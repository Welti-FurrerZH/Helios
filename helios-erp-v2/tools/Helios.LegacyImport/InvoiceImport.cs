using System.Globalization;
using Helios.Modules.Invoice.Domain.Calculation;
using Helios.Modules.Invoice.Domain.Invoices;
using Helios.Modules.Invoice.Infrastructure.Persistence;
using Helios.Modules.Order.Infrastructure.Persistence;
using Helios.Modules.SystemAdmin.Infrastructure.Persistence;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Pricing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.LegacyImport;

/// <summary>
/// Übernimmt die Rechnungen und Gutschriften des Altsystems als Belege (Befehl <c>invoices</c>; Paket
/// R8, Entwurf Rechnung Abschnitt 7; Register C-067). Vorher die Stammdaten sowie «dossiers»,
/// «orders», «order-tasks» und «order-positions»; danach «invoice-number-counter», «order-links» und
/// «order-report-links».
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// Liest nur die exportierten Dateien <c>tblInvoice.json</c>, <c>tblInvoiceDetail.json</c> und
/// <c>tblInvoiceItemPeriod.json</c> (Abfragen <c>exports/invoices.tblInvoice.sql</c>,
/// <c>invoices.tblInvoiceDetail.sql</c>, <c>invoices.tblInvoiceItemPeriod.sql</c>); nie eine Datenbank des Altsystems.
/// Rechnungen und Positionen sind nach <c>intInvoiceID</c> sortiert und werden als Strom
/// nebeneinander gelesen; gespeichert wird in Blöcken von <see cref="BlockSize"/> Rechnungen.
/// </item>
/// <item>
/// Eine Rechnung entsteht als Ganzes (Kopf, Positionen, Perioden, MwSt.-Summen) über
/// <see cref="InvoiceDocument.ImportLegacy"/>: ein Beleg ohne Positionen ist nie sichtbar. Darum gibt
/// es keine eigenen Befehle für Positionen und Perioden (Abweichung von Entwurf 7.3).
/// </item>
/// <item>
/// Belege: Beträge, Nummern, Sätze, Texte und Daten werden übernommen, wie sie gespeichert sind,
/// nie neu gerechnet. Der Bericht zählt nur, wie viele Rechnungen bei einer Neuberechnung abwichen.
/// </item>
/// <item>
/// Stichjahr <c>--from-year</c> (Vorgabe 2020): Rechnungen mit früherem Rechnungsdatum bleiben im
/// Altsystem. Entwürfe (Status 35) ab dem Stichjahr werden übernommen und bleiben Entwürfe.
/// </item>
/// <item>
/// Wiederholbar über den alten Schlüssel (<c>LegacyId</c>): Eine bereits übernommene Rechnung, die im
/// neuen System seither geändert wurde, bleibt unberührt und steht im Bericht. Eine unberührte wird
/// neu aufgebaut (gleiche Id), wenn das Altsystem sie seither gespeichert hat, ein Verweis des Kopfs
/// neu zuordenbar ist oder <c>--rebuild</c> gesetzt ist; ihr Journal aus dem neuen System bleibt dabei
/// erhalten. Hat das Altsystem sie gelöscht, wird sie entfernt, ausser eine Akonto-Anrechnung, eine
/// Gutschrift oder eine Auftragsposition des neuen Systems verweist auf sie.
/// </item>
/// <item>
/// Verweise über den Schlüssel des Altsystems; 0 oder nicht auffindbar heisst leer, der alte
/// Schlüssel steht im Bericht. Der Bericht nennt Zeilen nur mit alten Schlüsseln, nie Namen und nie
/// Beträge einzelner Rechnungen.
/// </item>
/// </list>
/// </remarks>
public static class InvoiceImport
{
    public const string Command = "invoices";

    public const string InvoiceFile = "tblInvoice.json";

    public const string LineFile = "tblInvoiceDetail.json";

    public const string PeriodFile = "tblInvoiceItemPeriod.json";

    /// <summary>Rechnungen je Speichervorgang.</summary>
    public const int BlockSize = 500;

    /// <summary>Übernahme mit den Vorgaben (ab 2020).</summary>
    public static Task<int> RunAsync(
        IServiceProvider services,
        string exportDirectory,
        Guid tenantId,
        bool dryRun,
        string? reportPath,
        CancellationToken cancellationToken) =>
        RunAsync(services, exportDirectory, tenantId, dryRun, reportPath, InvoiceImportOptions.Default, cancellationToken);

    /// <summary>Übernahme mit den Schaltern der Befehlszeile (<c>--from-year</c>, <c>--rebuild</c>, <c>--advance-accounts</c>).</summary>
    public static Task<int> RunAsync(
        IServiceProvider services,
        string exportDirectory,
        Guid tenantId,
        bool dryRun,
        string? reportPath,
        IReadOnlyList<string> arguments,
        CancellationToken cancellationToken)
    {
        InvoiceImportOptions options;
        try
        {
            options = InvoiceImportOptions.Parse(arguments);
        }
        catch (ArgumentException exception)
        {
            Console.Error.WriteLine("Abbruch: " + exception.Message);
            return Task.FromResult(1);
        }

        return RunAsync(services, exportDirectory, tenantId, dryRun, reportPath, options, cancellationToken);
    }

    /// <summary>Führt die Übernahme aus; 0 = in Ordnung, 1 = Abbruch, 2 = Zeilen fehlgeschlagen.</summary>
    public static Task<int> RunAsync(
        IServiceProvider services,
        string exportDirectory,
        Guid tenantId,
        bool dryRun,
        string? reportPath,
        InvoiceImportOptions options,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(exportDirectory);
        ArgumentNullException.ThrowIfNull(options);
        return OrderImportRunner.RunAsync(
            reportPath,
            () => ImportAsync(services, exportDirectory, tenantId, dryRun, options, cancellationToken),
            cancellationToken);
    }

    /// <summary>
    /// Die übernommenen, nicht gelöschten Rechnungen nach <c>intInvoiceID</c> für die Verweise der
    /// Auftragspositionen und Ist-Zeilen («order-links», «order-report-links»); <c>null</c>, solange
    /// keine Rechnung übernommen ist.
    /// </summary>
    internal static async Task<IReadOnlyDictionary<int, Guid>?> TargetsAsync(IServiceProvider services, Guid tenantId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(services);
        var context = services.GetRequiredService<InvoiceDbContext>();
        var invoices = await InvoiceImportStore.KnownQuery(context, tenantId)
            .Where(invoice => !invoice.IsDeleted)
            .Select(invoice => new { invoice.Id, LegacyId = invoice.LegacyId!.Value })
            .ToListAsync(cancellationToken);
        if (invoices.Count == 0)
        {
            return null;
        }

        var map = new Dictionary<int, Guid>(invoices.Count);
        foreach (var invoice in invoices)
        {
            map.TryAdd(invoice.LegacyId, invoice.Id.Value);
        }

        return map;
    }

