namespace Helios.Modules.Warehouse.Domain.Wms.Tracking;

/// <summary>
/// Ergebnis einer Regel des Trackings ohne Wert: Erfolg oder Regelname und Meldung der Ablehnung. Die Domäne kennt
/// <c>FluentResults</c> nicht (Projekt ohne Paketverweis); die Form ist dieselbe (<see cref="IsSuccess"/>,
/// <see cref="IsFailed"/>), <c>WmsTrackingErrors.From</c> macht daraus den Fehler der Anwendung.
/// </summary>
public readonly record struct WmsTrackingResult
{
    private readonly string? _rule;
    private readonly string? _message;

    private WmsTrackingResult(string? rule, string? message)
    {
        _rule = rule;
        _message = message;
    }

    /// <summary><c>true</c> ohne Ablehnung.</summary>
    public bool IsSuccess => _rule is null;

    /// <summary><c>true</c> bei einer Ablehnung.</summary>
    public bool IsFailed => _rule is not null;

    /// <summary>Regelname der Ablehnung (<see cref="WmsTrackingRuleNames"/>); leer bei Erfolg.</summary>
    public string Rule => _rule ?? string.Empty;

    /// <summary>Meldung der Ablehnung; leer bei Erfolg.</summary>
    public string Message => _message ?? string.Empty;

    /// <summary>Erfolg.</summary>
    public static WmsTrackingResult Ok() => default;

    /// <summary>Ablehnung mit Regelname und Meldung.</summary>
    /// <param name="rule">Regelname.</param>
    /// <param name="message">Meldung.</param>
    public static WmsTrackingResult Fail(string rule, string message)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rule);
        ArgumentException.ThrowIfNullOrWhiteSpace(message);
        return new WmsTrackingResult(rule, message);
    }
}

/// <summary>Ergebnis einer Regel des Trackings mit Wert (siehe <see cref="WmsTrackingResult"/>).</summary>
/// <typeparam name="T">Typ des Werts.</typeparam>
public readonly record struct WmsTrackingResult<T>
{
    private readonly T? _value;
    private readonly string? _rule;
    private readonly string? _message;

    private WmsTrackingResult(T? value, string? rule, string? message)
    {
        _value = value;
        _rule = rule;
        _message = message;
    }

    /// <summary><c>true</c>, wenn ein Wert vorliegt.</summary>
    public bool IsSuccess => _rule is null;

    /// <summary><c>true</c> bei einer Ablehnung.</summary>
    public bool IsFailed => _rule is not null;

    /// <summary>Der Wert.</summary>
    /// <exception cref="InvalidOperationException">Das Ergebnis ist eine Ablehnung.</exception>
    public T Value => _rule is null ? _value! : throw new InvalidOperationException(_message);

    /// <summary>Regelname der Ablehnung (<see cref="WmsTrackingRuleNames"/>); leer bei Erfolg.</summary>
    public string Rule => _rule ?? string.Empty;

    /// <summary>Meldung der Ablehnung; leer bei Erfolg.</summary>
    public string Message => _message ?? string.Empty;

    /// <summary>Erfolg mit Wert.</summary>
    /// <param name="value">Der Wert.</param>
    public static WmsTrackingResult<T> Ok(T value) => new(value, null, null);

    /// <summary>Ablehnung mit Regelname und Meldung.</summary>
    /// <param name="rule">Regelname.</param>
    /// <param name="message">Meldung.</param>
    public static WmsTrackingResult<T> Fail(string rule, string message)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rule);
        ArgumentException.ThrowIfNullOrWhiteSpace(message);
        return new WmsTrackingResult<T>(default, rule, message);
    }

    /// <summary>Die Ablehnung ohne Wert (für <c>WmsTrackingErrors.From</c>).</summary>
    public WmsTrackingResult WithoutValue() => IsSuccess ? WmsTrackingResult.Ok() : WmsTrackingResult.Fail(Rule, Message);
}
