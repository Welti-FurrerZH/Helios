namespace Helios.Shared.Domain.Primitives;

/// <summary>
/// Vertrag für typisierte Identifikatoren (Strongly Typed Ids). Verhindert das
/// versehentliche Vertauschen von Ids unterschiedlicher Aggregate.
/// </summary>
/// <typeparam name="TValue">Typ des zugrunde liegenden Primitivwerts.</typeparam>
public interface IStronglyTypedId<out TValue>
    where TValue : notnull
{
    /// <summary>Der zugrunde liegende Primitivwert.</summary>
    TValue Value { get; }
}

/// <summary>
/// Vorlage für <c>Guid</c>-basierte, typisierte Identifikatoren. Konkrete Ids
/// implementieren dieses Interface als <c>readonly record struct</c> und
/// erhalten damit ein einheitliches Factory-/Parse-Protokoll.
/// </summary>
/// <typeparam name="TSelf">Der implementierende Typ (F-bounded Polymorphism).</typeparam>
public interface IGuidStronglyTypedId<TSelf> : IStronglyTypedId<Guid>
    where TSelf : struct, IGuidStronglyTypedId<TSelf>
{
    /// <summary>Der leere Identifikator (<see cref="Guid.Empty"/>).</summary>
    static abstract TSelf Empty { get; }

    /// <summary>Erzeugt einen neuen, zufälligen Identifikator.</summary>
    /// <returns>Neuer Identifikator.</returns>
    static abstract TSelf New();

    /// <summary>Erzeugt einen Identifikator aus einem bestehenden <c>Guid</c>.</summary>
    /// <param name="value">Der zugrunde liegende Wert.</param>
    /// <returns>Der typisierte Identifikator.</returns>
    static abstract TSelf From(Guid value);

    /// <summary>Parst einen Identifikator aus seiner Zeichenkettenform.</summary>
    /// <param name="value">Zeichenkette im <c>Guid</c>-Format.</param>
    /// <returns>Der typisierte Identifikator.</returns>
    static abstract TSelf Parse(string value);

    /// <summary>Versucht, einen Identifikator zu parsen.</summary>
    /// <param name="value">Zeichenkette im <c>Guid</c>-Format.</param>
    /// <param name="result">Das Ergebnis bei Erfolg, andernfalls der leere Identifikator.</param>
    /// <returns><c>true</c> bei erfolgreichem Parsen.</returns>
    static abstract bool TryParse(string? value, out TSelf result);

    /// <summary>Gibt an, ob der Identifikator leer ist.</summary>
    bool IsEmpty { get; }
}
