using Helios.Modules.Warehouse.Domain.Rules;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Domain.Wms.Rules;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Warehouse.Domain.Locations;

/// <summary>
/// Lagerort (Tabelle <c>warehouse.storage_locations</c>; Entwurf «Lager» 3.1): ein Modell für die
/// sechs Arten statt der sechs Stammtabellen und der Zuordnung <c>tblWarehouseMapping</c> mit
/// polymorphem <c>intElementID</c> und den Sonderwerten −1 und −9 (A-L01).
/// </summary>
/// <remarks>
/// <para>
/// Die Regeln R-L01 bis R-L03, R-L06 und R-L07 prüft der Ort selbst; den Sichtbereich (R-L05) und das
/// Löschen (R-L04, <see cref="LocationRules.CannotDeleteRule"/>) prüft die Anwendung, weil sie Baum,
/// Bestand und Belegung kennt. Gelöscht wird weich (Prüfspalten des <see cref="AuditableEntity{TId}"/>).
/// </para>
/// <para>
/// Übernommene Orte (<see cref="LegacyMappingId"/> gesetzt) dürfen ohne Namen, Nummer oder Bereich
/// bestehen, weil das Altsystem diese Felder nicht erzwang; neue Orte nicht.
/// </para>
/// </remarks>
public sealed class StorageLocation : AuditableEntity<StorageLocationId>
{
    private readonly List<StorageLocationShare> _shares = [];

    private StorageLocation(StorageLocationId id, StorageLocationKind kind, int? legacyMappingId, int? legacyElementId)
        : base(id)
    {
        Kind = kind;
        LegacyMappingId = legacyMappingId;
        LegacyElementId = legacyElementId;
    }

    private StorageLocation()
    {
    }

    /// <summary>Art des Orts; sie ändert sich nie.</summary>
    public StorageLocationKind Kind { get; private set; }

    /// <summary>Übergeordneter Ort; leer beim Lagerhaus und bei Container/Liftvan «nicht im Lager».</summary>
    public StorageLocationId? ParentId { get; private set; }

    /// <summary>«im Lager»: bei Container und Liftvan, ob sie einen Ort haben; bei den übrigen Arten immer <c>true</c>.</summary>
    public bool IsCheckedIn { get; private set; }

    /// <summary>Name (Arten 1 bis 4); bei Container und Liftvan der Text.</summary>
    public string Name { get; private set; } = string.Empty;

    /// <summary>Nummer (nur Container und Liftvan).</summary>
    public string Number { get; private set; } = string.Empty;

    /// <summary>Volumen in m³ (Arten 2 bis 6).</summary>
    public decimal VolumeM3 { get; private set; }

    /// <summary>Bereich des Lagerhauses (nur Art 1).</summary>
    public Guid? DepartmentId { get; private set; }

    /// <summary>«Kunde» des Lagerhauses (nur Art 1).</summary>
    public Guid? CustomerId { get; private set; }

    public string Street1 { get; private set; } = string.Empty;

    public string Street2 { get; private set; } = string.Empty;

    public string PostalCode { get; private set; } = string.Empty;

    public string City { get; private set; } = string.Empty;

    public Guid? CountryId { get; private set; }

    public string Phone { get; private set; } = string.Empty;

    public string Fax { get; private set; } = string.Empty;

    /// <summary>«Reparatur» (nur Art 1).</summary>
    public bool IsRepair { get; private set; }

    /// <summary>«OZL» (nur Fach).</summary>
    public bool IsBonded { get; private set; }

    /// <summary>«ZFL» (nur Fach).</summary>
    public bool IsFreeZone { get; private set; }

    /// <summary>«Reservieren» (nur Fach).</summary>
    public bool IsReserved { get; private set; }

    public decimal LengthM { get; private set; }

    public decimal BreadthM { get; private set; }

    public decimal HeightM { get; private set; }

    /// <summary>«Vermietet» (nur Container und Liftvan): nur Anzeige, nur aus der Übernahme (kein Schreiber im Original).</summary>
    public bool IsRented { get; private set; }

    /// <summary>Kürzel des WMS (Arten 1 bis 4, leer erlaubt; Platzcode WR-33). Gesetzt nur über <see cref="SetWmsAttributes"/>.</summary>
    public string Abbreviation { get; private set; } = string.Empty;

    /// <summary>Länge des Fachs in cm (nur Fach; WMS-Kern 3.7).</summary>
    public decimal? BinLengthCm { get; private set; }

