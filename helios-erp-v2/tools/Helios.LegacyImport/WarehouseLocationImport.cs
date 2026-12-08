using System.Globalization;
using Helios.Modules.Address.Infrastructure.Persistence;
using Helios.Modules.Customer.Infrastructure.Persistence;
using Helios.Modules.SystemAdmin.Infrastructure.Persistence;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Rules;
using Helios.Modules.Warehouse.Infrastructure.Persistence;
using Helios.Shared.Domain.Exceptions;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.LegacyImport;

/// <summary>
/// Übernimmt den Baum des Lagers (Befehl <c>warehouse-locations</c>; Entwurf Lager 7): die sechs Stammtabellen
/// mit <c>tblWarehouseMapping</c> (Typen 1 bis 6) als Orte und <c>tblWarehouseShare</c> als Freigaben. Vorher:
/// <c>departments</c>, <c>countries</c>, <c>customers</c>. Danach <c>warehouse-stock</c>.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>Nur die Firma des Mandanten. Gelöschte Zuordnungen und Stammzeilen werden als gelöscht übernommen,
/// ebenso Lagerhaus, Stockwerk, Gestell und Fach unter einem gelöschten Ort (im Original im Baum unsichtbar).
/// Ein nicht gelöschter Container oder Liftvan unter einem gelöschten Ort bleibt lebendig und steht «nicht im
/// Lager» (im Original in der Container-Liste lebendig).</item>
/// <item>Wiederholbar über <c>intMappingID</c> (Container und Liftvan ohne Zuordnung über ihren Schlüssel):
/// bereits übernommene Orte und ihre Freigaben bleiben, wie sie sind; neue kommen dazu.</item>
/// <item>Der Bericht nennt nur Anzahlen und alte Schlüssel.</item>
/// </list>
/// </remarks>
public static class WarehouseLocationImport
{
    public const string Command = "warehouse-locations";

    public const string WarehouseFile = "tblWarehouse.json";

    public const string FloorFile = "tblWarehouseFloor.json";

    public const string RackFile = "tblWarehouseRack.json";

    public const string BinFile = "tblWarehouseBin.json";

    public const string ContainerFile = "tblContainerLiftvan.json";

    public const string MappingFile = "tblWarehouseMapping.json";

    public const string ShareFile = "tblWarehouseShare.json";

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
        var files = new WarehouseLocationFiles(
            OrderImportRunner.RequireFile(exportDirectory, WarehouseFile),
            OrderImportRunner.RequireFile(exportDirectory, FloorFile),
            OrderImportRunner.RequireFile(exportDirectory, RackFile),
            OrderImportRunner.RequireFile(exportDirectory, BinFile),
            OrderImportRunner.RequireFile(exportDirectory, ContainerFile),
            OrderImportRunner.RequireFile(exportDirectory, MappingFile),
            OrderImportRunner.RequireFile(exportDirectory, ShareFile));
        var systemAdmin = services.GetRequiredService<SystemAdminDbContext>();
        var (legacyCompanyId, _) = await OrderLegacyCompany.FindAsync(systemAdmin, tenantId, cancellationToken);
        var report = new OrderImportReport
        {
            Command = Command,
            Tables = "tblWarehouse, tblWarehouseFloor, tblWarehouseRack, tblWarehouseBin, tblContainerLiftvan, tblWarehouseMapping, tblWarehouseShare",
            DryRun = dryRun,
            LegacyCompanyId = legacyCompanyId,
        };

        var warehouse = services.GetRequiredService<WarehouseDbContext>();
        var flow = new WarehouseLocationImportFlow
        {
            Run = new OrderImportRun(tenantId, dryRun, legacyCompanyId, report),
            Departments = (await OrderImportLookups.DepartmentsAsync(systemAdmin, tenantId, cancellationToken)).Departments,
            Customers = await OrderImportLookups.CustomersAsync(services.GetRequiredService<CustomerDbContext>(), tenantId, cancellationToken),
            Countries = await OrderImportLookups.CountriesAsync(services.GetRequiredService<AddressDbContext>(), tenantId, cancellationToken),
            Existing = await WarehouseImportLookups.TrackedLocationsAsync(warehouse, tenantId, cancellationToken),
            Persist = async (created, token) =>
            {
                warehouse.AddRange(created);
                await warehouse.SaveChangesAsync(token);
                warehouse.ChangeTracker.Clear();
            },
        };

