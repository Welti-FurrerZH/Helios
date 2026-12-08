using System.Globalization;
using Helios.Modules.Customer.Infrastructure.Persistence;
using Helios.Modules.Item.Infrastructure.Persistence;
using Helios.Modules.Order.Infrastructure.Persistence;
using Helios.Modules.Project.Infrastructure.Persistence;
using Helios.Modules.SystemAdmin.Infrastructure.Persistence;
using Helios.Modules.Warehouse.Domain.Rental;
using Helios.Modules.Warehouse.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.LegacyImport;

/// <summary>
/// Übernimmt die Konten und Positionen des Mietkontos (Befehl <c>rent-accounts</c>; Entwurf Mietkonto
/// 7.2 bis 7.4, 7.6). Vorher: <c>customers</c>, <c>items</c>, <c>departments</c>, <c>dossiers</c>,
/// <c>orders</c>, <c>order-tasks</c>, <c>order-positions</c>. Danach <c>rent-journal</c>.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>Nur die Firma des Mandanten, nur die Arten 1 und 2, keine gelöschten Zeilen.</item>
/// <item>Ein Konto je Kunde und Art: das mit dem kleinsten Schlüssel; die Positionen der übrigen hängen daran.</item>
/// <item>
/// Wiederholbar über den alten Schlüssel: bereits übernommene Konten und Positionen bleiben, wie sie
/// sind (Mengen ändern sich im neuen System nur über Buchungen); neue kommen dazu. Einzig «fakturiert bis»
/// aus dem Altsystem (<c>LegacyBilledThrough</c>) wird bei jedem Lauf aus dem Export nachgeführt: Das
/// neue System ändert es nie (es führt <c>LastInvoicedThrough</c>), und nur so wirkt eine berichtigte
/// Ermittlung (Prüfbericht Mietperioden, Fehler A bis C) auch auf schon übernommene Positionen. Eine im
/// neuen System gelöschte Position bleibt auch dabei unberührt.
/// </item>
/// <item>
/// «Fakturiert bis» nach <see cref="RentBilledThroughRules"/>; Ersatzdatum, Zelle, Zukunft, Entwurf und
/// Perioden einer anderen Firma stehen als Befund mit dem alten Schlüssel im Bericht, getrennt nach offener und geschlossener Position.
/// </item>
/// <item>Der Bericht nennt nur Anzahlen, Saldo-Summen und alte Schlüssel.</item>
/// </list>
/// </remarks>
public static class RentAccountImport
{
    public const string Command = "rent-accounts";

    public const string AccountFile = "tblCustRentAccount.json";

    public const string LineFile = "tblCustRentAccountDetail.json";

    public static Task<int> RunAsync(
        IServiceProvider services,
        string exportDirectory,
        Guid tenantId,
        bool dryRun,
        string? reportPath,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(exportDirectory);
        return OrderImportRunner.RunAsync(
            reportPath,
            () => ImportAsync(services, exportDirectory, tenantId, dryRun, cancellationToken),
            cancellationToken);
    }