    /// <summary>Breite des Fachs in cm (nur Fach).</summary>
    public decimal? BinWidthCm { get; private set; }

    /// <summary>Höhe des Fachs in cm (nur Fach).</summary>
    public decimal? BinHeightCm { get; private set; }

    /// <summary>Paletten je Regal (nur Gestell).</summary>
    public int? PalletCapacity { get; private set; }

    /// <summary>Kennzeichen «WMS-Lagerhaus» (nur Lagerhaus; WR-30, WR-94).</summary>
    public bool IsWmsWarehouse { get; private set; }

    /// <summary>Freigaben für Bereiche (nur Fach, Container, Liftvan; R-L06).</summary>
    public IReadOnlyList<StorageLocationShare> Shares => _shares.AsReadOnly();

    /// <summary>Altsystem <c>intMappingID</c>; nur übernommene Orte.</summary>
    public int? LegacyMappingId { get; private set; }

    /// <summary>Schlüssel der Stammtabelle im Altsystem (<c>intWarehouseID</c>, <c>intWBinID</c>, <c>intContainerID</c> …).</summary>
    public int? LegacyElementId { get; private set; }

    /// <summary>Fach, Container oder Liftvan: Ort, an dem Bestand liegen kann.</summary>
    public bool IsStockLocation => LocationRules.IsStockLocation(Kind);

    /// <summary>Bezeichnung im Baum (R-L09).</summary>
    public string Label => LocationRules.Label(Kind, Name, Number, IsBonded, IsFreeZone);

    private bool IsImported => LegacyMappingId is not null;

    /// <summary>
    /// Legt einen Ort an (R-L01, R-L02, R-L06). Ein Lagerhaus erhält den Bereich aus
    /// <paramref name="data"/> bzw. den Bereich des Benutzers (R-L05, F-L28); Fach, Container und
    /// Liftvan erhalten eine Freigabe für den Bereich des Benutzers (R-L06).
    /// </summary>
    /// <param name="id">Neue Id.</param>
    /// <param name="kind">Art des Orts.</param>
    /// <param name="parent">Übergeordneter Ort; leer beim Lagerhaus und bei Container/Liftvan «nicht im Lager».</param>
    /// <param name="data">Die Felder des Eigenschaften-Dialogs.</param>
    /// <param name="creatorDepartmentId">Bereich des anlegenden Benutzers; leer ohne (Administrator, Übernahme).</param>
    /// <param name="legacyMappingId">Nur Übernahme: <c>intMappingID</c>.</param>
    /// <param name="legacyElementId">Nur Übernahme: Schlüssel der Stammtabelle.</param>
    /// <param name="isRented">Nur Übernahme: «Vermietet» eines Containers oder Liftvans.</param>
    public static StorageLocation Create(
        StorageLocationId id,
        StorageLocationKind kind,
        StorageLocation? parent,
        StorageLocationData data,
        Guid? creatorDepartmentId,
        int? legacyMappingId = null,
        int? legacyElementId = null,
        bool isRented = false)
    {
        ArgumentNullException.ThrowIfNull(data);
        if (id.IsEmpty)
        {
            throw new ArgumentException("Ein Lagerort braucht eine Id.", nameof(id));
        }

        if (!Enum.IsDefined(kind))
        {
            throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unbekannte Art eines Lagerorts.");
        }

        var location = new StorageLocation(id, kind, legacyMappingId, legacyElementId);
        location.PlaceUnder(parent, []);

        var department = kind == StorageLocationKind.Warehouse
            ? data.DepartmentId is { } chosen && chosen != Guid.Empty ? chosen : NonEmpty(creatorDepartmentId)
            : null;
        location.Apply(data with { DepartmentId = department });
        location.IsRented = location.IsContainerOrLiftvan && isRented;

        if (location.IsStockLocation && NonEmpty(creatorDepartmentId) is { } own)
        {
            location._shares.Add(new StorageLocationShare(location.Id, own));
        }

        return location;
    }

    /// <summary>Ändert die Felder des Eigenschaften-Dialogs; Art, Ort und Freigaben bleiben.</summary>
    public void Update(StorageLocationData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        Apply(data);
    }

    /// <summary>Umbenennen (F2): bei Container und Liftvan die Nummer, sonst der Name.</summary>
    public void Rename(string nameOrNumber)
    {
        if (IsContainerOrLiftvan)
        {
            Number = RequiredText(nameOrNumber, WarehouseValues.LocationNumberMaxLength, WarehouseRuleNames.LocationNumberRequired, "Nummer");
        }
        else
        {
            Name = RequiredText(nameOrNumber, WarehouseValues.LocationNameMaxLength, WarehouseRuleNames.LocationNameRequired, "Name");
        }
    }

