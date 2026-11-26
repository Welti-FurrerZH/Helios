using Helios.Modules.Employee.Domain.Agencies;
using Helios.Modules.Employee.Domain.AgencyEmployees;
using Helios.Modules.Employee.Domain.Functions;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Helios.Modules.Employee.Infrastructure.Persistence.AgencyEmployees;

internal sealed class AgencyEmployeeConfiguration : IEntityTypeConfiguration<AgencyEmployee>
{
    public void Configure(EntityTypeBuilder<AgencyEmployee> builder)
    {
        builder.ToTable("agency_employees");

        builder.HasKey(employee => employee.Id);
        builder.Property(employee => employee.Id).IsGuidId();
        builder.Property(employee => employee.Version).IsRowVersionToken();

        builder.Property(employee => employee.EmployeeNumber).IsRequired();
        builder.Property(employee => employee.AgencyId).HasConversion(new GuidIdConverter<AgencyId>());
        builder.Property(employee => employee.AgencyName).HasMaxLength(AgencyEmployee.AgencyNameMaxLength).IsRequired();
        builder.Property(employee => employee.Name).HasMaxLength(AgencyEmployee.NameMaxLength).IsRequired();
        builder.Property(employee => employee.Street).HasMaxLength(AgencyEmployee.StreetMaxLength).IsRequired();
        builder.Property(employee => employee.PostalCode).HasMaxLength(AgencyEmployee.PostalCodeMaxLength).IsRequired();
        builder.Property(employee => employee.City).HasMaxLength(AgencyEmployee.CityMaxLength).IsRequired();
        builder.Property(employee => employee.PhonePrivate).HasMaxLength(AgencyEmployee.PhoneMaxLength).IsRequired();
        builder.Property(employee => employee.PhoneBusiness).HasMaxLength(AgencyEmployee.PhoneMaxLength).IsRequired();
        builder.Property(employee => employee.Remarks).HasMaxLength(AgencyEmployee.RemarksMaxLength).IsRequired();
        builder.Property(employee => employee.FunctionId).HasConversion(new GuidIdConverter<ResourceFunctionId>());
        builder.Property(employee => employee.LicenseType);
        builder.Property(employee => employee.IsActive).IsRequired();
        builder.Property(employee => employee.IsInternal).IsRequired();

        // Verweise in andere Module (Adresse: Land; Systemverwaltung: Bereich): nur die Id, ohne Fremdschlüssel.
        builder.Property(employee => employee.CountryId);
        builder.Property(employee => employee.DepartmentId);

        builder.Property(employee => employee.CreatedBy).HasMaxLength(100).IsRequired();
        builder.Property(employee => employee.ModifiedBy).HasMaxLength(100);
        builder.Property(employee => employee.DeletedBy).HasMaxLength(100);

        builder.Ignore(employee => employee.DomainEvents);

        // Agentur: Verweis auf eine Agentur desselben Moduls. Eine gelöschte Agentur bleibt als
        // Zeile bestehen (Soft Delete), der Verweis bleibt gültig.
        builder.HasOne<Agency>()
            .WithMany()
            .HasForeignKey(employee => employee.AgencyId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        // Fähigkeit: Verweis auf eine Funktion desselben Moduls.
        builder.HasOne<ResourceFunction>()
            .WithMany()
            .HasForeignKey(employee => employee.FunctionId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        // Schlüssel des Altsystems: je Mandant eindeutig, nur für migrierte Zeilen gesetzt.
        builder.HasIndex(employee => new { employee.TenantId, employee.LegacyId })
            .IsUnique()
            .HasFilter("legacy_id IS NOT NULL");

        // Die Mitarbeiter-Nummer ist je Mandant eindeutig, auch gegenüber gelöschten Mitarbeitern:
        // Rückmeldungen und Bestellungen nennen sie. 0 (keine Nummer) gibt es nur bei Altdaten.
        // Gegenüber den Agenturfahrzeugen sichert es die gemeinsame Nummernfolge
        // (agency_resource_counters).
        builder.HasIndex(employee => new { employee.TenantId, employee.EmployeeNumber })
            .IsUnique()
            .HasFilter("employee_number > 0");

        // Die Einsatzplanung liest die Agenturmitarbeiter eines Bereichs, die Bestellung die einer Agentur.
        builder.HasIndex(employee => new { employee.TenantId, employee.DepartmentId });
        builder.HasIndex(employee => new { employee.TenantId, employee.AgencyId });
    }
}

/// <summary>
/// Zeiträume der Agenturmitarbeiter: eigene Zeilen mit Mandant, Änderungsangaben, Soft Delete und
/// eigener Versionsmarke, gleich aufgebaut wie <c>agency_vehicle_periods</c>.
/// </summary>
internal sealed class AgencyEmployeePeriodConfiguration : IEntityTypeConfiguration<AgencyEmployeePeriod>
{
    public void Configure(EntityTypeBuilder<AgencyEmployeePeriod> builder)
    {
        builder.ToTable("agency_employee_periods");

        builder.HasKey(period => period.Id);
        builder.Property(period => period.Id).IsGuidId();
        builder.Property(period => period.Version).IsRowVersionToken();

        builder.Property(period => period.AgencyEmployeeId).HasConversion(new GuidIdConverter<AgencyEmployeeId>()).IsRequired();
        builder.Property(period => period.DateFrom).IsRequired();
        builder.Property(period => period.DateTo).IsRequired();
        builder.Property(period => period.LegacyId);

        builder.Property(period => period.CreatedBy).HasMaxLength(100).IsRequired();
        builder.Property(period => period.ModifiedBy).HasMaxLength(100);
        builder.Property(period => period.DeletedBy).HasMaxLength(100);

        builder.Ignore(period => period.DomainEvents);
        builder.Ignore(period => period.Range);

        // Ein gelöschter Agenturmitarbeiter behält seine Zeiträume als Historie.
        builder.HasOne<AgencyEmployee>()
            .WithMany()
            .HasForeignKey(period => period.AgencyEmployeeId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        // Schlüssel des Altsystems: je Mandant eindeutig, nur für migrierte Zeilen gesetzt.
        builder.HasIndex(period => new { period.TenantId, period.LegacyId })
            .IsUnique()
            .HasFilter("legacy_id IS NOT NULL");

        // Die Maske liest die Zeiträume eines Mitarbeiters, die Einsatzplanung alle, die einen Tag decken.
        builder.HasIndex(period => new { period.TenantId, period.AgencyEmployeeId, period.DateFrom });
        builder.HasIndex(period => new { period.TenantId, period.DateFrom, period.DateTo });
    }
}