    private static async Task<OrderImportReport> ImportAsync(
        IServiceProvider services,
        string exportDirectory,
        Guid tenantId,
        bool dryRun,
        CancellationToken cancellationToken)
    {
        OrderImportRunner.RequireTenant(tenantId);
        var accountPath = OrderImportRunner.RequireFile(exportDirectory, AccountFile);
        var linePath = OrderImportRunner.RequireFile(exportDirectory, LineFile);
        var systemAdmin = services.GetRequiredService<SystemAdminDbContext>();
        var (legacyCompanyId, _) = await OrderLegacyCompany.FindAsync(systemAdmin, tenantId, cancellationToken);
        var report = new OrderImportReport
        {
            Command = Command,
            Tables = "tblCustRentAccount, tblCustRentAccountDetail",
            DryRun = dryRun,
            LegacyCompanyId = legacyCompanyId,
        };

        var run = new OrderImportRun(tenantId, dryRun, legacyCompanyId, report);
        var warehouse = services.GetRequiredService<WarehouseDbContext>();
        var orders = services.GetRequiredService<OrderDbContext>();
        var projects = services.GetRequiredService<ProjectDbContext>();
        var flow = new RentAccountImportFlow
        {
            Run = run,
            Customers = await OrderImportLookups.CustomersAsync(services.GetRequiredService<CustomerDbContext>(), tenantId, cancellationToken),
            Items = await RentImportLookups.ItemsAsync(services.GetRequiredService<ItemDbContext>(), tenantId, cancellationToken),
            Departments = await OrderImportLookups.DepartmentsAsync(systemAdmin, tenantId, cancellationToken),
            Existing = await RentImportLookups.AccountsAsync(warehouse, tenantId, cancellationToken),
            LoadBlock = (rows, token) => RentImportLookups.LineBlockAsync(orders, projects, warehouse, tenantId, rows, token),
            Persist = async (accounts, lines, token) =>
            {
                warehouse.AddRange(accounts);
                warehouse.AddRange(lines);
                await warehouse.SaveChangesAsync(token);
                warehouse.ChangeTracker.Clear();
            },
            UpdateBilledThrough = (changes, token) => RentImportLookups.UpdateBilledThroughAsync(warehouse, tenantId, changes, token),
        };

        await flow.RunAsync(accountPath, linePath, cancellationToken);
        return report;
    }
}

/// <summary>
/// Ablauf von <c>rent-accounts</c> ohne Datenbank: Nachschlagen und Speichern kommen von aussen, damit
/// sich Zuordnung, Zählung und Wiederholbarkeit ohne Datenbank prüfen lassen.
/// </summary>
internal sealed class RentAccountImportFlow
{
    public const int BlockSize = 1000;

    public const string AccountTable = "tblCustRentAccount";

    public const string LineTable = "tblCustRentAccountDetail";

    // Gründe, aus denen ein Konto nicht übernommen wird; seine Positionen tragen denselben (mit Saldo-Summe).
    public const string AccountDeleted = "Konto im Altsystem gelöscht";

    public const string AccountOtherCompany = "Konto einer anderen Firma";

    public const string AccountKindUnknown = "Konto weder Miete noch Kundenlager (intType)";

    public const string CustomerUnknown = "Kunde fehlt im neuen System";

    public const string AccountDeletedHere = "Konto im neuen System gelöscht";

    public const string AccountMissing = "Konto fehlt im Export";

    // Gründe, aus denen eine Position nicht übernommen wird.
    public const string LineDeleted = "Position im Altsystem gelöscht";

    public const string OrderMissingLegacy = "Auftrag fehlt im Altsystem";

    public const string OrderDeleted = "Auftrag gelöscht";

    public const string OrderMissing = "Auftrag fehlt im neuen System";

    public const string TaskMissing = "Auftrag ohne Etappe im neuen System";

    public const string ItemMissing = "Artikel fehlt im neuen System";

    // Befunde zu «fakturiert bis» (Prüfbericht Mietperioden, Abschnitt 4); im Bericht mit dem Zusatz
    // «offene Position» bzw. «geschlossene Position», damit die offenen nicht unter den geschlossenen untergehen.
    public const string BilledThroughFromFallback =
        "«fakturiert bis» aus einem Ersatzdatum: Periode ohne Bis-Datum, Bis der Rechnungszeile bzw. Periodenende der Rechnung eingesetzt";

    public const string UndatedPeriodCounted =
        "Periode ohne Bis-Datum mit Ersatzdatum (Rechnungszeile bzw. Rechnung) gezählt; «fakturiert bis» bestimmt eine andere Periode";

    public const string BilledThroughMovedToCellEnd =
        "«fakturiert bis» mitten in einer Zelle; die Rechnungszeile deckt die Zelle ab (Faktor), auf das Zellende gesetzt";

