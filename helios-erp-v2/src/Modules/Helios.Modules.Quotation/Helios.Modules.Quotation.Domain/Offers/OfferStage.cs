using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Quotation.Domain.Offers;

/// <summary>
/// Etappe einer Offerte, im Original «Bestellung» (Altsystem <c>tblQuotationTask</c>; Entwurf
/// Offerte 3.3): ein Arbeitsschritt mit Datum, Zeit und Lade- und Abladeadressen. Teil des
/// Aggregats <see cref="Offer"/>.
/// </summary>
/// <remarks>
/// Jede Etappe trägt eine eigene Versionsmarke und wird für sich gespeichert; eine Änderung an ihr
/// ändert die Zeile der Offerte nicht. Die Positionen der Etappe führt Paket 2 in einer eigenen
/// Wurzel (<c>OfferPosition</c>), die Kalkulation Paket 3; beide verweisen nur mit der Id hierher.
/// </remarks>
public sealed class OfferStage : Entity<OfferStageId>, IAuditable, IAuditStamp, ISoftDeletable, ITenantScoped, ITenantStamp
{
    public const int NameMaxLength = 255;

    public const int DescriptionMaxLength = 200_000;

    public const int DateTimeTextMaxLength = 500;

    private readonly List<OfferStageAddress> _addresses = [];

    internal OfferStage(OfferStageId id, OfferId offerId, int number, OfferStageData data, int? legacyId, bool checkRules)
        : base(id)
    {
        OfferId = offerId;
        Number = number;
        LegacyId = legacyId;
        Apply(data, checkRules);
    }

    private OfferStage()
    {
    }

    /// <summary>Die Offerte, zu der die Etappe gehört.</summary>
    public OfferId OfferId { get; private set; }

    /// <summary>«Nr.» bzw. «Arbeitsschrittnr.»: je Offerte eindeutig, vergeben als höchste + 1.</summary>
    public int Number { get; private set; }

    /// <summary>«Bezeichnung».</summary>
    public string Name { get; private set; } = string.Empty;

    /// <summary>«weitere Angaben», formatierter Text.</summary>
    public string DescriptionText { get; private set; } = string.Empty;

    /// <summary>Datum von; <c>null</c> = kein Datum (Altsystem: 01.01.1900).</summary>
    public DateOnly? DateFrom { get; private set; }

    public DateOnly? DateTo { get; private set; }

    /// <summary>Zeit von; <c>null</c> = keine Zeit (Altsystem: 00:00).</summary>
    public TimeOnly? TimeFrom { get; private set; }

    public TimeOnly? TimeTo { get; private set; }

    /// <summary>«Datum/Zeit (Text)».</summary>
    public string DateTimeText { get; private set; } = string.Empty;

    /// <summary>«Optionen»: die Etappe ist eine Option.</summary>
    public bool IsOption { get; private set; }

    /// <summary>Schlüssel im Altsystem (<c>intQuotationTaskID</c>), nur für übernommene Zeilen.</summary>
    public int? LegacyId { get; private set; }

    /// <summary>Versionsmarke der Zeile (PostgreSQL <c>xmin</c>).</summary>
    public uint Version { get; private set; }

    /// <summary>Die nicht gelöschten Adressen nach «Nr.».</summary>
    public IReadOnlyList<OfferStageAddress> Addresses =>
        _addresses
            .Where(address => !address.IsDeleted)
            .OrderBy(address => address.SortOrder)
            .ThenBy(address => address.Id.Value)
            .ToList();

    public Guid TenantId { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public string CreatedBy { get; private set; } = string.Empty;

    public DateTimeOffset? ModifiedAt { get; private set; }

    public string? ModifiedBy { get; private set; }

    public bool IsDeleted { get; private set; }

    public DateTimeOffset? DeletedAt { get; private set; }

    public string? DeletedBy { get; private set; }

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

    /// <summary>Nur für die Infrastruktur (Speicher-Interceptor).</summary>
    public void SetTenant(Guid tenantId) => TenantId = tenantId;

    /// <summary>Die Angaben der Etappe als Wert, z. B. zum Kopieren.</summary>
    public OfferStageData ToData() =>
        new(Name, DescriptionText, DateFrom, DateTo, TimeFrom, TimeTo, DateTimeText, IsOption);

    internal OfferStageAddress FindActiveAddress(OfferStageAddressId id) =>
        _addresses.FirstOrDefault(address => address.Id == id && !address.IsDeleted)
        ?? throw new BusinessRuleViolationException(
            "quotation.offer.address_not_found",
            "Die Adresse wurde nicht gefunden oder ist bereits gelöscht.");

    internal bool HasActiveAddress(OfferStageAddressId id) => _addresses.Any(address => address.Id == id && !address.IsDeleted);

    internal OfferStageAddress AddAddress(OfferStageAddressId id, OfferStageAddressData data, int? sortOrder, int? legacyId)
    {
        if (id.IsEmpty)
        {
            throw new ArgumentException("Die Id der Adresse darf nicht leer sein.", nameof(id));
        }

        if (_addresses.Any(address => address.Id == id))
        {
            throw new BusinessRuleViolationException("quotation.offer.address_duplicate", "Diese Adresse ist bereits vorhanden.");
        }

        // «Nr.» der neuen Adresse: die höchste der Etappe + 1. Das Original zählt die Zeilen + 1
        // (Quotation.resolved.xml:200); nach einem Löschen ergäbe das eine doppelte Nummer.
        var next = sortOrder ?? (_addresses.Where(address => !address.IsDeleted).Select(address => address.SortOrder).DefaultIfEmpty(0).Max() + 1);
        var address = new OfferStageAddress(id, Id, next, data, legacyId);
        _addresses.Add(address);
        return address;
    }

    internal void Change(OfferStageData data) => Apply(data, checkRules: true);

    internal void MarkRemoved(DateTimeOffset removedAt, string removedBy)
    {
        IsDeleted = true;
        DeletedAt = removedAt;
        DeletedBy = removedBy;
        foreach (var address in _addresses.Where(address => !address.IsDeleted))
        {
            address.MarkRemoved(removedAt, removedBy);
        }
    }

    private void Apply(OfferStageData data, bool checkRules)
    {
        ArgumentNullException.ThrowIfNull(data);

        // Zuerst alles prüfen, dann zuweisen: Eine abgelehnte Änderung lässt die Etappe unberührt.
        var name = OfferText.Line(data.Name, NameMaxLength, "quotation.offer.stage_name_too_long", "Die Bezeichnung der Etappe");
        var description = OfferText.Rich(
            data.DescriptionText,
            DescriptionMaxLength,
            "quotation.offer.stage_description_too_long",
            "Die weiteren Angaben der Etappe");
        var dateTimeText = OfferText.Line(
            data.DateTimeText,
            DateTimeTextMaxLength,
            "quotation.offer.stage_date_time_text_too_long",
            "«Datum/Zeit (Text)»");

        if (checkRules && data.DateFrom is { } from && data.DateTo is { } to && to < from)
        {
            throw new BusinessRuleViolationException(
                "quotation.offer.stage_date_order",
                "Das Datum bis darf nicht vor dem Datum von liegen.");
        }

        Name = name;
        DescriptionText = description;
        DateFrom = data.DateFrom;
        DateTo = data.DateTo;
        TimeFrom = data.TimeFrom;
        TimeTo = data.TimeTo;
        DateTimeText = dateTimeText;
        IsOption = data.IsOption;
    }
}