    /// <summary>
    /// Umhängen, Einchecken und Auschecken (R-L01 bis R-L03, R-L07). <c>null</c> checkt einen
    /// Container oder Liftvan aus; der Bestand bleibt an ihm.
    /// </summary>
    /// <param name="newParent">Der neue übergeordnete Ort; <c>null</c> = auschecken (nur Container und Liftvan).</param>
    /// <param name="descendantIds">Alle Nachkommen dieses Orts (<see cref="LocationTree.DescendantsOf"/>).</param>
    public void MoveTo(StorageLocation? newParent, IReadOnlyCollection<StorageLocationId> descendantIds)
    {
        ArgumentNullException.ThrowIfNull(descendantIds);
        PlaceUnder(newParent, descendantIds);
    }

    /// <summary>
    /// Ersetzt die Freigaben (nur Fach, Container, Liftvan; R-L06). Leere Ids und Doppel fallen weg;
    /// entfernte Freigaben werden hart gelöscht (die Geschichte trägt die Prüfspalte des Orts).
    /// </summary>
    public void SetShares(IEnumerable<Guid> departmentIds)
    {
        ArgumentNullException.ThrowIfNull(departmentIds);
        if (!IsStockLocation)
        {
            throw new BusinessRuleViolationException(
                WarehouseRuleNames.LocationSharesNotAllowed,
                "Bereiche lassen sich nur einem Fach, Container oder Liftvan zuordnen.");
        }

        var wanted = departmentIds.Where(department => department != Guid.Empty).Distinct().ToList();
        _shares.RemoveAll(share => !wanted.Contains(share.DepartmentId));
        foreach (var department in wanted.Where(department => _shares.TrueForAll(share => share.DepartmentId != department)))
        {
            _shares.Add(new StorageLocationShare(Id, department));
        }
    }

    /// <summary>
    /// Setzt die Felder des WMS (WMS-Kern 3.7, WR-31): Kürzel nur an den Arten 1 bis 4, an den Arten 1 bis 3 ohne
    /// <c>-</c> (Trenner des Platzcodes); Masse nur am Fach, ab 0; Paletten je Regal nur am Gestell, ab 0; das
    /// Kennzeichen «WMS-Lagerhaus» nur am Lagerhaus. <see cref="StorageLocationData"/> bleibt unverändert; die
    /// Eindeutigkeit des Kürzels unter Geschwistern (WR-32) prüft die Anwendung.
    /// </summary>
    public void SetWmsAttributes(
        string abbreviation,
        decimal? binLengthCm,
        decimal? binWidthCm,
        decimal? binHeightCm,
        int? palletCapacity,
        bool isWmsWarehouse = false)
    {
        var text = WmsValues.Text(abbreviation, WmsValues.AbbreviationMaxLength, "Kürzel");
        if (text.Length > 0 && Kind is StorageLocationKind.Container or StorageLocationKind.Liftvan)
        {
            throw new BusinessRuleViolationException(
                WmsRuleNames.LocationAbbreviationNotAllowed,
                "Ein Kürzel tragen nur Lagerhaus, Stockwerk, Gestell und Fach.");
        }

        if (Kind != StorageLocationKind.Bin && text.Contains(WmsLocationCode.Separator, StringComparison.Ordinal))
        {
            throw new BusinessRuleViolationException(
                WmsRuleNames.LocationAbbreviationDash,
                "Das Kürzel von Lagerhaus, Stockwerk und Gestell enthält kein «-».");
        }

        var isBin = Kind == StorageLocationKind.Bin;
        if (!isBin && (binLengthCm is not null || binWidthCm is not null || binHeightCm is not null))
        {
            throw new BusinessRuleViolationException(
                WmsRuleNames.LocationDimensionsNotAllowed,
                "Masse in cm tragen nur Fächer.");
        }

        if (Kind != StorageLocationKind.Rack && palletCapacity is not null)
        {
            throw new BusinessRuleViolationException(
                WmsRuleNames.LocationPalletsNotAllowed,
                "Paletten je Regal tragen nur Gestelle.");
        }

        if (palletCapacity is < 0)
        {
            throw new BusinessRuleViolationException(WmsRuleNames.ValueInvalid, "Die Paletten je Regal sind nie negativ.");
        }

        if (isWmsWarehouse && Kind != StorageLocationKind.Warehouse)
        {
            throw new BusinessRuleViolationException(
                WmsRuleNames.LocationWmsFlagNotAllowed,
                "Das Kennzeichen «WMS-Lagerhaus» trägt nur ein Lagerhaus.");
        }

        Abbreviation = text;
        BinLengthCm = binLengthCm is { } length ? WmsValues.Measure(length, "Länge (cm)") : null;
        BinWidthCm = binWidthCm is { } width ? WmsValues.Measure(width, "Breite (cm)") : null;
        BinHeightCm = binHeightCm is { } height ? WmsValues.Measure(height, "Höhe (cm)") : null;
        PalletCapacity = palletCapacity;
        IsWmsWarehouse = isWmsWarehouse;
    }

