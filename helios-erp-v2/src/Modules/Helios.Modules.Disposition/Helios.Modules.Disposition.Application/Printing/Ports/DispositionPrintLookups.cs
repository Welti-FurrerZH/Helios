namespace Helios.Modules.Disposition.Application.Printing.Ports;

// Port Disposition (Drucklisten) → Systemverwaltung: Bezeichnungen, die keine Abfrage des Fundaments
// (Entwurf Disposition 8.2) liefert und die das Original auf den Listen zeigt: Bewilligung der
// Bedarfszeile (Typ 1047), Art der Absenz (Typ 1024) bzw. des Fahrzeugausfalls (Typ 1155), Standort
// der Disposition. Die Abfragen dafür bestehen (ListTypeValues, ListDepartmentOptions); es fehlt nur
// der Adapter im Host.

/// <summary>Typgruppen, deren Bezeichnungen die Listen brauchen.</summary>
public static class DispositionPrintTypeGroups
{
    /// <summary>Bewilligungen (Typ 1047): «Kat. C», «Staplerausweis».</summary>
    public const int License = 1047;

    /// <summary>Art der Absenz eines Mitarbeiters (Typ 1024).</summary>
    public const int StaffLeave = 1024;

    /// <summary>Art des Ausfalls eines Fahrzeugs (Typ 1155).</summary>
    public const int VehicleLeave = 1155;
}

/// <summary>
/// Bezeichnungen für die Drucklisten. Die Methoden liefern Verzeichnisse ohne Fehlerkanal: Scheitert
/// eine Abfrage des Anbieters, bleibt das Verzeichnis leer (der Adapter protokolliert es).
/// </summary>
/// <remarks>
/// Adapter (Host, <c>Integration/Disposition/DispositionPrintLookupsAdapter.cs</c>):
/// <c>GetTypeNamesAsync</c> → <c>ListTypeValues(GroupKey: typeGroup, IncludeDeleted: true)</c>, Nummer →
/// Name; <c>GetLocationNamesAsync</c> → <c>ListDepartmentOptions(IncludeDeleted: true)</c>, alle
/// <c>Locations</c>, Id → Name.
/// </remarks>
public interface IDispositionPrintLookups
{
    /// <summary><c>true</c>, wenn der Adapter des Hosts angeschlossen ist; die Ersatz-Umsetzung meldet <c>false</c>.</summary>
    bool IsAvailable { get; }

    /// <summary>Bezeichnungen der Werte einer Typgruppe, auch gelöschter: Nummer → Name.</summary>
    /// <param name="typeGroup">Fester Schlüssel der Typgruppe (<see cref="DispositionPrintTypeGroups"/>).</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    Task<IReadOnlyDictionary<int, string>> GetTypeNamesAsync(int typeGroup, CancellationToken cancellationToken);

    /// <summary>Namen aller Standorte der Bereiche, auch gelöschter: Id → Name.</summary>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    Task<IReadOnlyDictionary<Guid, string>> GetLocationNamesAsync(CancellationToken cancellationToken);
}

/// <summary>
/// Ersatz-Umsetzung (M-5): leere Verzeichnisse. Die Listen zeigen dann «Bewilligung n» statt des
/// Namens, «Ausfall» ohne Art und keinen Standort.
/// </summary>
public sealed class UnavailableDispositionPrintLookups : IDispositionPrintLookups
{
    private static readonly IReadOnlyDictionary<int, string> _noTypes = new Dictionary<int, string>();
    private static readonly IReadOnlyDictionary<Guid, string> _noLocations = new Dictionary<Guid, string>();

    /// <inheritdoc />
    public bool IsAvailable => false;

    /// <inheritdoc />
    public Task<IReadOnlyDictionary<int, string>> GetTypeNamesAsync(int typeGroup, CancellationToken cancellationToken) =>
        Task.FromResult(_noTypes);

    /// <inheritdoc />
    public Task<IReadOnlyDictionary<Guid, string>> GetLocationNamesAsync(CancellationToken cancellationToken) =>
        Task.FromResult(_noLocations);
}
