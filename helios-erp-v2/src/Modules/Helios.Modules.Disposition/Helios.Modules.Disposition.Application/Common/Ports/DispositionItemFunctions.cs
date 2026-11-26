namespace Helios.Modules.Disposition.Application.Common.Ports;

// Port Disposition → Artikel (Entwurf Disposition 8.2, 6.3): Funktion des Mitarbeiters und
// Fahrzeugtyp eines Artikels, für den Bedarf aus Dienstleistungs-Positionen (R-08).

/// <summary>Was ein Artikel an Ressourcen verlangt.</summary>
/// <param name="ItemId">Der Artikel.</param>
/// <param name="EmployeeFunctionId">Funktion des Mitarbeiters; leer ohne.</param>
/// <param name="VehicleFunctionId">Fahrzeugtyp; leer ohne.</param>
public sealed record DispoItemFunctions(Guid ItemId, Guid? EmployeeFunctionId, Guid? VehicleFunctionId);

/// <summary>Funktionen der Artikel, gebündelt nach Ids.</summary>
public interface IDispositionItemFunctions
{
    /// <summary><c>true</c>, wenn der Adapter des Hosts angeschlossen ist; die Ersatz-Umsetzung meldet <c>false</c>.</summary>
    bool IsAvailable { get; }

    /// <summary>
    /// Die Funktionen der genannten Artikel, mit einem Aufruf für alle Ids einer Antwort; der Adapter
    /// teilt über 200 Ids selbst auf. Unbekannte Artikel fehlen in der Antwort.
    /// </summary>
    /// <param name="itemIds">Die Artikel; doppelte schaden nicht.</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    Task<IReadOnlyList<DispoItemFunctions>> GetAsync(IReadOnlyCollection<Guid> itemIds, CancellationToken cancellationToken);
}

/// <summary>Ersatz-Umsetzung (M-5): leere Liste; der Bedarf entsteht dann nur aus den Bedarfszeilen der Etappe.</summary>
public sealed class UnavailableDispositionItemFunctions : IDispositionItemFunctions
{
    /// <inheritdoc />
    public bool IsAvailable => false;

    /// <inheritdoc />
    public Task<IReadOnlyList<DispoItemFunctions>> GetAsync(IReadOnlyCollection<Guid> itemIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<DispoItemFunctions>>([]);
}
