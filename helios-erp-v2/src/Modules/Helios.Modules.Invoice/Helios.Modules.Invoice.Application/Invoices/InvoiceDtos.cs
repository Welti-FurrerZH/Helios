using Helios.Modules.Invoice.Domain.Invoices;
using Helios.Shared.Domain.Pricing;

namespace Helios.Modules.Invoice.Application.Invoices;

/// <summary>Was die Maske «Rechnung» anbieten kann, je nach angeschlossenen Teilen (Entwurf 8.4).</summary>
/// <param name="Orders">Der Auftrag ist angeschlossen: Rechnungen aus Etappen und Positionen.</param>
/// <param name="Dossiers">Das Dossier ist angeschlossen; ohne Dossier wird nichts gespeichert.</param>
/// <param name="Feedback">Dienstleistungen kommen aus den rückgemeldeten Stunden.</param>
/// <param name="RentAccount">Das Mietkonto ist angeschlossen (Mietperioden, Serienfakturierung).</param>
/// <param name="Templates">Druckvorlagen stehen zur Wahl.</param>
/// <param name="Archive">Das PDF einer definitiven Rechnung wird abgelegt.</param>
/// <param name="Mail">Adressen für den Mailversand sind lesbar.</param>
/// <param name="LedgerExport">Definitive Rechnungen werden der Buchhaltung bereitgestellt.</param>
/// <param name="CanEditValueDate">
/// Der angemeldete Benutzer darf das Valutadatum wählen (R-77), schon im Dialog «Neu» ohne Auftrag,
/// bevor eine Rechnung besteht.
/// </param>
public sealed record InvoiceCapabilitiesDto(
    bool Orders,
    bool Dossiers,
    bool Feedback,
    bool RentAccount,
    bool Templates,
    bool Archive,
    bool Mail,
    bool LedgerExport,
    bool CanEditValueDate = false);

/// <summary>
/// Kriterien des Dialogs «nach Daten suchen» (Entwurf 2.1, 5.1). Ohne Rechnungsnummer, Dossier,
/// Kunde, Zeitraum und Suchtext sucht der Server in den letzten zwölf Monaten.
/// </summary>
public sealed record InvoiceSearchCriteria
{
    /// <summary>Bereich; für Nicht-Administratoren gilt immer der Bereich des Benutzers.</summary>
    public Guid? DepartmentId { get; init; }

    public Guid? BranchId { get; init; }

    public long? NumberFrom { get; init; }

    public long? NumberTo { get; init; }

    public DateOnly? InvoiceDateFrom { get; init; }

    public DateOnly? InvoiceDateTo { get; init; }

    /// <summary>Status 35, 40 oder 45.</summary>
    public int? Status { get; init; }

    public InvoiceKind? Kind { get; init; }

    public Guid? ResponsibleUserId { get; init; }

    public decimal? AmountFrom { get; init; }

    public decimal? AmountTo { get; init; }

    /// <summary>Angekreuzte Kunden der Kundenliste.</summary>
    public IReadOnlyList<Guid>? CustomerIds { get; init; }

    /// <summary>Nur Rechnungen dieses Dossiers.</summary>
    public Guid? DossierId { get; init; }

    /// <summary>Schnellsuche (Rechnungsnummer).</summary>
    public string? Text { get; init; }

    /// <summary>«Referenz» des Auftrags.</summary>
    public string? CustomerReference { get; init; }

    /// <summary>«Volumen» des Auftrags in m³.</summary>
    public decimal? VolumeM3 { get; init; }

    /// <summary>«Verkehrsträger» des Auftrags.</summary>
    public int? CarrierType { get; init; }

    public string? EtsCity { get; init; }

    public string? EtaCity { get; init; }

    public string? LoadingCity { get; init; }

    public string? UnloadingCity { get; init; }

    public bool? IsSeries { get; init; }
}

/// <summary>Eine Zeile der Trefferliste (Entwurf 2.1).</summary>
/// <param name="Amount">Gesamtbetrag in der Währung der Rechnung.</param>
public sealed record InvoiceListItemDto(
    Guid Id,
    long? Number,
    DateOnly InvoiceDate,
    InvoiceKind Kind,
    int Status,
    Guid CustomerId,
    int? CustomerNumber,
    string CustomerName,
    Guid DossierId,
    long? DossierNumber,
    Guid DepartmentId,
    decimal Amount,
    decimal GrossAmount,
    decimal GrossAmountForeign,
    Guid CurrencyId,
    string CurrencyIsoCode,
    Guid ResponsibleUserId,
    string ResponsibleUserName,
    bool IsSeries,
    bool IsLegacy,
    LedgerExportState LedgerExportState);

