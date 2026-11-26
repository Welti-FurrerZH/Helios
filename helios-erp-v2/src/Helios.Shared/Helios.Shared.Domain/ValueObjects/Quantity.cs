using System.Globalization;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Shared.Domain.ValueObjects;

/// <summary>
/// Menge mit frei definierbarer Mengeneinheit (Stück, Kartons, Paletten,
/// Stunden usw.). Arithmetik ist nur innerhalb derselben Einheit erlaubt.
/// </summary>
public sealed record Quantity : IComparable<Quantity>
{
    /// <summary>Standard-Mengeneinheit "Stück".</summary>
    public const string PieceUnit = "Stk";

    /// <summary>Mengeneinheit "Stunde".</summary>
    public const string HourUnit = "h";

    private Quantity(decimal value, string unitOfMeasure)
    {
        Value = value;
        UnitOfMeasure = unitOfMeasure;
    }

    /// <summary>Der Mengenwert.</summary>
    public decimal Value { get; }

    /// <summary>Die Mengeneinheit.</summary>
    public string UnitOfMeasure { get; }

    /// <summary>Erzeugt eine Menge.</summary>
    /// <param name="value">Der Mengenwert (nicht negativ).</param>
    /// <param name="unitOfMeasure">Die Mengeneinheit (Pflicht).</param>
    /// <returns>Die Menge.</returns>
    /// <exception cref="InvalidValueObjectException">Bei negativem Wert oder leerer Einheit.</exception>
    public static Quantity Create(decimal value, string? unitOfMeasure)
    {
        if (value < 0m)
        {
            throw new InvalidValueObjectException(nameof(Quantity), "Eine Menge darf nicht negativ sein.");
        }

        if (string.IsNullOrWhiteSpace(unitOfMeasure))
        {
            throw new InvalidValueObjectException(nameof(Quantity), "Die Mengeneinheit darf nicht leer sein.");
        }

        return new Quantity(value, unitOfMeasure.Trim());
    }

    /// <summary>Erzeugt eine Stückzahl.</summary>
    /// <param name="value">Anzahl Stück.</param>
    /// <returns>Die Menge.</returns>
    public static Quantity Pieces(decimal value) => Create(value, PieceUnit);

    /// <summary>Erzeugt eine Stundenmenge.</summary>
    /// <param name="value">Anzahl Stunden.</param>
    /// <returns>Die Menge.</returns>
    public static Quantity Hours(decimal value) => Create(value, HourUnit);

    /// <summary>Erzeugt eine Nullmenge in der angegebenen Einheit.</summary>
    /// <param name="unitOfMeasure">Die Mengeneinheit.</param>
    /// <returns>Die Nullmenge.</returns>
    public static Quantity Zero(string unitOfMeasure) => Create(0m, unitOfMeasure);

    /// <summary>Addiert zwei Mengen derselben Einheit.</summary>
    /// <param name="left">Linker Operand.</param>
    /// <param name="right">Rechter Operand.</param>
    /// <returns>Die Summe.</returns>
    /// <exception cref="InvalidValueObjectException">Bei unterschiedlichen Einheiten.</exception>
    public static Quantity operator +(Quantity left, Quantity right)
    {
        ArgumentNullException.ThrowIfNull(left);
        ArgumentNullException.ThrowIfNull(right);
        EnsureSameUnit(left, right);

        return new Quantity(left.Value + right.Value, left.UnitOfMeasure);
    }

    /// <summary>Subtrahiert zwei Mengen derselben Einheit.</summary>
    /// <param name="left">Linker Operand.</param>
    /// <param name="right">Rechter Operand.</param>
    /// <returns>Die Differenz.</returns>
    /// <exception cref="InvalidValueObjectException">
    /// Bei unterschiedlichen Einheiten oder negativem Ergebnis.
    /// </exception>
    public static Quantity operator -(Quantity left, Quantity right)
    {
        ArgumentNullException.ThrowIfNull(left);
        ArgumentNullException.ThrowIfNull(right);
        EnsureSameUnit(left, right);

        return Create(left.Value - right.Value, left.UnitOfMeasure);
    }

    /// <summary>Multipliziert eine Menge mit einem Faktor.</summary>
    /// <param name="quantity">Die Menge.</param>
    /// <param name="factor">Der Faktor.</param>
    /// <returns>Das Produkt.</returns>
    public static Quantity operator *(Quantity quantity, decimal factor)
    {
        ArgumentNullException.ThrowIfNull(quantity);
        return Create(quantity.Value * factor, quantity.UnitOfMeasure);
    }

    /// <summary>Multipliziert die Menge mit einem Einzelpreis.</summary>
    /// <param name="unitPrice">Der Einzelpreis.</param>
    /// <returns>Der Gesamtbetrag.</returns>
    public Money MultiplyBy(Money unitPrice)
    {
        ArgumentNullException.ThrowIfNull(unitPrice);
        return unitPrice * Value;
    }

    /// <inheritdoc />
    public int CompareTo(Quantity? other)
    {
        if (other is null)
        {
            return 1;
        }

        EnsureSameUnit(this, other);
        return Value.CompareTo(other.Value);
    }

    /// <inheritdoc />
    public override string ToString() =>
        string.Create(CultureInfo.InvariantCulture, $"{Value:0.###} {UnitOfMeasure}");

    private static void EnsureSameUnit(Quantity left, Quantity right)
    {
        if (!string.Equals(left.UnitOfMeasure, right.UnitOfMeasure, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidValueObjectException(
                nameof(Quantity),
                $"Mengen unterschiedlicher Einheiten können nicht verrechnet werden ('{left.UnitOfMeasure}' vs. '{right.UnitOfMeasure}').");
        }
    }
}
