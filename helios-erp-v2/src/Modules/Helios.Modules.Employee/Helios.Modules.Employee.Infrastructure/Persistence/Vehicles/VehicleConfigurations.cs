using Helios.Modules.Employee.Domain.Functions;
using Helios.Modules.Employee.Domain.Vehicles;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Helios.Modules.Employee.Infrastructure.Persistence.Vehicles;

internal sealed class VehicleConfiguration : IEntityTypeConfiguration<Vehicle>
{
    /// <summary>Masse: zwei Nachkommastellen (Altsystem <c>decimal(10,2)</c> und <c>decimal(18,2)</c>).</summary>
    private const int MeasurePrecision = 12;

    public void Configure(EntityTypeBuilder<Vehicle> builder)
    {
        builder.ToTable("vehicles");

        builder.HasKey(vehicle => vehicle.Id);
        builder.Property(vehicle => vehicle.Id).IsGuidId();
        builder.Property(vehicle => vehicle.Version).IsRowVersionToken();

        // Zähler der Änderungen am Aggregat: Er schreibt die Zeile des Fahrzeugs auch dann, wenn sich
        // nur ein verlangter Führerschein ändert, und wechselt so die Versionsmarke (xmin).
        builder.Property(vehicle => vehicle.Revision).IsRequired();

        builder.Property(vehicle => vehicle.VehicleNumber).IsRequired();
        builder.Property(vehicle => vehicle.IdentityNumber).HasMaxLength(Vehicle.IdentityNumberMaxLength).IsRequired();
        builder.Property(vehicle => vehicle.Description).HasMaxLength(Vehicle.DescriptionMaxLength).IsRequired();
        builder.Property(vehicle => vehicle.VehicleSetup).HasMaxLength(Vehicle.TextMaxLength).IsRequired();
        builder.Property(vehicle => vehicle.IsActive).IsRequired();
        builder.Property(vehicle => vehicle.DepartmentId);
        builder.Property(vehicle => vehicle.FunctionId).HasConversion(new GuidIdConverter<ResourceFunctionId>());
        builder.Property(vehicle => vehicle.DriverEmployeeId);
        builder.Property(vehicle => vehicle.DeputyDriverEmployeeId);
        builder.Property(vehicle => vehicle.DriverEmployeeLegacyId);
        builder.Property(vehicle => vehicle.DeputyDriverEmployeeLegacyId);
        builder.Property(vehicle => vehicle.DefaultTrailerId).HasConversion(new GuidIdConverter<VehicleId>());
        builder.Property(vehicle => vehicle.Insurance).HasMaxLength(Vehicle.InsuranceMaxLength).IsRequired();
        builder.Property(vehicle => vehicle.LicensePlate).HasMaxLength(Vehicle.LicensePlateMaxLength).IsRequired();
        builder.Property(vehicle => vehicle.Mileage).HasPrecision(MeasurePrecision, Vehicle.MeasureDecimals);
        builder.Property(vehicle => vehicle.PurchaseDate);
        builder.Property(vehicle => vehicle.InspectionDate);
        builder.Property(vehicle => vehicle.Remarks).HasMaxLength(Vehicle.RemarksMaxLength).IsRequired();

        builder.Property(vehicle => vehicle.Seats).HasMaxLength(Vehicle.TextMaxLength).IsRequired();
        builder.Property(vehicle => vehicle.HorsePower).HasPrecision(MeasurePrecision, Vehicle.MeasureDecimals);
        builder.Property(vehicle => vehicle.EmissionStandard).HasMaxLength(Vehicle.TextMaxLength).IsRequired();
        builder.Property(vehicle => vehicle.Suspension).HasMaxLength(Vehicle.TextMaxLength).IsRequired();
        builder.Property(vehicle => vehicle.TareWeight).HasPrecision(MeasurePrecision, Vehicle.MeasureDecimals);
        builder.Property(vehicle => vehicle.Payload).HasMaxLength(Vehicle.TextMaxLength).IsRequired();
        builder.Property(vehicle => vehicle.TotalWeight).HasPrecision(MeasurePrecision, Vehicle.MeasureDecimals);
        builder.Property(vehicle => vehicle.TrailerLoad).HasMaxLength(Vehicle.TextMaxLength).IsRequired();
        builder.Property(vehicle => vehicle.TrainWeight).HasPrecision(MeasurePrecision, Vehicle.MeasureDecimals);
        builder.Property(vehicle => vehicle.ExternalLength).HasPrecision(MeasurePrecision, Vehicle.MeasureDecimals);
        builder.Property(vehicle => vehicle.ExternalWidth).HasPrecision(MeasurePrecision, Vehicle.MeasureDecimals);
        builder.Property(vehicle => vehicle.ExternalHeight).HasPrecision(MeasurePrecision, Vehicle.MeasureDecimals);
        builder.Property(vehicle => vehicle.InternalLength).HasPrecision(MeasurePrecision, Vehicle.MeasureDecimals);
        builder.Property(vehicle => vehicle.InternalWidth).HasPrecision(MeasurePrecision, Vehicle.MeasureDecimals);
        builder.Property(vehicle => vehicle.InternalHeight).HasPrecision(MeasurePrecision, Vehicle.MeasureDecimals);
        builder.Property(vehicle => vehicle.Volume).HasPrecision(MeasurePrecision, Vehicle.MeasureDecimals);
        builder.Property(vehicle => vehicle.HatchbackHeight).HasPrecision(MeasurePrecision, Vehicle.MeasureDecimals);
        builder.Property(vehicle => vehicle.LiftingPlatform).HasMaxLength(Vehicle.TextMaxLength).IsRequired();
        builder.Property(vehicle => vehicle.LiftingPlateLength).HasPrecision(MeasurePrecision, Vehicle.MeasureDecimals);
        builder.Property(vehicle => vehicle.TrailerCouplingType);
        builder.Property(vehicle => vehicle.AirCoupling).HasMaxLength(Vehicle.TextMaxLength).IsRequired();
        builder.Property(vehicle => vehicle.HasTrailerPowerOutlet).IsRequired();
        builder.Property(vehicle => vehicle.SpecialEquipment).HasMaxLength(Vehicle.TextMaxLength).IsRequired();
        builder.Property(vehicle => vehicle.CompatibleTrailer).HasMaxLength(Vehicle.TextMaxLength).IsRequired();
        builder.Property(vehicle => vehicle.ChassisHeight).HasMaxLength(Vehicle.TextMaxLength).IsRequired();
        builder.Property(vehicle => vehicle.HasMotorwaySticker).IsRequired();
        builder.Property(vehicle => vehicle.PalletCount);
        builder.Property(vehicle => vehicle.ContainerCount);
        builder.Property(vehicle => vehicle.TyreFrontWinter).HasMaxLength(Vehicle.TextMaxLength).IsRequired();
        builder.Property(vehicle => vehicle.TyreFrontSummer).HasMaxLength(Vehicle.TextMaxLength).IsRequired();
        builder.Property(vehicle => vehicle.TyreRearWinter).HasMaxLength(Vehicle.TextMaxLength).IsRequired();
        builder.Property(vehicle => vehicle.TyreRearSummer).HasMaxLength(Vehicle.TextMaxLength).IsRequired();

        builder.Property(vehicle => vehicle.CreatedBy).HasMaxLength(100).IsRequired();
        builder.Property(vehicle => vehicle.ModifiedBy).HasMaxLength(100);
        builder.Property(vehicle => vehicle.DeletedBy).HasMaxLength(100);

        builder.Ignore(vehicle => vehicle.DomainEvents);
        builder.Ignore(vehicle => vehicle.LicenseTypes);
        builder.Ignore(vehicle => vehicle.DisplayName);

        // Fahrzeugtyp: Verweis auf eine Funktion desselben Moduls.
        builder.HasOne<ResourceFunction>()
            .WithMany()
            .HasForeignKey(vehicle => vehicle.FunctionId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        // Standard-Anhänger: Verweis auf ein anderes Fahrzeug derselben Tabelle.
        builder.HasOne<Vehicle>()
            .WithMany()
            .HasForeignKey(vehicle => vehicle.DefaultTrailerId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(vehicle => vehicle.Licenses)
            .WithOne()
            .HasForeignKey(VehicleLicenseConfiguration.VehicleIdProperty)
            .IsRequired()
            .OnDelete(DeleteBehavior.Cascade);

        // Die Führerscheine gehören zum Aggregat und werden immer mitgeladen.
        builder.Navigation(vehicle => vehicle.Licenses)
            .UsePropertyAccessMode(PropertyAccessMode.Field)
            .AutoInclude();

        // Schlüssel des Altsystems: je Mandant eindeutig, nur für migrierte Zeilen gesetzt.
        builder.HasIndex(vehicle => new { vehicle.TenantId, vehicle.LegacyId })
            .IsUnique()
            .HasFilter("legacy_id IS NOT NULL");

        // Auswahllisten und die Maske lesen nach Fahrzeugnummer. Der Index ist nicht eindeutig:
        // Im Altsystem kann dieselbe Nummer mehrfach vorkommen und solche Zeilen werden unverändert
        // übernommen. Neue Doppel verhindert der Handler.
        builder.HasIndex(vehicle => new { vehicle.TenantId, vehicle.VehicleNumber });

        // Die Einsatzplanung sucht Fahrzeuge eines Typs.
        builder.HasIndex(vehicle => new { vehicle.TenantId, vehicle.FunctionId });
    }
}

internal sealed class VehicleLicenseConfiguration : IEntityTypeConfiguration<VehicleLicense>
{
    /// <summary>Fremdschlüssel auf das Fahrzeug; im Domänenmodell nicht als Eigenschaft sichtbar.</summary>
    public const string VehicleIdProperty = "VehicleId";

    public void Configure(EntityTypeBuilder<VehicleLicense> builder)
    {
        builder.ToTable("vehicle_licenses");

        builder.HasKey(license => license.Id);
        builder.Property(license => license.Id).IsGuidId();
        builder.Property<VehicleId>(VehicleIdProperty).HasConversion(new GuidIdConverter<VehicleId>());

        builder.Property(license => license.LicenseType).IsRequired();
        builder.Property(license => license.LegacyId);

        builder.Ignore(license => license.DomainEvents);

        // Jede Kategorie kommt je Fahrzeug nur einmal vor.
        builder.HasIndex(VehicleIdProperty, nameof(VehicleLicense.LicenseType)).IsUnique();
        builder.HasIndex(license => license.LegacyId).HasFilter("legacy_id IS NOT NULL");
    }
}

internal sealed class VehicleLeaveConfiguration : IEntityTypeConfiguration<VehicleLeave>
{
    public void Configure(EntityTypeBuilder<VehicleLeave> builder)
    {
        builder.ToTable("vehicle_leaves");

        builder.HasKey(leave => leave.Id);
        builder.Property(leave => leave.Id).IsGuidId();
        builder.Property(leave => leave.Version).IsRowVersionToken();

        builder.Property(leave => leave.VehicleId).HasConversion(new GuidIdConverter<VehicleId>()).IsRequired();
        builder.Property(leave => leave.LeaveType).IsRequired();
        builder.Property(leave => leave.Date).HasColumnName("leave_date").IsRequired();
        builder.Property(leave => leave.TimeFrom);
        builder.Property(leave => leave.TimeTo);

        builder.Property(leave => leave.CreatedBy).HasMaxLength(100).IsRequired();
        builder.Property(leave => leave.ModifiedBy).HasMaxLength(100);
        builder.Property(leave => leave.DeletedBy).HasMaxLength(100);

        builder.Ignore(leave => leave.DomainEvents);
        builder.Ignore(leave => leave.IsWholeDay);

        // Ein gelöschtes Fahrzeug behält seine Ausfälle als Historie.
        builder.HasOne<Vehicle>()
            .WithMany()
            .HasForeignKey(leave => leave.VehicleId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        // Schlüssel des Altsystems: je Mandant eindeutig, nur für migrierte Zeilen gesetzt.
        builder.HasIndex(leave => new { leave.TenantId, leave.LegacyId })
            .IsUnique()
            .HasFilter("legacy_id IS NOT NULL");

        // Die Maske liest die Ausfälle eines Fahrzeugs je Jahr, die Einsatzplanung alle eines Zeitraums.
        builder.HasIndex(leave => new { leave.TenantId, leave.VehicleId, leave.Date });
        builder.HasIndex(leave => new { leave.TenantId, leave.Date });
    }
}
