using System.Security.Cryptography;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Warehouse.Domain.Wms;

/// <summary>Die Felder einer Artikelgruppe (3.4).</summary>
/// <param name="Number">Nummer (<c>strNo</c>).</param>
/// <param name="Name">Name (Deutsch).</param>
/// <param name="TranslationsJson">Übersetzungen (fr/it/en: Name).</param>
/// <param name="TypeNumber">Typ (Liste 1078; Kundenartikel-Gruppen tragen 1).</param>
/// <param name="IsAccessories">«Zubehör»: zählt nicht als Palette (WR-80, WR-81).</param>
/// <param name="IsOrderable">Im Portal bestellbar.</param>
/// <param name="SortOrder">Reihenfolge.</param>
public sealed record WmsItemGroupData(
    string Number,
    string Name,
    string? TranslationsJson,
    int TypeNumber,
    bool IsAccessories,
    bool IsOrderable,
    int SortOrder);

/// <summary>Artikelgruppe je Lagerkunde (<c>wms_item_groups</c>; Altsystem <c>tblItemGroup</c> des WMS).</summary>
public sealed class WmsItemGroup : AuditableEntity<WmsItemGroupId>
{
    /// <summary>Typ der Kundenartikel-Gruppen.</summary>
    public const int DefaultTypeNumber = 1;

    private WmsItemGroup(WmsItemGroupId id, WmsClientId clientId, int? legacyId)
        : base(id)
    {
        ClientId = clientId;
        LegacyId = legacyId;
    }

    private WmsItemGroup()
    {
    }

    public WmsClientId ClientId { get; private set; }

    public string Number { get; private set; } = string.Empty;

    public string Name { get; private set; } = string.Empty;

    public string? TranslationsJson { get; private set; }

    public int TypeNumber { get; private set; } = DefaultTypeNumber;

    public bool IsAccessories { get; private set; }

    public bool IsOrderable { get; private set; }

    public int SortOrder { get; private set; }

    public int? LegacyId { get; private set; }

    /// <summary>Legt eine Gruppe an (WR-15: Name Pflicht; Eindeutigkeit prüft die Anwendung).</summary>
    public static WmsItemGroup Create(WmsItemGroupId id, WmsClientId clientId, WmsItemGroupData data, int? legacyId = null)
    {
        ArgumentNullException.ThrowIfNull(data);
        var group = new WmsItemGroup(RequiredId(id), WmsMasterData.RequiredClient(clientId), legacyId);
        group.Update(data);
        return group;
    }

    /// <summary>Ändert die Felder (WR-15).</summary>
    public void Update(WmsItemGroupData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        Number = WmsValues.Text(data.Number, WmsValues.GroupNumberMaxLength, "Nummer");
        Name = WmsValues.RequiredText(data.Name, WmsValues.GroupNameMaxLength, WmsRuleNames.GroupNameRequired, "Name");
        TranslationsJson = WmsTranslations.Normalize(data.TranslationsJson);
        TypeNumber = data.TypeNumber > 0 ? data.TypeNumber : DefaultTypeNumber;
        IsAccessories = data.IsAccessories;
        IsOrderable = data.IsOrderable;
        SortOrder = data.SortOrder;
    }

    private static WmsItemGroupId RequiredId(WmsItemGroupId id) =>
        id.IsEmpty ? throw new ArgumentException("Eine Gruppe braucht eine Id.", nameof(id)) : id;
}

/// <summary>Die Felder einer Artikelkategorie (3.4).</summary>
public sealed record WmsItemCategoryData(string Number, string Name, string? TranslationsJson);

/// <summary>Artikelkategorie je Lagerkunde (<c>wms_item_categories</c>; Altsystem <c>tblItemCategory</c> des WMS).</summary>
public sealed class WmsItemCategory : AuditableEntity<WmsItemCategoryId>
{
    private WmsItemCategory(WmsItemCategoryId id, WmsClientId clientId, int? legacyId)
        : base(id)
    {
        ClientId = clientId;
        LegacyId = legacyId;
    }

    private WmsItemCategory()
    {
    }

    public WmsClientId ClientId { get; private set; }

    public string Number { get; private set; } = string.Empty;

    public string Name { get; private set; } = string.Empty;

    public string? TranslationsJson { get; private set; }

    public int? LegacyId { get; private set; }

    /// <summary>Legt eine Kategorie an (WR-15).</summary>
    public static WmsItemCategory Create(WmsItemCategoryId id, WmsClientId clientId, WmsItemCategoryData data, int? legacyId = null)
    {
        ArgumentNullException.ThrowIfNull(data);
        if (id.IsEmpty)
        {
            throw new ArgumentException("Eine Kategorie braucht eine Id.", nameof(id));
        }

        var category = new WmsItemCategory(id, WmsMasterData.RequiredClient(clientId), legacyId);
        category.Update(data);
        return category;
    }