        await flow.RunAsync(files, cancellationToken);
        return report;
    }
}

/// <summary>Die sieben Exportdateien von <c>warehouse-locations</c>.</summary>
internal sealed record WarehouseLocationFiles(
    string Warehouses,
    string Floors,
    string Racks,
    string Bins,
    string Containers,
    string Mappings,
    string Shares);

/// <summary>
/// Ablauf von <c>warehouse-locations</c> ohne Datenbank: die bestehenden Orte und das Speichern kommen von
/// aussen, damit Baum, Löschstand, Freigaben und Wiederholbarkeit ohne Datenbank prüfbar sind.
/// </summary>
internal sealed class WarehouseLocationImportFlow
{
    // Gründe, aus denen eine Zuordnung nicht übernommen wird (Bericht mit intMappingID).
    public const string MasterMissing = "Zuordnung ohne Stammzeile (intElementID) der Firma; nicht übernommen";

    public const string ParentMissing = "übergeordneter Ort unbekannt, nicht übernommen oder von falscher Art; nicht übernommen";

    public const string ParentMissingNotInWarehouse = "übergeordneter Ort unbekannt, nicht übernommen oder von falscher Art; «nicht im Lager» übernommen";

    public const string DeletedWithParent = "übergeordneter Ort gelöscht; als gelöscht übernommen (im Original unsichtbar)";

    public const string ParentDeletedNotInWarehouse = "übergeordneter Ort gelöscht; Container oder Liftvan lebendig «nicht im Lager» übernommen (im Original in der Container-Liste lebendig)";

    public const string MovableUnderDeletedCount = "Container und Liftvans unter gelöschtem Ort («nicht im Lager», lebendig)";

    public const string ShareOnOtherKind = "Freigabe an Lagerhaus, Stockwerk oder Gestell (nur Fach, Container, Liftvan); nicht übernommen";

    public const string ShareWithoutLocation = "Freigabe an einem nicht übernommenen Ort; nicht übernommen";

    private const string MappingColumn = LegacyWarehouseMappingRow.IdColumn;

    private const string ShareColumn = LegacyWarehouseShareRow.IdColumn;

    private readonly Dictionary<int, StorageLocation> _known = [];
    private readonly Dictionary<int, StorageLocation> _createdByMapping = [];
    private readonly Dictionary<int, StorageLocation> _unmappedContainers = [];

    public required OrderImportRun Run { get; init; }

    /// <summary><c>intCompDepID</c> → Id des Bereichs.</summary>
    public required IReadOnlyDictionary<int, Guid> Departments { get; init; }

    /// <summary><c>intCustomerID</c> → Id des Kunden.</summary>
    public required IReadOnlyDictionary<int, Guid> Customers { get; init; }

    /// <summary><c>intCountryID</c> → Id des Landes.</summary>
    public required IReadOnlyDictionary<int, Guid> Countries { get; init; }

    /// <summary>Die Orte des Mandanten vor dem Lauf (auch gelöschte), verfolgt.</summary>
    public required IReadOnlyList<StorageLocation> Existing { get; init; }

    /// <summary>Fügt die neuen Orte hinzu und speichert (nicht im Probelauf).</summary>
    public required Func<IReadOnlyList<StorageLocation>, CancellationToken, Task> Persist { get; init; }

    /// <summary>Die in diesem Lauf angelegten Orte (auch im Probelauf).</summary>
    public List<StorageLocation> Created { get; } = [];

    private OrderImportReport Report => Run.Report;

