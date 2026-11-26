namespace Helios.Shared.Domain.Primitives;

/// <summary>
/// Standard-Basisklasse für fachliche Aggregate im Helios ERP: mandantengebunden,
/// auditierbar und mit Soft Delete. Die Setter-Methoden sind ausschliesslich für
/// die Infrastruktur-Schicht (EF-Core-Interceptor) gedacht.
/// </summary>
/// <typeparam name="TId">Typ des Identifikators.</typeparam>
public abstract class AuditableEntity<TId> : AggregateRoot<TId>, IAuditable, ISoftDeletable, ITenantScoped,
    IAuditStamp, ISoftDeleteStamp, ITenantStamp
    where TId : notnull
{
    /// <summary>Erzeugt eine auditierbare Entität mit vorgegebener Identität.</summary>
    /// <param name="id">Identifikator.</param>
    protected AuditableEntity(TId id)
        : base(id)
    {
        CreatedBy = string.Empty;
    }

    /// <summary>Geschützter Konstruktor für EF Core.</summary>
    protected AuditableEntity()
    {
        CreatedBy = string.Empty;
    }

    /// <inheritdoc />
    public Guid TenantId { get; private set; }

    /// <inheritdoc />
    public DateTimeOffset CreatedAt { get; private set; }

    /// <inheritdoc />
    public string CreatedBy { get; private set; }

    /// <inheritdoc />
    public DateTimeOffset? ModifiedAt { get; private set; }

    /// <inheritdoc />
    public string? ModifiedBy { get; private set; }

    /// <inheritdoc />
    public bool IsDeleted { get; private set; }

    /// <inheritdoc />
    public DateTimeOffset? DeletedAt { get; private set; }

    /// <inheritdoc />
    public string? DeletedBy { get; private set; }

    /// <summary>
    /// NUR FÜR DIE INFRASTRUKTUR: setzt die Erstellungs-Metadaten.
    /// Darf nicht aus Domänen- oder Anwendungscode aufgerufen werden.
    /// </summary>
    /// <param name="createdAt">Zeitpunkt der Erstellung.</param>
    /// <param name="createdBy">Erstellender Benutzer.</param>
    public void SetCreated(DateTimeOffset createdAt, string createdBy)
    {
        CreatedAt = createdAt;
        CreatedBy = createdBy;
    }

    /// <summary>
    /// NUR FÜR DIE INFRASTRUKTUR: setzt die Änderungs-Metadaten.
    /// Darf nicht aus Domänen- oder Anwendungscode aufgerufen werden.
    /// </summary>
    /// <param name="modifiedAt">Zeitpunkt der Änderung.</param>
    /// <param name="modifiedBy">Ändernder Benutzer.</param>
    public void SetModified(DateTimeOffset modifiedAt, string modifiedBy)
    {
        ModifiedAt = modifiedAt;
        ModifiedBy = modifiedBy;
    }

    /// <summary>
    /// NUR FÜR DIE INFRASTRUKTUR: markiert den Datensatz als logisch gelöscht.
    /// Darf nicht aus Domänen- oder Anwendungscode aufgerufen werden.
    /// </summary>
    /// <param name="deletedAt">Zeitpunkt der Löschung.</param>
    /// <param name="deletedBy">Löschender Benutzer.</param>
    public void MarkDeleted(DateTimeOffset deletedAt, string deletedBy)
    {
        IsDeleted = true;
        DeletedAt = deletedAt;
        DeletedBy = deletedBy;
    }

    /// <summary>
    /// NUR FÜR DIE INFRASTRUKTUR: hebt eine logische Löschung wieder auf.
    /// </summary>
    public void RestoreDeleted()
    {
        IsDeleted = false;
        DeletedAt = null;
        DeletedBy = null;
    }

    /// <summary>
    /// NUR FÜR DIE INFRASTRUKTUR: ordnet den Datensatz einem Mandanten zu.
    /// Darf nicht aus Domänen- oder Anwendungscode aufgerufen werden.
    /// </summary>
    /// <param name="tenantId">Der Mandant.</param>
    public void SetTenant(Guid tenantId)
    {
        TenantId = tenantId;
    }

    /// <summary>
    /// NUR FÜR DIE INFRASTRUKTUR: ordnet den Datensatz einem Mandanten zu.
    /// </summary>
    /// <param name="tenantId">Der typisierte Mandanten-Identifikator.</param>
    public void SetTenant(TenantId tenantId)
    {
        TenantId = tenantId.Value;
    }
}
