namespace Helios.Shared.Domain.Primitives;

/// <summary>
/// Schreibzugriff auf die Audit-Felder einer Entität. Wird ausschliesslich von der
/// Infrastruktur (Speicher-Interceptor, Datenübernahme) verwendet.
/// </summary>
public interface IAuditStamp
{
    DateTimeOffset CreatedAt { get; }

    void SetCreated(DateTimeOffset createdAt, string createdBy);

    void SetModified(DateTimeOffset modifiedAt, string modifiedBy);
}

/// <summary>Schreibzugriff auf die Lösch-Markierung (Soft Delete) einer Entität.</summary>
public interface ISoftDeleteStamp
{
    bool IsDeleted { get; }

    void MarkDeleted(DateTimeOffset deletedAt, string deletedBy);
}

/// <summary>Schreibzugriff auf die Mandantenzuordnung einer Entität.</summary>
public interface ITenantStamp
{
    Guid TenantId { get; }

    void SetTenant(Guid tenantId);
}