    public async Task RunAsync(WarehouseLocationFiles files, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(files);

        // Alle sieben Exporte vollständig lesen und prüfen, bevor etwas angelegt wird.
        var masters = new Dictionary<string, Dictionary<int, LegacyLocationMasterRow>>(StringComparer.Ordinal)
        {
            [LegacyLocationMasterRow.WarehouseTable] = await ReadMastersAsync(files.Warehouses, LegacyLocationMasterRow.ParseWarehouse, cancellationToken),
            [LegacyLocationMasterRow.FloorTable] = await ReadMastersAsync(files.Floors, LegacyLocationMasterRow.ParseFloor, cancellationToken),
            [LegacyLocationMasterRow.RackTable] = await ReadMastersAsync(files.Racks, LegacyLocationMasterRow.ParseRack, cancellationToken),
            [LegacyLocationMasterRow.BinTable] = await ReadMastersAsync(files.Bins, LegacyLocationMasterRow.ParseBin, cancellationToken),
            [LegacyLocationMasterRow.ContainerTable] = await ReadMastersAsync(files.Containers, LegacyLocationMasterRow.ParseContainer, cancellationToken),
        };
        var mappings = await ReadUniqueAsync(files.Mappings, LegacyWarehouseMappingRow.Parse, MappingColumn, row => row.Id, cancellationToken);
        var shares = await ReadUniqueAsync(files.Shares, LegacyWarehouseShareRow.Parse, ShareColumn, row => row.Id, cancellationToken);
        Report.Count("tblWarehouseMapping: Quellzeilen", mappings.Count);
        Report.Count("tblWarehouseShare: Quellzeilen", shares.Count);
        Report.SourceRows += mappings.Count + shares.Count;

        IndexExisting();
        var own = new List<LegacyWarehouseMappingRow>(mappings.Count);
        foreach (var row in mappings)
        {
            if (Run.BelongsToCompany(row))
            {
                own.Add(row);
            }
            else
            {
                Report.OtherCompany++;
            }
        }

        var winners = Winners(own);
        foreach (var row in own.OrderBy(row => row.Type).ThenBy(row => row.Id))
        {
            ImportMapping(row, masters, winners);
        }

        ImportUnmappedContainers(masters[LegacyLocationMasterRow.ContainerTable], own);
        ImportShares(shares);

        foreach (var group in Created.GroupBy(location => location.Kind).OrderBy(group => group.Key))
        {
            Report.Count(string.Create(CultureInfo.InvariantCulture, $"Orte Art {(int)group.Key} ({LocationRules.KindName(group.Key)}) angelegt"), group.Count());
        }

        if (!Run.DryRun && Created.Count > 0)
        {
            await Persist(Created, cancellationToken);
            Report.Batches++;
        }

        Run.Finish();
    }

    private void IndexExisting()
    {
        foreach (var location in Existing)
        {
            if (location.LegacyMappingId is { } mapping)
            {
                _known.TryAdd(mapping, location);
            }
            else if (LocationRules.IsMovable(location.Kind) && location.LegacyElementId is { } element)
            {
                _unmappedContainers.TryAdd(element, location);
            }
        }
    }

    /// <summary>
    /// Zwei Zuordnungen auf dieselbe Stammzeile: es gilt die nicht gelöschte mit dem kleinsten Schlüssel, ohne
    /// solche die kleinste (Entwurf Lager 7 «die mit dem kleinsten Schlüssel»; die gelöschte ist im Original unsichtbar).
    /// </summary>
    private static Dictionary<(string Table, int ElementId), int> Winners(IEnumerable<LegacyWarehouseMappingRow> rows) =>
        rows
            .Where(row => WarehouseLegacyValues.LocationKind(row.Type) is not null)
            .GroupBy(row => (WarehouseLegacyValues.MasterTable(WarehouseLegacyValues.LocationKind(row.Type)!.Value), row.ElementId))
            .ToDictionary(
                group => group.Key,
                group => group.OrderBy(row => row.IsDeleted).ThenBy(row => row.Id).First().Id);