    public const string BilledThroughMidCellKept =
        "«fakturiert bis» mitten in einer Zelle; Abdeckung durch die Rechnungszeile nicht nachgewiesen (Faktor zu klein oder leer, Zeile fehlt oder gehört zu einer anderen Position), Wert behalten (Helios fakturiert die Zelle ganz; von Hand prüfen)";

    public const string BilledThroughFarFuture =
        "«fakturiert bis» mehr als 24 Monate nach dem Stichtag des Laufs; Wert behalten (von Hand prüfen)";

    public const string UnbookedLater =
        "Entwurf (oder fehlende bzw. gelöschte Rechnung oder Rechnungszeile) reicht weiter als die verbuchten Rechnungen; für «fakturiert bis» nicht gezählt";

    public const string OtherCompanyPeriods =
        "Rechnungsperioden einer anderen oder ohne Firma; für «fakturiert bis» nicht gezählt (wie im Original)";

    public const string OpenSuffix = " (offene Position)";

    public const string ClosedSuffix = " (geschlossene Position)";

    public const string BilledThroughUpdated = "«fakturiert bis» einer übernommenen Position nachgeführt";

    public const string LineDeletedHere = "Position im neuen System gelöscht";

    private readonly Dictionary<int, RentAccountId> _accountTargets = [];
    private readonly Dictionary<int, (string Reason, OrderSkip Kind)> _accountSkips = [];
    private readonly Dictionary<RentAccountId, RentAccountKind> _kinds = [];
    private readonly Dictionary<RentAccountId, Guid> _customers = [];
    private readonly Dictionary<string, (int Count, decimal Balance)> _skippedLines = new(StringComparer.Ordinal);
    private readonly Dictionary<Guid, HashSet<RentAccountKind>> _kindsByCustomer = [];

    public enum OrderSkip
    {
        /// <summary>Im Altsystem gelöscht (zählt als «gelöscht, nicht übernommen»).</summary>
        Deleted,

        /// <summary>Im neuen System nicht darstellbar (zählt als «nicht übernehmbar»).</summary>
        NotImported,

        /// <summary>Ein Verweis fehlt; ein späterer Lauf versucht es wieder (zählt als «fehlgeschlagen»).</summary>
        Failed,
    }

    public required OrderImportRun Run { get; init; }

    /// <summary>Alter Schlüssel des Kunden → Id.</summary>
    public required IReadOnlyDictionary<int, Guid> Customers { get; init; }

    /// <summary>Alter Schlüssel des Artikels → Momentaufnahme.</summary>
    public required IReadOnlyDictionary<int, RentImportItem> Items { get; init; }

    public required OrderDepartmentTargets Departments { get; init; }

    public required RentExistingAccounts Existing { get; init; }

    public required Func<IReadOnlyList<LegacyRentAccountLineRow>, CancellationToken, Task<RentLineBlockLookups>> LoadBlock { get; init; }

    /// <summary>Fügt neue Konten und Positionen hinzu und speichert (nicht im Probelauf).</summary>
    public required Func<IReadOnlyList<RentAccount>, IReadOnlyList<RentAccountLine>, CancellationToken, Task> Persist { get; init; }

    /// <summary>Setzt «fakturiert bis» bereits übernommener Positionen (nicht im Probelauf); liefert die Anzahl.</summary>
    public required Func<IReadOnlyList<RentBilledThroughChange>, CancellationToken, Task<int>> UpdateBilledThrough { get; init; }

    /// <summary>Stichtag des Laufs (Schweizer Tag); leer: der Tag von <see cref="OrderImportRun.Now"/>.</summary>
    public DateOnly? KeyDate { get; init; }

    /// <summary>Die in diesem Lauf nachgeführten «fakturiert bis» (nur im Probelauf behalten, sonst nach dem Speichern geleert).</summary>
    public List<RentBilledThroughChange> BilledThroughChanges { get; } = [];

    /// <summary>Die in diesem Lauf angelegten Konten (auch im Probelauf, dann nicht gespeichert).</summary>
    public List<RentAccount> CreatedAccounts { get; } = [];

