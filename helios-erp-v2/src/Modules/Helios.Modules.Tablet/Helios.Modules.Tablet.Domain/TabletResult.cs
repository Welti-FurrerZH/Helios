namespace Helios.Modules.Tablet.Domain;

/// <summary>
/// Ergebnis einer reinen Funktion des Moduls Tablet: der Wert oder Regelname und Meldung der
/// Ablehnung. Die Domäne kennt <c>FluentResults</c> nicht; die Form ist dieselbe
/// (<see cref="IsSuccess"/>, <see cref="IsFailed"/>, <see cref="Value"/>, <see cref="Errors"/>),
/// <c>Result.Fail(result.Errors)</c> reicht die Meldung weiter.
/// </summary>
/// <typeparam name="T">Typ des Werts.</typeparam>
public readonly record struct TabletResult<T>
{
    private readonly T? _value;
    private readonly bool _ok;
    private readonly string? _rule;
    private readonly string? _error;

    private TabletResult(T? value, bool ok, string? rule, string? error)
    {
        _value = value;
        _ok = ok;
        _rule = rule;
        _error = error;
    }

    /// <summary><c>true</c>, wenn ein Wert vorliegt.</summary>
    public bool IsSuccess => _ok;

    /// <summary><c>true</c> bei einer Ablehnung.</summary>
    public bool IsFailed => !_ok;

    /// <summary>Der Wert.</summary>
    /// <exception cref="InvalidOperationException">Das Ergebnis ist eine Ablehnung.</exception>
    public T Value => _ok ? _value! : throw new InvalidOperationException(Error);

    /// <summary>Regelname der Ablehnung (<see cref="TabletRules"/>); leer bei Erfolg.</summary>
    public string Rule => _rule ?? string.Empty;

    /// <summary>Meldung der Ablehnung ohne Inhalte der Datei; leer bei Erfolg.</summary>
    public string Error => _ok ? string.Empty : _error ?? "Das Ergebnis fehlt.";

    /// <summary>Die Meldung als Liste (leer bei Erfolg).</summary>
    public IReadOnlyList<string> Errors => _ok ? [] : [Error];

    /// <summary>Erfolg mit Wert.</summary>
    public static TabletResult<T> Ok(T value) => new(value, true, null, null);

    /// <summary>Ablehnung mit Regelname und Meldung.</summary>
    public static TabletResult<T> Fail(string rule, string error)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rule);
        ArgumentException.ThrowIfNullOrWhiteSpace(error);
        return new TabletResult<T>(default, false, rule, error);
    }
}