    private void ImportMapping(
        LegacyWarehouseMappingRow row,
        Dictionary<string, Dictionary<int, LegacyLocationMasterRow>> masters,
        Dictionary<(string Table, int ElementId), int> winners)
    {
        if (WarehouseLegacyValues.LocationKind(row.Type) is not { } kind)
        {
            Report.NotImported++;
            Report.Count(string.Create(CultureInfo.InvariantCulture, $"nicht übernommen: Zuordnung der Art {row.Type}"));
            return;
        }

        if (_known.ContainsKey(row.Id))
        {
            Report.Unchanged++;
            return;
        }

        if (LocationRules.IsMovable(kind) && _unmappedContainers.TryGetValue(row.ElementId, out var unmapped))
        {
            // Früher ohne Zuordnung übernommen: derselbe Container, nicht ein zweiter.
            _known[row.Id] = unmapped;
            Report.Unchanged++;
            Run.Findings.Add("Container oder Liftvan früher ohne Zuordnung übernommen; unberührt", MappingColumn, row.Id);
            return;
        }

        var table = WarehouseLegacyValues.MasterTable(kind);
        if (!masters[table].TryGetValue(row.ElementId, out var master) || !Run.BelongsToCompany(master))
        {
            Report.NotImported++;
            Run.Findings.Add(MasterMissing, MappingColumn, row.Id);
            return;
        }

        var winner = winners[(table, row.ElementId)];
        if (winner != row.Id)
        {
            Report.NotImported++;
            Run.Findings.Add(
                string.Create(CultureInfo.InvariantCulture, $"weitere Zuordnung derselben Stammzeile ({master.IdColumn} {master.Id}); es gilt die Zuordnung {winner}"),
                MappingColumn,
                row.Id);
            return;
        }

        var rule = WarehouseLegacyValues.Parent(kind, row.ParentId);
        StorageLocation? parent = null;
        switch (rule.Placement)
        {
            case WarehouseParentPlacement.Rejected:
                Report.NotImported++;
                Run.Findings.Add(rule.Reason + "; nicht übernommen", MappingColumn, row.Id);
                return;

            case WarehouseParentPlacement.UnderParent:
                if (_known.TryGetValue(rule.ParentMappingId, out var found) && LocationRules.CanContain(found.Kind, kind))
                {
                    if (found.IsDeleted && LocationRules.IsMovable(kind) && !row.IsDeleted && !master.IsDeleted)
                    {
                        // Im Original bleibt ein Container oder Liftvan unter einem gelöschten Ort in der Container-Liste
                        // lebendig (usp_WARE_GetContainerLiftvan prüft nur tblContainerLiftvan.dbStatus), samt Bestand
                        // (udf_ITEM_GetItemStockQty). Unter einem gelöschten Ort kann er hier nicht stehen: «nicht im Lager».
                        Report.Count(MovableUnderDeletedCount);
                        Run.Findings.Add(ParentDeletedNotInWarehouse, MappingColumn, row.Id);
                    }
                    else
                    {
                        parent = found;
                    }
                }
                else if (LocationRules.IsMovable(kind))
                {
                    Run.Findings.Add(ParentMissingNotInWarehouse, MappingColumn, row.Id);
                }
                else
                {
                    Report.NotImported++;
                    Run.Findings.Add(ParentMissing, MappingColumn, row.Id);
                    return;
                }

                break;

            default:
                if (rule.Reason.Length > 0)
                {
                    Run.Findings.Add(rule.Reason, MappingColumn, row.Id);
                }

                break;
        }

        if (LocationRules.IsMovable(kind) && WarehouseLegacyValues.ContainerKind(master.ContainerType) != kind)
        {
            Run.Findings.Add("Art der Zuordnung weicht von tblContainerLiftvan.intType ab; Art der Zuordnung übernommen", MappingColumn, row.Id);
        }

        var location = Create(kind, parent, master, MappingColumn, row.Id, row.Id);
        if (location is null)
        {
            return;
        }

        if (row.IsDeleted || master.IsDeleted)
        {
            var stamp = row.IsDeleted ? row.Stamp : master.Stamp;
            location.MarkDeleted(DeletedAt(stamp), OrderImportRun.LegacyModifiedBy(stamp.UpdatedBy));
            Report.Count("Orte als gelöscht übernommen (Zuordnung oder Stammzeile gelöscht)");
        }
        else if (parent is { IsDeleted: true })
        {
            location.MarkDeleted(parent.DeletedAt ?? Run.Now, parent.DeletedBy ?? ImportUser.Name);
            Report.Count("Orte als gelöscht übernommen (übergeordneter Ort gelöscht)");
            Run.Findings.Add(DeletedWithParent, MappingColumn, row.Id);
        }

        _known[row.Id] = location;
        _createdByMapping[row.Id] = location;
    }

