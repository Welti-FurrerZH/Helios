using Helios.Modules.Address.Infrastructure.Persistence;
using Helios.Modules.SystemAdmin.Infrastructure.Persistence;
using Helios.Modules.Warehouse.Domain.Wms.Portal;
using Helios.Modules.Warehouse.Infrastructure.Persistence;
using Helios.Shared.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.LegacyImport;

/// <summary>
/// Übernimmt das Adressbuch der Lagerkunden (Befehl <c>portal-addresses</c>; Entwurf «Kundenportal» 7.1, 7.3; Tabelle
/// <c>wms_portal_addresses</c>, E-P3). Vorher: <c>countries</c>, <c>wms-clients</c>.
/// </summary>
/// <remarks>
/// Nur nicht gelöschte Adressen mit bekanntem Lagerkunden. Alle übernommenen Adressen sind aktiv (<c>IsActive</c> des
/// Originals wird nicht übernommen, WR-P26). Das Land kommt über den alten Schlüssel der Länder; ohne Treffer bleibt es
/// leer und der Bericht nennt die Zeile. Die alte Nummer bleibt, wenn sie ab 1 und beim Lagerkunden frei ist. Eine im
/// Altsystem inzwischen gelöschte Adresse wird bei einem späteren Lauf deaktiviert.
/// </remarks>
public static class PortalAddressImport
{
    public const string Command = "portal-addresses";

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
        var addressPath = OrderImportRunner.RequireFile(exportDirectory, PortalImportFiles.Addresses);
        var (legacyCompanyId, _) = await OrderLegacyCompany.FindAsync(services.GetRequiredService<SystemAdminDbContext>(), tenantId, cancellationToken);
        var report = new OrderImportReport
        {
            Command = Command,
            Tables = "tblAddress des WMS (mit intCompDepID)",
            DryRun = dryRun,
            LegacyCompanyId = legacyCompanyId,
        };

        var warehouse = services.GetRequiredService<WarehouseDbContext>();
        var clients = await PortalImportLookups.ClientsAsync(warehouse, tenantId, cancellationToken);
        var countries = await CountryImport.LoadIdMapAsync(services.GetRequiredService<AddressDbContext>(), tenantId, cancellationToken);

        // Adressen über den Index (tenant_id, legacy_id); höchstens einige Hundert (811 Zeilen in tblAddress insgesamt).
        var addresses = await warehouse.Set<PortalAddress>().IgnoreQueryFilters()
            .Where(address => address.TenantId == tenantId)
            .Take(WmsImportLookups.MaxMasterRows + 1)
            .ToListAsync(cancellationToken);
        PortalImportLookups.Limit(addresses.Count, "Adressen des Portals");

        var flow = new PortalAddressImportFlow
        {
            Run = new OrderImportRun(tenantId, dryRun, legacyCompanyId, report),
            Clients = clients,
            Countries = countries.ToDictionary(pair => pair.Key, pair => pair.Value.Value),
            Addresses = addresses.Where(address => address.LegacyId is not null)
                .GroupBy(address => address.LegacyId!.Value)
                .ToDictionary(group => group.Key, group => group.First()),
            Numbers = addresses.Where(address => !address.IsDeleted)
                .GroupBy(address => address.WmsClientId)
                .ToDictionary(group => group.Key, group => group.Select(address => address.Number).ToHashSet()),
            Persist = async (added, token) =>
            {
                warehouse.AddRange(added);
                await warehouse.SaveChangesAsync(token);
            },
        };

        await flow.RunAsync(addressPath, cancellationToken);
        return report;
    }
}

/// <summary>Ablauf von <c>portal-addresses</c> ohne Datenbank (Nachschlagen und Speichern kommen von aussen).</summary>
internal sealed class PortalAddressImportFlow
{
    public const string NumberChanged = "Nummer (intAddrNo) fehlt oder ist beim Lagerkunden doppelt; nächste freie Nummer vergeben";

    public const string CountryMissing = "Land (intCountryID) ohne übernommenes Land; ohne Land übernommen";

    public const string EmailInvalid = "E-Mail (strEMail) ist keine gültige Adresse; ohne E-Mail übernommen";

    public const string BuildingInvalid = "Gebäude-Nr. (intBuildingNo) negativ; ohne Gebäude-Nr. übernommen";

