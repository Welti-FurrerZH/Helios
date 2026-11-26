using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Quotation.Domain.Offers;

/// <summary>
/// Offerte (Altsystem <c>tblQuotation</c>, Maske «Offertenverwaltung»; Entwurf Offerte 3.2): Kopf
/// mit Kunde, Zuständigen, Status und Texten, dazu die Etappen mit ihren Lade- und Abladeadressen.
/// </summary>
/// <remarks>
/// <para>
/// Gespeichert wird in kleinen Schritten: der Kopf mit «Speichern» (Versionsmarke der Offerte),
/// jede Etappe und jede Etappenadresse für sich (eigene Versionsmarke je Zeile). Eine Änderung an
/// einer Etappe ändert die Zeile der Offerte nicht; ein offenes Kopfformular veraltet dadurch nicht.
/// </para>
/// <para>
/// Positionen (Paket 2), Verkehrsträger und Kalkulation (Paket 3) sind eigene Wurzeln und
/// verweisen nur mit der Id auf die Offerte und ihre Etappen.
/// </para>
/// <para>
/// Eine umgewandelte (<see cref="OrderedAt"/> gesetzt) oder gelöschte Offerte ist schreibgeschützt
/// (<see cref="IsLocked"/>); möglich bleiben Kopie, Druck und Statuswechsel (Entwurf 3.6, Regel 4).
/// </para>
/// </remarks>
public sealed class Offer : AuditableEntity<OfferId>
{
    public const int NumberMaxLength = 50;
    public const int TitleMaxLength = 500;
    public const int DeclineTextMaxLength = 255;
    public const int ContactPersonMaxLength = 255;
    public const int ContactPhoneMaxLength = 50;
    public const int ContactEmailMaxLength = 254;
    public const int ReferenceMaxLength = 100;

    /// <summary>Länge von «Volumen» und «Objekt» (Altsystem <c>nvarchar(4000)</c>).</summary>
    public const int LongTextMaxLength = 4000;

    /// <summary>Länge eines formatierten Texts (Einleitung, Leistungen, …).</summary>
    public const int RichTextMaxLength = 200_000;

    public const int InternalNotesMaxLength = 20_000;

    /// <summary>Nachkommastellen des Kurses, wie <c>ExchangeRate.RateDecimals</c> im Modul Finanzen.</summary>
    public const int ExchangeRateDecimals = 4;

    public const decimal MinimumExchangeRate = 0.0001m;

    public const decimal MaximumExchangeRate = 999_999.9999m;

    /// <summary>Nachkommastellen eines Betrags (<c>decimal(18,2)</c>).</summary>
    public const int AmountDecimals = 2;

    /// <summary>Grösster Betrag in <c>decimal(18,2)</c>.</summary>
    public const decimal MaximumAmount = 9_999_999_999_999_999.99m;

    public const decimal MaximumDiscountPercent = 100m;

    /// <summary>Sprache einer neuen Offerte, wenn nichts anderes bekannt ist.</summary>
    public const string DefaultLanguage = "de";

    /// <summary>Die Sprachen einer Offerte.</summary>
    public static IReadOnlyList<string> Languages { get; } = ["de", "fr", "it", "en"];

    private readonly List<OfferStage> _stages = [];

    private Offer(OfferId id)
        : base(id)
    {
    }

    private Offer()
    {
    }

    // ---- Kopf ---------------------------------------------------------------------------------

    /// <summary>Offertnummer, je Mandant eindeutig unter den nicht gelöschten Offerten.</summary>
    public string Number { get; private set; } = string.Empty;

    /// <summary>«Version» (Altsystem <c>intVersion</c>).</summary>
    public int EditionNumber { get; private set; } = 1;

    public string Title { get; private set; } = string.Empty;

    /// <summary>Status (Typgruppe 1092, <see cref="OfferStatus"/>).</summary>
    public int StatusNumber { get; private set; } = OfferStatus.Captured;

    /// <summary>Ablehnungsgrund (Typgruppe 1214); nur bei Status 11.</summary>
    public int? DeclineReasonNumber { get; private set; }

    public string DeclineText { get; private set; } = string.Empty;

    public DateOnly OfferDate { get; private set; }

    public DateOnly? FirstContactDate { get; private set; }

    public bool IsSurveyRequired { get; private set; }

    public DateOnly? SurveyDate { get; private set; }

    public Guid DepartmentId { get; private set; }

    public Guid? BranchId { get; private set; }

    /// <summary>Sachbearbeiter (zwischen Modulen <c>ResponsibleUserId</c>, Vertrag K-5).</summary>
    public Guid? ClerkUserId { get; private set; }

    /// <summary>Berater/Vermittler.</summary>
    public Guid? ConsultantUserId { get; private set; }

    /// <summary>Verkäufer.</summary>
    public Guid? SalesUserId { get; private set; }

    public Guid? CustomerId { get; private set; }

    public Guid? AddressId { get; private set; }

    public Guid? ContactId { get; private set; }

    public Guid? InvoiceAddressId { get; private set; }