    /// <summary>Container und Liftvans ohne Zuordnung: «nicht im Lager» (Entwurf Lager 7).</summary>
    private void ImportUnmappedContainers(Dictionary<int, LegacyLocationMasterRow> containers, IEnumerable<LegacyWarehouseMappingRow> ownMappings)
    {
        const string column = "intContainerID";
        var mapped = ownMappings
            .Where(row => WarehouseLegacyValues.LocationKind(row.Type) is { } kind && LocationRules.IsMovable(kind))
            .Select(row => row.ElementId)
            .ToHashSet();
        foreach (var master in containers.Values.Where(master => !mapped.Contains(master.Id)).OrderBy(master => master.Id))
        {
            Report.SourceRows++;
            Report.Count("tblContainerLiftvan: Zeilen ohne Zuordnung");
            if (!Run.BelongsToCompany(master))
            {
                Report.OtherCompany++;
                continue;
            }

            if (_unmappedContainers.ContainsKey(master.Id))
            {
                Report.Unchanged++;
                continue;
            }

            if (WarehouseLegacyValues.ContainerKind(master.ContainerType) is not { } kind)
            {
                Report.NotImported++;
                Run.Findings.Add("Container ohne Zuordnung mit unbekanntem intType; nicht übernommen", column, master.Id);
                continue;
            }

            if (string.IsNullOrWhiteSpace(master.Number))
            {
                // Ohne Zuordnung entsteht ein neuer Ort ohne alten Baumschlüssel; er braucht eine Nummer (R-L02).
                Report.NotImported++;
                Run.Findings.Add("Container oder Liftvan ohne Zuordnung und ohne Nummer; nicht übernommen", column, master.Id);
                continue;
            }

            var location = Create(kind, null, master, column, master.Id, null);
            if (location is null)
            {
                continue;
            }

            if (master.IsDeleted)
            {
                location.MarkDeleted(DeletedAt(master.Stamp), OrderImportRun.LegacyModifiedBy(master.Stamp.UpdatedBy));
                Report.Count("Orte als gelöscht übernommen (Zuordnung oder Stammzeile gelöscht)");
            }

            Report.Count("Container und Liftvans ohne Zuordnung («nicht im Lager»)");
            _unmappedContainers[master.Id] = location;
        }
    }

    /// <summary>Freigaben (Entwurf Lager 7): nur nicht gelöschte, nur an Fach, Container, Liftvan; Doppel werden eine.</summary>
    private void ImportShares(IReadOnlyList<LegacyWarehouseShareRow> shares)
    {
        var groups = new SortedDictionary<int, List<LegacyWarehouseShareRow>>();
        foreach (var row in shares)
        {
            if (!Run.BelongsToCompany(row))
            {
                Report.OtherCompany++;
                continue;
            }

            if (row.IsDeleted)
            {
                Report.SkippedDeleted++;
                Report.Count("Freigaben gelöscht; nicht übernommen");
                continue;
            }

            if (!groups.TryGetValue(row.MappingId, out var list))
            {
                list = [];
                groups[row.MappingId] = list;
            }

            list.Add(row);
        }

        foreach (var (mappingId, rows) in groups)
        {
            if (!_createdByMapping.TryGetValue(mappingId, out var location))
            {
                if (_known.ContainsKey(mappingId))
                {
                    Report.Unchanged += rows.Count;
                    Report.Count("Freigaben an schon übernommenem Ort; unberührt", rows.Count);
                }
                else
                {
                    Report.NotImported += rows.Count;
                    rows.ForEach(row => Run.Findings.Add(ShareWithoutLocation, ShareColumn, row.Id));
                }

                continue;
            }

            if (!location.IsStockLocation)
            {
                Report.NotImported += rows.Count;
                rows.ForEach(row => Run.Findings.Add(ShareOnOtherKind, ShareColumn, row.Id));
                continue;
            }

            var stamps = new Dictionary<Guid, LegacyStamp>();
            foreach (var row in rows)
            {
                var department = Run.Reference(Departments, row.DepartmentId, "intCompDepID", "Bereich", ShareColumn, row.Id, record: true, "nicht übernommen");
                if (department is null)
                {
                    Report.NotImported++;
                    if (row.DepartmentId <= 0)
                    {
                        Run.Findings.Add("Freigabe ohne Bereich; nicht übernommen", ShareColumn, row.Id);
                    }

                    continue;
                }

                if (!stamps.TryAdd(department.Value, row.Stamp))
                {
                    Report.NotImported++;
                    Report.Count("Freigaben doppelt (Ort und Bereich); eine übernommen");
                }
            }

            if (stamps.Count == 0)
            {
                continue;
            }

            location.SetShares(stamps.Keys);
            foreach (var share in location.Shares)
            {
                Run.Stamp(share, stamps[share.DepartmentId]);
                Report.Imported++;
                Report.Count("Freigaben übernommen");
            }
        }
    }

