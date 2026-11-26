namespace Helios.Modules.Invoice.Application.Series;

// ---------------------------------------------------------------------------
// Serienfakturierung: Datensätze der Maske (Entwurf «Rechnung» 2.2, 4.15, 5.9, 8.4)
// ---------------------------------------------------------------------------

/// <summary>Was die Maske «Serienfakturierung» im Augenblick kann (Entwurf 8.2).</summary>
/// <param name="RentAccount">Das Mietkonto ist angeschlossen: Vorschlag und Lauf sind möglich.</param>
/// <param name="Orders">Der Auftrag ist angeschlossen.</param>
/// <param name="Dossiers">Das Dossier ist angeschlossen.</param>
/// <param name="Mail">Sammelmail ist eingerichtet: mindestens eine Versandart gilt als «Mail».</param>
public sealed record SeriesCapabilitiesDto(bool RentAccount, bool Orders, bool Dossiers, bool Mail);

/// <summary>Was der Sammeldruck ausgibt (Original: Auswahl des Druckdialogs).</summary>
public enum SeriesPrintKind
{
    /// <summary>Alle definitiven Rechnungen des Laufs.</summary>
    Invoices = 0,

    /// <summary>Alle definitiven Rechnungen als Kopie.</summary>
    Copies = 1,

    /// <summary>Nur die Rechnungen, die nicht gemailt wurden (Papierversand).</summary>
    PaperOnly = 2,
}

/// <summary>Reihenfolge der Rechnungen im Sammeldruck.</summary>
public enum SeriesPrintSort
{
    Number = 0,
    Customer = 1,
}

/// <summary>Zustand einer Rechnung in der Maske, soweit er kein Status der Rechnung ist.</summary>
public static class SeriesInvoiceStatus
{
    /// <summary>Vorschlag, noch nicht gespeichert.</summary>
    public const int Proposal = 0;
}

/// <summary>
/// Stand eines Laufs: der Vorschlag aus dem Mietkonto und die schon gespeicherten Rechnungen
/// (R-81, R-86). Ohne gespeicherten Lauf ist <paramref name="RunId"/> leer.
/// </summary>
/// <param name="RunState">0 = offen, 1 = abgeschlossen.</param>
/// <param name="CanEditValueDate">Das Valutadatum ist für diesen Benutzer änderbar (R-77).</param>
/// <param name="Warnings">Hinweise zum Vorschlag (z. B. Auftrag ohne Kunde).</param>
public sealed record SeriesProposalDto(
    Guid? RunId,
    uint? RunVersion,
    int RunState,
    Guid DossierId,
    long? DossierNumber,
    string DossierName,
    bool IsDossierLocked,
    DateOnly PeriodEndDate,
    Guid? VatCodeId,
    Guid? ResponsibleUserId,
    string BaseCurrencyIsoCode,
    bool CanEditValueDate,
    IReadOnlyList<SeriesInvoiceDto> Invoices,
    IReadOnlyList<string> Warnings);

/// <summary>Eine Rechnung des Laufs: je Auftrag des Dossiers höchstens eine (R-81, R-84).</summary>
/// <param name="Status">0 = Vorschlag, 35 = Entwurf, 45 = definitiv.</param>
/// <param name="ItemState">Zustand der Zeile des Laufs: 0 vorgeschlagen, 1 gespeichert, 2 definitiv, 3 fehlgeschlagen.</param>
/// <param name="Message">Meldung des letzten Speicherns oder Abschliessens.</param>
/// <param name="IsEditable">Vorschlag oder Entwurf in einem offenen Lauf.</param>
/// <param name="IsInternalCustomer">Interner Kunde: das Belastungs-Dossier ist Pflicht.</param>
/// <param name="PaymentSlipKind">0 = ohne Zahlteil (Bank), 2 = QR.</param>
/// <param name="Contacts">Kontakte der Rechnungsadresse zur Wahl in der Spalte «Kontakt».</param>
/// <param name="Problems">Was dem Speichern oder Abschliessen im Weg steht.</param>
public sealed record SeriesInvoiceDto(
    Guid OrderId,
    int OrderNumber,
    string OrderReference,
    Guid? InvoiceId,
    uint? InvoiceVersion,
    long? InvoiceNumber,
    int Status,
    int ItemState,
    string Message,
    bool IsSelected,
    bool IsEditable,
    int DeliveryTypeNumber,
    string DeliveryTypeName,
    Guid? TargetDossierId,
    long? TargetDossierNumber,
    DateOnly InvoiceDate,
    DateOnly? ValueDate,
    Guid? CustomerId,
    int CustomerNumber,
    string CustomerName,
    bool IsInternalCustomer,
    Guid? InvoiceAddressId,
    string InvoiceAddressName,
    Guid? InvoiceContactId,
    string InvoiceContactName,
    int PaymentSlipKind,
    Guid? CurrencyId,
    string CurrencyIsoCode,
    decimal ExchangeRate,
    bool IsForeignCurrency,
    SeriesAmountsDto Amounts,
    IReadOnlyList<SeriesContactDto> Contacts,
    IReadOnlyList<SeriesLineDto> Lines,
    IReadOnlyList<string> Problems);

