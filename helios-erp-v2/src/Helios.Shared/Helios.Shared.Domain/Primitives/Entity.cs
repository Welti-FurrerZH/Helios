namespace Helios.Shared.Domain.Primitives;

/// <summary>
/// Basisklasse für alle Entitäten. Identität wird ausschliesslich über
/// <see cref="Id"/> und den konkreten Laufzeit-Typ bestimmt.
/// </summary>
/// <typeparam name="TId">Typ des Identifikators (z. B. <c>Guid</c> oder ein Strongly Typed Id).</typeparam>
public abstract class Entity<TId> : IEquatable<Entity<TId>>
    where TId : notnull
{
    private readonly List<IDomainEvent> _domainEvents = [];

    /// <summary>Erzeugt eine Entität mit vorgegebener Identität.</summary>
    /// <param name="id">Identifikator der Entität.</param>
    protected Entity(TId id)
    {
        Id = id;
    }

    /// <summary>
    /// Geschützter, parameterloser Konstruktor. Wird ausschliesslich von
    /// EF Core beim Materialisieren aus der Datenbank verwendet.
    /// </summary>
    protected Entity()
    {
        Id = default!;
    }

    /// <summary>Identität der Entität.</summary>
    public TId Id { get; protected set; }

    /// <summary>
    /// Die noch nicht publizierten Domain Events dieser Entität.
    /// Werden vom EF-Interceptor nach <c>SaveChanges</c> eingesammelt.
    /// </summary>
    public IReadOnlyCollection<IDomainEvent> DomainEvents => _domainEvents.AsReadOnly();

    /// <summary>Registriert ein Domain Event zur späteren Publikation.</summary>
    /// <param name="domainEvent">Das aufzunehmende Ereignis.</param>
    protected void RaiseDomainEvent(IDomainEvent domainEvent)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        _domainEvents.Add(domainEvent);
    }

    /// <summary>Entfernt alle registrierten Domain Events.</summary>
    public void ClearDomainEvents() => _domainEvents.Clear();

    /// <inheritdoc />
    public bool Equals(Entity<TId>? other)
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

        return EqualityComparer<TId>.Default.Equals(Id, other.Id);
    }

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is Entity<TId> other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode() => HashCode.Combine(GetType(), Id);

    /// <summary>Wertgleichheit zweier Entitäten.</summary>
    /// <param name="left">Linke Seite.</param>
    /// <param name="right">Rechte Seite.</param>
    /// <returns><c>true</c>, wenn beide Entitäten identisch sind.</returns>
    public static bool operator ==(Entity<TId>? left, Entity<TId>? right)
    {
        if (left is null)
        {
            return right is null;
        }

        return left.Equals(right);
    }

    /// <summary>Ungleichheit zweier Entitäten.</summary>
    /// <param name="left">Linke Seite.</param>
    /// <param name="right">Rechte Seite.</param>
    /// <returns><c>true</c>, wenn die Entitäten nicht identisch sind.</returns>
    public static bool operator !=(Entity<TId>? left, Entity<TId>? right) => !(left == right);
}
