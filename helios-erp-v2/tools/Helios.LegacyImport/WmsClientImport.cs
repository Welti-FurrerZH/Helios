using Helios.Modules.Customer.Infrastructure.Persistence;
using Helios.Modules.Project.Domain.Dossiers;
using Helios.Modules.Project.Infrastructure.Persistence;
using Helios.Modules.SystemAdmin.Infrastructure.Persistence;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Infrastructure.Persistence;
using Helios.Shared.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.LegacyImport;

/// <summary>
/// Übernimmt die Lagerkunden mit Sparten, die Standorte der Scanner-Benutzer und die Auftragsarten (Befehl
/// <c>wms-clients</c>; Entwurf «WMS-Kern» 7.1, 7.3). Vorher: <c>identity</c>, <c>departments</c>, <c>customers</c>,
/// <c>dossiers</c>.
/// </summary>
/// <remarks>
/// Bereich, Sparte und Zuständige kommen aus dem jüngsten Lager-Dossier des Kunden, sonst aus
/// <c>--department-number</c> (Vorgabe 301) und <c>--branch-number</c> (Vorgabe 3). WMS-Benutzer werden über die
/// Personal-Nr., sonst über den Benutzernamen gefunden; ohne Treffer nennt sie der Bericht (keine Anlage, Q-WK-6).
/// </remarks>
public static class WmsClientImport
{
    public const string Command = "wms-clients";

    public const string ClientFile = "WMS_tblCompanyDepartment.json";

    public const string TextFile = "WMS_tblTextDetail.json";

    public const string BranchFile = "WMS_tblCompanyDepartmentBranch.json";

    public const string UserFile = "WMS_tblUser.json";

    public const string LineTypeFile = "WMS_tblTypeMaster.json";

    public static Task<int> RunAsync(
        IServiceProvider services,
        string exportDirectory,
        Guid tenantId,
        bool dryRun,
        string? reportPath,
        IReadOnlyList<string> arguments,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(exportDirectory);
        return OrderImportRunner.RunAsync(
            reportPath,
            () => ImportAsync(services, exportDirectory, tenantId, dryRun, WmsImportOptions.Parse(arguments), cancellationToken),
            cancellationToken);
    }

    private static async Task<OrderImportReport> ImportAsync(
        IServiceProvider services,
        string exportDirectory,
        Guid tenantId,
        bool dryRun,
        WmsImportOptions options,
        CancellationToken cancellationToken)
    {
        OrderImportRunner.RequireTenant(tenantId);
        var clientPath = OrderImportRunner.RequireFile(exportDirectory, ClientFile);
        var branchPath = OrderImportRunner.RequireFile(exportDirectory, BranchFile);
        var userPath = OrderImportRunner.RequireFile(exportDirectory, UserFile);
        var lineTypePath = OrderImportRunner.RequireFile(exportDirectory, LineTypeFile);
        var textPath = Path.Combine(Path.GetFullPath(exportDirectory), TextFile);
        var systemAdmin = services.GetRequiredService<SystemAdminDbContext>();
        var (legacyCompanyId, _) = await OrderLegacyCompany.FindAsync(systemAdmin, tenantId, cancellationToken);
        var report = new OrderImportReport
        {
            Command = Command,
            Tables = "tblCompanyDepartment, tblTextDetail, tblCompanyDepartmentBranch, tblUser, tblTypeMaster (1087) des WMS",
            DryRun = dryRun,
            LegacyCompanyId = legacyCompanyId,
        };

        var warehouse = services.GetRequiredService<WarehouseDbContext>();
        var customers = await OrderImportLookups.CustomersAsync(services.GetRequiredService<CustomerDbContext>(), tenantId, cancellationToken);
        var candidates = await WmsImportLookups.ResponsibleCandidatesAsync(systemAdmin, tenantId, cancellationToken);
        var userKeys = new WmsKeyBook(WmsLegacyEntities.User, await WmsImportLookups.LegacyKeysAsync(warehouse, tenantId, WmsLegacyEntities.User, cancellationToken));
        var flow = new WmsClientImportFlow
        {
            Run = new OrderImportRun(tenantId, dryRun, legacyCompanyId, report),
            Options = options,
            Customers = customers,
            Dossiers = await WmsImportLookups.WarehouseDossiersAsync(services.GetRequiredService<ProjectDbContext>(), tenantId, [.. customers.Values], cancellationToken),
            Departments = await WmsImportLookups.DepartmentsAsync(systemAdmin, tenantId, cancellationToken),
            Users = new WmsUserMatcher(await WmsImportLookups.UsersAsync(systemAdmin, cancellationToken)),
            Candidates = candidates,
            DefaultResponsibles = candidates.Defaults(),
            UserKeys = userKeys,
            Clients = await WmsImportLookups.TrackedByLegacyIdAsync(
                warehouse.Set<WmsClient>().IgnoreQueryFilters().Include(nameof(WmsClient.Branches)).Where(client => client.TenantId == tenantId),
                client => client.LegacyId,
                "Lagerkunden",
                cancellationToken),
            Settings = (await warehouse.Set<WmsUserSetting>().IgnoreQueryFilters()
                    .Where(setting => setting.TenantId == tenantId)
                    .Take(WmsImportLookups.MaxMasterRows)
                    .ToListAsync(cancellationToken))
                .GroupBy(setting => setting.UserId)
                .ToDictionary(group => group.Key, group => group.First()),
            LineTypes = (await warehouse.Set<WmsLineType>().IgnoreQueryFilters()
                    .Where(type => type.TenantId == tenantId)
                    .Take(WmsImportLookups.MaxMasterRows)
                    .ToListAsync(cancellationToken))
                .GroupBy(type => type.Number)
                .ToDictionary(group => group.Key, group => group.First()),
            Persist = async (added, token) =>
            {
                warehouse.AddRange(added);
                await WmsImportLookups.StageKeysAsync(warehouse, tenantId, userKeys, token);
                await warehouse.SaveChangesAsync(token);
                userKeys.Saved();
            },
        };

        await flow.RunAsync(clientPath, File.Exists(textPath) ? textPath : null, branchPath, userPath, lineTypePath, cancellationToken);
        return report;
    }
}