    public Guid? InvoiceContactId { get; private set; }

    public Guid? BookingAgentAddressId { get; private set; }

    public Guid? BookingAgentContactId { get; private set; }

    public Guid? OriginAgentAddressId { get; private set; }

    public Guid? OriginAgentContactId { get; private set; }

    public Guid? DestinationAgentAddressId { get; private set; }

    public Guid? DestinationAgentContactId { get; private set; }

    public string ContactPerson1 { get; private set; } = string.Empty;

    public string ContactPerson2 { get; private set; } = string.Empty;

    public string ContactPhone1 { get; private set; } = string.Empty;

    public string ContactPhone2 { get; private set; } = string.Empty;

    public string ContactMobile { get; private set; } = string.Empty;

    public string ContactFax { get; private set; } = string.Empty;

    public string ContactEmail { get; private set; } = string.Empty;

    public TimeOnly? ReachableFrom { get; private set; }

    public TimeOnly? ReachableTo { get; private set; }

    public int ContactTypeNumber { get; private set; }

    public int DeliveryTypeNumber { get; private set; }

    public int PaymentTermNumber { get; private set; }

    public string Reference { get; private set; } = string.Empty;

    public string VolumeText { get; private set; } = string.Empty;

    public string ObjectText { get; private set; } = string.Empty;

    /// <summary>Sprache der Offerte: de, fr, it oder en. In ihr stehen die Texte und wird gedruckt.</summary>
    public string Language { get; private set; } = DefaultLanguage;

    public Guid? CleaningCompanyAddressId { get; private set; }

    public int CleaningStatusNumber { get; private set; }

    // ---- Preisrechnung (Paket 2) --------------------------------------------------------------

    public Guid? PriceListId { get; private set; }

    public Guid? CurrencyId { get; private set; }

    /// <summary>Kurs der Fremdwährung; ohne Fremdwährung 1.</summary>
    public decimal ExchangeRate { get; private set; } = 1m;

    public bool IsFlatRate { get; private set; }

    public decimal FlatTotal { get; private set; }

    public decimal FlatTotalForeign { get; private set; }

    public decimal DiscountPercent { get; private set; }

    // ---- Texte --------------------------------------------------------------------------------

    public string IntroText { get; private set; } = string.Empty;

    public string OurServicesText { get; private set; } = string.Empty;

    public string YourServicesText { get; private set; } = string.Empty;

    public string SpecialText { get; private set; } = string.Empty;

    public string RemarksText { get; private set; } = string.Empty;

    public string ClosingText { get; private set; } = string.Empty;

    public string FreightText { get; private set; } = string.Empty;

    /// <summary>Interne Notizen, reiner Text.</summary>
    public string InternalNotes { get; private set; } = string.Empty;

    // ---- Nachfassen und Umwandlung ------------------------------------------------------------

    /// <summary>Bei einer Nachfass-Kopie: die Offerte, von der sie kopiert wurde.</summary>
    public OfferId? FollowUpOfOfferId { get; private set; }

    /// <summary>Bei einer Nachfass-Kopie: ihre Folge unter den Kopien desselben Originals (ab 1).</summary>
    public int? FollowUpSequence { get; private set; }

    /// <summary>Zeitpunkt, zu dem das Nachfassen die Offerte auf Status 2 gesetzt hat.</summary>
    public DateTimeOffset? FollowedUpAt { get; private set; }

    /// <summary>Zeitpunkt der ersten Umwandlung in einen Auftrag; leer, solange kein Auftrag besteht.</summary>
    public DateTimeOffset? OrderedAt { get; private set; }

    /// <summary>Schlüssel im Altsystem (<c>intQuotationID</c>), nur für übernommene Offerten.</summary>
    public int? LegacyId { get; private set; }

    /// <summary>Die nicht gelöschten Etappen nach Nummer.</summary>
    public IReadOnlyList<OfferStage> Stages =>
        _stages
            .Where(stage => !stage.IsDeleted)
            .OrderBy(stage => stage.Number)
            .ThenBy(stage => stage.Id.Value)
            .ToList();

    /// <summary>Gelöscht oder in einen Auftrag umgewandelt: Kopf, Etappen und Adressen sind gesperrt.</summary>
    public bool IsLocked => IsDeleted || OrderedAt is not null;

    /// <summary>Mindestens ein Auftrag entstand aus dieser Offerte und besteht noch.</summary>
    public bool IsOrdered => OrderedAt is not null;

    // ---- Anlegen ------------------------------------------------------------------------------

