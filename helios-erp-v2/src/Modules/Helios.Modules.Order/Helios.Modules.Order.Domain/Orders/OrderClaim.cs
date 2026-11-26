using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Order.Domain.Orders;

/// <summary>
/// Die Angaben eines Schadenfalls (Reiter «Schadenfall»; Entwurf Auftrag 3.6; Altsystem
/// <c>tblOrderClaim</c>).
/// </summary>
public sealed record OrderClaimData
{
    /// <summary>Referenznummer der Versicherung (<c>strInsuranceReferenceNo</c>).</summary>
    public string? InsuranceReferenceNo { get; init; }

    /// <summary>Art, Typgruppe <see cref="OrderTypeGroups.ClaimType"/>.</summary>
    public int ClaimTypeNumber { get; init; }

    /// <summary>Verursacher, Typgruppe <see cref="OrderTypeGroups.ClaimOriginator"/>.</summary>
    public int OriginatorNumber { get; init; }

    /// <summary>Versicherungsart, Typgruppe <see cref="OrderTypeGroups.InsuranceType"/>.</summary>
    public int InsuranceTypeNumber { get; init; }

    /// <summary>Franchise, Typgruppe <see cref="OrderTypeGroups.FranchiseType"/>.</summary>
    public int FranchiseTypeNumber { get; init; }

    /// <summary>Deckung, Typgruppe <see cref="OrderTypeGroups.CoverageType"/>.</summary>
    public int CoverageTypeNumber { get; init; }

    public DateOnly? ClaimDate { get; init; }
    public decimal InsuranceSum { get; init; }
    public decimal ClaimAmount { get; init; }
    public decimal Compensation { get; init; }
    public DateOnly? PaymentDate { get; init; }
    public decimal ClaimPayment { get; init; }
    public DateOnly? StatusDate { get; init; }

    /// <summary>Status, Typgruppe <see cref="OrderTypeGroups.ClaimStatus"/>.</summary>
    public int StatusNumber { get; init; }

    /// <summary>Beschreibung, reiner Text.</summary>
    public string? Description { get; init; }
}

/// <summary>Ein Eintrag des Journals eines Schadenfalls, wie die Datenübernahme ihn mitbringt.</summary>
/// <param name="StatusDate">Statusdatum.</param>
/// <param name="StatusNumber">Status.</param>
/// <param name="PaymentDate">Auszahlungsdatum.</param>
/// <param name="ClaimPayment">Auszahlung.</param>
/// <param name="LegacyId">Schlüssel im Altsystem (<c>intOrderClaimJournalID</c>).</param>
public sealed record OrderClaimJournalData(
    DateOnly? StatusDate,
    int StatusNumber,
    DateOnly? PaymentDate,
    decimal ClaimPayment,
    int? LegacyId = null);

/// <summary>
/// Schadenfall eines Auftrags (Tabelle <c>orders.order_claims</c>; Altsystem <c>tblOrderClaim</c>;
/// Entwurf Auftrag 3.6) mit seinem Journal (<c>orders.order_claim_journal</c>).
/// </summary>
/// <remarks>
/// R-40 (<c>TR/utr_ORDE_UpdOrderClaim.sql:74-81</c>): Ändern sich Auszahlungsdatum, Auszahlung,
/// Statusdatum oder Status gegenüber dem letzten Journaleintrag (ohne Eintrag: gegenüber «leer»)
/// und ist ein Statusdatum gesetzt, entsteht ein Journaleintrag. Das Journal gehört zum Aggregat,
/// wird immer mitgeladen und nur so geschrieben.
/// </remarks>
public sealed class OrderClaim : AuditableEntity<OrderClaimId>
{
    public const int ReferenceMaxLength = OrderValues.NameMaxLength;
    public const int DescriptionMaxLength = OrderValues.NotesMaxLength;

    private readonly List<OrderClaimJournalEntry> _journal = [];

    private OrderClaim(OrderClaimId id)
        : base(id)
    {
    }

    private OrderClaim()
    {
    }

    /// <summary>Der Auftrag (<c>intOrderID</c>).</summary>
    public OrderEntryId OrderId { get; private set; }

    public string InsuranceReferenceNo { get; private set; } = string.Empty;
    public int ClaimTypeNumber { get; private set; }
    public int OriginatorNumber { get; private set; }
    public int InsuranceTypeNumber { get; private set; }
    public int FranchiseTypeNumber { get; private set; }
    public int CoverageTypeNumber { get; private set; }
    public DateOnly? ClaimDate { get; private set; }
    public decimal InsuranceSum { get; private set; }
    public decimal ClaimAmount { get; private set; }
    public decimal Compensation { get; private set; }
    public DateOnly? PaymentDate { get; private set; }
    public decimal ClaimPayment { get; private set; }
    public DateOnly? StatusDate { get; private set; }
    public int StatusNumber { get; private set; }
    public string Description { get; private set; } = string.Empty;