/// <summary>Kontakt der Rechnungsadresse.</summary>
public sealed record SeriesContactDto(Guid Id, string Name);

/// <summary>
/// Summen einer Rechnung in Haus- und Rechnungswährung; gerechnet nur auf dem Server und nur über
/// den Rechenkern der Rechnung (R-82; das Original rechnete in der Serienmaske anders, F-05).
/// <paramref name="PayableAmount"/> ist «Ausstehend»: Gesamtbetrag minus Akonto.
/// </summary>
public sealed record SeriesAmountsDto(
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
    public static SeriesAmountsDto Zero { get; } = new(0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0);
}

/// <summary>Eine Position der Rechnung (Raster «Rechnungsdetail»).</summary>
/// <param name="Key">
/// Schlüssel der Zeile innerhalb der Rechnung: bei Mietpositionen Mietkonto-Position und Zeitraum,
/// bei Auftragspositionen deren Id, bei Positionen von Hand ein Schlüssel der Maske.
/// </param>
/// <param name="Origin">Herkunft: 0 von Hand, 1 Auftragsposition, 3 Mietkonto.</param>
/// <param name="Kind">Art nach <c>PriceLineKind</c> (Typgruppe 1078).</param>
/// <param name="Factor">«Stunden/Periode».</param>
public sealed record SeriesLineDto(
    string Key,
    int Origin,
    bool IsSelected,
    int OrderNumber,
    string OrderReference,
    int DocumentNumber,
    string LedgerAccountNumber,
    string LedgerAccountName,
    int Kind,
    Guid ItemId,
    string ItemNumber,
    string ItemName,
    bool IsOverwritable,
    bool IsDiscountAllowed,
    bool IsFlatPrice,
    decimal Factor,
    decimal Quantity,
    decimal UnitPrice,
    decimal UnitPriceForeign,
    decimal DiscountPercent,
    Guid? VatCodeId,
    decimal? VatRatePercent,
    decimal NetAmount,
    decimal DiscountAmount,
    decimal VatAmount,
    decimal GrossAmount,
    decimal NetAmountForeign,
    decimal DiscountAmountForeign,
    decimal VatAmountForeign,
    decimal GrossAmountForeign,
    DateOnly? DateFrom,
    DateOnly? DateTo,
    bool IsFinalInvoice,
    bool HasReturns,
    string TextBlock);

/// <summary>
/// Eine Rechnung, wie die Maske sie zum Rechnen oder Speichern schickt: die änderbaren Felder aus
/// R-83. Beträge nimmt der Server nie entgegen.
/// </summary>
/// <param name="InvoiceId">Bestehender Entwurf des Laufs; leer bei einem Vorschlag.</param>
/// <param name="InvoiceVersion">Versionsmarke des bestehenden Entwurfs.</param>
/// <param name="IsSelected">Angekreuzt: nur angekreuzte Rechnungen werden gespeichert (R-84).</param>
/// <param name="CustomerId">Leer = Kunde des Vorschlags.</param>
/// <param name="PaymentSlipKind">0 = ohne Zahlteil (Bank), 2 = QR.</param>
/// <param name="Lines">Leer = die Positionen des Vorschlags unverändert.</param>
public sealed record SeriesInvoiceInput(
    Guid OrderId,
    Guid? InvoiceId,
    uint? InvoiceVersion,
    bool IsSelected,
    Guid? CustomerId,
    Guid? InvoiceAddressId,
    Guid? InvoiceContactId,
    Guid? TargetDossierId,
    DateOnly? ValueDate,
    int PaymentSlipKind,
    decimal AdvanceAmount,
    IReadOnlyList<SeriesLineInput>? Lines);