/// <summary>Ablauf von <c>wms-clients</c> ohne Datenbank (Nachschlagen und Speichern kommen von aussen).</summary>
internal sealed class WmsClientImportFlow
{
    public const string CustomerMissing = "Kunde (intCustomerID) nicht übernommen; Lagerkunde nicht übernommen";

    public const string DepartmentMissing = "kein Lager-Dossier und Bereich bzw. Sparte der Vorgabe fehlen; Lagerkunde nicht übernommen";

    public const string FromDossier = "Lagerkunden: Bereich, Sparte und Zuständige aus dem jüngsten Lager-Dossier";

    public const string FromDefault = "Lagerkunden: Bereich und Sparte aus der Vorgabe (kein Lager-Dossier)";

    public const string ResponsiblesFromOriginal = "Lagerkunden: Zuständige aus der Vorgabe des Originals (Benutzer 669, 220, 221; F-WK-20)";

    public const string ResponsiblesNotUsable = "Zuständige des Lagerkunden fehlen oder sind für das Monatsdossier nicht wählbar (WR-55, R-03); im Lagerkunden-Stamm nachtragen, dann wms-orders --create-missing erneut";

    public const string ClientMissing = "Lagerkunde (intCompDepID) nicht übernommen; Sparte nicht übernommen";

    public const string UserMissing = "kein Helios-Benutzer (Personal-Nr. bzw. Benutzername); Administrator legt das Konto von Hand an (Q-WK-6)";

    public const string UserShared = "mehrere WMS-Benutzer finden denselben Helios-Benutzer; der Standort des ersten gilt";

    public const string Rejected = "von der Regel abgelehnt; nicht übernommen";

    public required OrderImportRun Run { get; init; }

    public required WmsImportOptions Options { get; init; }

    public required IReadOnlyDictionary<int, Guid> Customers { get; init; }

    public required IReadOnlyDictionary<Guid, WmsDossierChoice> Dossiers { get; init; }

    public required IReadOnlyList<WmsDepartmentChoice> Departments { get; init; }

    public required WmsUserMatcher Users { get; init; }

    /// <summary>Benutzer mit den Kennzeichen für R-03; ohne Angabe prüft der Ablauf die Zuständigen nicht.</summary>
    public WmsResponsibleCandidates? Candidates { get; init; }

