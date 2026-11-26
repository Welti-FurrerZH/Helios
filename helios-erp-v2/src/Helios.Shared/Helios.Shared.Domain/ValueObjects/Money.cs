using System.Globalization;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Shared.Domain.ValueObjects;

/// <summary>
/// Geldbetrag mit Währung. Beträge werden bei der Erzeugung auf zwei
/// Dezimalstellen kaufmännisch-symmetrisch gerundet (Banker's Rounding).
/// </summary>
public sealed record Money : IComparable<Money>, IComparable
{
    /// <summary>Anzahl der signifikanten Dezimalstellen.</summary>
    public const int DecimalPlaces = 2;

    private static readonly NumberFormatInfo SwissNumberFormat = new()
    {
        NumberDecimalSeparator = ".",
        NumberGroupSeparator = "'",
        NumberGroupSizes = [3],
        NumberNegativePattern = 1,
    };

    private Money(decimal amount, Currency currency)
    {
        Currency = currency;
        Amount = decimal.Round(amount, DecimalPlaces, MidpointRounding.ToEven);
    }

    /// <summary>Der gerundete Betrag.</summary>
    public decimal Amount { get; }

    /// <summary>Die Währung des Betrags.</summary>
    public Currency Currency { get; }

    /// <summary>Gibt an, ob der Betrag null ist.</summary>
    public bool IsZero => Amount == 0m;

    /// <summary>Gibt an, ob der Betrag positiv ist.</summary>
    public bool IsPositive => Amount > 0m;

    /// <summary>Gibt an, ob der Betrag negativ ist.</summary>
    public bool IsNegative => Amount < 0m;

    /// <summary>Erzeugt einen Betrag in Schweizer Franken.</summary>
    /// <param name="amount">Der Betrag.</param>
    /// <returns>Der Geldbetrag in CHF.</returns>
    public static Money Chf(decimal amount) => new(amount, Currency.CHF);

    /// <summary>Erzeugt einen Nullbetrag in der angegebenen Währung.</summary>
    /// <param name="currency">Die Währung.</param>
    /// <returns>Der Nullbetrag.</returns>
    public static Money Zero(Currency currency)
    {
        ArgumentNullException.ThrowIfNull(currency);
        return new Money(0m, currency);
    }

    /// <summary>Erzeugt einen Betrag in beliebiger Währung.</summary>
    /// <param name="amount">Der Betrag.</param>
    /// <param name="currency">Die Währung.</param>
    /// <returns>Der Geldbetrag.</returns>
    public static Money Of(decimal amount, Currency currency)
    {
        ArgumentNullException.ThrowIfNull(currency);
        return new Money(amount, currency);
    }

    /// <summary>Erzeugt einen Betrag anhand eines ISO-4217-Codes.</summary>
    /// <param name="amount">Der Betrag.</param>
    /// <param name="currencyCode">Der ISO-4217-Code.</param>
    /// <returns>Der Geldbetrag.</returns>
    public static Money Of(decimal amount, string currencyCode) =>
        new(amount, Currency.FromCode(currencyCode));

    /// <summary>
    /// Rundet den Betrag auf die nächsten fünf Rappen (Schweizer Bargeldrundung).
    /// Halbe Schritte werden von der Null weg gerundet.
    /// </summary>
    /// <returns>Ein neuer Geldbetrag, gerundet auf 0.05.</returns>
    public Money RoundToNearestFiveRappen()
    {
        var rounded = decimal.Round(Amount * 20m, 0, MidpointRounding.AwayFromZero) / 20m;
        return new Money(rounded, Currency);
    }

    /// <summary>Liefert den Absolutbetrag.</summary>
    /// <returns>Der Betrag ohne Vorzeichen.</returns>
    public Money Abs() => new(Math.Abs(Amount), Currency);

    /// <summary>Addiert einen Betrag derselben Währung.</summary>
    /// <param name="other">Der zu addierende Betrag.</param>
    /// <returns>Die Summe.</returns>
    public Money Add(Money other) => this + other;

    /// <summary>Subtrahiert einen Betrag derselben Währung.</summary>
    /// <param name="other">Der zu subtrahierende Betrag.</param>
    /// <returns>Die Differenz.</returns>
    public Money Subtract(Money other) => this - other;

    /// <summary>Multipliziert den Betrag mit einem Faktor.</summary>
    /// <param name="factor">Der Faktor.</param>
    /// <returns>Das Produkt.</returns>
    public Money Multiply(decimal factor) => this * factor;

    /// <summary>Summiert eine Sequenz von Beträgen derselben Währung.</summary>
    /// <param name="amounts">Die zu summierenden Beträge.</param>
    /// <param name="currency">Währung des Ergebnisses (auch bei leerer Sequenz).</param>
    /// <returns>Die Summe.</returns>
    public static Money Sum(IEnumerable<Money> amounts, Currency currency)
    {
        ArgumentNullException.ThrowIfNull(amounts);
        ArgumentNullException.ThrowIfNull(currency);

        return amounts.Aggregate(Zero(currency), static (accumulated, next) => accumulated + next);
    }

