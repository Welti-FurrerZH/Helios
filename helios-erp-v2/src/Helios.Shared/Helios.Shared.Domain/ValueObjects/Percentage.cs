using System.Globalization;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Shared.Domain.ValueObjects;

/// <summary>
/// Prozentsatz zwischen 0 und 100. Wird für Rabatte, Zuschläge und
/// Mehrwertsteuersätze verwendet.
/// </summary>
public sealed record Percentage : IComparable<Percentage>
{
    private Percentage(decimal value)
    {
        Value = value;
    }

    /// <summary>Der Prozentwert (0–100).</summary>
    public decimal Value { get; }

    /// <summary>Der Wert als Bruchteil (Value / 100).</summary>
    public decimal AsFraction => Value / 100m;

    /// <summary>Null Prozent.</summary>
    public static Percentage Zero { get; } = new(0m);

    /// <summary>Einhundert Prozent.</summary>
    public static Percentage OneHundred { get; } = new(100m);

    /// <summary>Schweizer Normalsatz der Mehrwertsteuer (8.1 % ab 2024).</summary>
    public static Percentage SwissVatStandard { get; } = new(8.1m);

    /// <summary>Schweizer reduzierter Mehrwertsteuersatz (2.6 % ab 2024).</summary>
    public static Percentage SwissVatReduced { get; } = new(2.6m);

    /// <summary>Schweizer Sondersatz für Beherbergung (3.8 % ab 2024).</summary>
    public static Percentage SwissVatAccommodation { get; } = new(3.8m);

    /// <summary>Erzeugt einen Prozentsatz.</summary>
    /// <param name="value">Wert zwischen 0 und 100.</param>
    /// <returns>Der Prozentsatz.</returns>
    /// <exception cref="InvalidValueObjectException">Wenn der Wert ausserhalb von 0–100 liegt.</exception>
    public static Percentage Create(decimal value)
    {
        if (value is < 0m or > 100m)
        {
            throw new InvalidValueObjectException(
                nameof(Percentage),
                $"Prozentwert muss zwischen 0 und 100 liegen (war {value.ToString(CultureInfo.InvariantCulture)}).");
        }

        return new Percentage(value);
    }

    /// <summary>Erzeugt einen Prozentsatz aus einem Bruchteil (0.081 → 8.1 %).</summary>
    /// <param name="fraction">Bruchteil zwischen 0 und 1.</param>
    /// <returns>Der Prozentsatz.</returns>
    public static Percentage FromFraction(decimal fraction) => Create(fraction * 100m);

    /// <summary>
    /// Wendet den Prozentsatz auf einen Geldbetrag an (z. B. Rabatt- oder
    /// Steuerbetrag) und rundet auf zwei Dezimalstellen.
    /// </summary>
    /// <param name="money">Der Basisbetrag.</param>
    /// <returns>Der prozentuale Anteil des Betrags.</returns>
    public Money ApplyTo(Money money)
    {
        ArgumentNullException.ThrowIfNull(money);
        return money * AsFraction;
    }

    /// <summary>Zieht den Prozentsatz von einem Betrag ab (Rabattpreis).</summary>
    /// <param name="money">Der Basisbetrag.</param>
    /// <returns>Der reduzierte Betrag.</returns>
    public Money SubtractFrom(Money money)
    {
        ArgumentNullException.ThrowIfNull(money);
        return money - ApplyTo(money);
    }

    /// <summary>Schlägt den Prozentsatz auf einen Betrag auf (Bruttopreis).</summary>
    /// <param name="money">Der Basisbetrag.</param>
    /// <returns>Der erhöhte Betrag.</returns>
    public Money AddTo(Money money)
    {
        ArgumentNullException.ThrowIfNull(money);
        return money + ApplyTo(money);
    }

    /// <summary>Berechnet den Anteil eines Werts am Ganzen als Prozentsatz.</summary>
    /// <param name="part">Der Teilwert.</param>
    /// <param name="total">Der Gesamtwert (nicht null).</param>
    /// <returns>Der Prozentsatz.</returns>
    public static Percentage Of(decimal part, decimal total)
    {
        if (total == 0m)
        {
            throw new InvalidValueObjectException(nameof(Percentage), "Der Gesamtwert darf nicht null sein.");
        }

        return Create(part / total * 100m);
    }

    /// <inheritdoc />
    public int CompareTo(Percentage? other) => other is null ? 1 : Value.CompareTo(other.Value);

    /// <inheritdoc />
    public override string ToString() =>
        string.Create(CultureInfo.InvariantCulture, $"{Value:0.##} %");
}