/// <summary>Kurzangabe einer Rechnung für andere Masken (Dossier, Auftrag, Serie).</summary>
public sealed record InvoiceSummaryDto(
    Guid Id,
    long? Number,
    InvoiceKind Kind,
    int Status,
    DateOnly InvoiceDate,
    DateOnly PeriodEndDate,
    Guid DossierId,
    Guid? TargetDossierId,
    Guid CustomerId,
    Guid CurrencyId,
    decimal GrossAmount,
    decimal GrossAmountForeign,
    decimal AdvanceAmount,
    bool IsSeries,
    Guid? SeriesRunId,
    bool IsLegacy,
    LedgerExportState LedgerExportState,
    uint Version);

/// <summary>Was das Dossier über seine Rechnungen wissen muss (R-79).</summary>
public sealed record DossierInvoiceFactsDto(int InvoiceCount, int DraftCount, DateOnly? LatestInvoiceDate);

/// <summary>Eine frühere Akontorechnung im Dialog «Akonto» (R-52).</summary>
/// <param name="GrossAmount">Gesamtbetrag in Hauswährung.</param>
/// <param name="DeductedAmount">Bereits auf anderen Rechnungen angerechnet.</param>
/// <param name="RemainingAmount">Rest, der noch angerechnet werden kann.</param>
/// <param name="IsLegacy">Übernommene Akontorechnung: «angerechnet» ist geschätzt (Vermerk «Anrechnung im Altsystem geschätzt»).</param>
public sealed record AdvanceInvoiceDto(
    Guid InvoiceId,
    long Number,
    DateOnly InvoiceDate,
    Guid CurrencyId,
    decimal GrossAmount,
    decimal GrossAmountForeign,
    decimal DeductedAmount,
    decimal DeductedAmountForeign,
    decimal RemainingAmount,
    decimal RemainingAmountForeign,
    bool IsLegacy = false);

/// <summary>Eine Etappe der Liste «Auftrag» (R-10, R-13, R-14).</summary>
/// <param name="DocumentLabel">«Dokumentennr.»: Kennbuchstabe und Etappennummer je Art.</param>
/// <param name="DateFrom">«Datum (Von)»: Datum der Etappe bzw. das auf dieser Rechnung geänderte.</param>
/// <param name="IsSelected">Die Etappe hat Positionen auf dieser Rechnung.</param>
public sealed record InvoiceTaskDto(
    Guid TaskId,
    Guid OrderId,
    int OrderNumber,
    int TaskNumber,
    string DocumentLabel,
    DateOnly DateFrom,
    bool IsSelected);

/// <summary>Grund, weshalb eine Rechnung nicht änderbar ist (5.1).</summary>
/// <param name="Code"><c>status</c>, <c>dossier_locked</c>, <c>dossier_deleted</c>, <c>customer_blocked</c> oder <c>legacy</c>.</param>
public sealed record InvoiceLockDto(string Code, string Message);

/// <summary>Die änderbaren Felder des Kopfs (Entwurf 3.1). Rechnungsdatum, Sprache und Kurs setzt der Server.</summary>
public sealed record InvoiceHeaderInput
{
    public InvoiceKind Kind { get; init; } = InvoiceKind.Invoice;

    /// <summary>«Gutschrifts-Dossier»; Pflicht beim Speichern.</summary>
    public Guid? DossierId { get; init; }

    /// <summary>«Belastungs-Dossier»; Pflicht bei internem Kunden (R-72).</summary>
    public Guid? TargetDossierId { get; init; }

    public Guid? DepartmentId { get; init; }

    public Guid? BranchId { get; init; }

    public Guid? ResponsibleUserId { get; init; }

    public Guid? CustomerId { get; init; }

    public Guid? InvoiceAddressId { get; init; }

    public Guid? InvoiceContactId { get; init; }

    /// <summary>«Adresse (alternativ)»: reiner Text, mehrzeilig.</summary>
    public string? AddressText { get; init; }

    public DateOnly? ValueDate { get; init; }

    public DateOnly? PeriodEndDate { get; init; }