    /// <summary>Feste Zuständige des Originals, wo das Lager-Dossier keine liefert (F-WK-20; Monatsdossier WR-55).</summary>
    public WmsDefaultResponsibles DefaultResponsibles { get; init; } = WmsDefaultResponsibles.None;

    public required WmsKeyBook UserKeys { get; init; }

    /// <summary>Vorhandene Lagerkunden nach altem Schlüssel (verfolgt, mit Sparten).</summary>
    public required Dictionary<int, WmsClient> Clients { get; init; }

    /// <summary>Vorhandene Einstellungen nach Benutzer (verfolgt).</summary>
    public required Dictionary<Guid, WmsUserSetting> Settings { get; init; }

    /// <summary>Vorhandene Auftragsarten nach Nummer (verfolgt).</summary>
    public required Dictionary<int, WmsLineType> LineTypes { get; init; }

    public required Func<IReadOnlyList<object>, CancellationToken, Task> Persist { get; init; }

    private OrderImportReport Report => Run.Report;

    public async Task RunAsync(string clientPath, string? textPath, string branchPath, string userPath, string lineTypePath, CancellationToken cancellationToken)
    {
        await WmsImportSource.RequireAsync(clientPath, WmsImportSource.WmsDatabase, allowEmpty: false, cancellationToken);
        var clients = await WmsImportSource.ReadAllAsync(clientPath, WmsClientRow.Parse, WmsImportSource.WmsDatabase, false, cancellationToken);
        var texts = textPath is null
            ? []
            : await WmsImportSource.ReadAllAsync(textPath, WmsTextRow.Parse, WmsImportSource.WmsDatabase, true, cancellationToken);
        var branches = await WmsImportSource.ReadAllAsync(branchPath, WmsClientBranchRow.Parse, WmsImportSource.WmsDatabase, true, cancellationToken);
        var users = await WmsImportSource.ReadAllAsync(userPath, WmsUserRow.Parse, WmsImportSource.WmsDatabase, true, cancellationToken);
        var lineTypes = await WmsImportSource.ReadAllAsync(lineTypePath, WmsLineTypeRow.Parse, WmsImportSource.WmsDatabase, true, cancellationToken);
        if (textPath is null)
        {
            Report.Issues.Add(WmsClientImport.TextFile + " fehlt: Texte und Auftragsgruppe der Lagerkunden bleiben leer.");
        }

        var added = new List<object>();
        var textIndex = texts.Where(text => !text.IsDeleted && text.TextId > 0)
            .GroupBy(text => text.TextId)
            .ToDictionary(group => group.Key, group => group.GroupBy(text => text.LanguageId).ToDictionary(language => language.Key, language => language.First().Text));
        ImportClients(clients, textIndex, added);
        ImportBranches(branches, added);
        ImportUsers(users, added);
        ImportLineTypes(lineTypes, added);
        Run.Finish();
        if (!Run.DryRun)
        {
            await Persist(added, cancellationToken);
        }
    }