    /// <summary>Die in diesem Lauf angelegten Positionen (nur im Probelauf behalten, sonst nach dem Speichern geleert).</summary>
    public List<RentAccountLine> CreatedLines { get; } = [];

    private OrderImportReport Report => Run.Report;

    private DateOnly Today => KeyDate ?? RentalValues.SwissDate(Run.Now);

    public async Task RunAsync(string accountPath, string linePath, CancellationToken cancellationToken)
    {
        // Erster Durchgang durch beide Exporte (Format, doppelte Schlüssel), bevor etwas gespeichert wird.
        var accounts = await OrderRowReader.ReadAllAsync(accountPath, LegacyRentAccountRow.Parse, cancellationToken);
        var duplicates = accounts.GroupBy(row => row.Id).Where(group => group.Count() > 1).Select(group => group.Key).ToList();
        if (duplicates.Count > 0)
        {
            throw new InvalidDataException($"Der Export '{Path.GetFileName(accountPath)}' enthält {LegacyRentAccountRow.IdColumn} mehrfach: {OrderFindings.JoinIds(duplicates)}.");
        }

        var scan = await OrderRowReader.ScanAsync(
            linePath,
            LegacyRentAccountLineRow.Parse,
            LegacyRentAccountLineRow.IdColumn,
            Run.BelongsToCompany,
            null,
            null,
            cancellationToken);

        var newAccounts = PlanAccounts(accounts);
        Report.Count(LineTable + ": Quellzeilen", scan.Rows);
        Report.SourceRows += scan.Rows;

        var pendingAccounts = newAccounts;
        await foreach (var block in OrderRowReader.ReadBlocksAsync(linePath, LegacyRentAccountLineRow.Parse, BlockSize, null, cancellationToken))
        {
            var rows = new List<LegacyRentAccountLineRow>(block.Count);
            foreach (var row in block)
            {
                if (Run.BelongsToCompany(row))
                {
                    rows.Add(row);
                }
                else
                {
                    Report.OtherCompany++;
                }
            }

            if (rows.Count == 0)
            {
                continue;
            }

            var lookups = await LoadBlock(rows, cancellationToken);
            var created = new List<RentAccountLine>();
            var changes = new List<RentBilledThroughChange>();
            foreach (var row in rows)
            {
                if (lookups.ExistingLines.TryGetValue(row.Id, out var existing))
                {
                    if (Refresh(row, existing) is { } change)
                    {
                        changes.Add(change);
                    }

                    continue;
                }

                if (MapLine(row, lookups) is { } line)
                {
                    created.Add(line);
                }
            }

            await SaveAsync(pendingAccounts, created, changes, cancellationToken);
            pendingAccounts = [];
        }

        if (pendingAccounts.Count > 0)
        {
            await SaveAsync(pendingAccounts, [], [], cancellationToken);
        }

        FinishReport();
    }