    public int PaymentTermNumber { get; init; }

    public Guid? CurrencyId { get; init; }

    /// <summary>MwSt.-Code des Kopfs: Vorgabe für neue Positionen (R-40).</summary>
    public Guid? VatCodeId { get; init; }

    public Guid? BankId { get; init; }

    public PaymentSlipKind PaymentSlipKind { get; init; } = PaymentSlipKind.Qr;

    public decimal DiscountPercent { get; init; }

    public decimal Discount2Percent { get; init; }

    public decimal Discount3Percent { get; init; }

    public decimal Discount4Percent { get; init; }

    public string? HeaderText { get; init; }

    public string? FooterText { get; init; }

    /// <summary>«Akonto» in Hauswährung (R-51); mit gewählten Akontorechnungen rechnet der Server die Summe.</summary>
    public decimal AdvanceAmount { get; init; }

    /// <summary>«Akonto» in Fremdwährung; gilt nur mit <see cref="IsAdvanceInForeignCurrency"/>.</summary>
    public decimal AdvanceAmountForeign { get; init; }

    /// <summary>Das Akonto wurde in der Fremdwährungsansicht eingegeben (R-51).</summary>
    public bool IsAdvanceInForeignCurrency { get; init; }

    /// <summary>Rechnung, aus der diese Gutschrift entstand (R-76).</summary>
    public Guid? SourceInvoiceId { get; init; }
}

/// <summary>Eine Mietperiode einer Position (Entwurf 3.3).</summary>
public sealed record InvoiceLinePeriodInput(
    Guid? Id,
    Guid? OrderId,
    Guid ItemId,
    Guid? RentAccountLineId,
    decimal Period,
    decimal Quantity,
    DateOnly DateFrom,
    DateOnly DateTo,
    bool IsFinalInvoice);

/// <summary>
/// Eine angekreuzte Position ohne Beträge (Entwurf 3.2). Die Angaben des Artikels liest der Server
/// beim Rechnen und Speichern neu; die hier mitgegebenen gelten für Positionen aus Auftrag,
/// Rückmeldung, Mietkonto und Kopie sowie ersatzweise, wenn der Artikel nicht lesbar ist.
/// </summary>
public record InvoiceLineInput
{
    /// <summary>Id der Position; leer bei einer neuen.</summary>
    public Guid? Id { get; init; }

    public InvoiceLineOrigin Origin { get; init; } = InvoiceLineOrigin.Manual;

    public Guid? OrderId { get; init; }

    public int OrderNumber { get; init; }

    public string? OrderReference { get; init; }

    public Guid? OrderTaskId { get; init; }

    /// <summary>«Dokumentnr.» = Etappennummer.</summary>
    public int DocumentNumber { get; init; }

    public Guid? OrderPositionId { get; init; }

    public Guid ItemId { get; init; }

    public string? ItemNumber { get; init; }

    /// <summary>Bezeichnung; bei überschreibbarem Artikel der Text des Benutzers (R-26).</summary>
    public string? ItemName { get; init; }

    public int UnitNumber { get; init; }

    public bool IsOverwritable { get; init; }

    public bool IsDiscountAllowed { get; init; } = true;

    public bool IsFlatPrice { get; init; }

    /// <summary>«Typ»; leer = Art des Artikels.</summary>
    public PriceLineKind? Kind { get; init; }

    public string? TextBlock { get; init; }

    public Guid? LedgerAccountId { get; init; }

    /// <summary>«Konto Nr.»; der Server liest sie aus dem Konto, sie gilt nur ersatzweise ohne <see cref="LedgerAccountId"/>.</summary>
    public string? LedgerAccountNumber { get; init; }

    public decimal Quantity { get; init; }

    /// <summary>«Stunden/Periode».</summary>
    public decimal Factor { get; init; }

    public decimal UnitPrice { get; init; }

    public decimal UnitPriceForeign { get; init; }

    /// <summary>Der Preis wurde in der Fremdwährungsansicht eingegeben: <c>UnitPrice = R2(UnitPriceForeign × Kurs)</c> (R-47).</summary>
    public bool IsForeignPriceLeading { get; init; }

    public decimal DiscountPercent { get; init; }

    public Guid? VatCodeId { get; init; }

    /// <summary>Stichtag des MwSt.-Satzes (R-41); leer = Valutadatum, sonst Periodendatum.</summary>
    public DateOnly? ServiceDate { get; init; }