    /// <summary>
    /// Legt eine Offerte an. Der Status ist immer «Offerte erfasst», Ablehnung leer (Entwurf 5.1
    /// und 5.5); die übrigen Angaben kommen aus <paramref name="data"/>. Die Preisrechnung beginnt
    /// ohne Fremdwährung, ohne Pauschal und ohne Rabatt; Etappen legt der Aufrufer an.
    /// </summary>
    /// <param name="data">Kopf und Texte.</param>
    /// <param name="number">Die vergebene Offertnummer.</param>
    /// <param name="id">Id der neuen Offerte.</param>
    public static Offer Create(OfferData data, string number, OfferId id)
    {
        ArgumentNullException.ThrowIfNull(data);
        if (id.IsEmpty)
        {
            throw new ArgumentException("Die Id der Offerte darf nicht leer sein.", nameof(id));
        }

        var offer = new Offer(id) { Number = CheckNumber(number) };
        offer.Apply(data with { StatusNumber = OfferStatus.Captured, DeclineReasonNumber = null, DeclineText = null }, checkRules: true);
        return offer;
    }

    /// <summary>
    /// Übernahme aus dem Altsystem (Paket 6): ohne die Regeln für neue Offerten. Status, Nummer,
    /// Version, Beträge und Etappen werden unverändert übernommen; geprüft werden nur die Längen.
    /// </summary>
    public static Offer FromLegacy(OfferLegacyData data)
    {
        ArgumentNullException.ThrowIfNull(data);

        var offer = new Offer(OfferId.New()) { LegacyId = data.LegacyId, Number = CheckNumber(data.Number) };
        offer.Apply(data.Data, checkRules: false);
        offer.StatusNumber = data.StatusNumber;
        offer.ApplyDecline(data.DeclineReasonNumber, data.DeclineText);
        offer.ApplyPricing(data.Pricing, checkRules: false);
        offer.ApplyAgents(data.Agents);
        foreach (var legacyStage in data.Stages)
        {
            var stage = new OfferStage(OfferStageId.New(), offer.Id, legacyStage.Number, legacyStage.Data, legacyStage.LegacyId, checkRules: false);
            foreach (var legacyAddress in legacyStage.Addresses)
            {
                stage.AddAddress(OfferStageAddressId.New(), legacyAddress.Data, legacyAddress.SortOrder, legacyAddress.LegacyId);
            }

            offer._stages.Add(stage);
        }

        if (data.CreatedAt is { } createdAt)
        {
            offer.SetCreated(createdAt, string.IsNullOrWhiteSpace(data.CreatedBy) ? "legacy" : data.CreatedBy);
        }

        return offer;
    }

    // ---- Kopf ändern --------------------------------------------------------------------------

    /// <summary>
    /// Ändert Kopf und Texte («Speichern»). Prüft die Pflichtfelder (3.2) und den Status (3.6);
    /// formatierte Texte laufen durch <c>RichText.Sanitize</c>.
    /// </summary>
    public void Change(OfferData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        EnsureEditable();
        EnsureStatusSelectable(data.StatusNumber);
        Apply(data, checkRules: true);
    }

    /// <summary>
    /// Ändert die Angaben der Preisrechnung (Paket 2, <c>ChangeOfferPricing</c>): Preisliste,
    /// Währung, Kurs, Pauschal, Pauschalbetrag, Gesamtrabatt. Prüft 4.4 und 4.5 des Entwurfs; die
    /// Neuberechnung der Positionen ist Sache des Aufrufers.
    /// </summary>
    public void ChangePricing(OfferPricingData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        EnsureEditable();
        ApplyPricing(data, checkRules: true);
    }

    /// <summary>
    /// Übernimmt Preisrechnung und Agenten einer anderen Offerte unverändert (Kopie). Ohne die Regeln
    /// von <see cref="ChangePricing"/>: Eine übernommene Offerte darf so kopiert werden, wie sie ist.
    /// </summary>
    public void CopyPricingAndAgentsFrom(Offer source)
    {
        ArgumentNullException.ThrowIfNull(source);
        EnsureEditable();
        ApplyPricing(source.ToPricingData(), checkRules: false);
        ApplyAgents(source.ToAgentsData());
    }

    /// <summary>Ändert die drei Agenten des Reiters «International».</summary>
    public void ChangeAgents(OfferAgentsData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        EnsureEditable();
        ApplyAgents(data);
    }

    /// <summary>
    /// Wechselt den Status von Hand (auch bei einer umgewandelten Offerte). Ablehnungsgrund und -text
    /// gelten nur bei Status 11 und werden bei jedem anderen geleert.
    /// </summary>
    public void ChangeStatus(int statusNumber, int? declineReasonNumber, string? declineText)
    {
        if (IsDeleted)
        {
            throw new BusinessRuleViolationException("quotation.offer.deleted", "Die Offerte ist gelöscht.");
        }

        EnsureStatusSelectable(statusNumber);
        var text = OfferText.Line(declineText, DeclineTextMaxLength, "quotation.offer.decline_text_too_long", "Der Ablehnungstext");
        CheckTypeNumber(declineReasonNumber ?? 0, "quotation.offer.decline_reason_invalid", "Der Ablehnungsgrund");
        StatusNumber = statusNumber;
        ApplyDecline(declineReasonNumber, text);
    }

