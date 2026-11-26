using FluentResults;
using Helios.Shared.Application.Business;

namespace Helios.Modules.Invoice.Application.Common.Ports;

/// <summary>
/// Port P-R9 (Entwurf «Rechnung» 6.1, R-20; Auftrag «Welle 7»): Dienstleistungen aus den
/// rückgemeldeten Stunden je Funktion und das Kennzeichen «verrechnet» der Ist-Zeilen. Anbieter:
/// Rückmeldung im Modul Auftrag (alle Etappen in einem Aufruf, höchstens 200 Ids je Aufruf). Adapter:
/// <c>Integration/Invoice/Orders/InvoiceFeedbackSourceAdapter.cs</c> (Paket R7).
/// </summary>
/// <remarks>
/// Die Ist-Zeilen werden je Etappe und Funktion verrechnet, wie im Original
/// (<c>usp_INVO_SaveInvoice.sql:858-883</c>): Speichern setzt den Bezug zur Rechnung (Status 35),
/// Abschliessen bestätigt ihn (45), entfernte Positionen und Löschen geben frei, eine Storno-Gutschrift
/// gibt die Ist-Zeilen ihrer Rechnung frei (Reg. C-065). Alle Schreibaufrufe sind wiederholbar.
/// </remarks>
public interface IInvoiceFeedbackSource
{
    /// <summary><c>false</c>, solange nur die Ersatz-Umsetzung eingetragen ist.</summary>
    bool IsAvailable { get; }

    /// <summary>
    /// Die fakturierbaren Zeilen aus der Rückmeldung dieser Etappen: je Etappe und Artikel der
    /// Funktion die geleisteten Stunden der Ist-Zeilen ohne Rechnungsbezug und jener, die bereits an
    /// <paramref name="forInvoiceId"/> hängen. Etappen ohne Rückmeldung fehlen; für sie gilt der
    /// Rückfall auf die Auftragspositionen (R-20, Stufe 5).
    /// </summary>
    Task<IReadOnlyList<FeedbackLine>> GetServiceLinesAsync(IReadOnlyCollection<Guid> taskIds, Guid? forInvoiceId, CancellationToken cancellationToken);

    /// <summary>Wie <see cref="GetServiceLinesAsync(IReadOnlyCollection{Guid}, Guid?, CancellationToken)"/> ohne Rechnung: nur Ist-Zeilen ohne Rechnungsbezug.</summary>
    Task<IReadOnlyList<FeedbackLine>> GetServiceLinesAsync(IReadOnlyCollection<Guid> taskIds, CancellationToken cancellationToken) =>
        GetServiceLinesAsync(taskIds, null, cancellationToken);

    /// <summary>
    /// Zu denselben Ist-Zeilen wie <see cref="GetServiceLinesAsync(IReadOnlyCollection{Guid}, Guid?, CancellationToken)"/>
    /// je Etappe die Funktion und ihr Artikel: Schlüssel, über den die Rechnung ihre Positionen aus der
    /// Rückmeldung den Ist-Zeilen zuordnet, die sie verrechnet.
    /// </summary>
    Task<IReadOnlyList<FeedbackFunctionItem>> ListFunctionItemsAsync(IReadOnlyCollection<Guid> taskIds, Guid? forInvoiceId, CancellationToken cancellationToken);

    /// <summary>Die Funktionen je Etappe, deren Ist-Zeilen an dieser Rechnung hängen (Stand der Rückmeldung).</summary>
    Task<Result<IReadOnlyList<FeedbackFunction>>> ListInvoicedFunctionsAsync(Guid invoiceId, CancellationToken cancellationToken);

    /// <summary>
    /// Wie <see cref="ListInvoicedFunctionsAsync(Guid, CancellationToken)"/>, aber nur Funktionen, deren
    /// Ist-Zeilen an der Rechnung alle vor <paramref name="modifiedBefore"/> zuletzt geändert wurden
    /// (Schonfrist des Abgleichs 5.10 c): Eben verrechnete Ist-Zeilen gehören womöglich zu einem
    /// Speichern, das noch läuft. Ohne eigene Umsetzung: keine, der Abgleich gibt dann nichts frei.
    /// </summary>
    Task<Result<IReadOnlyList<FeedbackFunction>>> ListInvoicedFunctionsAsync(Guid invoiceId, DateTimeOffset modifiedBefore, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok<IReadOnlyList<FeedbackFunction>>([]));

