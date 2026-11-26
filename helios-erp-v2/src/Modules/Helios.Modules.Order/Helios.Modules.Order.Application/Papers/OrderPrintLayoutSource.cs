using FluentResults;
using Helios.Shared.Application.Printing;

namespace Helios.Modules.Order.Application.Papers;

/// <summary>
/// Drucklayout (Briefkopf) aus dem Modul Dokumente für die Auftragspapiere
/// (<c>docs/druck/druckgrundlage.md</c> Abschnitt 4). Adapter (Paket 7):
/// <c>Integration/Order/Papers/OrderPrintLayoutSourceAdapter.cs</c> mit
/// <c>GetEffectivePrintLayout(TemplateId: null, DepartmentId)</c>: Vorgabe des Bereichs, sonst der
/// Firma, sonst die eingebaute Vorgabe.
/// </summary>
/// <remarks>
/// Der Port gehört nach Vertrag M-2 nach <c>Common/Ports/</c>; er liegt hier, weil Paket 7 jenen
/// Ordner nicht ändert (gleich wie <c>IOrderVatRates</c> in Paket 4).
/// </remarks>
public interface IOrderPrintLayoutSource
{
    /// <summary><c>false</c>, solange nur die Ersatz-Umsetzung eingetragen ist (Vertrag 1.1, M-5).</summary>
    bool IsAvailable { get; }

    /// <summary>Das wirksame Drucklayout des Bereichs; <c>null</c> ohne angeschlossenes Modul.</summary>
    /// <param name="departmentId">Bereich des Auftrags.</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    Task<Result<OrderPrintLayout?>> GetAsync(Guid departmentId, CancellationToken cancellationToken);
}

/// <summary>Seiteneinrichtung und Briefkopf eines Drucklayouts als fertige Teile des Druckdokuments.</summary>
/// <param name="Name">Bezeichnung des Layouts (für Hinweise).</param>
/// <param name="Page">Seitenformat, Ränder, Adressfenster und Grundschrift.</param>
/// <param name="Letterhead">Briefkopf mit Logo, Absenderzeile, Kopf- und Fusstext.</param>
public sealed record OrderPrintLayout(string Name, PrintPageSetup Page, PrintLetterhead Letterhead)
{
    /// <summary>Setzt Seiteneinrichtung und Briefkopf in ein Druckdokument ein.</summary>
    public PrintDocument ApplyTo(PrintDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        return document with { Page = Page, Letterhead = Letterhead };
    }
}

/// <summary>Ersatz-Umsetzung ohne Modul Dokumente: kein Layout; die Papiere entstehen ohne Briefkopf.</summary>
public sealed class UnavailableOrderPrintLayoutSource : IOrderPrintLayoutSource
{
    /// <inheritdoc />
    public bool IsAvailable => false;

    /// <inheritdoc />
    public Task<Result<OrderPrintLayout?>> GetAsync(Guid departmentId, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok<OrderPrintLayout?>(null));
}
