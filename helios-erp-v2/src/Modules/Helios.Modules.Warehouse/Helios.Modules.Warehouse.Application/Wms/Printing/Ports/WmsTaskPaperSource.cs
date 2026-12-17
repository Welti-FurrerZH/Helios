using FluentResults;
using Helios.Shared.Application.Business;

namespace Helios.Modules.Warehouse.Application.Wms.Printing.Ports;

/// <summary>
/// Port P-WD1 (Teil 2 6.2): Angaben des Auftrags und der Etappe für den Lieferschein WMS. Anbieter: Auftrag (Abfrage
/// <c>GetWmsTaskPaperFacts</c> über den Adapter im Host). Kurzname <c>wms_task_paper_source</c>.
/// </summary>
public interface IWmsTaskPaperSource
{
    /// <summary>Ist der Auftrag angeschlossen?</summary>
    bool IsAvailable { get; }

    /// <summary>Angaben der Etappe; Fehler, wenn Auftrag oder Etappe fehlen oder die Etappe zu einem anderen Auftrag gehört.</summary>
    Task<Result<WmsTaskPaperFacts>> GetAsync(Guid orderId, Guid taskId, CancellationToken cancellationToken);
}

/// <summary>
/// Angaben des Auftrags und der Etappe, wie sie <c>usp_ORDE_LL_InitOrderTaskDeliveryNoteWMS</c> für die Vorlage
/// <c>MaterialscheinWMS.lst</c> liefert (WR-M50).
/// </summary>
/// <param name="OrderingPartyName">«Auftraggeber»: Name und Vorname der Auftragsadresse (Original <c>strName + ' ' + strFirstName</c>).</param>
/// <param name="ResponsibleName">Sachbearbeiter des Auftrags.</param>
/// <param name="ResponsiblePhone">E-Mail des Sachbearbeiters, ohne E-Mail sein Telefon (Original seit 17.03.2023).</param>
/// <param name="ContactName">Kontaktperson 1 des Auftrags.</param>
/// <param name="ContactPhone">Telefon 1 des Auftrags.</param>
/// <param name="RemarkRichText">«Bemerkung»: formatierter Text Transportgut der Etappe.</param>
/// <param name="Instruction">«Instruktionen» der Etappe.</param>
/// <param name="Addresses">Adressen der Etappe in ihrer Reihenfolge.</param>
public sealed record WmsTaskPaperFacts(
    Guid OrderId,
    int OrderNumber,
    string OrderTitle,
    long? DossierNumber,
    Guid DepartmentId,
    Guid? CustomerId,
    string CustomerLanguage,
    string OrderingPartyName,
    string ResponsibleName,
    string ResponsiblePhone,
    string ContactName,
    string ContactPhone,
    Guid TaskId,
    int TaskNumber,
    string TaskName,
    DateOnly? DateFrom,
    DateOnly? DateTo,
    TimeOnly? DepotTimeFrom,
    TimeOnly? CustomerTimeFrom,
    string DateTimeText,
    bool IsShownInScheduling,
    string RemarkRichText,
    string Instruction,
    IReadOnlyList<WmsPaperAddress> Addresses);

/// <summary>
/// Adresse der Etappe auf dem Lieferschein: nur die Felder, die die Vorlage zeigt (Art, PLZ, Ort, Strasse;
/// <c>MaterialscheinWMS.lst:1905</c>, <c>:1986</c>; C-097).
/// </summary>
/// <param name="Kind">Art; 1 = Ladeadresse, sonst Lieferadresse.</param>
public sealed record WmsPaperAddress(int Kind, string PostalCode, string City, string Street);

/// <summary>Ersatz-Umsetzung, solange der Auftrag nicht angeschlossen ist: Der Druck meldet «nicht verfügbar».</summary>
public sealed class UnavailableWmsTaskPaperSource : IWmsTaskPaperSource
{
    /// <summary>Kurzname des Ports im Regelnamen <c>integration.wms_task_paper_source.unavailable</c>.</summary>
    public const string PortName = "wms_task_paper_source";

    /// <inheritdoc />
    public bool IsAvailable => false;

    /// <inheritdoc />
    public Task<Result<WmsTaskPaperFacts>> GetAsync(Guid orderId, Guid taskId, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Fail<WmsTaskPaperFacts>(IntegrationErrors.Unavailable(PortName)));
}