    /// <summary>
    /// Folge der Umwandlung in einen Auftrag (<c>MarkOfferOrdered</c>, Paket 7): Status 15 und, beim
    /// ersten Mal, <see cref="OrderedAt"/>. Ein weiterer Aufruf ändert den Zeitpunkt nicht.
    /// </summary>
    public void MarkOrdered(DateTimeOffset at)
    {
        StatusNumber = OfferStatus.Ordered;
        ApplyDecline(null, null);
        OrderedAt ??= at;
    }

    /// <summary>
    /// Der letzte Auftrag der Offerte ist gelöscht (<c>ReleaseOfferOrder</c>, Paket 7): Der
    /// Schreibschutz endet, der Status bleibt (Vertrag 2.2).
    /// </summary>
    public void ReleaseOrdered() => OrderedAt = null;

    /// <summary>Das Nachfassen hat die Offerte kopiert (Paket 5): Status 2.</summary>
    public void MarkFollowedUp(DateTimeOffset at)
    {
        StatusNumber = OfferStatus.FollowedUp;
        ApplyDecline(null, null);
        FollowedUpAt = at;
    }

    /// <summary>Kennzeichnet eine neue Offerte als Nachfass-Kopie von <paramref name="source"/>.</summary>
    public void MarkAsFollowUpCopy(OfferId source, int sequence)
    {
        if (source.IsEmpty || source == Id)
        {
            throw new ArgumentException("Die Offerte, von der kopiert wurde, ist ungültig.", nameof(source));
        }

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(sequence);
        FollowUpOfOfferId = source;
        FollowUpSequence = sequence;
    }

    /// <summary>
    /// Setzt den Kunden einer Offerte, die keinen trägt (<c>AssignOfferCustomer</c>, Vertrag 2.2);
    /// auch bei Schreibschutz. Trägt sie schon einen oder ist sie gelöscht, geschieht nichts.
    /// </summary>
    /// <returns><c>true</c>, wenn der Kunde gesetzt wurde.</returns>
    public bool AssignCustomer(Guid customerId)
    {
        if (IsDeleted || CustomerId is not null || customerId == Guid.Empty)
        {
            return false;
        }

        CustomerId = customerId;
        return true;
    }

    /// <summary>Kopf und Texte als Wert, z. B. zum Kopieren.</summary>
    public OfferData ToData() =>
        new()
        {
            EditionNumber = EditionNumber,
            Title = Title,
            StatusNumber = StatusNumber,
            DeclineReasonNumber = DeclineReasonNumber,
            DeclineText = DeclineText,
            OfferDate = OfferDate,
            FirstContactDate = FirstContactDate,
            IsSurveyRequired = IsSurveyRequired,
            SurveyDate = SurveyDate,
            DepartmentId = DepartmentId,
            BranchId = BranchId,
            ClerkUserId = ClerkUserId,
            ConsultantUserId = ConsultantUserId,
            SalesUserId = SalesUserId,
            CustomerId = CustomerId,
            AddressId = AddressId,
            ContactId = ContactId,
            InvoiceAddressId = InvoiceAddressId,
            InvoiceContactId = InvoiceContactId,
            ContactPerson1 = ContactPerson1,
            ContactPerson2 = ContactPerson2,
            ContactPhone1 = ContactPhone1,
            ContactPhone2 = ContactPhone2,
            ContactMobile = ContactMobile,
            ContactFax = ContactFax,
            ContactEmail = ContactEmail,
            ReachableFrom = ReachableFrom,
            ReachableTo = ReachableTo,
            ContactTypeNumber = ContactTypeNumber,
            DeliveryTypeNumber = DeliveryTypeNumber,
            PaymentTermNumber = PaymentTermNumber,
            Reference = Reference,
            VolumeText = VolumeText,
            ObjectText = ObjectText,
            Language = Language,
            CleaningCompanyAddressId = CleaningCompanyAddressId,
            CleaningStatusNumber = CleaningStatusNumber,
            IntroText = IntroText,
            OurServicesText = OurServicesText,
            YourServicesText = YourServicesText,
            SpecialText = SpecialText,
            RemarksText = RemarksText,
            ClosingText = ClosingText,
            FreightText = FreightText,
            InternalNotes = InternalNotes,
        };

    /// <summary>Die Angaben der Preisrechnung als Wert.</summary>
    public OfferPricingData ToPricingData() =>
        new(PriceListId, CurrencyId, ExchangeRate, IsFlatRate, FlatTotal, FlatTotalForeign, DiscountPercent);

    /// <summary>Die drei Agenten als Wert.</summary>
    public OfferAgentsData ToAgentsData() =>
        new(BookingAgentAddressId, BookingAgentContactId, OriginAgentAddressId, OriginAgentContactId, DestinationAgentAddressId, DestinationAgentContactId);

    // ---- Etappen ------------------------------------------------------------------------------

    /// <summary>Legt eine Etappe an; ihre Nummer ist die höchste der Offerte + 1.</summary>
    public OfferStage AddStage(OfferStageData data) => AddStage(data, OfferStageId.New());