    /// <summary>Addition zweier Beträge gleicher Währung.</summary>
    /// <param name="left">Linker Operand.</param>
    /// <param name="right">Rechter Operand.</param>
    /// <returns>Die Summe.</returns>
    /// <exception cref="CurrencyMismatchException">Bei unterschiedlichen Währungen.</exception>
    public static Money operator +(Money left, Money right)
    {
        ArgumentNullException.ThrowIfNull(left);
        ArgumentNullException.ThrowIfNull(right);
        EnsureSameCurrency(left, right);

        return new Money(left.Amount + right.Amount, left.Currency);
    }

    /// <summary>Subtraktion zweier Beträge gleicher Währung.</summary>
    /// <param name="left">Linker Operand.</param>
    /// <param name="right">Rechter Operand.</param>
    /// <returns>Die Differenz.</returns>
    /// <exception cref="CurrencyMismatchException">Bei unterschiedlichen Währungen.</exception>
    public static Money operator -(Money left, Money right)
    {
        ArgumentNullException.ThrowIfNull(left);
        ArgumentNullException.ThrowIfNull(right);
        EnsureSameCurrency(left, right);

        return new Money(left.Amount - right.Amount, left.Currency);
    }

    /// <summary>Multiplikation mit einem Faktor.</summary>
    /// <param name="money">Der Betrag.</param>
    /// <param name="factor">Der Faktor.</param>
    /// <returns>Das Produkt.</returns>
    public static Money operator *(Money money, decimal factor)
    {
        ArgumentNullException.ThrowIfNull(money);
        return new Money(money.Amount * factor, money.Currency);
    }

    /// <summary>Multiplikation mit einem Faktor.</summary>
    /// <param name="factor">Der Faktor.</param>
    /// <param name="money">Der Betrag.</param>
    /// <returns>Das Produkt.</returns>
    public static Money operator *(decimal factor, Money money) => money * factor;

    /// <summary>Division durch einen Divisor.</summary>
    /// <param name="money">Der Betrag.</param>
    /// <param name="divisor">Der Divisor.</param>
    /// <returns>Der Quotient.</returns>
    public static Money operator /(Money money, decimal divisor)
    {
        ArgumentNullException.ThrowIfNull(money);

        if (divisor == 0m)
        {
            throw new DivideByZeroException("Ein Geldbetrag kann nicht durch null geteilt werden.");
        }

        return new Money(money.Amount / divisor, money.Currency);
    }

    /// <summary>Vorzeichenumkehr.</summary>
    /// <param name="money">Der Betrag.</param>
    /// <returns>Der negierte Betrag.</returns>
    public static Money operator -(Money money)
    {
        ArgumentNullException.ThrowIfNull(money);
        return new Money(-money.Amount, money.Currency);
    }

    /// <summary>Kleiner-als-Vergleich.</summary>
    /// <param name="left">Linker Operand.</param>
    /// <param name="right">Rechter Operand.</param>
    /// <returns><c>true</c>, wenn links kleiner ist.</returns>
    public static bool operator <(Money left, Money right) => Compare(left, right) < 0;

    /// <summary>Grösser-als-Vergleich.</summary>
    /// <param name="left">Linker Operand.</param>
    /// <param name="right">Rechter Operand.</param>
    /// <returns><c>true</c>, wenn links grösser ist.</returns>
    public static bool operator >(Money left, Money right) => Compare(left, right) > 0;

    /// <summary>Kleiner-oder-gleich-Vergleich.</summary>
    /// <param name="left">Linker Operand.</param>
    /// <param name="right">Rechter Operand.</param>
    /// <returns><c>true</c>, wenn links kleiner oder gleich ist.</returns>
    public static bool operator <=(Money left, Money right) => Compare(left, right) <= 0;

    /// <summary>Grösser-oder-gleich-Vergleich.</summary>
    /// <param name="left">Linker Operand.</param>
    /// <param name="right">Rechter Operand.</param>
    /// <returns><c>true</c>, wenn links grösser oder gleich ist.</returns>
    public static bool operator >=(Money left, Money right) => Compare(left, right) >= 0;

    /// <inheritdoc />
    public int CompareTo(Money? other)
    {
        if (other is null)
        {
            return 1;
        }

        EnsureSameCurrency(this, other);
        return Amount.CompareTo(other.Amount);
    }

    /// <inheritdoc />
    public int CompareTo(object? obj)
    {
        if (obj is null)
        {
            return 1;
        }

        if (obj is not Money other)
        {
            throw new ArgumentException($"Vergleich mit '{obj.GetType().Name}' ist nicht möglich.", nameof(obj));
        }

        return CompareTo(other);
    }

    /// <summary>
    /// Formatiert den Betrag im schweizerischen Format, z. B. <c>CHF 1'234.50</c>.
    /// </summary>
    /// <returns>Die formatierte Darstellung.</returns>
    public override string ToString() =>
        $"{Currency.Code} {Amount.ToString("N" + DecimalPlaces.ToString(CultureInfo.InvariantCulture), SwissNumberFormat)}";

    private static int Compare(Money left, Money right)
    {
        ArgumentNullException.ThrowIfNull(left);
        ArgumentNullException.ThrowIfNull(right);

        return left.CompareTo(right);
    }

    private static void EnsureSameCurrency(Money left, Money right)
    {
        if (left.Currency != right.Currency)
        {
            throw new CurrencyMismatchException(left.Currency.Code, right.Currency.Code);
        }
    }
}