    private static async Task<OrderImportReport> ImportAsync(
        IServiceProvider services,
        string exportDirectory,
        Guid tenantId,
        bool dryRun,
        InvoiceImportOptions options,
        CancellationToken cancellationToken)
    {
        OrderImportRunner.RequireTenant(tenantId);
        var invoicePath = OrderImportRunner.RequireFile(exportDirectory, InvoiceFile);
        var linePath = OrderImportRunner.RequireFile(exportDirectory, LineFile);
        var periodPath = OrderImportRunner.RequireFile(exportDirectory, PeriodFile);

        var systemAdmin = services.GetRequiredService<SystemAdminDbContext>();
        var (legacyCompanyId, _) = await OrderLegacyCompany.FindAsync(systemAdmin, tenantId, cancellationToken);
        var report = new OrderImportReport
        {
            Command = Command,
            Tables = "tblInvoice, tblInvoiceDetail, tblInvoiceItemPeriod",
            DryRun = dryRun,
            LegacyCompanyId = legacyCompanyId,
        };
        var run = new OrderImportRun(tenantId, dryRun, legacyCompanyId, report);
        var context = services.GetRequiredService<InvoiceDbContext>();
        var orderContext = services.GetRequiredService<OrderDbContext>();
        var targets = await InvoiceImportTargets.LoadAsync(services, tenantId, cancellationToken);
        if (targets.Customers.Count == 0 || targets.Departments.Count == 0)
        {
            throw new InvalidDataException("Im neuen System gibt es keine übernommenen Kunden oder Bereiche. Zuerst die Stammdaten übernehmen.");
        }

        var flow = new InvoiceImportFlow
        {
            Run = run,
            Context = context,
            Targets = targets,
            Options = options,
            Today = DateOnly.FromDateTime(DateTime.Today),
            Known = await InvoiceImportStore.KnownAsync(context, tenantId, cancellationToken),
            LoadExisting = (ids, token) => InvoiceImportStore.HeadsQuery(context, tenantId, ids).ToListAsync(token),
            LoadPositions = (ids, token) => OrderReportLookups.PositionsAsync(orderContext, tenantId, ids, token),
            LoadAdvanceUse = (ids, token) => InvoiceImportStore.AdvanceUseAsync(context, tenantId, ids, token),
            LoadJournal = (ids, token) => InvoiceImportStore.JournalQuery(context, tenantId, ids).ToListAsync(token),
            LoadUsage = (ids, token) => InvoiceImportStore.UsageAsync(context, orderContext, tenantId, ids, token),
            Persist = (removeIds, token) => InvoiceImportStore.PersistAsync(context, tenantId, removeIds, token),
        };

        await flow.RunAsync(invoicePath, linePath, periodPath, cancellationToken);
        return report;
    }
}

/// <summary>
/// Der Ablauf des Befehls «invoices». Nachschlagetabellen, das Laden bereits übernommener Rechnungen
/// und das Speichern kommen von aussen, damit sich Zuordnung, Zählung und Wiederholbarkeit ohne
/// Datenbank prüfen lassen.
/// </summary>
internal sealed class InvoiceImportFlow
{
    public const string Column = "intInvoiceID";

    public const string LineColumn = "intInvoiceDID";

    public const string PeriodColumn = "intInvoiceItemPeriodID";

    public const string InvoiceTable = "tblInvoice";

    public const string LineTable = "tblInvoiceDetail";

    public const string PeriodTable = "tblInvoiceItemPeriod";

    // Gründe, aus denen eine Rechnung nicht übernommen wird; ihre Positionen und Perioden tragen denselben.
    public const string Deleted = "Rechnung im Altsystem gelöscht";

    public const string BeforeYear = "Rechnung vor dem Stichjahr (bleibt im Altsystem)";

    public const string WithoutDate = "Rechnung ohne Rechnungs- und Erstelldatum";

    public const string OtherCompany = "Rechnung einer anderen Firma";

    public const string InvoiceMissing = "Rechnung fehlt im Export";

    public const string ChangedHere = "Rechnung im neuen System geändert oder gelöscht (unberührt)";

    public const string RowDeleted = "im Altsystem gelöscht";

    /// <summary>Befund: Die Rechnung ist im neuen System als Akonto angerechnet und bleibt darum, wie sie ist.</summary>
    public const string UsedAsAdvance = "im neuen System als Akonto angerechnet; weder neu aufgebaut noch entfernt";

    /// <summary>Grund für Positionen einer im Altsystem gelöschten Rechnung, die im neuen System verwendet wird.</summary>
    public const string UsedHere = "Rechnung im neuen System verwendet (bleibt bestehen)";

    /// <summary>Zählung: Journaleinträge, die ein Neuaufbau mit derselben Id wieder anlegt (uebernahme/B4).</summary>
    public const string JournalKept = "Journal beim Neuaufbau behalten (Einträge)";

    private readonly Dictionary<long, List<int>> _numbers = [];
    private readonly Dictionary<int, List<LegacyInvoiceLinePeriodRow>> _periodsByLine = [];
    private readonly HashSet<int> _accountedPeriods = [];
    private List<LegacyInvoiceLinePeriodRow> _periods = [];
    private OrderTextConverter? _headTexts;
    private OrderTextConverter? _lineTexts;

    public required OrderImportRun Run { get; init; }

    public required DbContext Context { get; init; }

    public required InvoiceImportTargets Targets { get; init; }

    public required InvoiceImportOptions Options { get; init; }

    /// <summary>Heute: für «Entwürfe älter als ein Jahr».</summary>
    public required DateOnly Today { get; init; }

    /// <summary>Bereits übernommene Rechnungen: alter Schlüssel → Id.</summary>
    public required Dictionary<int, Guid> Known { get; init; }

    /// <summary>Lädt die Köpfe bereits übernommener Rechnungen zu alten Schlüsseln; nicht verfolgt.</summary>
    public required Func<IReadOnlyList<int>, CancellationToken, Task<List<InvoiceDocument>>> LoadExisting { get; init; }

    /// <summary>Auftragspositionen zu alten Schlüsseln (<c>intOrderDID</c>), je Block.</summary>
    public required Func<IReadOnlyCollection<int>, CancellationToken, Task<Dictionary<int, OrderReportPositionTarget>>> LoadPositions { get; init; }

    /// <summary>
    /// Welche der genannten Rechnungen eine andere Rechnung des neuen Systems als Akonto anrechnet; sie
    /// werden nie entfernt oder neu aufgebaut (der Abzug verweist auf sie).
    /// </summary>
    public required Func<IReadOnlyCollection<Guid>, CancellationToken, Task<HashSet<Guid>>> LoadAdvanceUse { get; init; }

    /// <summary>
    /// Das Journal der genannten Rechnungen (auch logisch gelöschte Einträge), nicht verfolgt. Drucken,
    /// «Gutschrift angelegt» und «Aufträge schliessen» ändern den Kopf einer übernommenen Rechnung nicht,
    /// sie gilt danach weiter als unberührt; ein Neuaufbau legt ihr Journal darum mit denselben Ids
    /// wieder an (uebernahme/B4). Ohne Angabe: kein Journal.
    /// </summary>
    public Func<IReadOnlyCollection<Guid>, CancellationToken, Task<List<InvoiceJournalEntry>>> LoadJournal { get; init; } =
        (_, _) => Task.FromResult(new List<InvoiceJournalEntry>());

    /// <summary>
    /// Welche der genannten Rechnungen das neue System verwendet, je Id mit dem Grund: eine Gutschrift
    /// (<c>SourceInvoiceId</c>) oder Auftragspositionen (<c>InvoiceId</c>, z. B. Status 99 aus «Aufträge
    /// schliessen») verweisen auf sie. Eine im Altsystem gelöschte Rechnung wird dann nicht entfernt
    /// (uebernahme/B4). Ohne Angabe: keine.
    /// </summary>
    public Func<IReadOnlyCollection<Guid>, CancellationToken, Task<Dictionary<Guid, string>>> LoadUsage { get; init; } =
        (_, _) => Task.FromResult(new Dictionary<Guid, string>());