/// <summary>Eine Position, wie die Maske sie schickt.</summary>
/// <param name="Key">Schlüssel der vorgeschlagenen Zeile; bei einer Position von Hand beliebig, aber in der Rechnung eindeutig.</param>
/// <param name="ItemId">Nur bei einer Position von Hand: der Artikel.</param>
/// <param name="ItemName">Text des Benutzers bei überschreibbarem Artikel.</param>
/// <param name="IsPriceForeign">Der Preis ist in der Rechnungswährung eingegeben (Ansicht «Fremdwährung»).</param>
public sealed record SeriesLineInput(
    string Key,
    bool IsSelected,
    Guid? ItemId,
    string? ItemName,
    decimal Factor,
    decimal Quantity,
    decimal UnitPrice,
    bool IsPriceForeign,
    decimal DiscountPercent,
    Guid? VatCodeId,
    DateOnly? DateFrom,
    DateOnly? DateTo,
    bool IsFinalInvoice,
    string? TextBlock);

/// <summary>Ergebnis von Speichern und Abschliessen: je Rechnung eine Zeile (R-84, R-85).</summary>
/// <param name="State">Zustand des Laufs: 0 = offen, 1 = abgeschlossen.</param>
public sealed record SeriesRunResultDto(Guid RunId, uint Version, int State, IReadOnlyList<SeriesItemResultDto> Items);

/// <summary>Ergebnis einer Rechnung des Laufs.</summary>
/// <param name="State">Zustand der Zeile des Laufs: 0 vorgeschlagen, 1 gespeichert, 2 definitiv, 3 fehlgeschlagen.</param>
/// <param name="Succeeded">Der Schritt dieses Aufrufs ist für diese Rechnung gelungen.</param>
/// <param name="Message">Grund bei einem Fehler, sonst ein kurzer Vermerk («gespeichert», «bereits definitiv»).</param>
public sealed record SeriesItemResultDto(
    Guid OrderId,
    int OrderNumber,
    Guid? InvoiceId,
    long? InvoiceNumber,
    int State,
    bool Succeeded,
    string Message,
    IReadOnlyList<string> Warnings);

/// <summary>Suchkriterien des Dialogs «nach Daten suchen» (Original <c>XS:208-240</c>).</summary>
/// <param name="DossierId">Nur Serienrechnungen dieses Dossiers (das Original suchte Dossiers und lud deren Serie).</param>
public sealed record SeriesSearchCriteria(
    Guid? DossierId = null,
    long? InvoiceNumberFrom = null,
    long? InvoiceNumberTo = null,
    DateOnly? DateFrom = null,
    DateOnly? DateTo = null,
    Guid? CustomerId = null,
    Guid? ResponsibleUserId = null,
    string? CustomerReference = null,
    string? LoadingCity = null,
    string? UnloadingCity = null);

/// <summary>Treffer der Suche: eine Serienrechnung, auch eine übernommene ohne Lauf (Entwurf 8.2).</summary>
/// <param name="RunId">Lauf der Rechnung; leer bei übernommenen Serienrechnungen.</param>
/// <param name="RunState">Zustand des Laufs (0 offen, 1 abgeschlossen); leer ohne Lauf.</param>
public sealed record SeriesInvoiceListItemDto(
    Guid InvoiceId,
    long? Number,
    DateOnly InvoiceDate,
    int Status,
    Guid DossierId,
    long? DossierNumber,
    int CustomerNumber,
    string CustomerName,
    decimal GrossAmount,
    string CurrencyIsoCode,
    Guid? ResponsibleUserId,
    string ResponsibleUserName,
    Guid? RunId,
    int? RunState,
    bool IsLegacy);

/// <summary>Ausgang der Sammelmail für eine Rechnung (Entwurf 5.9).</summary>
public enum SeriesMailOutcome
{
    Sent = 0,
    NoAddress = 1,
    NotMailDelivery = 2,
    AlreadyMailed = 3,
    Failed = 4,
}

/// <summary>Ergebnis der Sammelmail für eine Rechnung.</summary>
public sealed record SeriesMailItemDto(
    Guid InvoiceId,
    long? InvoiceNumber,
    string CustomerName,
    SeriesMailOutcome Outcome,
    string Message,
    IReadOnlyList<string> Recipients);

/// <summary>Ergebnis der Sammelmail.</summary>
public sealed record SeriesMailResultDto(int Sent, int Skipped, int Failed, IReadOnlyList<SeriesMailItemDto> Items);