    public DateOnly? DateFrom { get; init; }

    public DateOnly? DateTo { get; init; }

    public bool IsFinalInvoice { get; init; }

    public bool HasReturns { get; init; }

    public IReadOnlyList<InvoiceLinePeriodInput>? Periods { get; init; }
}

/// <summary>Eine Position mit den Angaben und Beträgen, die der Server gerechnet hat (Entwurf 3.2, 4.5).</summary>
public sealed record InvoiceLineDto : InvoiceLineInput
{
    public int Sequence { get; init; }

    public string LedgerAccountName { get; init; } = string.Empty;

    /// <summary>Am Stichtag gültiger Satz; leer, wenn keiner gilt (R-43).</summary>
    public decimal? VatRatePercent { get; init; }

    public string VatKey { get; init; } = string.Empty;

    /// <summary>Die Position bucht auf ein Akontokonto (R-50).</summary>
    public bool IsAdvance { get; init; }

    /// <summary>Wirksamer Rabatt nach dem Gesamtrabatt (Vertrag RK-4).</summary>
    public decimal EffectiveDiscountPercent { get; init; }

    public decimal NetAmount { get; init; }

    public decimal Discount1Amount { get; init; }

    public decimal Discount2Amount { get; init; }

    public decimal Discount3Amount { get; init; }

    public decimal Discount4Amount { get; init; }

    /// <summary>«Rabattbetrag»: Summe der vier Stufen.</summary>
    public decimal DiscountAmount { get; init; }

    public decimal VatAmount { get; init; }

    public decimal GrossAmount { get; init; }

    public decimal NetAmountForeign { get; init; }

    public decimal Discount1AmountForeign { get; init; }

    public decimal Discount2AmountForeign { get; init; }

    public decimal Discount3AmountForeign { get; init; }

    public decimal Discount4AmountForeign { get; init; }

    public decimal DiscountAmountForeign { get; init; }

    public decimal VatAmountForeign { get; init; }

    public decimal GrossAmountForeign { get; init; }
}

/// <summary>MwSt.-Summe je Code und Satz (R-33).</summary>
public sealed record InvoiceVatGroupDto(
    Guid? VatCodeId,
    string VatName,
    string VatKey,
    decimal? RatePercent,
    decimal BaseAmount,
    decimal VatAmount,
    decimal BaseAmountForeign,
    decimal VatAmountForeign);

/// <summary>Gruppe «Betrag» der Maske, je in Haus- und Fremdwährung (4.5).</summary>
/// <param name="RoundingDifference">«Rundung»: Betrag, der zum Gesamtbetrag führt (R-36).</param>
/// <param name="PayableAmount">«Ausstehend» (R-37).</param>
public sealed record InvoiceTotalsDto(
    decimal NetAmount,
    decimal DiscountAmount,
    decimal VatAmount,
    decimal GrossAmount,
    decimal RoundingDifference,
    decimal AdvanceAmount,
    decimal PayableAmount,
    decimal NetAmountForeign,
    decimal DiscountAmountForeign,
    decimal VatAmountForeign,
    decimal GrossAmountForeign,
    decimal AdvanceAmountForeign,
    decimal PayableAmountForeign)
{
    /// <summary>Alle Beträge 0.</summary>
    public static InvoiceTotalsDto Zero { get; } = new(0m, 0m, 0m, 0m, 0m, 0m, 0m, 0m, 0m, 0m, 0m, 0m, 0m);
}

/// <summary>Ein Akonto-Abzug: gewählte Akontorechnung mit dem angerechneten Betrag (R-52).</summary>
public sealed record InvoiceAdvanceInput(Guid AdvanceInvoiceId, decimal Amount);

/// <summary>Ein gespeicherter Akonto-Abzug.</summary>
public sealed record InvoiceAdvanceDto(Guid AdvanceInvoiceId, long? AdvanceInvoiceNumber, decimal Amount, decimal AmountForeign);

/// <summary>Anzeigenamen zu den Ids des Kopfs, gebündelt gelesen (Vertrag K-2).</summary>
public sealed record InvoiceNamesDto
{
    public int? CustomerNumber { get; init; }

    public string CustomerName { get; init; } = string.Empty;

    /// <summary>Interner Kunde: «Belastungs-Dossier» ist Pflicht und änderbar (R-72).</summary>
    public bool IsInternalCustomer { get; init; }