    private bool IsContainerOrLiftvan => Kind is StorageLocationKind.Container or StorageLocationKind.Liftvan;

    private static Guid? NonEmpty(Guid? value) => value is { } id && id != Guid.Empty ? id : null;

    private void PlaceUnder(StorageLocation? newParent, IReadOnlyCollection<StorageLocationId> descendantIds)
    {
        if (newParent is null)
        {
            switch (Kind)
            {
                case StorageLocationKind.Warehouse:
                    ParentId = null;
                    IsCheckedIn = true;
                    return;
                case StorageLocationKind.Container or StorageLocationKind.Liftvan:
                    ParentId = null;
                    IsCheckedIn = false;
                    return;
                default:
                    throw new BusinessRuleViolationException(
                        WarehouseRuleNames.LocationParentRequired,
                        "Stockwerk, Gestell und Fach stehen immer unter einem anderen Ort; nur Container und Liftvans lassen sich auschecken.");
            }
        }

        if (Kind == StorageLocationKind.Warehouse)
        {
            throw new BusinessRuleViolationException(
                WarehouseRuleNames.LocationParentNotAllowed,
                "Ein Lagerhaus steht immer zuoberst im Baum.");
        }

        if (newParent.Id == Id || descendantIds.Contains(newParent.Id))
        {
            throw new BusinessRuleViolationException(
                WarehouseRuleNames.LocationCycle,
                "Ein Ort kann nicht unter sich selbst oder einem seiner untergeordneten Orte stehen.");
        }

        if (newParent.IsDeleted)
        {
            throw new BusinessRuleViolationException(
                WarehouseRuleNames.LocationParentDeleted,
                "Der gewählte übergeordnete Ort ist gelöscht.");
        }

        if (!LocationRules.CanContain(newParent.Kind, Kind))
        {
            throw new BusinessRuleViolationException(
                WarehouseRuleNames.LocationKindNotAllowed,
                $"{LocationRules.KindName(Kind)} kann nicht unter {LocationRules.KindName(newParent.Kind)} stehen.");
        }

        ParentId = newParent.Id;
        IsCheckedIn = true;
    }