    /// <summary>Ändert die Felder (WR-15).</summary>
    public void Update(WmsItemCategoryData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        Number = WmsValues.Text(data.Number, WmsValues.GroupNumberMaxLength, "Nummer");
        Name = WmsValues.RequiredText(data.Name, WmsValues.GroupNameMaxLength, WmsRuleNames.CategoryNameRequired, "Name");
        TranslationsJson = WmsTranslations.Normalize(data.TranslationsJson);
    }
}

/// <summary>Die Felder eines Herstellers (3.4; Spalten <c>tblItemManufacturer</c>).</summary>
public sealed record WmsManufacturerData(
    string Company,
    string Name,
    string Street1,
    string Street2,
    string City,
    string PostalCode,
    Guid? CountryId,
    string Phone,
    string Fax,
    string Email,
    string Website);

/// <summary>Hersteller je Lagerkunde (<c>wms_manufacturers</c>).</summary>
public sealed class WmsManufacturer : AuditableEntity<WmsManufacturerId>
{
    private WmsManufacturer(WmsManufacturerId id, WmsClientId clientId, int? legacyId)
        : base(id)
    {
        ClientId = clientId;
        LegacyId = legacyId;
    }

    private WmsManufacturer()
    {
    }

    public WmsClientId ClientId { get; private set; }

    public string Company { get; private set; } = string.Empty;

    public string Name { get; private set; } = string.Empty;

    public string Street1 { get; private set; } = string.Empty;

    public string Street2 { get; private set; } = string.Empty;

    public string City { get; private set; } = string.Empty;

    public string PostalCode { get; private set; } = string.Empty;

    public Guid? CountryId { get; private set; }

    public string Phone { get; private set; } = string.Empty;

    public string Fax { get; private set; } = string.Empty;

    public string Email { get; private set; } = string.Empty;

    public string Website { get; private set; } = string.Empty;

    public int? LegacyId { get; private set; }

    /// <summary>Legt einen Hersteller an: Firma oder Name Pflicht.</summary>
    public static WmsManufacturer Create(WmsManufacturerId id, WmsClientId clientId, WmsManufacturerData data, int? legacyId = null)
    {
        ArgumentNullException.ThrowIfNull(data);
        if (id.IsEmpty)
        {
            throw new ArgumentException("Ein Hersteller braucht eine Id.", nameof(id));
        }

        var manufacturer = new WmsManufacturer(id, WmsMasterData.RequiredClient(clientId), legacyId);
        manufacturer.Update(data);
        return manufacturer;
    }

    /// <summary>Ändert die Felder.</summary>
    public void Update(WmsManufacturerData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        var company = WmsValues.Text(data.Company, WmsValues.NameMaxLength, "Firma");
        var name = WmsValues.Text(data.Name, WmsValues.NameMaxLength, "Name");
        if (company.Length == 0 && name.Length == 0)
        {
            throw new BusinessRuleViolationException(WmsRuleNames.ManufacturerNameRequired, "Bitte Firma oder Name eingeben.");
        }

        Company = company;
        Name = name;
        Street1 = WmsValues.Text(data.Street1, WmsValues.AddressLineMaxLength, "Strasse 1");
        Street2 = WmsValues.Text(data.Street2, WmsValues.AddressLineMaxLength, "Strasse 2");
        City = WmsValues.Text(data.City, WmsValues.AddressLineMaxLength, "Ort");
        PostalCode = WmsValues.Text(data.PostalCode, WmsValues.PostalCodeMaxLength, "PLZ");
        CountryId = WmsValues.OptionalId(data.CountryId);
        Phone = WmsValues.Text(data.Phone, WmsValues.AddressLineMaxLength, "Telefon");
        Fax = WmsValues.Text(data.Fax, WmsValues.AddressLineMaxLength, "Telefax");
        Email = WmsValues.Text(data.Email, WmsValues.EmailMaxLength, "E-Mail");
        Website = WmsValues.Text(data.Website, WmsValues.AddressLineMaxLength, "Website");
    }
}

/// <summary>
/// Bild eines Kundenartikels (<c>wms_item_pictures</c>; 3.5). Der Inhalt liegt getrennt in <c>wms_files</c>, damit
/// Listen nie Bilder laden.
/// </summary>
public sealed class WmsItemPicture : AuditableEntity<WmsItemPictureId>
{
    /// <summary>Zulässige Medientypen (WR-16).</summary>
    public static readonly IReadOnlyList<string> AllowedContentTypes = ["image/jpeg", "image/png", "image/gif", "image/bmp"];

    private WmsItemPicture(WmsItemPictureId id, WmsItemId itemId, WmsFileId fileId, int? legacyId)
        : base(id)
    {
        ItemId = itemId;
        FileId = fileId;
        LegacyId = legacyId;
    }

    private WmsItemPicture()
    {
    }

    public WmsItemId ItemId { get; private set; }

    public WmsFileId FileId { get; private set; }