    public long? DossierNumber { get; init; }

    public string DossierName { get; init; } = string.Empty;

    public long? TargetDossierNumber { get; init; }

    public string DepartmentName { get; init; } = string.Empty;

    public string BranchName { get; init; } = string.Empty;

    public string ResponsibleUserName { get; init; } = string.Empty;

    public string CurrencyIsoCode { get; init; } = string.Empty;

    public string BaseCurrencyIsoCode { get; init; } = string.Empty;

    public long? SourceInvoiceNumber { get; init; }
}

/// <summary>Die Rechnung der Maske: gespeicherter Beleg oder Vorschlag (Entwurf 8.4).</summary>
public sealed record InvoiceDto
{
    /// <summary>Id der Rechnung; leer bei einem Vorschlag.</summary>
    public Guid? Id { get; init; }

    public uint Version { get; init; }

    /// <summary>Vorschlag: nichts ist gespeichert (4.1).</summary>
    public bool IsProposal { get; init; }

    public long? Number { get; init; }

    public int Status { get; init; } = InvoiceStatus.Draft;

    public InvoiceHeaderInput Header { get; init; } = new();

    public DateOnly InvoiceDate { get; init; }

    public string Language { get; init; } = InvoiceLanguages.Default;

    public decimal ExchangeRate { get; init; } = 1m;

    /// <summary>Die Währung der Rechnung ist nicht die Hauswährung: Ansicht «Fremdwährung» wählbar (R-47).</summary>
    public bool IsForeignCurrency { get; init; }

    public PaymentReferenceType PaymentReferenceType { get; init; }

    public string PaymentReference { get; init; } = string.Empty;

    public bool IsSeries { get; init; }

    public Guid? SeriesRunId { get; init; }

    public DateTimeOffset? FinalizedAt { get; init; }

    public Guid? FinalizedByUserId { get; init; }

    public LedgerExportState LedgerExportState { get; init; }

    public DateTimeOffset? LedgerExportedAt { get; init; }

    public bool IsLegacy { get; init; }

    /// <summary>Das Valutadatum ist änderbar (R-77).</summary>
    public bool CanEditValueDate { get; init; }

    /// <summary>Die Rechnung ist änderbar: Entwurf oder Vorschlag ohne Sperrgrund.</summary>
    public bool IsEditable { get; init; }

    public IReadOnlyList<InvoiceLineDto> Lines { get; init; } = [];

    public IReadOnlyList<InvoiceVatGroupDto> VatGroups { get; init; } = [];

    public InvoiceTotalsDto Totals { get; init; } = InvoiceTotalsDto.Zero;

    /// <summary>Standardpositionen des Bereichs als nicht angekreuzte Vorschläge mit Menge 1 (R-09); nur im Vorschlag.</summary>
    public IReadOnlyList<InvoiceLineDto> SuggestedLines { get; init; } = [];

    /// <summary>Liste «Auftrag» (R-10).</summary>
    public IReadOnlyList<InvoiceTaskDto> Tasks { get; init; } = [];

    public IReadOnlyList<InvoiceAdvanceDto> Advances { get; init; } = [];

    public IReadOnlyList<InvoiceLockDto> Locks { get; init; } = [];

    public InvoiceNamesDto Names { get; init; } = new();

    /// <summary>Warnungen des Vorschlags bzw. der Rechnung (Position ohne Code, Code ohne Satz, kein Kurs).</summary>
    public IReadOnlyList<string> Warnings { get; init; } = [];

    /// <summary>Hinweise, z. B. «Auftrag ist pauschal: Betrag …» (F-24).</summary>
    public IReadOnlyList<string> Hints { get; init; } = [];
}

/// <summary>Eine angekreuzte Etappe mit ihrem «Datum (Von)» (R-14).</summary>
public sealed record BillableTaskSelection(Guid TaskId, DateOnly? DateFrom);

/// <summary>Anfrage «Etappe ankreuzen» (R-15, 4.4): die Etappen und die Kopfangaben für Preis, Währung, MwSt. und Sprache.</summary>
public sealed record BillableLinesRequest
{
    public Guid DossierId { get; init; }

    /// <summary>Die Rechnung, für die geladen wird; ihre eigenen Positionen gelten als fakturierbar.</summary>
    public Guid? InvoiceId { get; init; }

