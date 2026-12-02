using FluentResults;
using Helios.Shared.Application.Printing;

namespace Helios.Modules.Warehouse.Application.Common.Ports;

/// <summary>Das wirksame Drucklayout eines Bereichs als fertige Teile des Druckdokuments.</summary>
/// <param name="LayoutId">Das Layout; <c>null</c> bei der eingebauten Vorgabe.</param>
/// <param name="Name">Bezeichnung des Layouts.</param>
/// <param name="Source">Herkunft: <c>template</c>, <c>department</c>, <c>company</c> oder <c>builtIn</c>.</param>
/// <param name="Page">Seitenformat, Ränder, Adressfenster und Grundschrift.</param>
/// <param name="Letterhead">Briefkopf.</param>
public sealed record WarehousePrintLayout(Guid? LayoutId, string Name, string Source, PrintPageSetup Page, PrintLetterhead Letterhead)
{
    /// <summary>Setzt Seiteneinrichtung und Briefkopf in ein Druckdokument ein.</summary>
    public PrintDocument ApplyTo(PrintDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        return document with { Page = Page, Letterhead = Letterhead };
    }
}

/// <summary>
/// Modulweiter Port (Gesamtplan 3.1): Kopf der Drucklisten. Ersetzt Mietkonto
/// <c>IRentPrintLayoutSource</c> und Kundenlager P-W5; neu für die Listen des Lagers (Entwurf «Lager» 6.2).
/// Adapter: <c>Integration/Warehouse/Core/WarehousePrintLayoutSourceAdapter.cs</c>.
/// </summary>
public interface IWarehousePrintLayoutSource
{
    /// <summary><c>true</c>, wenn der Adapter des Hosts angeschlossen ist.</summary>
    bool IsAvailable { get; }

    /// <summary>Das wirksame Layout des Bereichs (ohne Druckvorlage: Vorgabe des Bereichs, der Firma, eingebaut).</summary>
    /// <param name="departmentId">Bereich; <c>null</c> = Vorgabe der Firma.</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    /// <returns>Das Layout; <c>null</c> ohne Anbieter (der Druck erscheint dann ohne Briefkopf).</returns>
    Task<Result<WarehousePrintLayout?>> GetAsync(Guid? departmentId, CancellationToken cancellationToken);
}

/// <summary>Ersatz-Umsetzung: kein Layout; der Druck erscheint ohne Briefkopf.</summary>
public sealed class UnavailableWarehousePrintLayoutSource : IWarehousePrintLayoutSource
{
    /// <inheritdoc />
    public bool IsAvailable => false;

    /// <inheritdoc />
    public Task<Result<WarehousePrintLayout?>> GetAsync(Guid? departmentId, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok<WarehousePrintLayout?>(null));
}