    public string FileName { get; private set; } = string.Empty;

    public string ContentType { get; private set; } = string.Empty;

    public string Description { get; private set; } = string.Empty;

    /// <summary>Art des Bilds (<c>intPictureType</c>).</summary>
    public int PictureType { get; private set; }

    public int SortOrder { get; private set; }

    public int? LegacyId { get; private set; }

    /// <summary>
    /// Prüft Typ und Grösse eines Bilds (WR-16): <see cref="AllowedContentTypes"/>, 1 bis <paramref name="maxBytes"/> Byte.
    /// Übernommene Bilder dürfen andere Typen tragen (die Übernahme ruft die Prüfung nicht).
    /// </summary>
    public static void EnsureAllowed(string? contentType, long sizeBytes, long maxBytes)
    {
        if (sizeBytes <= 0)
        {
            throw new BusinessRuleViolationException(WmsRuleNames.PictureEmpty, "Das Bild ist leer.");
        }

        if (sizeBytes > maxBytes)
        {
            throw new BusinessRuleViolationException(
                WmsRuleNames.PictureTooLarge,
                $"Das Bild ist grösser als {maxBytes / (1024 * 1024)} MB.");
        }

        var type = WmsValues.Clean(contentType).ToLowerInvariant();
        if (!AllowedContentTypes.Contains(type))
        {
            throw new BusinessRuleViolationException(
                WmsRuleNames.PictureTypeNotAllowed,
                "Erlaubt sind Bilder im Format JPEG, PNG, GIF oder BMP.");
        }
    }

    /// <summary>Legt ein Bild an (der Inhalt liegt schon in der Ablage).</summary>
    public static WmsItemPicture Create(
        WmsItemPictureId id,
        WmsItemId itemId,
        WmsFileId fileId,
        string fileName,
        string contentType,
        string description,
        int pictureType,
        int sortOrder,
        int? legacyId = null)
    {
        if (id.IsEmpty || itemId.IsEmpty || fileId.IsEmpty)
        {
            throw new ArgumentException("Bild, Kundenartikel und Datei brauchen eine Id.");
        }

        var picture = new WmsItemPicture(id, itemId, fileId, legacyId)
        {
            FileName = WmsValues.Truncate(fileName, WmsValues.NameMaxLength),
            ContentType = WmsValues.Truncate(contentType, WmsValues.ContentTypeMaxLength).ToLowerInvariant(),
        };
        picture.Update(description, pictureType, sortOrder);
        return picture;
    }

    /// <summary>Ändert Beschreibung, Art und Reihenfolge.</summary>
    public void Update(string description, int pictureType, int sortOrder)
    {
        Description = WmsValues.LongText(description);
        PictureType = pictureType;
        SortOrder = sortOrder;
    }
}

/// <summary>
/// Abgelegter Inhalt (<c>wms_files</c>; 3.5, A-WK-07): Bilder und die Ersatz-Ablage der Lieferscheine. Nur
/// anhängen; geschrieben über <c>IWmsFileStore</c>.
/// </summary>
public sealed class WmsFile : Entity<WmsFileId>, IAuditable, IAuditStamp, ITenantScoped, ITenantStamp
{
    private WmsFile(WmsFileId id, byte[] content, string contentType)
        : base(id)
    {
        Content = content;
        ContentType = contentType;
        SizeBytes = content.LongLength;
        Sha256 = Convert.ToHexStringLower(SHA256.HashData(content));
    }

    private WmsFile()
    {
    }

    public byte[] Content { get; private set; } = [];

    public string ContentType { get; private set; } = string.Empty;

    public long SizeBytes { get; private set; }

    /// <summary>SHA-256 des Inhalts als Hex-Text (Prüfung der Übernahme, Doppel).</summary>
    public string Sha256 { get; private set; } = string.Empty;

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

    /// <summary>Legt einen Inhalt ab (mindestens ein Byte).</summary>
    public static WmsFile Create(WmsFileId id, byte[] content, string contentType)
    {
        ArgumentNullException.ThrowIfNull(content);
        if (id.IsEmpty)
        {
            throw new ArgumentException("Eine Datei braucht eine Id.", nameof(id));
        }

        if (content.Length == 0)
        {
            throw new BusinessRuleViolationException(WmsRuleNames.FileEmpty, "Die Datei ist leer.");
        }

        return new WmsFile(id, content, WmsValues.Truncate(contentType, WmsValues.ContentTypeMaxLength).ToLowerInvariant());
    }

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

/// <summary>Gemeinsame Prüfungen des Stamms je Lagerkunde.</summary>
internal static class WmsMasterData
{
    public static WmsClientId RequiredClient(WmsClientId clientId) =>
        clientId.IsEmpty
            ? throw new BusinessRuleViolationException(WmsRuleNames.ItemClientRequired, "Der Stamm gehört genau einem Lagerkunden.")
            : clientId;
}