    public IReadOnlyList<BillableTaskSelection> Tasks { get; init; } = [];

    public Guid? DepartmentId { get; init; }

    public Guid? CustomerId { get; init; }

    public Guid? CurrencyId { get; init; }

    public Guid? VatCodeId { get; init; }

    public string? Language { get; init; }

    public DateOnly? ValueDate { get; init; }

    public DateOnly? PeriodEndDate { get; init; }
}

/// <summary>Die vier Rabattstufen eines Auftrags (R-07).</summary>
public sealed record InvoiceOrderDiscountsDto(
    Guid OrderId,
    int OrderNumber,
    decimal DiscountPercent,
    decimal Discount2Percent,
    decimal Discount3Percent,
    decimal Discount4Percent);

/// <summary>Vorschlag der Positionen der angekreuzten Etappen (4.4), noch ohne Beträge.</summary>
/// <param name="Lines">Positionen, alle angekreuzt.</param>
/// <param name="OrderDiscounts">Rabattstufen des ersten Auftrags; sie gelten, wenn der Gesamtrabatt der Rechnung 0 ist (R-07).</param>
/// <param name="Warnings">Was nicht gelesen werden konnte.</param>
/// <param name="Hints">Hinweise, z. B. Pauschalauftrag (F-24).</param>
public sealed record BillableLinesDto(
    IReadOnlyList<InvoiceLineDto> Lines,
    InvoiceOrderDiscountsDto? OrderDiscounts,
    IReadOnlyList<string> Warnings,
    IReadOnlyList<string> Hints);

/// <summary>Eingabe von «Rechnen» (5.3): Kopf, angekreuzte Positionen und gewählte Akontorechnungen.</summary>
public sealed record InvoiceCalculationInput
{
    /// <summary>Die gespeicherte Rechnung, falls vorhanden (für die Akonto-Reste).</summary>
    public Guid? InvoiceId { get; init; }

    public InvoiceHeaderInput Header { get; init; } = new();

    public IReadOnlyList<InvoiceLineInput> Lines { get; init; } = [];

    public IReadOnlyList<InvoiceAdvanceInput> Advances { get; init; } = [];

    /// <summary>Gesamtrabatt vor der Änderung: Wird er von ≠ 0 auf 0 gesetzt, ist der Rabatt jeder berechtigten Position 0 (R-39).</summary>
    public decimal? PreviousDiscountPercent { get; init; }

    /// <summary>Der Kunde wurde eben gewählt: Ein interner Kunde erhält den MwSt.-Code der Einstellung in Kopf und Positionen (R-44).</summary>
    public bool ApplyCustomerDefaults { get; init; }
}

/// <summary>Ergebnis von «Rechnen» (5.3).</summary>
/// <param name="VatCodeId">MwSt.-Code des Kopfs nach der Rechnung (bei internem Kunden der Code der Einstellung, R-44).</param>
/// <param name="IsInternalCustomer">Interner Kunde: «Belastungs-Dossier» ist Pflicht (R-72).</param>
public sealed record InvoiceCalculationDto(
    IReadOnlyList<InvoiceLineDto> Lines,
    IReadOnlyList<InvoiceVatGroupDto> VatGroups,
    InvoiceTotalsDto Totals,
    decimal ExchangeRate,
    bool IsForeignCurrency,
    string CurrencyIsoCode,
    string Language,
    Guid? VatCodeId,
    bool IsInternalCustomer,
    IReadOnlyList<string> Warnings);

/// <summary>Ergebnis des Speicherns.</summary>
public sealed record InvoiceSavedDto(Guid Id, uint Version);

/// <summary>Ergebnis des Abschliessens (5.5).</summary>
/// <param name="Warnings">Was nach dem Abschliessen nicht gelang (Nachmeldung, Ablage); der Abgleich holt es nach.</param>
public sealed record InvoiceFinalizedDto(Guid Id, long Number, uint Version, IReadOnlyList<string> Warnings);

/// <summary>Ergebnis des Abgleichs (5.10).</summary>
/// <param name="Confirmed">Nachmeldungen und Abgleiche, die gelangen.</param>
/// <param name="Released">Rechnungsbezüge ohne Entwurf, die freigegeben wurden.</param>
/// <param name="Failed">Aufrufe, die scheiterten.</param>
public sealed record ReconcileInvoiceLinksResult(int Confirmed, int Released, int Failed);