    /// <summary>Prüft die Konten, legt die Gruppen fest und erzeugt die neuen Konten.</summary>
    private List<RentAccount> PlanAccounts(IReadOnlyList<LegacyRentAccountRow> rows)
    {
        Report.Count(AccountTable + ": Quellzeilen", rows.Count);
        Report.SourceRows += rows.Count;
        var candidates = new List<RentAccountCandidate>();
        var deletedHere = new HashSet<(Guid CustomerId, RentAccountKind Kind)>();
        foreach (var row in rows)
        {
            if (!Run.BelongsToCompany(row))
            {
                Report.OtherCompany++;
                _accountSkips[row.Id] = (AccountOtherCompany, OrderSkip.NotImported);
                continue;
            }

            if (row.IsDeleted)
            {
                Report.SkippedDeleted++;
                Report.Count("nicht übernommen: " + AccountDeleted);
                _accountSkips[row.Id] = (AccountDeleted, OrderSkip.Deleted);
                continue;
            }

            if (RentLegacyValues.AccountKind(row.Type) is not { } kind)
            {
                Report.NotImported++;
                Report.Count(string.Create(CultureInfo.InvariantCulture, $"nicht übernommen: Konto der Art {row.Type}"));
                _accountSkips[row.Id] = (AccountKindUnknown, OrderSkip.NotImported);
                continue;
            }

            var customer = Run.Reference(Customers, row.CustomerId, "intCustomerID", "Kunde", LegacyRentAccountRow.IdColumn, row.Id, record: true, OrderImportRun.NotTaken);
            if (customer is null)
            {
                Report.Failed++;
                _accountSkips[row.Id] = (CustomerUnknown, OrderSkip.Failed);
                continue;
            }

            if (Existing.DeletedLegacyIds.Contains(row.Id))
            {
                Report.Unchanged++;
                Report.Count(AccountDeletedHere + "; unberührt");
                _accountSkips[row.Id] = (AccountDeletedHere, OrderSkip.NotImported);
                deletedHere.Add((customer.Value, kind));
                continue;
            }

            Report.Count(kind == RentAccountKind.Rent ? "Konten Art 1 (Miete)" : "Konten Art 2 (Kundenlager)");
            var department = Run.Reference(Departments.Departments, row.DepartmentId, "intCompDepID", "Bereich", LegacyRentAccountRow.IdColumn, row.Id, record: true);
            candidates.Add(new RentAccountCandidate(row.Id, customer.Value, kind, department));
        }

        // Ist ein Konto der Gruppe im neuen System gelöscht, entsteht es nicht über ein Doppel neu.
        foreach (var candidate in candidates.Where(candidate => deletedHere.Contains((candidate.CustomerId, candidate.Kind))))
        {
            Report.NotImported++;
            Report.Count(AccountDeletedHere + " (gleicher Kunde und Art); nicht übernommen");
            _accountSkips[candidate.LegacyId] = (AccountDeletedHere, OrderSkip.NotImported);
        }

        candidates.RemoveAll(candidate => deletedHere.Contains((candidate.CustomerId, candidate.Kind)));

        var stamps = rows.ToDictionary(row => row.Id, row => row.Stamp);
        var created = new List<RentAccount>();
        foreach (var group in RentAccountPlanner.Plan(candidates, Existing.ByLegacyId, Existing.ByCustomerKind))
        {
            RentAccountId target;
            if (group.ExistingTarget is { } existing)
            {
                target = existing;
                Report.Unchanged++;
                if (!group.IsLegacyTarget)
                {
                    Run.Findings.Add("Konto im neuen System schon angelegt (gleicher Kunde und Art); Positionen hängen daran", LegacyRentAccountRow.IdColumn, group.Keep.LegacyId);
                }
            }
            else
            {
                var account = RentAccount.ImportLegacy(group.Keep.LegacyId, group.Keep.CustomerId, group.Keep.Kind, group.Keep.DepartmentId);
                Run.Stamp(account, stamps[group.Keep.LegacyId]);
                created.Add(account);
                CreatedAccounts.Add(account);
                Report.Imported++;
                target = account.Id;
            }

            _kinds[target] = group.Keep.Kind;
            _customers[target] = group.Keep.CustomerId;
            foreach (var member in group.Members)
            {
                _accountTargets[member] = target;
            }

            foreach (var merged in group.Merged)
            {
                Report.NotImported++;
                Report.Count("Konto zusammengelegt (gleicher Kunde und Art; Positionen am Konto mit dem kleinsten Schlüssel)");
                Run.Findings.Add(
                    string.Create(CultureInfo.InvariantCulture, $"Konto zusammengelegt mit {group.Keep.LegacyId} (gleicher Kunde und Art)"),
                    LegacyRentAccountRow.IdColumn,
                    merged);
            }
        }

        return created;
    }