    /// <summary>
    /// Speichert den Block: entfernt die genannten Rechnungen aus der Datenbank und speichert die neuen
    /// in einer Transaktion. Wird im Probelauf nie aufgerufen.
    /// </summary>
    public required Func<IReadOnlyCollection<Guid>, CancellationToken, Task> Persist { get; init; }

    public int BlockSize { get; init; } = InvoiceImport.BlockSize;

    private OrderImportReport Report => Run.Report;

    private OrderTextConverter HeadTexts => _headTexts ??= new OrderTextConverter(Run, Column);

    private OrderTextConverter LineTexts => _lineTexts ??= new OrderTextConverter(Run, LineColumn);

    /// <summary>Liest die drei Exporte, übernimmt die Rechnungen und schreibt die Befunde in den Bericht.</summary>
    public async Task RunAsync(string invoicePath, string linePath, string periodPath, CancellationToken cancellationToken)
    {
        _periods = await InvoiceExports.ReadPeriodsAsync(periodPath, cancellationToken);
        foreach (var period in _periods)
        {
            if (!period.IsDeleted && period.LineId > 0)
            {
                if (!_periodsByLine.TryGetValue(period.LineId, out var list))
                {
                    list = [];
                    _periodsByLine[period.LineId] = list;
                }

                list.Add(period);
            }
        }

        await using var lines = InvoiceLineReader.Open(linePath, cancellationToken);
        await using var invoices = OfferJsonRows<LegacyInvoiceRow>.Open(invoicePath, LegacyInvoiceRow.Parse, cancellationToken);
        var block = new List<InvoiceEntry>(BlockSize);
        var lastId = int.MinValue;
        while (await invoices.NextAsync() is { } row)
        {
            if (row.Id <= lastId)
            {
                throw new InvalidDataException(
                    $"Der Export '{invoices.FileName}' ist nicht nach intInvoiceID sortiert oder nennt einen Schlüssel doppelt (Zeile {invoices.RowNumber}); die Abfrage unter exports/ sortiert ihn, bitte unverändert ausführen.");
            }

            lastId = row.Id;
            var (rowLines, orphans) = await lines.TakeAsync(row.Id);
            SkipLines(orphans, InvoiceMissing, list: true);
            block.Add(new InvoiceEntry(row, rowLines));
            if (block.Count >= BlockSize)
            {
                await ProcessBlockAsync(block, cancellationToken);
                block.Clear();
            }
        }

        if (block.Count > 0)
        {
            await ProcessBlockAsync(block, cancellationToken);
        }

        await foreach (var rest in lines.RestAsync(InvoiceLineReader.RestBlockSize))
        {
            SkipLines(rest, InvoiceMissing, list: true);
        }

        FinishPeriods();
        FinishNumbers();
        Report.SourceRows = invoices.RowNumber + lines.ReadRows + _periods.Count;
        Report.Counts[$"{InvoiceTable}: Quellzeilen"] = invoices.RowNumber;
        Report.Counts[$"{LineTable}: Quellzeilen"] = lines.ReadRows;
        Report.Counts[$"{PeriodTable}: Quellzeilen"] = _periods.Count;
        Report.Counts["Stichjahr (--from-year)"] = Options.FromYear;
        if (Options.AdvanceAccountNumbers.Count == 0)
        {
            Report.Issues.Add(
                "Akonto: Ohne --advance-accounts gilt keine übernommene Position als Akontoposition (R-50). " +
                "Für die Anrechnung alter Akontorechnungen den Befehl mit den Kontonummern der Einstellung Helios:Invoice:AdvanceAccountNumbers und --rebuild wiederholen.");
        }

        Run.Finish();
    }

    /// <summary>
    /// Bildet die Daten einer Rechnung für <see cref="InvoiceDocument.ImportLegacy"/> aus den Zeilen des
    /// Altsystems. Rechnet nichts: Beträge, Sätze und Nummern bleiben, wie sie gespeichert sind.
    /// </summary>
    /// <param name="row">Der Kopf.</param>
    /// <param name="lines">Die nicht gelöschten Positionen in der Reihenfolge ihres Schlüssels.</param>
    /// <param name="positions">Auftragspositionen des Blocks nach <c>intOrderDID</c>.</param>
    /// <param name="id">Id der Rechnung im neuen System.</param>
    /// <param name="record">Befunde vermerken.</param>
    public InvoiceLegacyData Build(
        LegacyInvoiceRow row,
        IReadOnlyList<LegacyInvoiceLineRow> lines,
        IReadOnlyDictionary<int, OrderReportPositionTarget> positions,
        InvoiceDocumentId id,
        bool record)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentNullException.ThrowIfNull(positions);

        var number = InvoiceLegacyValues.Number(row.Number);
        var (status, isStatusKnown) = InvoiceLegacyValues.Status(row.Status, number is not null);
        var (paymentSlip, isSlipKnown) = InvoiceLegacyValues.PaymentSlip(row.PaymentSlip);
        var reference = InvoiceLegacyValues.PaymentReference(row.PaymentSlipLine, row.PaymentSlip);
        var (rate, rateReplaced) = InvoiceLegacyValues.ExchangeRate(row.ExchangeRate);
        var header = BuildHeader(row, paymentSlip, rate, record);
        if (record)
        {
            if (!isStatusKnown)
            {
                Run.Findings.Add(
                    string.Create(CultureInfo.InvariantCulture, $"Status {row.Status?.ToString(CultureInfo.InvariantCulture) ?? "leer"} im Altsystem; übernommen als {status}"),
                    Column,
                    row.Id);
            }

            if (!isSlipKnown)
            {
                Run.Findings.Add("Art des Zahlscheins (IsISR) unbekannt; übernommen als «ohne»", Column, row.Id);
            }

            if (reference.IsLost)
            {
                Run.Findings.Add("Zahlungsreferenz (strISRNumber) nicht lesbar; leer übernommen", Column, row.Id);
            }

            if (rateReplaced)
            {
                Report.Count("Kurs leer oder nicht positiv (intConversionRate); übernommen als 1");
            }
        }

        var legacyLines = new List<InvoiceLegacyLineData>(lines.Count);
        var sequence = 0;
        foreach (var line in lines)
        {
            sequence++;
            legacyLines.Add(BuildLine(row, header, line, sequence, positions, record));
        }