    /// <summary>Schlüssel im Altsystem (<c>tblOrderClaim.intOrderClaimID</c>), nur für übernommene Zeilen.</summary>
    public int? LegacyId { get; private set; }

    /// <summary>Das Journal (immer mitgeladen).</summary>
    public IReadOnlyCollection<OrderClaimJournalEntry> Journal => _journal.AsReadOnly();

    /// <summary>Das Journal in der Reihenfolge der Entstehung.</summary>
    public IReadOnlyList<OrderClaimJournalEntry> OrderedJournal => _journal.OrderBy(entry => entry.Sequence).ToList();

    /// <summary>Legt einen Schadenfall an und führt das Journal nach R-40.</summary>
    public static OrderClaim Create(OrderClaimId id, OrderEntryId orderId, OrderClaimData data, int? legacyId = null)
    {
        var claim = New(id, orderId, data, legacyId);
        claim.RecordJournal();
        return claim;
    }

    /// <summary>
    /// Nur für die Datenübernahme: legt einen Schadenfall mit seinem Journal aus dem Altsystem an.
    /// Das Journal wird unverändert übernommen; R-40 schreibt dabei keinen Eintrag.
    /// </summary>
    public static OrderClaim Restore(
        OrderClaimId id,
        OrderEntryId orderId,
        OrderClaimData data,
        IEnumerable<OrderClaimJournalData> journal,
        int? legacyId = null)
    {
        ArgumentNullException.ThrowIfNull(journal);
        var claim = New(id, orderId, data, legacyId);
        foreach (var entry in journal)
        {
            ArgumentNullException.ThrowIfNull(entry);
            claim.AddJournalEntry(entry.StatusDate, entry.StatusNumber, entry.PaymentDate, entry.ClaimPayment, entry.LegacyId);
        }

        return claim;
    }

    /// <summary>Ändert die Angaben und führt das Journal nach R-40.</summary>
    public void Update(OrderClaimData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        Apply(data);
        RecordJournal();
    }

    /// <summary>Die Angaben als Wert.</summary>
    public OrderClaimData ToData() => new()
    {
        InsuranceReferenceNo = InsuranceReferenceNo,
        ClaimTypeNumber = ClaimTypeNumber,
        OriginatorNumber = OriginatorNumber,
        InsuranceTypeNumber = InsuranceTypeNumber,
        FranchiseTypeNumber = FranchiseTypeNumber,
        CoverageTypeNumber = CoverageTypeNumber,
        ClaimDate = ClaimDate,
        InsuranceSum = InsuranceSum,
        ClaimAmount = ClaimAmount,
        Compensation = Compensation,
        PaymentDate = PaymentDate,
        ClaimPayment = ClaimPayment,
        StatusDate = StatusDate,
        StatusNumber = StatusNumber,
        Description = Description,
    };

    private static OrderClaim New(OrderClaimId id, OrderEntryId orderId, OrderClaimData data, int? legacyId)
    {
        if (id.IsEmpty)
        {
            throw new ArgumentException("Die Id des Schadenfalls darf nicht leer sein.", nameof(id));
        }

        if (orderId.IsEmpty)
        {
            throw new ArgumentException("Der Schadenfall braucht einen Auftrag.", nameof(orderId));
        }

        ArgumentNullException.ThrowIfNull(data);
        var claim = new OrderClaim(id) { OrderId = orderId, LegacyId = legacyId };
        claim.Apply(data);
        return claim;
    }

    private void RecordJournal()
    {
        // TR/utr_ORDE_UpdOrderClaim.sql:56-81: Vergleich mit dem letzten Eintrag, ohne Eintrag mit «leer».
        var last = _journal.MaxBy(entry => entry.Sequence);
        var changed = last is null
            ? PaymentDate is not null || ClaimPayment != 0m || StatusDate is not null || StatusNumber != 0
            : last.PaymentDate != PaymentDate || last.ClaimPayment != ClaimPayment
                || last.StatusDate != StatusDate || last.StatusNumber != StatusNumber;

        if (changed && StatusDate is not null)
        {
            AddJournalEntry(StatusDate, StatusNumber, PaymentDate, ClaimPayment, legacyId: null);
        }
    }

