using Helios.Modules.SystemAdmin.Infrastructure.Persistence;
using Helios.Modules.Warehouse.Domain.Wms.Portal;
using Helios.Modules.Warehouse.Infrastructure.Persistence;
using Helios.Shared.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.LegacyImport;

/// <summary>
/// Übernimmt die Portal-Einstellungen der Lagerkunden (Befehl <c>portal-settings</c>; Entwurf «Kundenportal» 7.1, 7.3;
/// Tabelle <c>wms_portal_client_settings</c>). Vorher: <c>wms-clients</c>, <c>portal-accounts</c> (Freigabe nach Konten).
/// </summary>
/// <remarks>
/// Je Lagerkunde eine Zeile: Empfänger der Bestätigung aus <c>strOtherPagesTray</c> (geprüft, ungültige im Bericht),
/// Preise anzeigen bei <c>intPriceID = 1</c>, Bestätigungstext aus Text 6 Deutsch (RTF über <c>LegacyRtf</c>), sonst aus
/// <c>strNotes</c>. Freigegeben ist das Portal, wenn der Lagerkunde mindestens ein übernommenes, nicht deaktiviertes Konto
/// hat. <c>strToken</c> wird weder exportiert noch übernommen.
/// </remarks>
public static class PortalSettingsImport
{
    public const string Command = "portal-settings";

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
        var settingsPath = OrderImportRunner.RequireFile(exportDirectory, PortalImportFiles.ClientSettings);
        var textPath = OrderImportRunner.RequireFile(exportDirectory, PortalImportFiles.ClientTexts);
        var (legacyCompanyId, _) = await OrderLegacyCompany.FindAsync(services.GetRequiredService<SystemAdminDbContext>(), tenantId, cancellationToken);
        var report = new OrderImportReport
        {
            Command = Command,
            Tables = "tblCompanyDepartment (ohne strToken), tblTextDetail (Text 6) des WMS",
            DryRun = dryRun,
            LegacyCompanyId = legacyCompanyId,
        };

        var warehouse = services.GetRequiredService<WarehouseDbContext>();
        var clients = await PortalImportLookups.ClientsAsync(warehouse, tenantId, cancellationToken);
        var clientIds = clients.Values.Select(client => client.Id).ToList();

        // Einstellungen über den eindeutigen Index wms_client_id; Konten über (wms_client_id, status).
        var settings = await warehouse.Set<PortalClientSettings>().IgnoreQueryFilters()
            .Where(entry => entry.TenantId == tenantId && !entry.IsDeleted && clientIds.Contains(entry.WmsClientId))
            .Take(WmsImportLookups.MaxMasterRows + 1)
            .ToListAsync(cancellationToken);
        PortalImportLookups.Limit(settings.Count, "Portal-Einstellungen");
        var withAccounts = await warehouse.Set<PortalAccount>().IgnoreQueryFilters().AsNoTracking()
            .Where(account => clientIds.Contains(account.WmsClientId)
                && account.TenantId == tenantId
                && !account.IsDeleted
                && account.LegacyIdentityId != null
                && account.Status != PortalAccountStatus.Deactivated)
            .Select(account => account.WmsClientId)
            .Distinct()
            .ToListAsync(cancellationToken);

        var flow = new PortalSettingsImportFlow
        {
            Run = new OrderImportRun(tenantId, dryRun, legacyCompanyId, report),
            Clients = clients,
            Settings = settings.GroupBy(entry => entry.WmsClientId).ToDictionary(group => group.Key, group => group.First()),
            ClientsWithAccounts = [.. withAccounts],
            Persist = async (added, token) =>
            {
                warehouse.AddRange(added);
                await warehouse.SaveChangesAsync(token);
            },
        };

        await flow.RunAsync(settingsPath, textPath, cancellationToken);
        return report;
    }
}

/// <summary>Ablauf von <c>portal-settings</c> ohne Datenbank (Nachschlagen und Speichern kommen von aussen).</summary>
internal sealed class PortalSettingsImportFlow
{
    /// <summary>Sprache des übernommenen Bestätigungstexts (2 = Deutsch).</summary>
    public const int GermanLanguageId = 2;

    public const string RecipientsInvalid = "Empfänger der Bestätigung (strOtherPagesTray) mit ungültigen Adressen; diese weggelassen";

    public const string RecipientsOverLimit = "Empfänger der Bestätigung (strOtherPagesTray) mehr als 5; die übrigen weggelassen";

    public const string OtherLanguages = "Text 6 auch in anderen Sprachen; nur Deutsch übernommen";

    public const string Rejected = "von der Regel abgelehnt; nicht übernommen";

    public required OrderImportRun Run { get; init; }

    /// <summary>Übernommene Lagerkunden nach altem Schlüssel.</summary>
    public required IReadOnlyDictionary<int, PortalClientRef> Clients { get; init; }

    /// <summary>Vorhandene Einstellungen nach Lagerkunde (verfolgt).</summary>
    public required Dictionary<Guid, PortalClientSettings> Settings { get; init; }