    /// <summary>Setzt eine Position um; <c>null</c>, wenn sie nicht übernommen wird (gezählt).</summary>
    private RentAccountLine? MapLine(LegacyRentAccountLineRow row, RentLineBlockLookups lookups)
    {
        const string column = LegacyRentAccountLineRow.IdColumn;
        if (row.IsDeleted)
        {
            return Skip(row, LineDeleted, OrderSkip.Deleted);
        }

        if (!_accountTargets.TryGetValue(row.AccountId, out var accountId))
        {
            return _accountSkips.TryGetValue(row.AccountId, out var accountSkip)
                ? Skip(row, accountSkip.Reason, accountSkip.Kind)
                : Skip(row, AccountMissing, OrderSkip.NotImported);
        }

        if (row.IsOrderMissing)
        {
            return Skip(row, OrderMissingLegacy, OrderSkip.NotImported);
        }

        if (row.IsOrderDeleted)
        {
            return Skip(row, OrderDeleted, OrderSkip.Deleted);
        }

        if (!lookups.Orders.TryGetValue(row.OrderId, out var order))
        {
            Run.Findings.Missing("intOrderID", "Auftrag", OrderImportRun.NotTaken, row.OrderId, column, row.Id);
            return Skip(row, OrderMissing, OrderSkip.Failed);
        }

        if (order.IsDeleted)
        {
            return Skip(row, OrderDeleted, OrderSkip.Deleted);
        }

        if (!Items.TryGetValue(row.ItemId, out var item))
        {
            Run.Findings.Missing("intItemID", "Artikel", OrderImportRun.NotTaken, row.ItemId, column, row.Id);
            return Skip(row, ItemMissing, OrderSkip.Failed);
        }

        var task = ResolveTask(row, order, lookups);
        if (task is null)
        {
            return Skip(row, TaskMissing, OrderSkip.Failed);
        }

        var reference = new RentLineReference(
            order.Id,
            task.Id,
            ResolvePosition(row, lookups),
            order.Number,
            order.OrderDate,
            task.Number,
            order.DossierId,
            ResolveDossierNumber(row, order, lookups),
            Run.Reference(Departments.Departments, row.DepartmentId, "intCompDepID", "Bereich", column, row.Id, record: true) ?? order.DepartmentId,
            Run.Reference(Departments.Branches, row.BranchId, "intCompDepBraID", "Sparte", column, row.Id, record: true) ?? order.BranchId,
            task.SchedulingDepartmentId,
            IsOrderDeleted: false);

        var snapshot = Snapshot(row, item);
        var billedThrough = BilledThrough(row, snapshot.Grid);
        if (row.IsQuantityMissing || row.IsReturnedQuantityMissing)
        {
            Report.Count("Menge oder Rücknahme leer (NULL); als 0 übernommen");
        }

        if (row.DateEntered is null || row.DateEntered.Value.Year <= OrderLegacyValues.EmptyDateYear)
        {
            Report.Count("Eingang leer; Erstelldatum übernommen");
        }

        var line = RentAccountLine.ImportLegacy(new RentAccountLineLegacyData
        {
            LegacyId = row.Id,
            AccountId = accountId,
            Reference = reference,
            Item = snapshot,
            Quantity = row.Quantity,
            ReturnedQuantity = row.ReturnedQuantity,
            EnteredAt = RentLegacyValues.EnteredAt(row.DateEntered, row.Stamp.CreatedAt, Run.Now),
            IsClosed = row.IsClosed,
            LegacyBilledThrough = billedThrough,
        });
        Run.Stamp(line, row.Stamp);
        Report.Imported++;
        Check(row, accountId);
        return line;
    }

    /// <summary>
    /// Eine bereits übernommene Position: bleibt, wie sie ist, ausser «fakturiert bis» aus dem Altsystem
    /// (siehe Klasse <see cref="RentAccountImport"/>). Eine im neuen System gelöschte Position bleibt ganz
    /// unberührt (wie ein dort gelöschtes Konto, <see cref="AccountDeletedHere"/>), ebenso eine im Altsystem
    /// inzwischen gelöschte. Liefert die Änderung oder <c>null</c>.
    /// </summary>
    private RentBilledThroughChange? Refresh(LegacyRentAccountLineRow row, RentImportExistingLine existing)
    {
        if (existing.IsDeleted)
        {
            Report.Unchanged++;
            Report.Count(LineDeletedHere + "; unberührt");
            return null;
        }

        if (row.IsDeleted)
        {
            Report.Unchanged++;
            return null;
        }

        var billedThrough = BilledThrough(row, existing.Grid);
        if (billedThrough == existing.LegacyBilledThrough)
        {
            Report.Unchanged++;
            return null;
        }

        Report.Updated++;
        Report.Count(BilledThroughUpdated);
        return new RentBilledThroughChange(existing.Id, billedThrough);
    }

