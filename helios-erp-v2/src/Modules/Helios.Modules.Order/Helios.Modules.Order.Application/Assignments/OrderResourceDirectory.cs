using FluentResults;

namespace Helios.Modules.Order.Application.Assignments;

/// <summary>
/// Port des Auftrags zu den Ressourcen im Modul Mitarbeiter (Mitarbeiter, Fahrzeuge,
/// Agenturmitarbeiter, Agenturfahrzeuge; Entwurf Auftrag 3.5, 3.11). Der Server braucht ihn beim
/// Zuteilen: Gibt es die Ressource, ist sie aktiv, und welcher Fahrzeugtyp gilt als Fähigkeit eines
/// Fahrzeugs (Original: <c>dlgOrderTaskResource.tbxFunctionID</c>, <c>X:281</c>)?
/// </summary>
/// <remarks>
/// <para>
/// Liegt im Ordner des Pakets 6 wie <c>IOrderPriceSource</c> im Ordner des Pakets 4
/// (<c>Calculation/</c>): Der Ordner <c>Common/Ports/</c> gehört dem Fundament. Kurzname für
/// <c>IntegrationErrors.Unavailable</c>: <c>order_resource_directory</c>.
/// </para>
/// <para>
/// Ersatz-Umsetzung <see cref="UnavailableOrderResourceDirectory"/>: Sie kennt keine Ressource;
/// der Server prüft dann weder Bestand noch Aktiv und übernimmt die Fähigkeit aus der Anfrage. Die
/// Auswahl der Maske lädt ohnehin nur aktive Ressourcen über die API des Moduls Mitarbeiter.
/// </para>
/// </remarks>
public interface IOrderResourceDirectory
{
    /// <summary><c>false</c>, solange nur die Ersatz-Umsetzung eingetragen ist.</summary>
    bool IsAvailable { get; }

    /// <summary>
    /// Die Ressource der Art <paramref name="resourceKind"/> (<c>OrderResourceKinds</c>) mit der Id
    /// <paramref name="resourceId"/>, auch eine nicht aktive; <c>null</c>, wenn es sie nicht gibt.
    /// Fehler des anderen Moduls (etwa eine fehlende Anmeldung) kommen unverändert zurück.
    /// </summary>
    /// <param name="resourceKind">1 Mitarbeiter, 2 Fahrzeug, 3 Agenturmitarbeiter, 4 Agenturfahrzeug.</param>
    /// <param name="resourceId">Id im Modul Mitarbeiter.</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    Task<Result<OrderResourceReference?>> FindAsync(int resourceKind, Guid resourceId, CancellationToken cancellationToken);
}

/// <summary>Was der Auftrag von einer Ressource wissen muss (nur einfache Typen, Vertrag M-1).</summary>
/// <param name="ResourceKind">Art der Ressource (<c>OrderResourceKinds</c>).</param>
/// <param name="ResourceId">Id im Modul Mitarbeiter.</param>
/// <param name="IsActive">Aktiv; neue Zuteilungen verlangen eine aktive Ressource.</param>
/// <param name="DepartmentId">Bereich der Ressource.</param>
/// <param name="FunctionId">Fahrzeugtyp (Fahrzeug, Agenturfahrzeug) bzw. Funktion (Agenturmitarbeiter); bei Mitarbeitern leer.</param>
public sealed record OrderResourceReference(int ResourceKind, Guid ResourceId, bool IsActive, Guid? DepartmentId, Guid? FunctionId);

/// <summary>
/// Ersatz-Umsetzung, solange der Host keinen Adapter einträgt: kennt keine Ressource (Vertrag M-5).
/// </summary>
public sealed class UnavailableOrderResourceDirectory : IOrderResourceDirectory
{
    /// <inheritdoc />
    public bool IsAvailable => false;

    /// <inheritdoc />
    public Task<Result<OrderResourceReference?>> FindAsync(int resourceKind, Guid resourceId, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok<OrderResourceReference?>(null));
}
