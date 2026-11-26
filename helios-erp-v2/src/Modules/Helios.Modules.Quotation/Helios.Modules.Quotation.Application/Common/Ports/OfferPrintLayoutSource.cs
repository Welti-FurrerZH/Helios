using FluentResults;
using Helios.Shared.Application.Printing;

namespace Helios.Modules.Quotation.Application.Common.Ports;

/// <summary>
/// Das wirksame Drucklayout einer Druckvorlage als fertige Teile des Druckdokuments:
/// Seiteneinrichtung (Ränder, Schrift, Adressfenster) und Briefkopf (Logo, Absenderzeile,
/// Kopftext, Fusstext, Seitenzahl).
/// </summary>
/// <param name="LayoutId">Das Layout; <c>null</c> bei der eingebauten Vorgabe.</param>
/// <param name="Name">Bezeichnung des Layouts.</param>
/// <param name="Source">Herkunft nach <see cref="OfferPrintLayoutSources"/>.</param>
/// <param name="Page">Seitenformat, Ränder, Adressfenster und Grundschrift.</param>
/// <param name="Letterhead">Briefkopf; Kopf- und Fusstext dürfen Wertmarken enthalten.</param>
public sealed record OfferPrintLayout(Guid? LayoutId, string Name, string Source, PrintPageSetup Page, PrintLetterhead Letterhead)
{
    /// <summary>
    /// Setzt Seiteneinrichtung und Briefkopf in ein Druckdokument ein, wie
    /// <c>EffectivePrintLayoutDto.ApplyTo</c> des Moduls Dokumente.
    /// </summary>
    public PrintDocument ApplyTo(PrintDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        return document with { Page = Page, Letterhead = Letterhead };
    }
}

/// <summary>Herkunft des wirksamen Drucklayouts (gleiche Werte wie <c>PrintLayoutSources</c> im Modul Dokumente).</summary>
public static class OfferPrintLayoutSources
{
    /// <summary>Das Layout, das die Druckvorlage nennt.</summary>
    public const string Template = "template";

    /// <summary>Die Vorgabe des Bereichs.</summary>
    public const string Department = "department";

    /// <summary>Die Vorgabe der Firma (Layout ohne Bereich).</summary>
    public const string Company = "company";

    /// <summary>Kein Layout erfasst: eingebaute Vorgabe (A4, Arial 10, nur die Seitenzahl).</summary>
    public const string BuiltIn = "builtIn";
}

/// <summary>
/// Drucklayout für den Druck der Offerte (Anbieter: Modul Dokumente,
/// <c>GetEffectivePrintLayout(TemplateId?, DepartmentId?)</c>; Entwurf «Offerte» 5.7, Paket 4,
/// Stufe 2). Reihenfolge beim Anbieter: Layout der Druckvorlage → Vorgabe des Bereichs → Vorgabe
/// der Firma → eingebaute Vorgabe.
/// </summary>
public interface IOfferPrintLayoutSource
{
    /// <summary><c>true</c>, wenn der Adapter des Hosts angeschlossen ist; die Ersatz-Umsetzung meldet <c>false</c>.</summary>
    bool IsAvailable { get; }

    /// <summary>Das wirksame Layout der Druckvorlage für die Offerte eines Bereichs.</summary>
    /// <param name="templateId">Die Druckvorlage.</param>
    /// <param name="departmentId">Bereich der Offerte (für die Vorgabe des Bereichs); <c>null</c> = Bereich der Vorlage.</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    /// <returns>
    /// Das Layout; <c>null</c> ohne Anbieter (der Druck erscheint dann ohne Briefkopf);
    /// <c>NotFoundError</c>, wenn es die Druckvorlage nicht gibt.
    /// </returns>
    Task<Result<OfferPrintLayout?>> GetEffectiveAsync(Guid templateId, Guid? departmentId, CancellationToken cancellationToken);
}

/// <summary>
/// Ersatz-Umsetzung, solange kein Adapter angeschlossen ist (Vertrag M-5): kein Layout; der Druck
/// erscheint wie in Stufe 1 ohne Briefkopf, mit dem Fusstext der Vorlage.
/// </summary>
public sealed class UnavailableOfferPrintLayoutSource : IOfferPrintLayoutSource
{
    /// <inheritdoc />
    public bool IsAvailable => false;

    /// <inheritdoc />
    public Task<Result<OfferPrintLayout?>> GetEffectiveAsync(Guid templateId, Guid? departmentId, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok<OfferPrintLayout?>(null));
}