    /// <summary>Legt eine Etappe mit vorgegebener Id an; ihre Nummer ist die höchste der Offerte + 1.</summary>
    public OfferStage AddStage(OfferStageData data, OfferStageId id)
    {
        ArgumentNullException.ThrowIfNull(data);
        EnsureEditable();
        EnsureNewStageId(id);
        var stage = new OfferStage(id, Id, NextStageNumber(), data, legacyId: null, checkRules: true);
        _stages.Add(stage);
        return stage;
    }

    /// <summary>Ändert eine nicht gelöschte Etappe.</summary>
    public void ChangeStage(OfferStageId id, OfferStageData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        EnsureEditable();
        FindActiveStage(id).Change(data);
    }

    /// <summary>
    /// Löscht eine Etappe samt ihren Adressen; sie bleiben als Historie erhalten. Die letzte Etappe
    /// lässt sich nicht löschen. Positionen und Kalkulation räumen die Pakete 2 und 3 ab
    /// (<c>IOfferStructureParticipant.StageRemovedAsync</c>).
    /// </summary>
    public void RemoveStage(OfferStageId id, DateTimeOffset removedAt, string removedBy)
    {
        EnsureEditable();
        var stage = FindActiveStage(id);
        if (_stages.Count(candidate => !candidate.IsDeleted) <= 1)
        {
            throw new BusinessRuleViolationException(
                "quotation.offer.last_stage",
                "Die letzte Etappe lässt sich nicht löschen; eine Offerte hat immer mindestens eine Etappe.");
        }

        stage.MarkRemoved(removedAt, removedBy);
    }

    /// <summary>
    /// Kopiert eine Etappe innerhalb der Offerte samt ihren Adressen («Kopiert die ausgewählten
    /// Bestellungen mit allen Untereinträgen»). Die Kopie erhält die höchste Nummer + 1; die
    /// Positionen kopiert Paket 2 (<c>IOfferStructureParticipant.StageCopiedAsync</c>).
    /// </summary>
    public OfferStage CopyStage(OfferStageId sourceId)
    {
        EnsureEditable();
        var source = FindActiveStage(sourceId);
        var copy = new OfferStage(OfferStageId.New(), Id, NextStageNumber(), source.ToData(), legacyId: null, checkRules: false);
        foreach (var address in source.Addresses)
        {
            copy.AddAddress(OfferStageAddressId.New(), address.ToData(), address.SortOrder, legacyId: null);
        }

        _stages.Add(copy);
        return copy;
    }

    /// <summary>
    /// Übernimmt alle Etappen einer anderen Offerte mit Nummern und Adressen (Kopie einer Offerte).
    /// </summary>
    /// <returns>Welche Etappe der Quelle zu welcher neuen Etappe wurde.</returns>
    public IReadOnlyDictionary<OfferStageId, OfferStageId> CopyStagesFrom(Offer source)
    {
        ArgumentNullException.ThrowIfNull(source);
        EnsureEditable();
        var map = new Dictionary<OfferStageId, OfferStageId>();
        foreach (var sourceStage in source.Stages)
        {
            var number = _stages.Any(stage => !stage.IsDeleted && stage.Number == sourceStage.Number) ? NextStageNumber() : sourceStage.Number;
            var copy = new OfferStage(OfferStageId.New(), Id, number, sourceStage.ToData(), legacyId: null, checkRules: false);
            foreach (var address in sourceStage.Addresses)
            {
                copy.AddAddress(OfferStageAddressId.New(), address.ToData(), address.SortOrder, legacyId: null);
            }

            _stages.Add(copy);
            map[sourceStage.Id] = copy.Id;
        }

        return map;
    }

    /// <summary>Die nicht gelöschte Etappe mit dieser Id oder <c>null</c>.</summary>
    public OfferStage? FindStage(OfferStageId id) => _stages.FirstOrDefault(stage => stage.Id == id && !stage.IsDeleted);

    // ---- Etappenadressen ----------------------------------------------------------------------

    /// <summary>Legt eine Lade- oder Abladeadresse an; ihre «Nr.» ist die höchste der Etappe + 1.</summary>
    public OfferStageAddress AddStageAddress(OfferStageId stageId, OfferStageAddressData data) =>
        AddStageAddress(stageId, data, OfferStageAddressId.New());

    /// <summary>Legt eine Adresse mit vorgegebener Id an.</summary>
    public OfferStageAddress AddStageAddress(OfferStageId stageId, OfferStageAddressData data, OfferStageAddressId id)
    {
        ArgumentNullException.ThrowIfNull(data);
        EnsureEditable();
        return FindActiveStage(stageId).AddAddress(id, data, sortOrder: null, legacyId: null);
    }

    /// <summary>Ändert eine nicht gelöschte Adresse einer nicht gelöschten Etappe.</summary>
    public void ChangeStageAddress(OfferStageAddressId id, OfferStageAddressData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        EnsureEditable();
        FindStageOfAddress(id).FindActiveAddress(id).Change(data);
    }

    /// <summary>Löscht eine Adresse; sie bleibt als Historie erhalten.</summary>
    public void RemoveStageAddress(OfferStageAddressId id, DateTimeOffset removedAt, string removedBy)
    {
        EnsureEditable();
        FindStageOfAddress(id).FindActiveAddress(id).MarkRemoved(removedAt, removedBy);
    }