    /// <summary>Lagerkunden mit mindestens einem übernommenen, nicht deaktivierten Konto.</summary>
    public required HashSet<Guid> ClientsWithAccounts { get; init; }

    public required Func<IReadOnlyList<object>, CancellationToken, Task> Persist { get; init; }

    private OrderImportReport Report => Run.Report;

    public async Task RunAsync(string settingsPath, string textPath, CancellationToken cancellationToken)
    {
        var rows = await PortalImportSource.ReadAsync(settingsPath, PortalClientSettingsRow.Parse, allowEmpty: false, cancellationToken);
        var texts = await PortalImportSource.ReadAsync(textPath, PortalClientTextRow.Parse, allowEmpty: true, cancellationToken);
        var textIndex = texts
            .Where(text => !text.IsDeleted && text.TextId > 0 && !string.IsNullOrWhiteSpace(text.Text))
            .GroupBy(text => text.TextId)
            .ToDictionary(
                group => group.Key,
                group => group.GroupBy(text => text.LanguageId).ToDictionary(language => language.Key, language => language.MaxBy(text => text.Id)!.Text));
        var clientIds = Clients.ToDictionary(pair => pair.Key, pair => pair.Value.Id);
        var converter = new OrderTextConverter(Run, PortalClientSettingsRow.IdColumn);
        var added = new List<object>();
        foreach (var row in rows.OrderBy(row => row.Id))
        {
            Report.SourceRows++;
            if (!Run.BelongsToCompany(row))
            {
                Report.OtherCompany++;
                continue;
            }

            if (row.IsDeleted)
            {
                Report.SkippedDeleted++;
                continue;
            }

            if (Run.Reference(clientIds, row.Id, "intCompDepID", "Lagerkunde (wms-clients)", PortalClientSettingsRow.IdColumn, row.Id, true, OrderImportRun.NotTaken) is not { } clientId)
            {
                Report.NotImported++;
                continue;
            }

            var (recipients, invalid, overLimit) = PortalImportRules.Recipients(row.Recipients);
            if (invalid > 0)
            {
                Run.Findings.Add(RecipientsInvalid, PortalClientSettingsRow.IdColumn, row.Id);
            }

            if (overLimit > 0)
            {
                Run.Findings.Add(RecipientsOverLimit, PortalClientSettingsRow.IdColumn, row.Id);
            }

            if (row.PriceId is not (0 or 1))
            {
                Report.Count("intPriceID weder 0 noch 1; Preise nicht angezeigt");
            }

            var text = ConfirmationText(row, textIndex, converter);
            var isEnabled = ClientsWithAccounts.Contains(clientId);
            Report.Count(isEnabled ? "Portal freigegeben (Lagerkunde mit Konten)" : "Portal nicht freigegeben (Lagerkunde ohne übernommenes Konto)");
            try
            {
                if (!Settings.TryGetValue(clientId, out var existing))
                {
                    var entry = PortalClientSettings.Create(clientId, row.Id);
                    entry.Update(isEnabled, recipients, text, row.PriceId == 1);
                    Run.Stamp(entry, row.Stamp);
                    Settings[clientId] = entry;
                    added.Add(entry);
                    Report.Imported++;
                }
                else if (OrderImportRun.IsUntouchedSinceImport(existing, row.Stamp))
                {
                    existing.Update(isEnabled, recipients, text, row.PriceId == 1);
                    Report.Updated++;
                }
                else
                {
                    Report.NotUpdatedChanged++;
                }
            }
            catch (BusinessRuleViolationException exception)
            {
                Run.Findings.Add($"{Rejected} ({exception.Rule})", PortalClientSettingsRow.IdColumn, row.Id);
                Report.Failed++;
            }
        }

        Run.Finish();
        if (!Run.DryRun)
        {
            await Persist(added, cancellationToken);
        }
    }

    /// <summary>Text 6 in Deutsch (jüngste Zeile), sonst <c>strNotes</c>; RTF wird formatierter Text (7.3).</summary>
    private string? ConfirmationText(
        PortalClientSettingsRow row,
        Dictionary<int, Dictionary<int, string?>> texts,
        OrderTextConverter converter)
    {
        if (row.TextKey > 0 && texts.TryGetValue(row.TextKey, out var byLanguage))
        {
            if (byLanguage.Keys.Any(language => language != GermanLanguageId))
            {
                Run.Findings.Add(OtherLanguages, PortalClientSettingsRow.IdColumn, row.Id);
            }

            if (byLanguage.TryGetValue(GermanLanguageId, out var german) && converter.Rich(german, "Bestätigungstext (Text 6)", row.Id, true) is { Length: > 0 } rich)
            {
                Report.Count("Bestätigungstext aus Text 6 (Deutsch)");
                return rich;
            }
        }

        if (converter.Rich(row.Notes, "Bestätigungstext (strNotes)", row.Id, true) is { Length: > 0 } notes)
        {
            Report.Count("Bestätigungstext aus strNotes (kein deutscher Text 6)");
            return notes;
        }

        Report.Count("ohne Bestätigungstext (der kurze feste Text gilt, WR-P53)");
        return null;
    }
}