        return new InvoiceLegacyData
        {
            Id = id,
            LegacyId = row.Id,
            Number = number,
            Status = status,
            Header = header,
            NetAmount = row.NetAmount,
            DiscountAmount = row.DiscountAmount,
            VatAmount = row.VatAmount,
            GrossAmount = row.GrossAmount,
            NetAmountForeign = row.NetAmountForeign,
            DiscountAmountForeign = row.DiscountAmountForeign,
            VatAmountForeign = row.VatAmountForeign,
            GrossAmountForeign = row.GrossAmountForeign,
            RoundingDifference = InvoiceLegacyValues.RoundingDifference(row.RoundingDifference),
            PaymentReferenceType = reference.Type,
            PaymentReference = reference.Reference,
            Lines = legacyLines,
            VatTotals = InvoiceLegacyValues.VatTotals(legacyLines),
        };
    }

    private async Task ProcessBlockAsync(List<InvoiceEntry> block, CancellationToken cancellationToken)
    {
        var entries = new List<InvoiceEntry>(block.Count);
        foreach (var entry in block)
        {
            if (Run.BelongsToCompany(entry.Row))
            {
                entries.Add(entry);
            }
            else
            {
                Report.OtherCompany++;
                SkipLines(entry.Lines, OtherCompany, list: false);
            }
        }

        var existingIds = entries.Select(entry => entry.Row.Id).Where(Known.ContainsKey).ToList();
        var existing = existingIds.Count == 0
            ? []
            : (await LoadExisting(existingIds, cancellationToken)).Where(invoice => invoice.LegacyId is not null).ToDictionary(invoice => invoice.LegacyId!.Value);
        var usedAsAdvance = existing.Count == 0
            ? []
            : await LoadAdvanceUse(existing.Values.Select(invoice => invoice.Id.Value).ToList(), cancellationToken);

        // uebernahme/B4: Verweist eine Gutschrift oder eine Auftragsposition auf eine im Altsystem
        // gelöschte Rechnung, bleibt sie bestehen (wie beim Akonto).
        var deletedIds = entries
            .Where(entry => entry.Row.IsDeleted && existing.ContainsKey(entry.Row.Id))
            .Select(entry => existing[entry.Row.Id].Id.Value)
            .ToList();
        var usage = deletedIds.Count == 0 ? [] : await LoadUsage(deletedIds, cancellationToken);

        // Zuerst entscheiden, dann die Auftragspositionen der Rechnungen nachschlagen, die entstehen.
        var plans = new List<(InvoiceEntry Entry, InvoiceDocumentId Id, bool IsRebuild)>();
        var removeIds = new List<Guid>();
        foreach (var entry in entries)
        {
            var row = entry.Row;
            var year = InvoiceLegacyValues.Year(row.InvoiceDate, row.Stamp.CreatedAt);
            if (!row.IsDeleted)
            {
                Report.Count(string.Create(
                    CultureInfo.InvariantCulture,
                    $"Altsystem {(year is { } known ? known.ToString(CultureInfo.InvariantCulture) : "ohne Datum")}: Status {row.Status?.ToString(CultureInfo.InvariantCulture) ?? "leer"}"));
            }

            if (Known.TryGetValue(row.Id, out var knownId))
            {
                PlanExisting(entry, existing.GetValueOrDefault(row.Id), knownId, usedAsAdvance, usage, plans, removeIds);
                continue;
            }

            var skip = row.IsDeleted ? Deleted
                : year is null ? WithoutDate
                : !Options.Includes(year.Value) ? BeforeYear
                : null;
            if (skip is not null)
            {
                SkipInvoice(entry, skip);
                continue;
            }

            plans.Add((entry, InvoiceDocumentId.New(), false));
        }

        var positionIds = plans
            .SelectMany(plan => plan.Entry.Lines)
            .Where(line => !line.IsDeleted && line.OrderPositionId > 0)
            .Select(line => line.OrderPositionId)
            .Distinct()
            .ToList();
        var positions = positionIds.Count == 0 ? [] : await LoadPositions(positionIds, cancellationToken);

        var rebuilt = new List<Guid>();
        foreach (var (entry, id, isRebuild) in plans)
        {
            if (CreateOne(entry, id, isRebuild, positions))
            {
                if (isRebuild)
                {
                    rebuilt.Add(id.Value);
                }
            }
            else if (isRebuild)
            {
                // Lässt sich die Rechnung nicht neu aufbauen, bleibt die bestehende.
                removeIds.Remove(id.Value);
            }
        }

        await KeepJournalAsync(rebuilt, cancellationToken);

        if (!Run.DryRun)
        {
            await Persist(removeIds, cancellationToken);
        }

        Context.ChangeTracker.Clear();
        Report.Batches++;
    }

    /// <summary>
    /// uebernahme/B4: Das Journal einer neu aufgebauten Rechnung (Druck, «Gutschrift angelegt»,
    /// «Aufträge geschlossen») entsteht mit denselben Ids, Zeitpunkten und Benutzern wieder; Persist
    /// entfernt es zusammen mit der alten Rechnung und speichert es mit der neuen in derselben Transaktion.
    /// </summary>
    private async Task KeepJournalAsync(List<Guid> rebuilt, CancellationToken cancellationToken)
    {
        if (rebuilt.Count == 0)
        {
            return;
        }

        var journal = await LoadJournal(rebuilt, cancellationToken);
        foreach (var entry in journal)
        {
            Context.Add(entry);
        }

        if (journal.Count > 0)
        {
            Report.Count(JournalKept, journal.Count);
        }
    }

    private void PlanExisting(
        InvoiceEntry entry,
        InvoiceDocument? invoice,
        Guid knownId,
        HashSet<Guid> usedAsAdvance,
        Dictionary<Guid, string> usage,
        List<(InvoiceEntry Entry, InvoiceDocumentId Id, bool IsRebuild)> plans,
        List<Guid> removeIds)
    {
        var row = entry.Row;
        NoteNumber(row);
        if (invoice is null)
        {
            // Zwischen dem Laden der Schlüssel und dem Block entfernt: nichts tun.
            Report.Unchanged++;
            AccountLines(entry.Lines);
            return;
        }

        if (invoice.IsDeleted)
        {
            Report.Unchanged++;
            Report.Count("im neuen System gelöscht; unberührt");
            SkipLines(entry.Lines, ChangedHere, list: false);
            return;
        }

        if (!OrderImportRun.IsUntouchedSinceImport(invoice, row.Stamp) || !invoice.IsLegacy)
        {
            Report.NotUpdatedChanged++;
            Run.Findings.Add(
                row.IsDeleted
                    ? "im Altsystem inzwischen gelöscht, im neuen System aber geändert; bleibt bestehen"
                    : "im neuen System seit der Übernahme geändert; nicht nachgeführt",
                Column,
                row.Id);
            SkipLines(entry.Lines, ChangedHere, list: false);
            return;
        }

        var legacyModifiedAt = row.Stamp.UpdatedAt is { } updated ? OrderImportRun.ToOffset(updated) : (DateTimeOffset?)null;
        var isUnchanged = !row.IsDeleted && !Options.Rebuild && invoice.ModifiedAt == legacyModifiedAt && !HeadReferencesDiffer(invoice, row);
        if (!isUnchanged && usedAsAdvance.Contains(knownId))
        {
            Report.NotUpdatedChanged++;
            Run.Findings.Add(UsedAsAdvance, Column, row.Id);
            SkipLines(entry.Lines, ChangedHere, list: false);
            return;
        }

        if (row.IsDeleted)
        {
            if (usage.TryGetValue(knownId, out var usedBy))
            {
                Report.NotUpdatedChanged++;
                Run.Findings.Add($"im Altsystem inzwischen gelöscht, im neuen System aber verwendet ({usedBy}); bleibt bestehen", Column, row.Id);
                SkipLines(entry.Lines, UsedHere, list: false);
                return;
            }

            removeIds.Add(knownId);
            Known.Remove(row.Id);
            Report.MarkedDeleted++;
            Run.Findings.Add(
                invoice.Number is null
                    ? "im Altsystem inzwischen gelöscht; im neuen System entfernt"
                    : "definitive Rechnung im Altsystem inzwischen gelöscht (F-10); im neuen System entfernt",
                Column,
                row.Id);
            SkipLines(entry.Lines, Deleted, list: false);
            return;
        }

        if (isUnchanged)
        {
            Report.Unchanged++;
            AccountLines(entry.Lines);
            return;
        }

        removeIds.Add(knownId);
        plans.Add((entry, InvoiceDocumentId.From(knownId), true));
    }

    private bool CreateOne(InvoiceEntry entry, InvoiceDocumentId id, bool isRebuild, IReadOnlyDictionary<int, OrderReportPositionTarget> positions)
    {
        var row = entry.Row;
        var lines = new List<LegacyInvoiceLineRow>(entry.Lines.Count);
        foreach (var line in entry.Lines)
        {
            if (line.IsDeleted)
            {
                SkipLine(line, RowDeleted, list: false);
            }
            else
            {
                lines.Add(line);
            }
        }

        InvoiceDocument invoice;
        try
        {
            invoice = InvoiceDocument.ImportLegacy(Build(row, lines, positions, id, record: true));
        }
        catch (Exception exception) when (exception is DomainException or ArgumentException)
        {
            Report.Failed++;
            Run.Findings.Add($"nicht übernommen: {exception.Message}", Column, row.Id);
            return false;
        }

        Stamp(invoice, row, lines);
        Context.Add(invoice);
        Known[row.Id] = invoice.Id.Value;
        if (!isRebuild)
        {
            NoteNumber(row);
            Report.Imported++;
        }
        else
        {
            Report.Updated++;
        }

        Report.Count($"{LineTable}: übernommen", lines.Count);
        Report.Count($"{PeriodTable}: übernommen", invoice.Lines.Sum(line => line.Periods.Count));
        Inspect(invoice, row, lines);
        return true;
    }

    private InvoiceHeaderData BuildHeader(LegacyInvoiceRow row, PaymentSlipKind paymentSlip, decimal rate, bool record)
    {
        var customer = row.CustomerId > 0 && Targets.Customers.TryGetValue(row.CustomerId, out var foundCustomer) ? foundCustomer : null;
        if (record)
        {
            if (row.CustomerId > 0 && customer is null)
            {
                Run.Findings.Missing("intCustomerID", "Kunde", OrderImportRun.TakenWithout, row.CustomerId, Column, row.Id);
            }

            CountEmpty(row.DossierId, "Dossier (intProjectID)");
            CountEmpty(row.CustomerId, "Kunde (intCustomerID)");
            CountEmpty(row.CurrencyId, "Währung (intCurrencyID)");
            CountEmpty(row.BankId, "Bank (intBankID)");
            if (customer is not null && row.DebtorNumber != 0 && row.DebtorNumber != customer.Number)
            {
                Run.Findings.Add("Debitorennummer der Rechnung (intSesamID) weicht von der heutigen Kundennummer ab", Column, row.Id);
            }
        }

        var addressId = Run.Reference(Targets.Addresses, row.InvoiceAddressId, "intInvoiceAddrID", "Adresse", Column, row.Id, record);
        var invoiceDate = OrderLegacyValues.Date(row.InvoiceDate);
        if (record && invoiceDate is null)
        {
            Run.Findings.Add("ohne Rechnungsdatum; das Erstelldatum eingesetzt", Column, row.Id);
        }

        var date = invoiceDate ?? OrderLegacyValues.Date(row.Stamp.CreatedAt) ?? DateOnly.FromDateTime(Run.Now.UtcDateTime);
        var periodEnd = OrderLegacyValues.Date(row.PeriodEndDate);
        if (record && periodEnd is null)
        {
            Report.Count("ohne Periodendatum (dtmPeriodEndDate); das Rechnungsdatum eingesetzt");
        }

        var vat = row.VatCodeId > 0 && Targets.VatCodes.TryGetValue(row.VatCodeId, out var foundVat) ? foundVat : null;
        if (record && row.VatCodeId > 0 && vat is null)
        {
            Run.Findings.Missing("intVATID", "MwSt.-Code", OrderImportRun.TakenWithout, row.VatCodeId, Column, row.Id);
        }

        return new InvoiceHeaderData
        {
            Kind = InvoiceLegacyValues.Kind(row.PaymentType),
            DossierId = Run.Reference(Targets.Dossiers, row.DossierId, "intProjectID", "Dossier", Column, row.Id, record) ?? Guid.Empty,
            TargetDossierId = Run.Reference(Targets.Dossiers, row.TargetDossierId, "intTargetProjectID", "Dossier", Column, row.Id, record),
            DepartmentId = Run.Reference(Targets.Departments, row.DepartmentId, "intCompDepID", "Bereich", Column, row.Id, record) ?? Guid.Empty,
            BranchId = Run.Reference(Targets.Branches, row.BranchId, "intCompDepBraID", "Sparte", Column, row.Id, record),
            ResponsibleUserId = Run.Reference(Targets.Users, row.ResponsibleUserId, "intInvoiceUserID", "Benutzer", Column, row.Id, record) ?? Guid.Empty,
            CustomerId = customer?.Id ?? Guid.Empty,
            InvoiceAddressId = addressId,
            InvoiceContactId = Run.Reference(Targets.Contacts, row.InvoiceContactId, "intInvoiceAddrDID", "Kontakt", Column, row.Id, record),
            AddressText = HeadTexts.Plain(InvoiceLegacyValues.StripCData(row.AddressText), InvoiceValues.AddressTextMaxLength, "strAddressText", row.Id, record),
            Language = LanguageOf(addressId, customer),
            InvoiceDate = date,
            ValueDate = OrderLegacyValues.Date(row.ValueDate),
            PeriodEndDate = periodEnd ?? date,
            PaymentTermNumber = Math.Max(0, row.PaymentTermNumber),
            CurrencyId = Run.Reference(Targets.Currencies, row.CurrencyId, "intCurrencyID", "Währung", Column, row.Id, record) ?? Guid.Empty,
            ExchangeRate = rate,
            VatCodeId = vat?.Id ?? Guid.Empty,
            BankId = Run.Reference(Targets.Banks, row.BankId, "intBankID", "Bank", Column, row.Id, record) ?? Guid.Empty,
            PaymentSlipKind = paymentSlip,
            DiscountPercent = Percent(row.DiscountPercent, "Gesamtrabatt (decDiscount)", record),
            Discount2Percent = Percent(row.Discount2Percent, "Rabattstufe 2 (decDiscount2)", record),
            Discount3Percent = Percent(row.Discount3Percent, "Rabattstufe 3 (decDiscount3)", record),
            Discount4Percent = Percent(row.Discount4Percent, "Rabattstufe 4 (decDiscount4)", record),
            HeaderText = HeadTexts.Rich(InvoiceLegacyValues.StripCData(row.HeaderText), "strHeader", row.Id, record),
            FooterText = HeadTexts.Rich(InvoiceLegacyValues.StripCData(row.FooterText), "strFooter", row.Id, record),
            AdvanceAmount = row.AdvanceAmount,
            AdvanceAmountForeign = row.AdvanceAmountForeign,
            IsSeries = row.IsSeries,
        };
    }

    private InvoiceLegacyLineData BuildLine(
        LegacyInvoiceRow head,
        InvoiceHeaderData header,
        LegacyInvoiceLineRow line,
        int sequence,
        IReadOnlyDictionary<int, OrderReportPositionTarget> positions,
        bool record)
    {
        var item = line.ItemId > 0 && Targets.Items.TryGetValue(line.ItemId, out var foundItem) ? foundItem : null;
        if (record && item is null)
        {
            if (line.ItemId > 0)
            {
                Run.Findings.Missing("intItemID", "Artikel", "übernommen ohne Artikel (Bezeichnung aus dem Altsystem)", line.ItemId, LineColumn, line.Id);
            }
            else
            {
                Report.Count("Position ohne Artikel (intItemID leer oder 0); übernommen ohne Artikel");
            }
        }

        var userText = LineTexts.Line(InvoiceLegacyValues.StripCData(line.ItemText), InvoiceValues.ItemNameMaxLength, "strDummyItemDesc", line.Id, record);
        var itemName = userText.Length > 0 ? userText
            : item is not null ? item.NameIn(header.Language)
            : string.Create(CultureInfo.InvariantCulture, $"Artikel {line.ItemId}");

        var order = line.OrderId > 0 && Targets.Orders.TryGetValue(line.OrderId, out var foundOrder) ? foundOrder : null;
        if (record && line.OrderId > 0 && order is null)
        {
            Run.Findings.Missing("intOrderID", "Auftrag", OrderImportRun.TakenWithout, line.OrderId, LineColumn, line.Id);
        }

        Guid? positionId = null;
        if (line.OrderPositionId > 0)
        {
            if (positions.TryGetValue(line.OrderPositionId, out var position))
            {
                positionId = position.Id;
            }
            else if (record)
            {
                Run.Findings.Missing("intOrderDID", "Auftragsposition", OrderImportRun.TakenWithout, line.OrderPositionId, LineColumn, line.Id);
            }
        }

        Guid? taskId = null;
        if (line.TaskId > 0)
        {
            taskId = Run.Reference(Targets.Tasks, line.TaskId, "intOrderTaskID", "Etappe", LineColumn, line.Id, record);
        }
        else if (record && line.ReportId > 0)
        {
            Report.Count("Position mit Rückmeldung (intPostOrderTaskID), die es im Altsystem nicht mehr gibt; ohne Etappe und Stichtag übernommen");
        }

        var vat = line.VatCodeId > 0 && Targets.VatCodes.TryGetValue(line.VatCodeId, out var foundVat) ? foundVat : null;
        if (record && line.VatCodeId > 0 && vat is null)
        {
            Run.Findings.Missing("intVATID", "MwSt.-Code", OrderImportRun.TakenWithout, line.VatCodeId, LineColumn, line.Id);
        }

        var accountNumber = InvoiceValues.Truncate((line.AccountNumber ?? string.Empty).Trim(), InvoiceValues.LedgerAccountNumberMaxLength);
        var periods = _periodsByLine.TryGetValue(line.Id, out var periodRows) ? periodRows : [];
        var data = new InvoiceLineData
        {
            Id = InvoiceLineId.New(),
            Sequence = sequence,
            Origin = InvoiceLegacyValues.Origin(line.OrderPositionId > 0, periods.Count > 0),
            OrderId = order?.Id,
            OrderNumber = order?.Number ?? 0,
            OrderReference = InvoiceValues.Truncate(order?.Reference.Trim(), InvoiceValues.OrderReferenceMaxLength),
            OrderTaskId = taskId,
            DocumentNumber = line.DocumentNumber,
            OrderPositionId = positionId,
            ItemId = item?.Id ?? Guid.Empty,
            ItemNumber = InvoiceValues.Truncate(item?.Number.Trim(), InvoiceValues.ItemNumberMaxLength),
            ItemName = itemName,
            UnitNumber = item?.UnitNumber ?? 0,
            IsOverwritable = item?.IsOverwritable ?? false,
            IsDiscountAllowed = item?.IsDiscountAllowed ?? false,
            IsFlatPrice = item?.IsFlatPrice ?? false,
            Kind = item?.Kind ?? PriceLineKind.Other,
            TextBlock = LineTexts.Rich(InvoiceLegacyValues.StripCData(line.TextBlock), "strTextBlock", line.Id, record),
            LedgerAccountId = accountNumber.Length > 0 && Targets.LedgerAccounts.TryGetValue(accountNumber, out var accountId) ? accountId : null,
            LedgerAccountNumber = accountNumber,
            Quantity = line.Quantity,
            Factor = line.Factor,
            UnitPrice = line.UnitPrice,
            UnitPriceForeign = line.UnitPriceForeign,
            DiscountPercent = Percent(line.DiscountPercent, "Rabatt der Position (decDiscount)", record),
            VatCodeId = vat?.Id,
            VatRatePercent = line.VatRatePercent,
            VatKey = InvoiceValues.Truncate(vat?.VatKey.Trim(), InvoiceValues.VatKeyMaxLength),
            ServiceDate = InvoiceLegacyValues.ServiceDate(line.ReportDate),
            DateFrom = OrderLegacyValues.Date(line.DateFrom),
            DateTo = OrderLegacyValues.Date(line.DateTo),
            IsFinalInvoice = line.IsFinalInvoice,
            HasReturns = InvoiceLegacyValues.HasReturns(line.ReturnDeliveries),
            IsAdvance = Options.IsAdvanceAccount(accountNumber),
            Periods = [.. periods.OrderBy(period => period.Id).Select(period => BuildPeriod(head, line, period, item, record))],
        };

        if (record)
        {
            if (accountNumber.Length > 0 && data.LedgerAccountId is null)
            {
                Report.Count("Kontonummer ohne eindeutiges Buchungskonto der Kontoart 1; nur die Nummer übernommen");
            }

            if (data.IsAdvance)
            {
                Report.Count("Akontopositionen (Konto aus --advance-accounts)");
            }

            CountUnusedLineColumns(head, line);
        }

        var discountHome = line.Discount1Amount + line.Discount2Amount + line.Discount3Amount + line.Discount4Amount;
        var discountForeign = line.Discount1AmountForeign + line.Discount2AmountForeign + line.Discount3AmountForeign + line.Discount4AmountForeign;
        return new InvoiceLegacyLineData
        {
            Line = data,
            LegacyId = line.Id,
            Home = new PriceAmounts(
                line.NetAmount,
                line.Discount1Amount,
                line.Discount2Amount,
                line.Discount3Amount,
                line.Discount4Amount,
                line.NetAmount - discountHome),
            Foreign = new PriceAmounts(
                line.NetAmountForeign,
                line.Discount1AmountForeign,
                line.Discount2AmountForeign,
                line.Discount3AmountForeign,
                line.Discount4AmountForeign,
                line.NetAmountForeign - discountForeign),
            VatAmount = line.VatAmount,
            VatAmountForeign = line.VatAmountForeign,
            GrossAmount = line.GrossAmount,
            GrossAmountForeign = line.GrossAmountForeign,
        };
    }

    private InvoiceLinePeriodData BuildPeriod(
        LegacyInvoiceRow head,
        LegacyInvoiceLineRow line,
        LegacyInvoiceLinePeriodRow period,
        InvoiceItemTarget? lineItem,
        bool record)
    {
        var item = period.ItemId == line.ItemId ? lineItem
            : period.ItemId > 0 && Targets.Items.TryGetValue(period.ItemId, out var found) ? found
            : null;
        var order = period.OrderId > 0 && Targets.Orders.TryGetValue(period.OrderId, out var foundOrder) ? foundOrder : null;
        var from = OrderLegacyValues.Date(period.DateFrom);
        var to = OrderLegacyValues.Date(period.DateTo);
        if (record)
        {
            _accountedPeriods.Add(period.Id);
            if (from is null || to is null)
            {
                Report.Count("Periode ohne Datum von oder bis; das Datum der Position bzw. das Periodendatum der Rechnung eingesetzt");
            }

            if (period.ItemId > 0 && item is null)
            {
                Run.Findings.Missing("intItemID", "Artikel", OrderImportRun.TakenWithout, period.ItemId, PeriodColumn, period.Id);
            }
        }

        var fallback = OrderLegacyValues.Date(line.DateFrom)
            ?? OrderLegacyValues.Date(head.PeriodEndDate)
            ?? OrderLegacyValues.Date(head.InvoiceDate)
            ?? DateOnly.FromDateTime(Run.Now.UtcDateTime);
        var dateFrom = from ?? fallback;
        return new InvoiceLinePeriodData
        {
            OrderId = order?.Id,
            ItemId = item?.Id ?? Guid.Empty,
            LegacyRentAccountLineId = period.RentAccountLineId > 0 ? period.RentAccountLineId : null,
            Period = period.Period,
            Quantity = period.Quantity,
            DateFrom = dateFrom,
            DateTo = to ?? dateFrom,
            IsFinalInvoice = period.IsFinalInvoice,
            LegacyId = period.Id,
        };
    }

    /// <summary>Die Prüfungen aus Entwurf 7.6; nur Zahlen und alte Schlüssel.</summary>
    private void Inspect(InvoiceDocument invoice, LegacyInvoiceRow row, List<LegacyInvoiceLineRow> lines)
    {
        Report.Count(string.Create(CultureInfo.InvariantCulture, $"übernommen: Status {invoice.Status}"));
        if (invoice.Status == InvoiceStatus.Final && invoice.Number is null)
        {
            Run.Findings.Add("Status 45 ohne Rechnungsnummer", Column, row.Id);
        }

        if (invoice.Status == InvoiceStatus.Final && row.IsReadyForTransfer != 1)
        {
            Report.Count("Status 45 ohne Kennzeichen der Übergabe (IsReadyForTransfer ≠ 1, F-26); gilt als übergeben");
        }

        if (invoice.Status == InvoiceStatus.Draft && invoice.InvoiceDate < Today.AddYears(-1))
        {
            Run.Findings.Add("Entwurf älter als ein Jahr", Column, row.Id);
        }

        if (invoice.IsSeries)
        {
            Report.Count("Serienrechnungen (IsInvoiceSeries); übernommen ohne Lauf");
        }

        if (lines.Count == 0)
        {
            Report.Count("Rechnungen ohne Position");
        }
        else if (InvoiceLegacyValues.HeadDiffersFromLines(row.GrossAmount, lines.Sum(line => line.GrossAmount), row.RoundingDifference))
        {
            Run.Findings.Add("Summe der Zeilen-Gesamtbeträge minus Rundung weicht um mehr als 0.05 vom Gesamtbetrag des Kopfs ab", Column, row.Id);
        }

        foreach (var line in invoice.Lines)
        {
            if (line.VatCodeId is not { } codeId)
            {
                Report.Count("Positionen ohne MwSt.-Code");
                continue;
            }

            if (line.VatRatePercent is null or 0m)
            {
                var date = line.ServiceDate ?? invoice.ValueDate ?? invoice.InvoiceDate;
                var code = Targets.VatCodes.Values.FirstOrDefault(target => target.Id == codeId);
                if (code?.RateOn(date) is > 0m && line.LegacyId is { } lineId)
                {
                    Run.Findings.Add("Satz 0 bei einem MwSt.-Code, der am Stichtag einen Satz hatte (Reg. C-011); unverändert übernommen", LineColumn, lineId);
                }
            }
        }

        CountUnusedHeadColumns(row);
        Recalculate(invoice);
    }

    /// <summary>
    /// Rechnet die Rechnung zum Vergleich neu und zählt je Grund, wie viele abweichen (Entwurf 7.2).
    /// Das Ergebnis wird nie gespeichert.
    /// </summary>
    private void Recalculate(InvoiceDocument invoice)
    {
        var group = invoice.Status == InvoiceStatus.Draft ? "Entwürfe" : "Belege";
        InvoiceAmountsResult recalculated;
        try
        {
            // Wie InvoiceComposer: Die 5-Rappen-Rundung hängt an der Hauswährung CHF, auch bei einer
            // Rechnung in Fremdwährung (R-48).
            recalculated = InvoiceAmounts.Calculate(invoice.ToAmountsInput(Targets.RoundTotalsToFiveCentimes), new PricingOptions());
        }
        catch (Exception exception) when (exception is DomainException or ArgumentException or OverflowException)
        {
            Report.Count($"Neuberechnung nicht möglich ({group})");
            return;
        }

        var difference = InvoiceLegacyValues.Compare(invoice.NetAmount, invoice.DiscountAmount, invoice.VatAmount, invoice.GrossAmount, recalculated);
        if (!difference.Any)
        {
            return;
        }

        Report.Count($"Neuberechnung weicht um mehr als 0.05 ab ({group}); gespeicherte Beträge unverändert");
        Count(difference.GrossDiffers, $"Neuberechnung ({group}): Gesamtbetrag weicht ab");
        Count(difference.VatDiffers, $"Neuberechnung ({group}): MwSt. weicht ab");
        Count(difference.NetDiffers, $"Neuberechnung ({group}): Netto weicht ab");
        Count(difference.DiscountDiffers, $"Neuberechnung ({group}): Rabatt weicht ab");
    }

    private void Stamp(InvoiceDocument invoice, LegacyInvoiceRow row, List<LegacyInvoiceLineRow> lines)
    {
        Run.Stamp(invoice, row.Stamp);
        var lineStamps = lines.ToDictionary(line => line.Id, line => line.Stamp);
        foreach (var line in invoice.Lines)
        {
            Run.Stamp(line, line.LegacyId is { } lineId && lineStamps.TryGetValue(lineId, out var stamp) ? stamp : row.Stamp);
            foreach (var period in line.Periods)
            {
                var periodRow = period.LegacyId is { } periodId && _periodsByLine.TryGetValue(line.LegacyId ?? 0, out var rows)
                    ? rows.Find(candidate => candidate.Id == periodId)
                    : null;
                Run.Stamp(period, periodRow?.Stamp ?? row.Stamp);
            }
        }

        foreach (var total in invoice.VatTotals)
        {
            Run.Stamp(total, row.Stamp);
        }
    }

    /// <summary>Ein Verweis des Kopfs ist heute anders zuordenbar als beim letzten Lauf (z. B. Dossier nachträglich übernommen).</summary>
    private bool HeadReferencesDiffer(InvoiceDocument invoice, LegacyInvoiceRow row)
    {
        var customer = row.CustomerId > 0 && Targets.Customers.TryGetValue(row.CustomerId, out var found) ? found.Id : Guid.Empty;
        var vat = row.VatCodeId > 0 && Targets.VatCodes.TryGetValue(row.VatCodeId, out var foundVat) ? foundVat.Id : Guid.Empty;
        return invoice.DossierId != Quiet(Targets.Dossiers, row.DossierId)
            || (invoice.TargetDossierId ?? Guid.Empty) != Quiet(Targets.Dossiers, row.TargetDossierId)
            || invoice.DepartmentId != Quiet(Targets.Departments, row.DepartmentId)
            || (invoice.BranchId ?? Guid.Empty) != Quiet(Targets.Branches, row.BranchId)
            || invoice.ResponsibleUserId != Quiet(Targets.Users, row.ResponsibleUserId)
            || invoice.CustomerId != customer
            || (invoice.InvoiceAddressId ?? Guid.Empty) != Quiet(Targets.Addresses, row.InvoiceAddressId)
            || (invoice.InvoiceContactId ?? Guid.Empty) != Quiet(Targets.Contacts, row.InvoiceContactId)
            || invoice.CurrencyId != Quiet(Targets.Currencies, row.CurrencyId)
            || invoice.VatCodeId != vat
            || invoice.BankId != Quiet(Targets.Banks, row.BankId);
    }

    private static Guid Quiet(IReadOnlyDictionary<int, Guid> map, int legacyId) =>
        legacyId > 0 && map.TryGetValue(legacyId, out var id) ? id : Guid.Empty;

    /// <summary>Sprache der Rechnungsadresse, sonst der Kundenadresse, sonst Deutsch (Entwurf 3.1).</summary>
    private string LanguageOf(Guid? invoiceAddressId, InvoiceCustomerTarget? customer)
    {
        if (invoiceAddressId is { } addressId && Targets.AddressLanguages.TryGetValue(addressId, out var language) && !string.IsNullOrWhiteSpace(language))
        {
            return InvoiceLanguages.NormalizeOrDefault(language);
        }

        return customer?.AddressId is { } customerAddressId && Targets.AddressLanguages.TryGetValue(customerAddressId, out var customerLanguage)
            ? InvoiceLanguages.NormalizeOrDefault(customerLanguage)
            : InvoiceLanguages.Default;
    }

    private decimal Percent(decimal legacyValue, string field, bool record)
    {
        var (value, isOutOfRange) = InvoiceLegacyValues.Percent(legacyValue);
        if (record && isOutOfRange)
        {
            Report.Count($"{field} ausserhalb 0 bis 100; unverändert übernommen");
        }

        return value;
    }

    private void CountEmpty(int legacyId, string what)
    {
        if (legacyId <= 0)
        {
            Report.Count($"Rechnungen ohne {what}");
        }
    }

    private void Count(bool condition, string key)
    {
        if (condition)
        {
            Report.Count(key);
        }
    }

    /// <summary>Spalten ohne Feld im neuen System (Entwurf 7.5): wie viele Rechnungen einen Wert tragen.</summary>
    private void CountUnusedHeadColumns(LegacyInvoiceRow row)
    {
        Count(row.TargetDepartmentId > 0, "nicht übernommene Spalte mit Wert: intTargetCompDepID");
        Count(row.TargetBranchId > 0, "nicht übernommene Spalte mit Wert: intTargetCompDepBraID");
        Count(row.IsCashInvoice, "nicht übernommene Spalte mit Wert: IsCashInvoice");
        Count(row.IsExport, "nicht übernommene Spalte mit Wert: IsExport");
        Count(row.AlternateCompanyId > 0, "nicht übernommene Spalte mit Wert: intAlternateCompanyID");
        Count(row.IsLedgerTransferDateFilled, "nicht übernommene Spalte mit Wert: dtmSesamTransferDate");
        Count(row.IsPrintedDateFilled, "nicht übernommene Spalte mit Wert: dtmPrintedDate");
    }

    private void CountUnusedLineColumns(LegacyInvoiceRow head, LegacyInvoiceLineRow line)
    {
        Count(line.Kilometres != 0m, "nicht übernommene Spalte mit Wert: decKm");
        Count(line.LineRate != 0m && line.LineRate != (head.ExchangeRate ?? 0m), "nicht übernommene Spalte: decRate der Position weicht vom Kurs des Kopfs ab");
        Count(line.DepartmentId > 0 && line.DepartmentId != head.DepartmentId, "nicht übernommene Spalte: Bereich der Position weicht vom Kopf ab");
        Count(line.BranchId > 0 && line.BranchId != head.BranchId, "nicht übernommene Spalte: Sparte der Position weicht vom Kopf ab");
    }

    private void SkipInvoice(InvoiceEntry entry, string reason)
    {
        var row = entry.Row;
        if (row.IsDeleted)
        {
            Report.SkippedDeleted++;
            if (row.Number > 0)
            {
                Run.Findings.Add("gelöschte Rechnung mit Rechnungsnummer (definitive Rechnung gelöscht, F-10); nicht übernommen", Column, row.Id);
            }
        }
        else
        {
            Report.NotImported++;
            if (reason == WithoutDate)
            {
                Run.Findings.Add(WithoutDate + "; nicht übernommen", Column, row.Id);
            }
        }

        Report.Count($"{InvoiceTable} nicht übernommen: {reason}");
        SkipLines(entry.Lines, reason, list: false);
    }

    private void SkipLines(IEnumerable<LegacyInvoiceLineRow> lines, string reason, bool list)
    {
        foreach (var line in lines)
        {
            SkipLine(line, reason, list);
        }
    }

    private void SkipLine(LegacyInvoiceLineRow line, string reason, bool list)
    {
        Report.Count($"{LineTable} nicht übernommen: {reason}");
        if (list)
        {
            Run.Findings.Add($"Position: {reason}; nicht übernommen", LineColumn, line.Id);
        }

        if (_periodsByLine.TryGetValue(line.Id, out var periods))
        {
            foreach (var period in periods)
            {
                if (_accountedPeriods.Add(period.Id))
                {
                    Report.Count($"{PeriodTable} nicht übernommen: Position nicht übernommen ({reason})");
                }
            }
        }
    }

    /// <summary>Positionen einer unverändert bestehenden Rechnung: bereits übernommen, nichts zu zählen ausser «unverändert».</summary>
    private void AccountLines(IEnumerable<LegacyInvoiceLineRow> lines)
    {
        foreach (var line in lines)
        {
            if (line.IsDeleted)
            {
                continue;
            }

            Report.Count($"{LineTable}: unverändert (Rechnung bereits übernommen)");
            if (_periodsByLine.TryGetValue(line.Id, out var periods))
            {
                foreach (var period in periods)
                {
                    _accountedPeriods.Add(period.Id);
                }
            }
        }
    }

    /// <summary>Perioden, die keine übernommene Position verbraucht hat, je Grund.</summary>
    private void FinishPeriods()
    {
        foreach (var period in _periods)
        {
            if (_accountedPeriods.Contains(period.Id))
            {
                continue;
            }

            if (period.CompanyId > 0 && period.CompanyId != Run.LegacyCompanyId)
            {
                Report.Count($"{PeriodTable} nicht übernommen: andere Firma");
            }
            else if (period.IsDeleted)
            {
                Report.Count($"{PeriodTable} nicht übernommen: {RowDeleted}");
            }
            else if (period.LineId <= 0 || period.IsLineMissing)
            {
                Report.Count($"{PeriodTable} nicht übernommen: Position fehlt im Altsystem");
                Run.Findings.Add("Periode ohne Position im Altsystem; nicht übernommen", PeriodColumn, period.Id);
            }
            else
            {
                Report.Count($"{PeriodTable} nicht übernommen: Position im Altsystem gelöscht oder nicht im Export der Positionen");
            }
        }
    }

    private void NoteNumber(LegacyInvoiceRow row)
    {
        if (row.IsDeleted || InvoiceLegacyValues.Number(row.Number) is not { } number)
        {
            return;
        }

        if (!_numbers.TryGetValue(number, out var ids))
        {
            ids = [];
            _numbers[number] = ids;
        }

        if (!ids.Contains(row.Id))
        {
            ids.Add(row.Id);
        }
    }

    /// <summary>Doppelte Rechnungsnummern bleiben erhalten und stehen im Bericht (Entwurf 7.4).</summary>
    private void FinishNumbers()
    {
        foreach (var ids in _numbers.Values.Where(list => list.Count > 1))
        {
            foreach (var id in ids)
            {
                Run.Findings.Add("Rechnungsnummer mehrfach vergeben; unverändert übernommen", Column, id);
            }
        }
    }

    /// <summary>Eine Rechnung des Exports mit ihren Positionen.</summary>
    private sealed record InvoiceEntry(LegacyInvoiceRow Row, List<LegacyInvoiceLineRow> Lines);
}