    /// <summary>
    /// Funktion und Artikel der Ist-Zeilen dieser Etappen, die an einer anderen Rechnung als
    /// <paramref name="exceptInvoiceId"/> hängen. Damit unterscheidet die Rechnung beim Speichern eine
    /// Position, deren Stunden schon eine andere Rechnung hält, von einer, deren Funktion einen anderen
    /// Artikel erhalten hat. Ohne eigene Umsetzung: keine.
    /// </summary>
    Task<IReadOnlyList<FeedbackFunctionItem>> ListTakenFunctionItemsAsync(IReadOnlyCollection<Guid> taskIds, Guid? exceptInvoiceId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<FeedbackFunctionItem>>([]);

    /// <summary>
    /// Die verschiedenen Rechnungs-Ids, an denen Ist-Zeilen von Rückmeldungen im Status 35 hängen, nur
    /// Rechnungen, deren Ist-Zeilen alle vor <paramref name="modifiedBefore"/> zuletzt geändert wurden
    /// (Schonfrist des Abgleichs 5.10 b; Gegenstück zu <c>IInvoiceOrderGateway.ListDraftInvoiceReferencesAsync</c>).
    /// Damit findet der Abgleich auch eine Rechnung nur mit Stunden, die nie gespeichert wurde
    /// (Nachbesserung N1). <c>null</c>: Der Anbieter kennt die Abfrage nicht; der Abgleich sucht dann
    /// über die gelöschten Entwürfe der letzten 30 Tage.
    /// </summary>
    Task<IReadOnlyList<Guid>?> ListDraftInvoiceReferencesAsync(DateTimeOffset modifiedBefore, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Guid>?>(null);

    /// <summary>
    /// Die Ist-Zeilen dieser Funktionen ohne Rechnungsbezug erhalten den Bezug zur Rechnung; die
    /// Rückmeldungen mit Ist-Zeilen an ihr steigen auf <paramref name="status"/> (35 oder 45). Ist-Zeilen
    /// einer anderen Rechnung bleiben, wie sie sind.
    /// </summary>
    Task<Result> MarkInvoicedAsync(Guid invoiceId, IReadOnlyCollection<FeedbackFunction> functions, int status, CancellationToken cancellationToken);

    /// <summary>
    /// Die Ist-Zeilen an dieser Rechnung verlieren den Bezug: mit <paramref name="functions"/> nur jene
    /// dieser Funktionen, sonst alle. Eine Rückmeldung ohne verrechnete Ist-Zeile fällt auf 30 zurück.
    /// </summary>
    Task<Result> ReleaseAsync(Guid invoiceId, IReadOnlyCollection<FeedbackFunction>? functions, CancellationToken cancellationToken);
}

/// <summary>Art einer Zeile aus der Rückmeldung.</summary>
public enum FeedbackLineKind
{
    /// <summary>Dienstleistung aus den Stunden einer Funktion (R-20, Stufe 1).</summary>
    Service = 1,

    /// <summary>Zuschlag nach Lohnart (R-20, Stufe 2).</summary>
    WageType = 2,
}

/// <summary>Eine Zeile aus der Rückmeldung: Menge × Stunden ergibt die geleisteten Stunden der Funktion.</summary>
/// <param name="TaskId">Die Etappe.</param>
/// <param name="ItemId">Artikel der Funktion (Dienstleistung) bzw. der Lohnart.</param>
/// <param name="Hours">Stunden je Einheit der Menge; wird «Stunden/Periode» der Position.</param>
/// <param name="Quantity">Menge, z. B. Anzahl Mitarbeiter oder Fahrzeuge mit dieser Funktion.</param>
/// <param name="Kind">Dienstleistung oder Lohnart.</param>
public sealed record FeedbackLine(Guid TaskId, Guid ItemId, decimal Hours, decimal Quantity, FeedbackLineKind Kind);

/// <summary>Funktion der Ist-Zeilen einer Etappe und der Artikel, mit dem sie verrechnet werden.</summary>
/// <param name="TaskId">Die Etappe.</param>
/// <param name="FunctionId">Die Funktion.</param>
/// <param name="ItemId">Artikel der Funktion (wie in <see cref="FeedbackLine.ItemId"/>).</param>
public sealed record FeedbackFunctionItem(Guid TaskId, Guid FunctionId, Guid ItemId);

/// <summary>Eine Funktion einer Etappe: Schlüssel, nach dem die Ist-Zeilen verrechnet werden.</summary>
/// <param name="TaskId">Die Etappe.</param>
/// <param name="FunctionId">Funktion der Ist-Zeilen; leer nur bei übernommenen Ist-Zeilen ohne Funktion.</param>
public sealed record FeedbackFunction(Guid TaskId, Guid? FunctionId);

/// <summary>
/// Ersatz-Umsetzung: keine Zeilen, nichts verrechnet. Folge: Dienstleistungen kommen aus den
/// Auftragspositionen (R-20, Stufe 5). Ist-Zeilen verrechnen scheitert mit
/// <c>integration.invoice_feedback_source.unavailable</c>, sobald eine Funktion genannt ist.
/// </summary>
public sealed class UnavailableInvoiceFeedbackSource : IInvoiceFeedbackSource
{
    /// <summary>Kurzname des Ports in Fehlermeldungen.</summary>
    public const string PortName = "invoice_feedback_source";

    /// <inheritdoc />
    public bool IsAvailable => false;

    /// <inheritdoc />
    public Task<IReadOnlyList<FeedbackLine>> GetServiceLinesAsync(IReadOnlyCollection<Guid> taskIds, Guid? forInvoiceId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<FeedbackLine>>([]);

    /// <inheritdoc />
    public Task<IReadOnlyList<FeedbackLine>> GetServiceLinesAsync(IReadOnlyCollection<Guid> taskIds, CancellationToken cancellationToken) =>
        GetServiceLinesAsync(taskIds, null, cancellationToken);

    /// <inheritdoc />
    public Task<IReadOnlyList<FeedbackFunctionItem>> ListFunctionItemsAsync(IReadOnlyCollection<Guid> taskIds, Guid? forInvoiceId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<FeedbackFunctionItem>>([]);

    /// <inheritdoc />
    public Task<Result<IReadOnlyList<FeedbackFunction>>> ListInvoicedFunctionsAsync(Guid invoiceId, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok<IReadOnlyList<FeedbackFunction>>([]));

    /// <inheritdoc />
    public Task<Result<IReadOnlyList<FeedbackFunction>>> ListInvoicedFunctionsAsync(Guid invoiceId, DateTimeOffset modifiedBefore, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok<IReadOnlyList<FeedbackFunction>>([]));

    /// <inheritdoc />
    public Task<IReadOnlyList<FeedbackFunctionItem>> ListTakenFunctionItemsAsync(IReadOnlyCollection<Guid> taskIds, Guid? exceptInvoiceId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<FeedbackFunctionItem>>([]);

    /// <inheritdoc />
    /// <remarks>Ohne Rückmeldung hängt keine Ist-Zeile an einer Rechnung: keine.</remarks>
    public Task<IReadOnlyList<Guid>?> ListDraftInvoiceReferencesAsync(DateTimeOffset modifiedBefore, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Guid>?>([]);

    /// <inheritdoc />
    public Task<Result> MarkInvoicedAsync(Guid invoiceId, IReadOnlyCollection<FeedbackFunction> functions, int status, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(functions);
        return Task.FromResult(functions.Count == 0 ? Result.Ok() : Result.Fail(IntegrationErrors.Unavailable(PortName)));
    }

    /// <inheritdoc />
    /// <remarks>Ohne Rückmeldung hängt keine Ist-Zeile an einer Rechnung: Erfolg ohne Wirkung.</remarks>
    public Task<Result> ReleaseAsync(Guid invoiceId, IReadOnlyCollection<FeedbackFunction>? functions, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok());
}
