using Helios.Shared.Domain.Primitives;

namespace Helios.Shared.Application.Abstractions;

/// <summary>
/// Sammelmeldung eines Laufs von <see cref="IBackgroundRunner"/>: Die Arbeit ist für einzelne
/// Mandanten gescheitert, für die übrigen ist sie gelaufen.
/// </summary>
/// <remarks>
/// Die Meldung nennt nur Dienst und Anzahlen. Die ursprünglichen Ausnahmen stehen bewusst nicht
/// in <see cref="Exception.InnerException"/>, sondern nur in <see cref="Failures"/>: Ihre
/// Meldungen können Inhalte tragen, und wer die Sammelmeldung protokolliert, soll sie nicht
/// unbemerkt mitschreiben.
/// </remarks>
public sealed class BackgroundJobFailedException : Exception
{
    /// <summary>Erzeugt die Sammelmeldung.</summary>
    /// <param name="jobName">Name des Dienstes.</param>
    /// <param name="tenantCount">Anzahl der bearbeiteten Mandanten.</param>
    /// <param name="failures">Die gescheiterten Mandanten, mindestens einer.</param>
    public BackgroundJobFailedException(string jobName, int tenantCount, IReadOnlyList<BackgroundTenantFailure> failures)
        : base($"Der Hintergrunddienst «{jobName}» ist für {failures?.Count ?? 0} von {tenantCount} Mandanten gescheitert.")
    {
        ArgumentNullException.ThrowIfNull(failures);
        JobName = jobName;
        TenantCount = tenantCount;
        Failures = failures;
    }

    /// <summary>Name des Dienstes.</summary>
    public string JobName { get; }

    /// <summary>Anzahl der bearbeiteten Mandanten.</summary>
    public int TenantCount { get; }

    /// <summary>Die gescheiterten Mandanten in der Reihenfolge der Bearbeitung.</summary>
    public IReadOnlyList<BackgroundTenantFailure> Failures { get; }
}

/// <summary>Ein Mandant, für den die Arbeit eines Hintergrunddienstes gescheitert ist.</summary>
/// <param name="TenantId">Der Mandant.</param>
/// <param name="ErrorType">Voller Name des Ausnahmetyps; die Meldung der Ausnahme fehlt hier, weil sie Inhalte tragen kann.</param>
/// <param name="Exception">Die ursprüngliche Ausnahme, nur zur gezielten Untersuchung.</param>
public sealed record BackgroundTenantFailure(TenantId TenantId, string ErrorType, Exception Exception)
{
    /// <summary>Mandant und Ausnahmetyp, ohne die Meldung der Ausnahme.</summary>
    /// <returns>Die Beschreibung ohne Inhalte.</returns>
    public override string ToString() => $"{TenantId}: {ErrorType}";
}