    /// <summary>«Fakturiert bis» nach <see cref="RentBilledThroughRules"/>; jede Auffälligkeit als Befund mit dem alten Schlüssel.</summary>
    private DateOnly? BilledThrough(LegacyRentAccountLineRow row, RentGridKind grid)
    {
        var result = RentBilledThroughRules.Evaluate(row.BilledThroughSource, grid, Today);
        var suffix = row.IsClosed ? ClosedSuffix : OpenSuffix;
        void Note(string text) => Run.Findings.Add(text + suffix, LegacyRentAccountLineRow.IdColumn, row.Id);

        if (row.IsLastDateToFallback)
        {
            Note(BilledThroughFromFallback);
        }
        else if (row.UndatedPeriodCount > 0)
        {
            Note(UndatedPeriodCounted);
        }

        if (result.IsMidCell)
        {
            Note(result.MovedToCellEnd ? BilledThroughMovedToCellEnd : BilledThroughMidCellKept);
        }

        if (result.IsFarFuture)
        {
            Note(BilledThroughFarFuture);
        }

        if (result.IsUnbookedLater)
        {
            Note(UnbookedLater);
        }

        if (row.OtherCompanyPeriodCount > 0)
        {
            Note(OtherCompanyPeriods);
        }

        return result.Value;
    }

    private RentImportTask? ResolveTask(LegacyRentAccountLineRow row, RentImportOrder order, RentLineBlockLookups lookups)
    {
        if (lookups.Tasks.TryGetValue(row.TaskId, out var task) && !task.IsDeleted && task.OrderId == order.Id && !row.IsTaskDeleted)
        {
            return task;
        }

        if (!lookups.FirstTasks.TryGetValue(order.Id, out var first))
        {
            Run.Findings.Add("Auftrag ohne nicht gelöschte Etappe im neuen System; nicht übernommen", LegacyRentAccountLineRow.IdColumn, row.Id);
            return null;
        }

        Run.Findings.Add("Etappe fehlt, gelöscht oder gehört zu einem anderen Auftrag; erste Etappe des Auftrags übernommen", LegacyRentAccountLineRow.IdColumn, row.Id);
        return first;
    }

    private Guid? ResolvePosition(LegacyRentAccountLineRow row, RentLineBlockLookups lookups)
    {
        if (row.PositionId <= 0)
        {
            Report.Count("ohne Auftragsposition (intOrderDID leer)");
            return null;
        }

        if (!row.IsPositionMissing && lookups.Positions.TryGetValue(row.PositionId, out var position) && !position.IsDeleted)
        {
            return position.Id;
        }

        Report.Count("Auftragsposition fehlt oder gelöscht; ohne Auftragsposition übernommen");
        return null;
    }

    private long? ResolveDossierNumber(LegacyRentAccountLineRow row, RentImportOrder order, RentLineBlockLookups lookups)
    {
        if (order.DossierId is { } dossierId && lookups.DossierNumbers.TryGetValue(dossierId, out var number) && number is not null)
        {
            return number;
        }

        if (row.DossierNumber is { } legacyNumber && legacyNumber > 0)
        {
            Report.Count("Dossiernummer aus dem Export (Dossier im neuen System fehlt)");
            return legacyNumber;
        }

        return null;
    }