    /// <summary>Legt einen Ort an; <c>null</c>, wenn der Lagerkern ihn ablehnt (gezählt als fehlgeschlagen).</summary>
    private StorageLocation? Create(StorageLocationKind kind, StorageLocation? parent, LegacyLocationMasterRow master, string column, int rowId, int? mappingId)
    {
        CountIgnored(master);
        var data = Data(kind, master, column, rowId);
        StorageLocation location;
        try
        {
            location = UnderPossiblyDeleted(parent, () => StorageLocation.Create(
                StorageLocationId.New(),
                kind,
                parent,
                data,
                creatorDepartmentId: null,
                legacyMappingId: mappingId,
                legacyElementId: master.Id,
                isRented: master.IsRented));
        }
        catch (BusinessRuleViolationException exception)
        {
            Report.Failed++;
            Run.Findings.Add($"vom Lagerkern abgelehnt (Regel {exception.Rule}); nicht übernommen", column, rowId);
            return null;
        }

        Run.Stamp(location, master.Stamp);
        Created.Add(location);
        Report.Imported++;
        return location;
    }

    /// <summary>
    /// Ein Ort unter einem gelöschten Ort: Der Lagerkern lehnt einen gelöschten übergeordneten Ort ab (R-L01);
    /// die Übernahme hebt die Löschung für die Anlage auf und setzt sie unverändert wieder.
    /// </summary>
    private static StorageLocation UnderPossiblyDeleted(StorageLocation? parent, Func<StorageLocation> create)
    {
        if (parent is not { IsDeleted: true })
        {
            return create();
        }

        var deletedAt = parent.DeletedAt;
        var deletedBy = parent.DeletedBy;
        parent.RestoreDeleted();
        try
        {
            return create();
        }
        finally
        {
            parent.MarkDeleted(deletedAt ?? DateTimeOffset.UnixEpoch, deletedBy ?? ImportUser.Name);
        }
    }

    private StorageLocationData Data(StorageLocationKind kind, LegacyLocationMasterRow master, string column, int rowId)
    {
        var text = new OrderTextConverter(Run, column);
        var isWarehouse = kind == StorageLocationKind.Warehouse;
        var isMovable = LocationRules.IsMovable(kind);
        return new StorageLocationData
        {
            Name = text.Line(master.Name, WarehouseValues.LocationNameMaxLength, "Name", rowId, record: true),
            Number = isMovable ? text.Line(master.Number, WarehouseValues.LocationNumberMaxLength, "Nummer", rowId, record: true) : string.Empty,
            VolumeM3 = isWarehouse ? 0m : Measure(master.Volume, "Volumen", column, rowId),
            DepartmentId = isWarehouse ? Run.Reference(Departments, master.DepartmentId, "intCompDepID", "Bereich", column, rowId, record: true) : null,
            CustomerId = isWarehouse ? Run.Reference(Customers, master.CustomerId, "intCustomerID", "Kunde", column, rowId, record: true) : null,
            Street1 = isWarehouse ? text.Line(master.Street1, WarehouseValues.StreetMaxLength, "Strasse 1", rowId, record: true) : string.Empty,
            Street2 = isWarehouse ? text.Line(master.Street2, WarehouseValues.StreetMaxLength, "Strasse 2", rowId, record: true) : string.Empty,
            PostalCode = isWarehouse ? text.Line(master.PostalCode, WarehouseValues.PostalCodeMaxLength, "PLZ", rowId, record: true) : string.Empty,
            City = isWarehouse ? text.Line(master.City, WarehouseValues.CityMaxLength, "Ort", rowId, record: true) : string.Empty,
            CountryId = isWarehouse ? Run.Reference(Countries, master.CountryId, "intCountryID", "Land", column, rowId, record: true) : null,
            Phone = isWarehouse ? text.Line(master.Phone, WarehouseValues.PhoneMaxLength, "Telefon", rowId, record: true) : string.Empty,
            Fax = isWarehouse ? text.Line(master.Fax, WarehouseValues.PhoneMaxLength, "Telefax", rowId, record: true) : string.Empty,
            IsRepair = isWarehouse && master.IsRepair,
            IsBonded = master.IsBonded,
            IsFreeZone = master.IsFreeZone,
            IsReserved = master.IsReserved,
            LengthM = isMovable ? Measure(master.Length, "Länge", column, rowId) : 0m,
            BreadthM = isMovable ? Measure(master.Breadth, "Breite", column, rowId) : 0m,
            HeightM = isMovable ? Measure(master.Height, "Höhe", column, rowId) : 0m,
        };
    }