    private void Apply(StorageLocationData data)
    {
        var name = WarehouseValues.Text(data.Name, WarehouseValues.LocationNameMaxLength, WarehouseRuleNames.LocationTextTooLong, "Name");
        var number = IsContainerOrLiftvan
            ? WarehouseValues.Text(data.Number, WarehouseValues.LocationNumberMaxLength, WarehouseRuleNames.LocationTextTooLong, "Nummer")
            : string.Empty;

        if (!IsImported && !IsContainerOrLiftvan && name.Length == 0)
        {
            throw new BusinessRuleViolationException(WarehouseRuleNames.LocationNameRequired, "Bitte einen Namen eingeben.");
        }

        if (!IsImported && IsContainerOrLiftvan && number.Length == 0)
        {
            throw new BusinessRuleViolationException(WarehouseRuleNames.LocationNumberRequired, "Bitte eine Nummer eingeben.");
        }

        var isWarehouse = Kind == StorageLocationKind.Warehouse;
        var department = isWarehouse ? NonEmpty(data.DepartmentId) : null;
        if (isWarehouse && !IsImported && department is null)
        {
            throw new BusinessRuleViolationException(WarehouseRuleNames.LocationDepartmentRequired, "Ein Lagerhaus braucht einen Bereich.");
        }

        Name = name;
        Number = number;
        VolumeM3 = isWarehouse ? 0m : WarehouseValues.Measure(data.VolumeM3, "Volumen");
        DepartmentId = department;
        CustomerId = isWarehouse ? NonEmpty(data.CustomerId) : null;
        Street1 = isWarehouse ? WarehouseValues.Text(data.Street1, WarehouseValues.StreetMaxLength, WarehouseRuleNames.LocationTextTooLong, "Strasse 1") : string.Empty;
        Street2 = isWarehouse ? WarehouseValues.Text(data.Street2, WarehouseValues.StreetMaxLength, WarehouseRuleNames.LocationTextTooLong, "Strasse 2") : string.Empty;
        PostalCode = isWarehouse ? WarehouseValues.Text(data.PostalCode, WarehouseValues.PostalCodeMaxLength, WarehouseRuleNames.LocationTextTooLong, "PLZ") : string.Empty;
        City = isWarehouse ? WarehouseValues.Text(data.City, WarehouseValues.CityMaxLength, WarehouseRuleNames.LocationTextTooLong, "Ort") : string.Empty;
        CountryId = isWarehouse ? NonEmpty(data.CountryId) : null;
        Phone = isWarehouse ? WarehouseValues.Text(data.Phone, WarehouseValues.PhoneMaxLength, WarehouseRuleNames.LocationTextTooLong, "Telefon") : string.Empty;
        Fax = isWarehouse ? WarehouseValues.Text(data.Fax, WarehouseValues.PhoneMaxLength, WarehouseRuleNames.LocationTextTooLong, "Telefax") : string.Empty;
        IsRepair = isWarehouse && data.IsRepair;

        var isBin = Kind == StorageLocationKind.Bin;
        IsBonded = isBin && data.IsBonded;
        IsFreeZone = isBin && data.IsFreeZone;
        IsReserved = isBin && data.IsReserved;

        LengthM = IsContainerOrLiftvan ? WarehouseValues.Measure(data.LengthM, "Länge") : 0m;
        BreadthM = IsContainerOrLiftvan ? WarehouseValues.Measure(data.BreadthM, "Breite") : 0m;
        HeightM = IsContainerOrLiftvan ? WarehouseValues.Measure(data.HeightM, "Höhe") : 0m;
    }

    private static string RequiredText(string? value, int maxLength, string requiredRule, string field)
    {
        var text = WarehouseValues.Text(value, maxLength, WarehouseRuleNames.LocationTextTooLong, field);
        return text.Length > 0
            ? text
            : throw new BusinessRuleViolationException(requiredRule, $"Bitte «{field}» eingeben.");
    }
}

/// <summary>
/// Freigabe eines Fachs, Containers oder Liftvans für einen Bereich (Tabelle
/// <c>warehouse.storage_location_shares</c>; Altsystem <c>tblWarehouseShare</c>; Entwurf «Lager» 3.1).
/// Grundlage des Vorschlags eines Orts (R-L32) und der Menge «verfügbar im Bereich» (R-L51).
/// </summary>
public sealed class StorageLocationShare : Entity<Guid>, IAuditable, IAuditStamp, ITenantScoped, ITenantStamp
{
    internal StorageLocationShare(StorageLocationId locationId, Guid departmentId)
        : base(Guid.CreateVersion7())
    {
        LocationId = locationId;
        DepartmentId = departmentId;
    }

    private StorageLocationShare()
    {
    }

    /// <summary>Der freigegebene Ort.</summary>
    public StorageLocationId LocationId { get; private set; }

    /// <summary>Der Bereich, für den der Ort freigegeben ist.</summary>
    public Guid DepartmentId { get; private set; }

    /// <inheritdoc />
    public Guid TenantId { get; private set; }

    /// <inheritdoc />
    public DateTimeOffset CreatedAt { get; private set; }

    /// <inheritdoc />
    public string CreatedBy { get; private set; } = string.Empty;

    /// <inheritdoc />
    public DateTimeOffset? ModifiedAt { get; private set; }

    /// <inheritdoc />
    public string? ModifiedBy { get; private set; }

    /// <summary>Nur für die Infrastruktur (Speicher-Interceptor, Datenübernahme).</summary>
    public void SetTenant(Guid tenantId) => TenantId = tenantId;

    /// <summary>Nur für die Infrastruktur (Speicher-Interceptor, Datenübernahme).</summary>
    public void SetCreated(DateTimeOffset createdAt, string createdBy)
    {
        CreatedAt = createdAt;
        CreatedBy = createdBy;
    }

    /// <summary>Nur für die Infrastruktur (Speicher-Interceptor, Datenübernahme).</summary>
    public void SetModified(DateTimeOffset modifiedAt, string modifiedBy)
    {
        ModifiedAt = modifiedAt;
        ModifiedBy = modifiedBy;
    }
}