    public const string NameMissing = "Adresse ohne Name (strName); nicht übernommen";

    public const string ClientChanged = "Lagerkunde der Adresse im Altsystem gewechselt; nicht nachgeführt";

    public const string Rejected = "von der Regel abgelehnt; nicht übernommen";

    public required OrderImportRun Run { get; init; }

    /// <summary>Übernommene Lagerkunden nach altem Schlüssel.</summary>
    public required IReadOnlyDictionary<int, PortalClientRef> Clients { get; init; }

    /// <summary>Länder nach altem Schlüssel (<c>intCountryID</c>; Befehl <c>countries</c>).</summary>
    public required IReadOnlyDictionary<int, Guid> Countries { get; init; }

    /// <summary>Vorhandene Adressen nach altem Schlüssel (verfolgt).</summary>
    public required Dictionary<int, PortalAddress> Addresses { get; init; }

    /// <summary>Vergebene Nummern je Lagerkunde (nicht gelöschte Adressen).</summary>
    public required Dictionary<Guid, HashSet<int>> Numbers { get; init; }

    public required Func<IReadOnlyList<object>, CancellationToken, Task> Persist { get; init; }

    private OrderImportReport Report => Run.Report;

    public async Task RunAsync(string addressPath, CancellationToken cancellationToken)
    {
        var rows = await PortalImportSource.ReadAsync(addressPath, PortalAddressRow.Parse, allowEmpty: false, cancellationToken);
        var added = new List<object>();

        // Zwei Durchgänge (3.2: die Übernahme behält die alte Nummer): zuerst entstehen die neuen Adressen, deren alte Nummer
        // gültig und beim Lagerkunden frei ist; erst danach erhalten die übrigen die nächste freie Nummer. So nimmt eine
        // Adresse ohne gültige Nummer keiner späteren die ihre weg.
        var renumbered = new List<(PortalAddressRow Row, Guid ClientId, PortalAddressData Data)>();
        foreach (var row in rows.OrderBy(row => row.ClientId).ThenBy(row => row.Id))
        {
            Report.SourceRows++;
            if (!Run.BelongsToCompany(row))
            {
                Report.OtherCompany++;
                continue;
            }

            Addresses.TryGetValue(row.Id, out var existing);
            if (row.IsDeleted)
            {
                if (existing is { IsActive: true, IsDeleted: false } && OrderImportRun.IsUntouchedSinceImport(existing, row.Stamp))
                {
                    existing.Deactivate();
                    Report.MarkedDeleted++;
                    Report.Count("Adressen im Altsystem gelöscht; deaktiviert");
                }
                else
                {
                    Report.SkippedDeleted++;
                }

                continue;
            }

            if (Run.Reference(ClientIds, row.ClientId, "intCompDepID", "Lagerkunde", PortalAddressRow.IdColumn, row.Id, true, OrderImportRun.NotTaken) is not { } clientId)
            {
                Report.NotImported++;
                continue;
            }

            if (Data(row) is not { } data)
            {
                Report.NotImported++;
                continue;
            }

            if (!row.IsActive)
            {
                Report.Count("Adressen im Altsystem inaktiv; aktiv übernommen (WR-P26)");
            }

            try
            {
                if (existing is null)
                {
                    var (number, kept) = PortalImportRules.AddressNumber(row.Number, Taken(clientId));
                    if (kept)
                    {
                        Create(row, clientId, data, number, added);
                    }
                    else
                    {
                        renumbered.Add((row, clientId, data));
                    }
                }
                else if (existing.WmsClientId != clientId)
                {
                    Run.Findings.Add(ClientChanged, PortalAddressRow.IdColumn, row.Id);
                    Report.NotUpdatedChanged++;
                }
                else if (OrderImportRun.IsUntouchedSinceImport(existing, row.Stamp))
                {
                    if (existing.IsDeleted)
                    {
                        existing.RestoreDeleted();
                    }

                    if (existing.Data == data)
                    {
                        Report.Unchanged++;
                    }
                    else
                    {
                        existing.Update(data);
                        Report.Updated++;
                    }
                }
                else
                {
                    Report.NotUpdatedChanged++;
                }
            }
            catch (BusinessRuleViolationException exception)
            {
                Run.Findings.Add($"{Rejected} ({exception.Rule})", PortalAddressRow.IdColumn, row.Id);
                Report.Failed++;
            }
        }

        foreach (var (row, clientId, data) in renumbered)
        {
            try
            {
                var (number, kept) = PortalImportRules.AddressNumber(row.Number, Taken(clientId));
                if (!kept)
                {
                    Run.Findings.Add(NumberChanged, PortalAddressRow.IdColumn, row.Id);
                }

                Create(row, clientId, data, number, added);
            }
            catch (BusinessRuleViolationException exception)
            {
                Run.Findings.Add($"{Rejected} ({exception.Rule})", PortalAddressRow.IdColumn, row.Id);
                Report.Failed++;
            }
        }

        Run.Finish();
        if (!Run.DryRun)
        {
            await Persist(added, cancellationToken);
        }
    }