    private void ImportClients(List<WmsClientRow> rows, Dictionary<int, Dictionary<int, string?>> texts, List<object> added)
    {
        foreach (var row in rows)
        {
            Report.SourceRows++;
            if (!Run.BelongsToCompany(row))
            {
                Report.OtherCompany++;
                continue;
            }

            Clients.TryGetValue(row.Id, out var existing);
            if (row.IsDeleted)
            {
                if (existing is { IsDeleted: false })
                {
                    existing.MarkDeleted(Run.Now, OrderImportRun.LimitUser(row.Stamp.UpdatedBy));
                    Report.MarkedDeleted++;
                }
                else
                {
                    Report.SkippedDeleted++;
                }

                continue;
            }

            if (Run.Reference(Customers, row.CustomerId, "intCustomerID", "Kunde", WmsClientRow.IdColumn, row.Id, true, OrderImportRun.NotTaken) is not { } customerId)
            {
                if (row.CustomerId <= 0)
                {
                    Run.Findings.Add(CustomerMissing, WmsClientRow.IdColumn, row.Id);
                }

                Report.NotImported++;
                continue;
            }

            if (Responsibility(customerId) is not { } responsibility)
            {
                Run.Findings.Add(DepartmentMissing, WmsClientRow.IdColumn, row.Id);
                Report.NotImported++;
                continue;
            }

            if (row.PriceId != 0)
            {
                Report.Count("Kennzeichen «alle Preise im Webshop» (intPriceID) gesetzt; führt Teil 4");
            }

            if (Text(texts, row.TextKeys[5], 2) is { Length: > 0 })
            {
                Report.Count("Bestätigungstext (intText6_tx_key) vorhanden; führt Teil 4");
            }

            var data = new WmsClientData(
                row.Number,
                row.Abbreviation ?? string.Empty,
                row.Name ?? string.Empty,
                customerId,
                responsibility.DepartmentId,
                responsibility.BranchId,
                responsibility.Dossier?.ResponsibleUserId ?? DefaultResponsibles.ResponsibleUserId,
                responsibility.Dossier?.ConsultantUserId ?? DefaultResponsibles.ConsultantUserId,
                responsibility.Dossier?.SalesUserId ?? DefaultResponsibles.SalesUserId,
                responsibility.Dossier?.ChecklistId,
                row.Email ?? string.Empty,
                ClientTexts(texts, row.TextKeys),
                Text(texts, row.TextKeys[4], 2) ?? string.Empty,
                existing?.DefaultDistanceId,
                row.Notes ?? string.Empty);
            try
            {
                if (existing is null)
                {
                    var client = WmsClient.Create(WmsClientId.New(), data, row.Id);
                    Run.Stamp(client, row.Stamp);
                    Clients[row.Id] = client;
                    added.Add(client);
                    Report.Imported++;
                }
                else if (OrderImportRun.IsUntouchedSinceImport(existing, row.Stamp))
                {
                    existing.Update(data);
                    if (existing.IsDeleted)
                    {
                        existing.RestoreDeleted();
                    }

                    Report.Updated++;
                }
                else
                {
                    Report.NotUpdatedChanged++;
                }

                Report.Count(responsibility.Dossier is null ? FromDefault : FromDossier);
                if (UsesDefaultResponsibles(responsibility.Dossier))
                {
                    Report.Count(ResponsiblesFromOriginal);
                }

                CheckResponsibles(data, row.Id);
            }
            catch (BusinessRuleViolationException exception)
            {
                Run.Findings.Add($"{Rejected} ({exception.Rule})", WmsClientRow.IdColumn, row.Id);
                Report.Failed++;
            }
        }
    }

    /// <summary>Meldet Lagerkunden, deren Monatsdossier das Dossier-Modul ablehnen würde (alle drei Zuständigen Pflicht).</summary>
    private void CheckResponsibles(WmsClientData data, int legacyId)
    {
        if (Candidates is null)
        {
            return;
        }

        var usable = true;
        foreach (var (role, userId) in new[]
        {
            (DossierResponsibleRole.Responsible, data.ResponsibleUserId),
            (DossierResponsibleRole.Consultant, data.ConsultantUserId),
            (DossierResponsibleRole.Sales, data.SalesUserId),
        })
        {
            var label = DossierResponsibilityRules.Label(role);
            if (userId is not { } id)
            {
                Report.Count($"Lagerkunden: {label} fehlt");
                usable = false;
            }
            else if (Candidates.Problem(role, id) is not null)
            {
                Report.Count($"Lagerkunden: {label} nicht wählbar (gesperrt, gelöscht, nicht in der Firma oder Rolle nicht erlaubt)");
                usable = false;
            }
        }

        if (!usable)
        {
            Run.Findings.Add(ResponsiblesNotUsable, WmsClientRow.IdColumn, legacyId);
        }
    }

    private bool UsesDefaultResponsibles(WmsDossierChoice? dossier) =>
        (dossier?.ResponsibleUserId is null && DefaultResponsibles.ResponsibleUserId is not null)
        || (dossier?.ConsultantUserId is null && DefaultResponsibles.ConsultantUserId is not null)
        || (dossier?.SalesUserId is null && DefaultResponsibles.SalesUserId is not null);