    /// <summary>Die Etappe, zu der eine nicht gelöschte Adresse gehört, oder <c>null</c>.</summary>
    public OfferStage? FindStageOfAddressOrDefault(OfferStageAddressId id) =>
        _stages.FirstOrDefault(stage => !stage.IsDeleted && stage.HasActiveAddress(id));

    // ---- Hilfen -------------------------------------------------------------------------------

    /// <summary>Ein Kurs hat höchstens vier Nachkommastellen und liegt zwischen 0.0001 und 999'999.9999.</summary>
    public static bool IsValidExchangeRate(decimal value) =>
        value is >= MinimumExchangeRate and <= MaximumExchangeRate && decimal.Round(value, ExchangeRateDecimals) == value;

    /// <summary>Ein Betrag ist nicht negativ, hat höchstens zwei Nachkommastellen und passt in <c>decimal(18,2)</c>.</summary>
    public static bool IsValidAmount(decimal value) =>
        value is >= 0m and <= MaximumAmount && decimal.Round(value, AmountDecimals) == value;

    /// <summary>Ein Rabatt liegt zwischen 0 und 100 und hat höchstens zwei Nachkommastellen.</summary>
    public static bool IsValidDiscountPercent(decimal value) =>
        value is >= 0m and <= MaximumDiscountPercent && decimal.Round(value, 2) == value;

    /// <summary>Normalisiert eine Sprache (Kleinbuchstaben); <c>null</c>, wenn sie keine der vier ist.</summary>
    public static string? NormalizeLanguage(string? language)
    {
        var value = (language ?? string.Empty).Trim().ToLowerInvariant();
        return Languages.Contains(value) ? value : null;
    }

    private static string CheckNumber(string? number)
    {
        var value = (number ?? string.Empty).Trim();
        if (value.Length == 0)
        {
            throw new BusinessRuleViolationException("quotation.offer.number_required", "Die Offertnummer fehlt.");
        }

        if (value.Length > NumberMaxLength)
        {
            throw new BusinessRuleViolationException(
                "quotation.offer.number_too_long",
                $"Die Offertnummer darf höchstens {NumberMaxLength} Zeichen lang sein.");
        }

        return value;
    }

    private static void CheckTypeNumber(int value, string rule, string fieldName)
    {
        if (value < 0)
        {
            throw new BusinessRuleViolationException(rule, $"{fieldName} ist ungültig.");
        }
    }

    private static Guid? OptionalId(Guid? value) => value is { } id && id != Guid.Empty ? id : null;

    private void EnsureEditable()
    {
        if (IsDeleted)
        {
            throw new BusinessRuleViolationException("quotation.offer.deleted", "Die Offerte ist gelöscht.");
        }

        if (OrderedAt is not null)
        {
            throw new BusinessRuleViolationException(
                "quotation.offer.locked",
                "Die Offerte ist in einen Auftrag umgewandelt und deshalb schreibgeschützt. Möglich bleiben Kopie, Druck und Statuswechsel.");
        }
    }

    private void EnsureStatusSelectable(int statusNumber)
    {
        if (!OfferStatusRules.CanChangeManually(StatusNumber, statusNumber))
        {
            throw new BusinessRuleViolationException(
                "quotation.offer.status_not_selectable",
                "Dieser Status lässt sich nicht von Hand wählen. Wählbar sind «Offerte erfasst», «in Verhandlung», «abgelehnt», «Vorerfasst/Reserviert» und «Auftrag erfasst».");
        }
    }

    private void EnsureNewStageId(OfferStageId id)
    {
        if (id.IsEmpty)
        {
            throw new ArgumentException("Die Id der Etappe darf nicht leer sein.", nameof(id));
        }

        if (_stages.Any(stage => stage.Id == id))
        {
            throw new BusinessRuleViolationException("quotation.offer.stage_duplicate", "Diese Etappe ist bereits vorhanden.");
        }
    }

    private int NextStageNumber() =>
        _stages.Where(stage => !stage.IsDeleted).Select(stage => stage.Number).DefaultIfEmpty(0).Max() + 1;

    private OfferStage FindActiveStage(OfferStageId id) =>
        FindStage(id)
        ?? throw new BusinessRuleViolationException(
            "quotation.offer.stage_not_found",
            "Die Etappe wurde nicht gefunden oder ist bereits gelöscht.");

    private OfferStage FindStageOfAddress(OfferStageAddressId id) =>
        FindStageOfAddressOrDefault(id)
        ?? throw new BusinessRuleViolationException(
            "quotation.offer.address_not_found",
            "Die Adresse wurde nicht gefunden oder ist bereits gelöscht.");

    private void ApplyDecline(int? reasonNumber, string? text)
    {
        if (OfferStatusRules.AllowsDecline(StatusNumber))
        {
            DeclineReasonNumber = reasonNumber is > 0 ? reasonNumber : null;
            DeclineText = (text ?? string.Empty).Trim();
        }
        else
        {
            // Beim Verlassen von 11 werden Grund und Text geleert (xsQuotationManager.cs:1079-1083).
            DeclineReasonNumber = null;
            DeclineText = string.Empty;
        }
    }