    /// <summary>Legt die Adresse an und belegt ihre Nummer beim Lagerkunden (erst nach Erfolg).</summary>
    private void Create(PortalAddressRow row, Guid clientId, PortalAddressData data, int number, List<object> added)
    {
        var address = PortalAddress.Create(clientId, number, data, row.Id);
        Run.Stamp(address, row.Stamp);
        Taken(clientId).Add(number);
        Addresses[row.Id] = address;
        added.Add(address);
        Report.Imported++;
    }

    private Dictionary<int, Guid> ClientIds => _clientIds ??= Clients.ToDictionary(pair => pair.Key, pair => pair.Value.Id);

    private Dictionary<int, Guid>? _clientIds;

    private HashSet<int> Taken(Guid clientId)
    {
        if (!Numbers.TryGetValue(clientId, out var numbers))
        {
            numbers = [];
            Numbers[clientId] = numbers;
        }

        return numbers;
    }

    /// <summary>Die Felder nach 3.2; zu lange Texte gekürzt, ungültige E-Mail und Gebäude-Nr. leer, jeweils mit Befund.</summary>
    private PortalAddressData? Data(PortalAddressRow row)
    {
        var fitter = new PortalFieldFitter(text => Run.Findings.Add(text, PortalAddressRow.IdColumn, row.Id));
        var name = fitter.Fit(row.Name, PortalLimits.AddressNameMaxLength, "Name");
        if (name.Length == 0)
        {
            Run.Findings.Add(NameMissing, PortalAddressRow.IdColumn, row.Id);
            return null;
        }

        Guid? countryId = null;
        if (row.CountryId > 0)
        {
            if (Countries.TryGetValue(row.CountryId, out var country))
            {
                countryId = country;
            }
            else
            {
                Run.Findings.Add(CountryMissing, PortalAddressRow.IdColumn, row.Id);
            }
        }

        var email = PortalText.Clean(row.Email);
        if (email.Length > 0 && !PortalText.IsEmail(email))
        {
            Run.Findings.Add(EmailInvalid, PortalAddressRow.IdColumn, row.Id);
            email = string.Empty;
        }

        var building = row.BuildingNumber;
        if (building is < 0)
        {
            Run.Findings.Add(BuildingInvalid, PortalAddressRow.IdColumn, row.Id);
            building = null;
        }

        return new PortalAddressData(
            building,
            fitter.Fit(row.ShortName, PortalLimits.AddressShortNameMaxLength, "Kurzname"),
            name,
            fitter.Fit(row.FirstName, PortalLimits.AddressFirstNameMaxLength, "Vorname"),
            fitter.Fit(row.Line1, PortalLimits.AddressLineMaxLength, "Adresszeile 1"),
            fitter.Fit(row.Line2, PortalLimits.AddressLineMaxLength, "Adresszeile 2"),
            fitter.Fit(row.Line3, PortalLimits.AddressLineMaxLength, "Adresszeile 3"),
            fitter.Fit(row.Line4, PortalLimits.BuildingCodeMaxLength, "Gebäudecode (strAddress4)"),
            fitter.Fit(row.Zip, PortalLimits.ZipMaxLength, "PLZ"),
            fitter.Fit(row.City, PortalLimits.CityMaxLength, "Ort"),
            countryId,
            fitter.Fit(row.Phone1, PortalLimits.PhoneMaxLength, "Telefon"),
            fitter.Fit(row.Phone2, PortalLimits.PhoneMaxLength, "Mobile (strPhone2)"),
            email,
            fitter.Fit(row.Web, PortalLimits.WebMaxLength, "Web"));
    }
}
