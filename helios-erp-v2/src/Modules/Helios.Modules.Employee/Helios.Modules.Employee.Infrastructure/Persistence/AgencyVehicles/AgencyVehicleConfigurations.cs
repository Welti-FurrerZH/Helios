using Helios.Modules.Employee.Domain.Agencies;
using Helios.Modules.Employee.Domain.AgencyVehicles;
using Helios.Modules.Employee.Domain.Functions;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Helios.Modules.Employee.Infrastructure.Persistence.AgencyVehicles;

internal sealed class AgencyVehicleConfiguration : IEntityTypeConfiguration<AgencyVehicle>
{
    public void Configure(EntityTypeBuilder<AgencyVehicle> builder)
    {
        builder.ToTable("agency_vehicles");

        builder.HasKey(vehicle => vehicle.Id);
        builder.Property(vehicle => vehicle.Id).IsGuidId();
        builder.Property(vehicle => vehicle.Version).IsRowVersionToken();

        builder.Property(vehicle => vehicle.Number).IsRequired();
        builder.Property(vehicle => vehicle.Name).HasMaxLength(AgencyVehicle.NameMaxLength).IsRequired();
        builder.Property(vehicle => vehicle.AgencyId).HasConversion(new GuidIdConverter<AgencyId>());
        builder.Property(vehicle => vehicle.AgencyName).HasMaxLength(AgencyVehicle.AgencyNameMaxLength).IsRequired();
        builder.Property(vehicle => vehicle.FunctionId).HasConversion(new GuidIdConverter<ResourceFunctionId>());
        builder.Property(vehicle => vehicle.LicenseType);
        builder.Property(vehicle => vehicle.IsActive).IsRequired();
        builder.Property(vehicle => vehicle.IsInternal).IsRequired();

        // Verweis in die Systemverwaltung (Bereich): nur die Id, ohne Fremdschlüssel.
        builder.Property(vehicle => vehicle.DepartmentId);

        builder.Property(vehicle => vehicle.CreatedBy).HasMaxLength(100).IsRequired();
        builder.Property(vehicle => vehicle.ModifiedBy).HasMaxLength(100);
        builder.Property(vehicle => vehicle.DeletedBy).HasMaxLength(100);

        builder.Ignore(vehicle => vehicle.DomainEvents);
        builder.Ignore(vehicle => vehicle.DisplayName);

        // Agentur: Verweis auf eine Agentur desselben Moduls. Agenturen werden nur als gelöscht
        // markiert; der Verweis bleibt dann stehen.
        builder.HasOne<Agency>()
            .WithMany()
            .HasForeignKey(vehicle => vehicle.AgencyId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        // Fahrzeugtyp: Verweis auf eine Funktion desselben Moduls.
        builder.HasOne<ResourceFunction>()
            .WithMany()
            .HasForeignKey(vehicle => vehicle.FunctionId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        // Schlüssel des Altsystems: je Mandant eindeutig, nur für migrierte Zeilen gesetzt.
        builder.HasIndex(vehicle => new { vehicle.TenantId, vehicle.LegacyId })
            .IsUnique()
            .HasFilter("legacy_id IS NOT NULL");

        // Die Nummer ist unter den nicht gelöschten Agenturfahrzeugen eindeutig. Gegenüber den
        // Agenturmitarbeitern sichert es die gemeinsame Nummernfolge (agency_resource_counters).
        builder.HasIndex(vehicle => new { vehicle.TenantId, vehicle.Number })
            .IsUnique()
            .HasFilter("is_deleted = false");

        // «Agentur Bestellung» sucht die Fahrzeuge einer Agentur, die Einsatzplanung die eines Typs.
        builder.HasIndex(vehicle => new { vehicle.TenantId, vehicle.AgencyId });
        builder.HasIndex(vehicle => new { vehicle.TenantId, vehicle.FunctionId });
    }
}

internal sealed class AgencyVehiclePeriodConfiguration : IEntityTypeConfiguration<AgencyVehiclePeriod>
{
    public void Configure(EntityTypeBuilder<AgencyVehiclePeriod> builder)
    {
        builder.ToTable("agency_vehicle_periods");

        builder.HasKey(period => period.Id);
        builder.Property(period => period.Id).IsGuidId();
        builder.Property(period => period.Version).IsRowVersionToken();

        builder.Property(period => period.AgencyVehicleId).HasConversion(new GuidIdConverter<AgencyVehicleId>()).IsRequired();
        builder.Property(period => period.DateFrom).IsRequired();
        builder.Property(period => period.DateTo).IsRequired();

        builder.Property(period => period.CreatedBy).HasMaxLength(100).IsRequired();
        builder.Property(period => period.ModifiedBy).HasMaxLength(100);
        builder.Property(period => period.DeletedBy).HasMaxLength(100);

        builder.Ignore(period => period.DomainEvents);
        builder.Ignore(period => period.Range);

        // Ein gelöschtes Agenturfahrzeug behält seine Zeiträume als Historie.
        builder.HasOne<AgencyVehicle>()
            .WithMany()
            .HasForeignKey(period => period.AgencyVehicleId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        // Schlüssel des Altsystems: je Mandant eindeutig, nur für migrierte Zeilen gesetzt.
        builder.HasIndex(period => new { period.TenantId, period.LegacyId })
            .IsUnique()
            .HasFilter("legacy_id IS NOT NULL");

        // Die Maske liest die Zeiträume eines Fahrzeugs, die Einsatzplanung alle, die einen Tag decken.
        builder.HasIndex(period => new { period.TenantId, period.AgencyVehicleId, period.DateFrom });
        builder.HasIndex(period => new { period.TenantId, period.DateFrom, period.DateTo });
    }
}