    private decimal Measure(decimal value, string field, string column, int rowId)
    {
        var measured = WarehouseLegacyValues.Measure(value);
        if (measured != value)
        {
            Run.Findings.Add($"{field} negativ, über dem Höchstwert oder mit mehr als zwei Nachkommastellen; angepasst", column, rowId);
        }

        return measured;
    }

    /// <summary>Felder ohne Ziel im Nachbau (Entwurf Lager 7): nur gezählt, wenn gesetzt.</summary>
    private void CountIgnored(LegacyLocationMasterRow master)
    {
        if (!string.IsNullOrWhiteSpace(master.State))
        {
            Report.Count("nur gezählt: tblWarehouse.strState gesetzt");
        }

        if (master.TotalRacks != 0 || master.TotalBins != 0 || master.TotalVolume != 0m)
        {
            Report.Count("nur gezählt: Summen des Lagerhauses (intTotalRacks, intTotalBins, decTotalVolume) gesetzt");
        }

        if (master.VolumeOccupied != 0m)
        {
            Report.Count("nur gezählt: tblWarehouseBin.decVolumeOccupied gesetzt");
        }

        if (master.IsCraneTransfer)
        {
            Report.Count("nur gezählt: tblContainerLiftvan.IsCraneTransfer gesetzt");
        }

        if (master.Table == LegacyLocationMasterRow.ContainerTable && master.DepartmentId != 0)
        {
            Report.Count("nur gezählt: tblContainerLiftvan.intCompDepID gesetzt");
        }
    }

    private DateTimeOffset DeletedAt(LegacyStamp stamp) =>
        (stamp.UpdatedAt ?? stamp.CreatedAt) is { } at ? OrderImportRun.ToOffset(at) : Run.Now;

    private async Task<Dictionary<int, LegacyLocationMasterRow>> ReadMastersAsync(
        string path,
        Func<System.Text.Json.JsonElement, LegacyLocationMasterRow> parse,
        CancellationToken cancellationToken)
    {
        var rows = await OrderRowReader.ReadAllAsync(path, parse, cancellationToken);
        var column = rows.Count > 0 ? rows[0].IdColumn : "Schlüssel";
        var map = new Dictionary<int, LegacyLocationMasterRow>(rows.Count);
        var duplicates = new List<int>();
        foreach (var row in rows)
        {
            if (!map.TryAdd(row.Id, row))
            {
                duplicates.Add(row.Id);
            }
        }

        if (duplicates.Count > 0)
        {
            throw new InvalidDataException($"Der Export '{Path.GetFileName(path)}' enthält {column} mehrfach: {OrderFindings.JoinIds(duplicates)}.");
        }

        if (rows.Count > 0)
        {
            Report.Count(rows[0].Table + ": Quellzeilen", rows.Count);
        }

        return map;
    }

    private static async Task<List<TRow>> ReadUniqueAsync<TRow>(
        string path,
        Func<System.Text.Json.JsonElement, TRow> parse,
        string column,
        Func<TRow, int> id,
        CancellationToken cancellationToken)
    {
        var rows = await OrderRowReader.ReadAllAsync(path, parse, cancellationToken);
        var duplicates = rows.GroupBy(id).Where(group => group.Count() > 1).Select(group => group.Key).ToList();
        return duplicates.Count == 0
            ? rows
            : throw new InvalidDataException($"Der Export '{Path.GetFileName(path)}' enthält {column} mehrfach: {OrderFindings.JoinIds(duplicates)}.");
    }
}