    private (Guid DepartmentId, Guid BranchId, WmsDossierChoice? Dossier)? Responsibility(Guid customerId)
    {
        if (Dossiers.TryGetValue(customerId, out var dossier))
        {
            var branch = dossier.BranchId
                ?? Departments.FirstOrDefault(department => department.Id == dossier.DepartmentId)?.BranchesByNumber.GetValueOrDefault(Options.BranchNumber);
            if (branch is { } branchId && branchId != Guid.Empty)
            {
                return (dossier.DepartmentId, branchId, dossier);
            }
        }

        var fallback = Departments.FirstOrDefault(department => department.Number == Options.DepartmentNumber && !department.IsDeleted);
        return fallback is not null && fallback.BranchesByNumber.TryGetValue(Options.BranchNumber, out var fallbackBranch)
            ? (fallback.Id, fallbackBranch, null)
            : null;
    }

    private static string? Text(Dictionary<int, Dictionary<int, string?>> texts, int textId, int languageId) =>
        textId > 0 && texts.TryGetValue(textId, out var byLanguage) && byLanguage.TryGetValue(languageId, out var text)
            ? text?.Trim()
            : null;

    /// <summary>Text 4 Mandantenname, 1 Kopf, 2 AGB, 3 Fusszeile je Sprache (2 de, 3 fr, 4 it, 1 en; Entwurf 3.3).</summary>
    private static WmsClientTexts ClientTexts(Dictionary<int, Dictionary<int, string?>> texts, IReadOnlyList<int> keys)
    {
        var byLanguage = new Dictionary<string, WmsClientTextSet>(StringComparer.Ordinal);
        foreach (var (language, languageId) in new[] { ("de", 2), ("fr", 3), ("it", 4), ("en", 1) })
        {
            var set = new WmsClientTextSet(
                Text(texts, keys[3], languageId) ?? string.Empty,
                Text(texts, keys[0], languageId) ?? string.Empty,
                Text(texts, keys[1], languageId) ?? string.Empty,
                Text(texts, keys[2], languageId) ?? string.Empty);
            if (!set.IsEmpty)
            {
                byLanguage[language] = set;
            }
        }

        return byLanguage.Count == 0 ? WmsClientTexts.Empty : new WmsClientTexts(byLanguage).Normalize();
    }

    private void ImportBranches(List<WmsClientBranchRow> rows, List<object> added)
    {
        foreach (var row in rows)
        {
            if (!Run.BelongsToCompany(row))
            {
                continue;
            }

            if (row.IsDeleted)
            {
                // Eine schon übernommene Sparte, die das Altsystem inzwischen gelöscht hat, wird als gelöscht markiert.
                var gone = Clients.TryGetValue(row.ClientId, out var owner) ? owner.Branches.FirstOrDefault(branch => branch.LegacyId == row.Id) : null;
                if (gone is { IsDeleted: false })
                {
                    gone.MarkDeleted(Run.Now, OrderImportRun.LimitUser(row.Stamp.UpdatedBy));
                    Report.Count("Sparten im Altsystem gelöscht; als gelöscht markiert");
                }
                else
                {
                    Report.Count("Sparten gelöscht; nicht übernommen");
                }

                continue;
            }

            if (!Clients.TryGetValue(row.ClientId, out var client) || client.IsDeleted)
            {
                Run.Findings.Add(ClientMissing, WmsClientBranchRow.IdColumn, row.Id);
                continue;
            }

            try
            {
                var existing = client.Branches.FirstOrDefault(branch => branch.LegacyId == row.Id);
                if (existing is null)
                {
                    var branch = client.AddBranch(row.Number, row.Abbreviation ?? string.Empty, row.Name ?? string.Empty, row.Notes ?? string.Empty, row.Id);
                    Run.Stamp(branch, row.Stamp);
                    if (!added.Contains(client))
                    {
                        added.Add(branch);
                    }

                    Report.Count("Sparten übernommen");
                }
                else
                {
                    if (existing.IsDeleted)
                    {
                        existing.RestoreDeleted();
                        Report.Count("Sparten wiederhergestellt (im Altsystem nicht mehr gelöscht)");
                    }

                    client.UpdateBranch(existing.Id, row.Number, row.Abbreviation ?? string.Empty, row.Name ?? string.Empty, row.Notes ?? string.Empty);
                    Report.Count("Sparten nachgeführt");
                }
            }
            catch (BusinessRuleViolationException exception)
            {
                Run.Findings.Add($"{Rejected} ({exception.Rule})", WmsClientBranchRow.IdColumn, row.Id);
                Report.Failed++;
            }
        }
    }

