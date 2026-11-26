using Helios.Modules.Disposition.Application.Common.Ports;

namespace Helios.Modules.Disposition.Application.Common;

/// <summary>Wirkung eines Konflikts beim Zuteilen (R-24; Reg. C-055).</summary>
public enum DispositionConflictPolicy
{
    /// <summary>Warnen; mit Bestätigung («trotzdem zuteilen») wird gespeichert. Vorgabe.</summary>
    Warn = 0,

    /// <summary>Ablehnen; eine Bestätigung hilft nicht.</summary>
    Block = 1,
}

/// <summary>
/// Zwei gekoppelte Dispositionsbereiche (Reg. C-057), je mit ihrem Schlüssel im Altsystem
/// (<c>intCompDepID</c>, <c>DispoDepartment.LegacyId</c>). Die Bereichsnummer taugt dafür nicht: Sie
/// ist der Nummernkreis der Aufträge, und mehrere Bereiche können dieselbe tragen.
/// </summary>
/// <param name="First">Alter Schlüssel des einen Bereichs.</param>
/// <param name="Second">Alter Schlüssel des anderen Bereichs.</param>
public sealed record DispositionDepartmentPair(int First, int Second);

/// <summary>
/// Einstellungen der Disposition aus dem Abschnitt <c>Helios:Disposition</c> (Entwurf 8.2). Das
/// Modul trägt die Vorgaben ein (<c>services.TryAddSingleton(new DispositionOptions())</c>); der
/// Host ersetzt sie durch die gelesenen Werte (<c>DispositionConfiguration.Read</c>).
/// </summary>
/// <example>
/// <code>
/// "Helios": { "Disposition": {
///   "PartnerDepartments": [ [ 4, 58 ] ],
///   "ConflictPolicy": "Warn",
///   "DefaultStartTime": "07:00",
///   "DefaultStopTime": "18:00",
///   "UntimedLimit": 500 } }
/// </code>
/// </example>
public sealed record DispositionOptions
{
    /// <summary>Name des Konfigurationsabschnitts.</summary>
    public const string SectionName = "Helios:Disposition";

    /// <summary>Grösste zulässige Grenze der Liste ohne Zeit.</summary>
    public const int UntimedLimitMax = 5000;

    /// <summary>
    /// Gekoppelte Bereiche: Die Ressourcen des einen erscheinen in der Tafel des anderen als Gruppe
    /// «Partnerbereich» (Original: fest 4 ↔ 58). Vorgabe leer.
    /// </summary>
    public IReadOnlyList<DispositionDepartmentPair> PartnerDepartments { get; init; } = [];

    /// <summary>Wirkung der Konflikte (R-24). Vorgabe <see cref="DispositionConflictPolicy.Warn"/>.</summary>
    public DispositionConflictPolicy ConflictPolicy { get; init; } = DispositionConflictPolicy.Warn;

    /// <summary>Vorgabe «Start» im Dialog «Zeit festlegen» (Original 07:00, R-26).</summary>
    public TimeOnly DefaultStartTime { get; init; } = new(7, 0);

    /// <summary>Vorgabe «Ende» im Dialog «Zeit festlegen» (Original 18:00, R-26).</summary>
    public TimeOnly DefaultStopTime { get; init; } = new(18, 0);

    /// <summary>Höchste Anzahl Zeilen der Liste ohne Zeit (R-03). Vorgabe 500.</summary>
    public int UntimedLimit { get; init; } = 500;

    /// <summary>Die alten Schlüssel der Bereiche, die mit <paramref name="legacyId"/> gekoppelt sind (beide Richtungen), ohne Wiederholung.</summary>
    public IReadOnlyList<int> PartnerKeysOf(int legacyId) =>
        PartnerDepartments
            .Where(pair => pair.First != pair.Second && (pair.First == legacyId || pair.Second == legacyId))
            .Select(pair => pair.First == legacyId ? pair.Second : pair.First)
            .Distinct()
            .ToList();

    /// <summary>
    /// Die Ids der Partnerbereiche eines Bereichs, in der Reihenfolge der Einstellung. Ein Bereich,
    /// den die Liste nicht kennt oder der keinen alten Schlüssel trägt, hat keine Partner; gelöschte
    /// Bereiche sind keine Partner.
    /// </summary>
    /// <param name="departmentId">Der gewählte Bereich.</param>
    /// <param name="departments">Alle Bereiche (<see cref="IDispositionNames.GetDepartmentsAsync"/>).</param>
    public IReadOnlyList<Guid> PartnerDepartmentIds(Guid departmentId, IEnumerable<DispoDepartment> departments)
    {
        ArgumentNullException.ThrowIfNull(departments);

        var known = departments as IReadOnlyCollection<DispoDepartment> ?? departments.ToList();
        var own = known.FirstOrDefault(department => department.Id == departmentId);
        if (own?.LegacyId is not { } ownKey)
        {
            return [];
        }

        return PartnerKeysOf(ownKey)
            .SelectMany(key => known.Where(department => department.LegacyId == key && department.Id != departmentId && !department.IsDeleted))
            .Select(department => department.Id)
            .Distinct()
            .ToList();
    }
}