    private void Apply(OfferData data, bool checkRules)
    {
        // Zuerst alles prüfen, dann zuweisen: Eine abgelehnte Änderung lässt die Offerte unberührt.
        var title = OfferText.Line(data.Title, TitleMaxLength, "quotation.offer.title_too_long", "Der Titel");
        var declineText = OfferText.Line(data.DeclineText, DeclineTextMaxLength, "quotation.offer.decline_text_too_long", "Der Ablehnungstext");
        var contactPerson1 = OfferText.Line(data.ContactPerson1, ContactPersonMaxLength, "quotation.offer.contact_person_too_long", "Der Kontakt");
        var contactPerson2 = OfferText.Line(data.ContactPerson2, ContactPersonMaxLength, "quotation.offer.contact_person2_too_long", "Der 2. Kontakt");
        var phone1 = OfferText.Line(data.ContactPhone1, ContactPhoneMaxLength, "quotation.offer.contact_phone_too_long", "Das Telefon");
        var phone2 = OfferText.Line(data.ContactPhone2, ContactPhoneMaxLength, "quotation.offer.contact_phone2_too_long", "Das 2. Telefon");
        var mobile = OfferText.Line(data.ContactMobile, ContactPhoneMaxLength, "quotation.offer.contact_mobile_too_long", "Das Mobil");
        var fax = OfferText.Line(data.ContactFax, ContactPhoneMaxLength, "quotation.offer.contact_fax_too_long", "Der Fax");
        var email = OfferText.Line(data.ContactEmail, ContactEmailMaxLength, "quotation.offer.contact_email_too_long", "Die E-Mail");
        var reference = OfferText.Line(data.Reference, ReferenceMaxLength, "quotation.offer.reference_too_long", "Die Referenz");
        var volume = OfferText.Plain(data.VolumeText, LongTextMaxLength, "quotation.offer.volume_too_long", "Das Volumen");
        var objectText = OfferText.Plain(data.ObjectText, LongTextMaxLength, "quotation.offer.object_too_long", "Das Objekt");
        var intro = OfferText.Rich(data.IntroText, RichTextMaxLength, "quotation.offer.intro_text_too_long", "Die Einleitung");
        var ourServices = OfferText.Rich(data.OurServicesText, RichTextMaxLength, "quotation.offer.our_services_text_too_long", "«Unsere Leistungen»");
        var yourServices = OfferText.Rich(data.YourServicesText, RichTextMaxLength, "quotation.offer.your_services_text_too_long", "«Ihre Leistungen»");
        var special = OfferText.Rich(data.SpecialText, RichTextMaxLength, "quotation.offer.special_text_too_long", "«Spezielles»");
        var remarks = OfferText.Rich(data.RemarksText, RichTextMaxLength, "quotation.offer.remarks_text_too_long", "Die Bemerkungen");
        var closing = OfferText.Rich(data.ClosingText, RichTextMaxLength, "quotation.offer.closing_text_too_long", "Der Abschluss");
        var freight = OfferText.Rich(data.FreightText, RichTextMaxLength, "quotation.offer.freight_text_too_long", "Das Transportgut");
        var notes = OfferText.Plain(data.InternalNotes, InternalNotesMaxLength, "quotation.offer.internal_notes_too_long", "Die internen Notizen");

        var language = NormalizeLanguage(data.Language)
            ?? throw new BusinessRuleViolationException(
                "quotation.offer.language_invalid",
                "Die Sprache der Offerte muss Deutsch, Französisch, Italienisch oder Englisch sein.");

        CheckTypeNumber(data.ContactTypeNumber, "quotation.offer.contact_type_invalid", "Die Kontaktart");
        CheckTypeNumber(data.DeliveryTypeNumber, "quotation.offer.delivery_type_invalid", "Der Versand");
        CheckTypeNumber(data.PaymentTermNumber, "quotation.offer.payment_term_invalid", "Die Zahlungskondition");
        CheckTypeNumber(data.CleaningStatusNumber, "quotation.offer.cleaning_status_invalid", "Der Status der Reinigungsofferte");
        CheckTypeNumber(data.DeclineReasonNumber ?? 0, "quotation.offer.decline_reason_invalid", "Der Ablehnungsgrund");

        if (checkRules)
        {
            if (data.EditionNumber < 1)
            {
                throw new BusinessRuleViolationException("quotation.offer.edition_invalid", "Die Version muss eine ganze Zahl ab 1 sein.");
            }

            if (data.OfferDate == default)
            {
                throw new BusinessRuleViolationException("quotation.offer.date_required", "Das Datum der Offerte fehlt.");
            }

            if (data.DepartmentId == Guid.Empty)
            {
                throw new BusinessRuleViolationException("quotation.offer.department_required", "Der Bereich der Offerte fehlt.");
            }
        }

        EditionNumber = data.EditionNumber;
        Title = title;
        StatusNumber = data.StatusNumber;
        OfferDate = data.OfferDate;
        FirstContactDate = data.FirstContactDate;
        IsSurveyRequired = data.IsSurveyRequired;

        // Das Datum der Besichtigung gilt nur mit dem Kennzeichen (Entwurf 3.2).
        SurveyDate = data.IsSurveyRequired || !checkRules ? data.SurveyDate : null;
        DepartmentId = data.DepartmentId;
        BranchId = OptionalId(data.BranchId);
        ClerkUserId = OptionalId(data.ClerkUserId);
        ConsultantUserId = OptionalId(data.ConsultantUserId);
        SalesUserId = OptionalId(data.SalesUserId);
        CustomerId = OptionalId(data.CustomerId);
        AddressId = OptionalId(data.AddressId);

        // Eine Kontaktperson gehört zu ihrer Adresse: ohne Adresse keine Kontaktperson.
        ContactId = AddressId is null ? null : OptionalId(data.ContactId);
        InvoiceAddressId = OptionalId(data.InvoiceAddressId);
        InvoiceContactId = InvoiceAddressId is null ? null : OptionalId(data.InvoiceContactId);
        ContactPerson1 = contactPerson1;
        ContactPerson2 = contactPerson2;
        ContactPhone1 = phone1;
        ContactPhone2 = phone2;
        ContactMobile = mobile;
        ContactFax = fax;
        ContactEmail = email;
        ReachableFrom = data.ReachableFrom;
        ReachableTo = data.ReachableTo;
        ContactTypeNumber = data.ContactTypeNumber;
        DeliveryTypeNumber = data.DeliveryTypeNumber;
        PaymentTermNumber = data.PaymentTermNumber;
        Reference = reference;
        VolumeText = volume;
        ObjectText = objectText;
        Language = language;
        CleaningCompanyAddressId = OptionalId(data.CleaningCompanyAddressId);
        CleaningStatusNumber = data.CleaningStatusNumber;
        IntroText = intro;
        OurServicesText = ourServices;
        YourServicesText = yourServices;
        SpecialText = special;
        RemarksText = remarks;
        ClosingText = closing;
        FreightText = freight;
        InternalNotes = notes;
        ApplyDecline(data.DeclineReasonNumber, declineText);
    }