    private void ImportUsers(List<WmsUserRow> rows, List<object> added)
    {
        var seen = new HashSet<Guid>();
        foreach (var row in rows.OrderBy(row => row.Id))
        {
            if (row.IsDeleted)
            {
                Report.Count("WMS-Benutzer gelöscht; nicht übernommen");
                continue;
            }

            if (Users.Match(row.AbacusNumber, row.UserName) is not { } match)
            {
                Run.Findings.Add(UserMissing, WmsUserRow.IdColumn, row.Id);
                Report.Count("WMS-Benutzer ohne Helios-Benutzer");
                continue;
            }

            UserKeys.Set(row.Id, match.Id);
            Report.Count("WMS-Benutzer zugeordnet über " + match.Way);
            if (!seen.Add(match.Id))
            {
                Run.Findings.Add(UserShared, WmsUserRow.IdColumn, row.Id);
                continue;
            }

            var orderGroup = row.Occupation?.Trim() ?? string.Empty;
            if (orderGroup.Length == 0)
            {
                Report.Count("WMS-Benutzer ohne Standort (strOccupation leer)");
                continue;
            }

            try
            {
                if (Settings.TryGetValue(match.Id, out var setting))
                {
                    setting.SetOrderGroup(orderGroup);
                }
                else
                {
                    setting = WmsUserSetting.Create(Guid.CreateVersion7(), match.Id, orderGroup);
                    Run.Stamp(setting, row.Stamp);
                    Settings[match.Id] = setting;
                    added.Add(setting);
                }

                Report.Count("Standorte der Scanner-Benutzer gesetzt");
            }
            catch (BusinessRuleViolationException exception)
            {
                Run.Findings.Add($"{Rejected} ({exception.Rule})", WmsUserRow.IdColumn, row.Id);
                Report.Failed++;
            }
        }
    }

    private void ImportLineTypes(List<WmsLineTypeRow> rows, List<object> added)
    {
        // Eine Nummer gilt als gelöscht, wenn keine nicht gelöschte Zeile sie mehr trägt.
        var active = rows.Where(row => Run.BelongsToCompany(row) && !row.IsDeleted && row.Value > 0).Select(row => row.Value).ToHashSet();
        foreach (var row in rows.Where(row => Run.BelongsToCompany(row)))
        {
            if (row.IsDeleted || row.Value <= 0)
            {
                if (row.Value > 0 && !active.Contains(row.Value) && LineTypes.TryGetValue(row.Value, out var gone) && !gone.IsDeleted)
                {
                    gone.MarkDeleted(Run.Now, OrderImportRun.LimitUser(row.Stamp.UpdatedBy));
                    Report.Count("Auftragsarten im Altsystem gelöscht; als gelöscht markiert");
                }
                else
                {
                    Report.Count("Auftragsarten gelöscht oder ohne Nummer; nicht übernommen");
                }

                continue;
            }

            var (name, translations, fallback) = WmsLegacyValues.Texts(row.Names);
            if (fallback)
            {
                Report.Count("Auftragsarten ohne deutschen Namen (Ersatz aus einer anderen Sprache)");
            }

            var json = WmsImportJson.Translations(("Name", translations));
            try
            {
                if (LineTypes.TryGetValue(row.Value, out var existing))
                {
                    if (existing.IsDeleted)
                    {
                        existing.RestoreDeleted();
                        Report.Count("Auftragsarten wiederhergestellt (im Altsystem nicht mehr gelöscht)");
                    }

                    existing.Update(row.Abbreviation ?? string.Empty, name, json, existing.CausesIssue, existing.CausesReceipt);
                    Report.Count("Auftragsarten nachgeführt");
                }
                else
                {
                    var direction = WmsLineTypes.DirectionOf(row.Value);
                    var type = WmsLineType.Create(Guid.CreateVersion7(), row.Value, row.Abbreviation ?? string.Empty, name, json, direction == WmsDirection.Issue, direction == WmsDirection.Receipt);
                    Run.Stamp(type, row.Stamp);
                    LineTypes[row.Value] = type;
                    added.Add(type);
                    Report.Count("Auftragsarten übernommen");
                }
            }
            catch (BusinessRuleViolationException exception)
            {
                Run.Findings.Add($"{Rejected} ({exception.Rule})", WmsLineTypeRow.IdColumn, row.Id);
                Report.Failed++;
            }
        }
    }
}
