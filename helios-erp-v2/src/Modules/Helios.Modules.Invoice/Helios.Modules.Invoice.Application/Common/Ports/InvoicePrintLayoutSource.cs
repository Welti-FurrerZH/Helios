using FluentResults;
using Helios.Shared.Application.Printing;

namespace Helios.Modules.Invoice.Application.Common.Ports;

/// <summary>
/// Das wirksame Drucklayout als fertige Teile des Druckdokuments: Seiteneinrichtung (Ränder,
/// Schrift, Adressfenster) und Briefkopf (Logo, Absenderzeile, Kopftext, Fusstext, Seitenzahl).
/// </summary>
/// <param name="LayoutId">Das Layout; <c>null</c> bei der eingebauten Vorgabe.</param>
/// <param name="Name">Bezeichnung des Layouts.</param>
/// <param name="Source">Herkunft: <c>template</c>, <c>department</c>, <c>company</c> oder <c>builtIn</c>.</param>
/// <param name="Page">Seitenformat, Ränder, Adressfenster und Grundschrift.</param>
/// <param name="Letterhead">Briefkopf; Kopf- und Fusstext dürfen Wertmarken enthalten.</param>
public sealed record InvoicePrintLayout(Guid? LayoutId, string Name, string Source, PrintPageSetup Page, PrintLetterhead Letterhead)
{
    /// <summary>Setzt Seiteneinrichtung und Briefkopf in ein Druckdokument ein.</summary>
    public PrintDocument ApplyTo(PrintDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        return document with { Page = Page, Letterhead = Letterhead };
    }
}

/// <summary>
/// Port P-R8, Teil 2 (Entwurf «Rechnung» 6.1): Drucklayout der Rechnung, wie
/// <c>IOfferPrintLayoutSource</c> der Offerte. Anbieter: Modul Dokumente
/// (<c>GetEffectivePrintLayout(TemplateId?, DepartmentId?)</c>): Layout der Druckvorlage → Vorgabe
/// des Bereichs → Vorgabe der Firma → eingebaute Vorgabe. Adapter:
/// <c>Integration/Invoice/Documents/InvoicePrintLayoutSourceAdapter.cs</c> (Paket R7).
/// </summary>
public interface IInvoicePrintLayoutSource
{
    /// <summary><c>true</c>, wenn der Adapter des Hosts angeschlossen ist; die Ersatz-Umsetzung meldet <c>false</c>.</summary>
    bool IsAvailable { get; }

    /// <summary>Das wirksame Layout für die Rechnung eines Bereichs.</summary>
    /// <param name="templateId">Die Druckvorlage; <c>null</c> = ohne Vorlage (Vorgabe des Bereichs bzw. der Firma).</param>
    /// <param name="departmentId">Bereich der Rechnung; <c>null</c> = Bereich der Vorlage.</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    /// <returns>
    /// Das Layout; <c>null</c> ohne Anbieter (der Druck erscheint dann ohne Briefkopf);
    /// <c>NotFoundError</c>, wenn es die Druckvorlage nicht gibt.
    /// </returns>
    Task<Result<InvoicePrintLayout?>> GetEffectiveAsync(Guid? templateId, Guid? departmentId, CancellationToken cancellationToken);
}

/// <summary>Ersatz-Umsetzung: kein Layout; der Druck erscheint ohne Briefkopf.</summary>
public sealed class UnavailableInvoicePrintLayoutSource : IInvoicePrintLayoutSource
{
    /// <inheritdoc />
    public bool IsAvailable => false;

    /// <inheritdoc />
    public Task<Result<InvoicePrintLayout?>> GetEffectiveAsync(Guid? templateId, Guid? departmentId, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok<InvoicePrintLayout?>(null));
}