    private void ApplyPricing(OfferPricingData data, bool checkRules)
    {
        var currencyId = OptionalId(data.CurrencyId);

        // Ohne Fremdwährung ist der Kurs 1 (Vertrag RK-11).
        var rate = currencyId is null ? 1m : data.ExchangeRate;
        if (checkRules)
        {
            if (currencyId is not null && !IsValidExchangeRate(rate))
            {
                throw new BusinessRuleViolationException(
                    "quotation.offer.exchange_rate_invalid",
                    $"Der Kurs muss zwischen {MinimumExchangeRate} und {MaximumExchangeRate} liegen und darf höchstens {ExchangeRateDecimals} Nachkommastellen haben.");
            }

            if (!IsValidAmount(data.FlatTotal) || !IsValidAmount(data.FlatTotalForeign))
            {
                throw new BusinessRuleViolationException(
                    "quotation.offer.flat_total_invalid",
                    "Der Pauschalbetrag darf nicht negativ sein und höchstens zwei Nachkommastellen haben.");
            }

            if (data.IsFlatRate && data.FlatTotal <= 0m)
            {
                // Validator «Currency.GreaterZero» des Originals (Quotation.resolved.xml:1678).
                throw new BusinessRuleViolationException(
                    "quotation.offer.flat_total_required",
                    "Bei «Pauschal» muss der Gesamtbetrag grösser als 0 sein.");
            }

            if (!IsValidDiscountPercent(data.DiscountPercent))
            {
                throw new BusinessRuleViolationException(
                    "quotation.offer.discount_invalid",
                    "Der Gesamtrabatt muss zwischen 0 und 100 % liegen und darf höchstens zwei Nachkommastellen haben.");
            }
        }

        PriceListId = OptionalId(data.PriceListId);
        CurrencyId = currencyId;
        ExchangeRate = rate;
        IsFlatRate = data.IsFlatRate;
        FlatTotal = data.FlatTotal;
        FlatTotalForeign = data.FlatTotalForeign;
        DiscountPercent = data.DiscountPercent;
    }

    private void ApplyAgents(OfferAgentsData data)
    {
        BookingAgentAddressId = OptionalId(data.BookingAgentAddressId);
        BookingAgentContactId = BookingAgentAddressId is null ? null : OptionalId(data.BookingAgentContactId);
        OriginAgentAddressId = OptionalId(data.OriginAgentAddressId);
        OriginAgentContactId = OriginAgentAddressId is null ? null : OptionalId(data.OriginAgentContactId);
        DestinationAgentAddressId = OptionalId(data.DestinationAgentAddressId);
        DestinationAgentContactId = DestinationAgentAddressId is null ? null : OptionalId(data.DestinationAgentContactId);
    }
}