    private void AddJournalEntry(DateOnly? statusDate, int statusNumber, DateOnly? paymentDate, decimal claimPayment, int? legacyId)
    {
        var sequence = _journal.Count == 0 ? 1 : _journal.Max(entry => entry.Sequence) + 1;
        _journal.Add(new OrderClaimJournalEntry(
            OrderClaimJournalEntryId.New(),
            Id,
            sequence,
            statusDate,
            OrderValues.NotNegative(statusNumber, "order.claim.status_invalid", "Der Status"),
            paymentDate,
            OrderValues.Money(claimPayment, "order.claim.amount_invalid", "Die Auszahlung"),
            legacyId));
    }

    private void Apply(OrderClaimData data)
    {
        // Zuerst alles prüfen, dann zuweisen: Eine abgelehnte Änderung lässt den Schadenfall unberührt.
        const string Prefix = "order.claim.";
        const string AmountRule = Prefix + "amount_invalid";
        var reference = OrderValues.Text(data.InsuranceReferenceNo, ReferenceMaxLength, Prefix + "text_too_long", "Die Referenznummer");
        var description = OrderValues.PlainText(data.Description, DescriptionMaxLength, Prefix + "text_too_long", "Die Beschreibung");
        var claimType = OrderValues.NotNegative(data.ClaimTypeNumber, Prefix + "type_invalid", "Die Art");
        var originator = OrderValues.NotNegative(data.OriginatorNumber, Prefix + "type_invalid", "Der Verursacher");
        var insuranceType = OrderValues.NotNegative(data.InsuranceTypeNumber, Prefix + "type_invalid", "Die Versicherungsart");
        var franchiseType = OrderValues.NotNegative(data.FranchiseTypeNumber, Prefix + "type_invalid", "Die Franchise");
        var coverageType = OrderValues.NotNegative(data.CoverageTypeNumber, Prefix + "type_invalid", "Die Deckung");
        var status = OrderValues.NotNegative(data.StatusNumber, Prefix + "status_invalid", "Der Status");
        var insuranceSum = OrderValues.Money(data.InsuranceSum, AmountRule, "Die Versicherungssumme");
        var claimAmount = OrderValues.Money(data.ClaimAmount, AmountRule, "Der Schadenbetrag");
        var compensation = OrderValues.Money(data.Compensation, AmountRule, "Die Entschädigung");
        var payment = OrderValues.Money(data.ClaimPayment, AmountRule, "Die Auszahlung");

        InsuranceReferenceNo = reference;
        ClaimTypeNumber = claimType;
        OriginatorNumber = originator;
        InsuranceTypeNumber = insuranceType;
        FranchiseTypeNumber = franchiseType;
        CoverageTypeNumber = coverageType;
        ClaimDate = data.ClaimDate;
        InsuranceSum = insuranceSum;
        ClaimAmount = claimAmount;
        Compensation = compensation;
        PaymentDate = data.PaymentDate;
        ClaimPayment = payment;
        StatusDate = data.StatusDate;
        StatusNumber = status;
        Description = description;
    }
}

/// <summary>
/// Eintrag des Journals eines Schadenfalls (Tabelle <c>orders.order_claim_journal</c>; Altsystem
/// <c>tblOrderClaimJournal</c>). Teil des Aggregats <see cref="OrderClaim"/>; entsteht nach R-40
/// und wird nie geändert.
/// </summary>
public sealed class OrderClaimJournalEntry : Entity<OrderClaimJournalEntryId>, IAuditable, IAuditStamp, ITenantStamp
{
    internal OrderClaimJournalEntry(
        OrderClaimJournalEntryId id,
        OrderClaimId claimId,
        int sequence,
        DateOnly? statusDate,
        int statusNumber,
        DateOnly? paymentDate,
        decimal claimPayment,
        int? legacyId)
        : base(id)
    {
        ClaimId = claimId;
        Sequence = sequence;
        StatusDate = statusDate;
        StatusNumber = statusNumber;
        PaymentDate = paymentDate;
        ClaimPayment = claimPayment;
        LegacyId = legacyId;
    }

    private OrderClaimJournalEntry()
    {
    }

    /// <summary>Der Schadenfall (<c>intOrderClaimID</c>).</summary>
    public OrderClaimId ClaimId { get; private set; }

    /// <summary>Laufende Nummer im Journal; der letzte Eintrag hat die höchste.</summary>
    public int Sequence { get; private set; }

    public DateOnly? StatusDate { get; private set; }
    public int StatusNumber { get; private set; }
    public DateOnly? PaymentDate { get; private set; }
    public decimal ClaimPayment { get; private set; }

    /// <summary>Schlüssel im Altsystem (<c>tblOrderClaimJournal.intOrderClaimJournalID</c>), nur für übernommene Zeilen.</summary>
    public int? LegacyId { get; private set; }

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