    /// <summary>Momentaufnahme aus dem Artikelstamm des Nachbaus; hat der Artikel keine Gruppe, Art und Lagermiete aus dem Export.</summary>
    private RentItemSnapshot Snapshot(LegacyRentAccountLineRow row, RentImportItem item)
    {
        if (item.GroupTypeNumber is { } typeNumber)
        {
            return new RentItemSnapshot(item.Id, typeNumber, item.IsWarehouseRent, item.HasSerialNumbers);
        }

        Report.Count("Artikel ohne Gruppe im neuen System; Art und Lagermiete aus dem Export");
        return new RentItemSnapshot(item.Id, Math.Max(0, row.ItemGroupType ?? 0), row.IsWarehouseRent, item.HasSerialNumbers || row.HasSerialNumbers);
    }

    /// <summary>Prüfungen 7.6 für eine übernommene Position.</summary>
    private void Check(LegacyRentAccountLineRow row, RentAccountId accountId)
    {
        const string column = LegacyRentAccountLineRow.IdColumn;
        var balance = row.Balance;
        if (balance < 0m)
        {
            Run.Findings.Add("Saldo kleiner als 0 (Altdaten; liefert keine Perioden)", column, row.Id);
        }

        if (row.IsClosed)
        {
            Report.Count("Positionen geschlossen");
        }
        else if (balance == 0m)
        {
            Report.Count("Positionen ausgeglichen (Saldo 0, offen)");
        }
        else
        {
            Report.Count("Positionen offen (Saldo ≠ 0)");
        }

        if (row.Quantity != row.JournalIn || row.ReturnedQuantity != row.JournalOut)
        {
            Run.Findings.Add("Menge oder Rücknahme weicht von den Summen des Journals ab (nicht korrigiert)", column, row.Id);
        }

        if (_kinds.TryGetValue(accountId, out var kind) && _customers.TryGetValue(accountId, out var customer))
        {
            if (!_kindsByCustomer.TryGetValue(customer, out var kinds))
            {
                kinds = [];
                _kindsByCustomer[customer] = kinds;
            }

            kinds.Add(kind);
        }
    }

    private RentAccountLine? Skip(LegacyRentAccountLineRow row, string reason, OrderSkip kind)
    {
        switch (kind)
        {
            case OrderSkip.Deleted:
                Report.SkippedDeleted++;
                break;
            case OrderSkip.Failed:
                Report.Failed++;
                break;
            default:
                Report.NotImported++;
                break;
        }

        Report.Count("Position nicht übernommen: " + reason);
        _skippedLines.TryGetValue(reason, out var sum);
        _skippedLines[reason] = (sum.Count + 1, sum.Balance + row.Balance);
        return null;
    }

    private async Task SaveAsync(
        List<RentAccount> accounts,
        List<RentAccountLine> lines,
        List<RentBilledThroughChange> changes,
        CancellationToken cancellationToken)
    {
        if (Run.DryRun)
        {
            CreatedLines.AddRange(lines);
            BilledThroughChanges.AddRange(changes);
            return;
        }

        if (accounts.Count > 0 || lines.Count > 0)
        {
            await Persist(accounts, lines, cancellationToken);
            Report.Batches++;
        }

        if (changes.Count > 0)
        {
            var updated = await UpdateBilledThrough(changes, cancellationToken);
            if (updated < changes.Count)
            {
                Report.Count("«fakturiert bis»: Position beim Nachführen nicht gefunden", changes.Count - updated);
            }

            Report.Batches++;
        }
    }

    private void FinishReport()
    {
        foreach (var (reason, sum) in _skippedLines.OrderBy(entry => entry.Key, StringComparer.Ordinal))
        {
            Report.Issues.Add(string.Create(
                CultureInfo.InvariantCulture,
                $"Positionen nicht übernommen ({reason}): {sum.Count}, Saldo-Summe {RentLegacyValues.Amount(sum.Balance)}."));
        }

        var both = _kindsByCustomer.Count(entry => entry.Value.Count > 1);
        if (both > 0)
        {
            Report.Count("Kunden mit Positionen in beiden Kontoarten", both);
        }

        Run.Finish();
    }
}
