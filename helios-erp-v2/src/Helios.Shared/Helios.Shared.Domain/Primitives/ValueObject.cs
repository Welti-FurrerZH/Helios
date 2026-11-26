namespace Helios.Shared.Domain.Primitives;

/// <summary>
/// Basisklasse für Value Objects, die nicht als <c>record</c> ausgedrückt werden
/// können oder sollen. Gleichheit basiert ausschliesslich auf den Komponenten
/// aus <see cref="GetEqualityComponents"/>.
/// </summary>
public abstract class ValueObject : IEquatable<ValueObject>
{
    /// <summary>
    /// Liefert die Komponenten, die für die Wertgleichheit relevant sind.
    /// Die Reihenfolge ist bedeutsam.
    /// </summary>
    /// <returns>Sequenz der Vergleichskomponenten.</returns>
    protected abstract IEnumerable<object?> GetEqualityComponents();

    /// <inheritdoc />
    public bool Equals(ValueObject? other)
    {
        if (other is null)
        {
            return false;
        }

        if (ReferenceEquals(this, other))
        {
            return true;
        }

        if (GetType() != other.GetType())
        {
            return false;
        }

        return GetEqualityComponents().SequenceEqual(other.GetEqualityComponents());
    }

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is ValueObject other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode()
    {
        var hash = default(HashCode);

        foreach (var component in GetEqualityComponents())
        {
            hash.Add(component);
        }

        return hash.ToHashCode();
    }

    /// <summary>Wertgleichheit zweier Value Objects.</summary>
    /// <param name="left">Linke Seite.</param>
    /// <param name="right">Rechte Seite.</param>
    /// <returns><c>true</c>, wenn beide Objekte wertgleich sind.</returns>
    public static bool operator ==(ValueObject? left, ValueObject? right)
    {
        if (left is null)
        {
            return right is null;
        }

        return left.Equals(right);
    }

    /// <summary>Ungleichheit zweier Value Objects.</summary>
    /// <param name="left">Linke Seite.</param>
    /// <param name="right">Rechte Seite.</param>
    /// <returns><c>true</c>, wenn die Objekte nicht wertgleich sind.</returns>
    public static bool operator !=(ValueObject? left, ValueObject? right) => !(left == right);
}
