using Helios.Modules.Employee.Domain.Employees;
using Helios.Modules.Employee.Domain.Functions;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Helios.Modules.Employee.Infrastructure.Persistence.Employees;

internal sealed class StaffMemberConfiguration : IEntityTypeConfiguration<StaffMember>
{
    public void Configure(EntityTypeBuilder<StaffMember> builder)
    {
        builder.ToTable("staff_members");

        builder.HasKey(member => member.Id);
        builder.Property(member => member.Id).IsGuidId();
        builder.Property(member => member.Version).IsRowVersionToken();

        // Zähler der Änderungen am Aggregat: Er schreibt die Zeile des Mitarbeiters auch dann, wenn
        // sich nur ein Führerschein, eine Bewilligung oder eine Qualifikation ändert, und wechselt
        // so die Versionsmarke (xmin).
        builder.Property(member => member.Revision).IsRequired();

        builder.Property(member => member.DepartmentId);
        builder.Property(member => member.EmployeeType);
        builder.Property(member => member.IsActive).IsRequired();

        builder.Property(member => member.PersonnelNumber).IsRequired();
        builder.Property(member => member.BatchId).HasMaxLength(StaffMember.TextMaxLength).IsRequired();
        builder.Property(member => member.SalutationId);
        builder.Property(member => member.Title).HasMaxLength(StaffMember.TextMaxLength).IsRequired();
        builder.Property(member => member.LastName).HasMaxLength(StaffMember.TextMaxLength).IsRequired();
        builder.Property(member => member.FirstName).HasMaxLength(StaffMember.TextMaxLength).IsRequired();
        builder.Property(member => member.ShortName).HasMaxLength(StaffMember.TextMaxLength).IsRequired();
        builder.Property(member => member.Language).HasMaxLength(StaffMember.LanguageMaxLength).IsRequired();
        builder.Property(member => member.AddressSupplement).HasMaxLength(StaffMember.TextMaxLength).IsRequired();
        builder.Property(member => member.Street1).HasMaxLength(StaffMember.TextMaxLength).IsRequired();
        builder.Property(member => member.Street2).HasMaxLength(StaffMember.TextMaxLength).IsRequired();
        builder.Property(member => member.Street3).HasMaxLength(StaffMember.TextMaxLength).IsRequired();
        builder.Property(member => member.Street4).HasMaxLength(StaffMember.TextMaxLength).IsRequired();
        builder.Property(member => member.ZipCode).HasMaxLength(StaffMember.ZipCodeMaxLength).IsRequired();
        builder.Property(member => member.City).HasMaxLength(StaffMember.TextMaxLength).IsRequired();
        builder.Property(member => member.CountryId);
        builder.Property(member => member.PhonePrivate).HasMaxLength(StaffMember.PhoneMaxLength).IsRequired();
        builder.Property(member => member.PhoneBusiness).HasMaxLength(StaffMember.PhoneMaxLength).IsRequired();
        builder.Property(member => member.Fax).HasMaxLength(StaffMember.PhoneMaxLength).IsRequired();
        builder.Property(member => member.Mobile).HasMaxLength(StaffMember.PhoneMaxLength).IsRequired();
        builder.Property(member => member.Email).HasMaxLength(StaffMember.TextMaxLength).IsRequired();
        builder.Property(member => member.Designation).HasMaxLength(StaffMember.DesignationMaxLength).IsRequired();
        builder.Property(member => member.DateOfBirth);
        builder.Property(member => member.DateOfJoining);
        builder.Property(member => member.DateOfLeaving);
        builder.Property(member => member.Remarks).HasMaxLength(StaffMember.RemarksMaxLength).IsRequired();
        builder.Property(member => member.LegacyAddressId);

        // Heikle Angaben: nur für Administratoren (die Handler setzen das durch).
        builder.Property(member => member.HasGoodConductCertificate).IsRequired().HasDefaultValue(false);
        builder.Property(member => member.SalaryType);
        builder.Property(member => member.HolidayBalance).HasPrecision(14, StaffMember.HolidayBalanceScale);

        builder.Property(member => member.CreatedBy).HasMaxLength(100).IsRequired();
        builder.Property(member => member.ModifiedBy).HasMaxLength(100);
        builder.Property(member => member.DeletedBy).HasMaxLength(100);

        builder.Ignore(member => member.DomainEvents);
        builder.Ignore(member => member.LicenseTypes);
        builder.Ignore(member => member.AllowanceTypes);
        builder.Ignore(member => member.DisplayName);

        builder.HasMany(member => member.Licenses)
            .WithOne()
            .HasForeignKey(StaffLicenseConfiguration.StaffMemberIdProperty)
            .IsRequired()
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasMany(member => member.Qualifications)
            .WithOne()
            .HasForeignKey(StaffQualificationConfiguration.StaffMemberIdProperty)
            .IsRequired()
            .OnDelete(DeleteBehavior.Cascade);

        // Führerscheine, Bewilligungen und Qualifikationen gehören zum Aggregat und werden immer mitgeladen.
        builder.Navigation(member => member.Licenses)
            .UsePropertyAccessMode(PropertyAccessMode.Field)
            .AutoInclude();
        builder.Navigation(member => member.Qualifications)
            .UsePropertyAccessMode(PropertyAccessMode.Field)
            .AutoInclude();

        // Schlüssel des Altsystems: je Mandant eindeutig, nur für migrierte Zeilen gesetzt.
        builder.HasIndex(member => new { member.TenantId, member.LegacyId })
            .IsUnique()
            .HasFilter("legacy_id IS NOT NULL");

        // Personalnummer: unter den nicht gelöschten Mitarbeitern eindeutig, ausser 0 (keine Nummer).
        // Der Index ist nicht eindeutig: Im Altsystem kann dieselbe Nummer mehrfach vorkommen und
        // solche Zeilen werden unverändert übernommen. Neue Doppel verhindert der Handler.
        builder.HasIndex(member => new { member.TenantId, member.PersonnelNumber });

        // Auswahllisten und die Maske lesen nach Name; die Einsatzplanung nach Bereich.
        builder.HasIndex(member => new { member.TenantId, member.LastName, member.FirstName });
        builder.HasIndex(member => new { member.TenantId, member.DepartmentId });
    }
}

internal sealed class StaffLicenseConfiguration : IEntityTypeConfiguration<StaffLicense>
{
    /// <summary>Fremdschlüssel auf den Mitarbeiter; im Domänenmodell nicht als Eigenschaft sichtbar.</summary>
    public const string StaffMemberIdProperty = "StaffMemberId";

    public void Configure(EntityTypeBuilder<StaffLicense> builder)
    {
        builder.ToTable("staff_member_licenses");

        builder.HasKey(license => license.Id);
        builder.Property(license => license.Id).IsGuidId();
        builder.Property<StaffMemberId>(StaffMemberIdProperty).HasConversion(new GuidIdConverter<StaffMemberId>());

        builder.Property(license => license.Kind).IsRequired();
        builder.Property(license => license.LicenseType).IsRequired();
        builder.Property(license => license.LegacyId);

        builder.Ignore(license => license.DomainEvents);

        // Jeder Führerschein und jede Bewilligung kommt je Mitarbeiter nur einmal vor.
        builder.HasIndex(StaffMemberIdProperty, nameof(StaffLicense.Kind), nameof(StaffLicense.LicenseType)).IsUnique();
        builder.HasIndex(license => license.LegacyId).HasFilter("legacy_id IS NOT NULL");

        // Die Einsatzplanung sucht Mitarbeiter mit einem Führerschein.
        builder.HasIndex(license => new { license.Kind, license.LicenseType });
    }
}

internal sealed class StaffQualificationConfiguration : IEntityTypeConfiguration<StaffQualification>
{
    /// <summary>Fremdschlüssel auf den Mitarbeiter; im Domänenmodell nicht als Eigenschaft sichtbar.</summary>
    public const string StaffMemberIdProperty = "StaffMemberId";

    public void Configure(EntityTypeBuilder<StaffQualification> builder)
    {
        builder.ToTable("staff_member_qualifications");

        builder.HasKey(qualification => qualification.Id);
        builder.Property(qualification => qualification.Id).IsGuidId();
        builder.Property<StaffMemberId>(StaffMemberIdProperty).HasConversion(new GuidIdConverter<StaffMemberId>());

        builder.Property(qualification => qualification.FunctionId)
            .HasConversion(new GuidIdConverter<ResourceFunctionId>())
            .IsRequired();
        builder.Property(qualification => qualification.Points).IsRequired();
        builder.Property(qualification => qualification.LegacyId);

        builder.Ignore(qualification => qualification.DomainEvents);

        // Funktion, Fähigkeit oder Beurteilung: Verweis auf eine Funktion desselben Moduls.
        builder.HasOne<ResourceFunction>()
            .WithMany()
            .HasForeignKey(qualification => qualification.FunctionId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        // Jede Funktion kommt je Mitarbeiter nur einmal vor.
        builder.HasIndex(StaffMemberIdProperty, nameof(StaffQualification.FunctionId)).IsUnique();
        builder.HasIndex(qualification => qualification.LegacyId).HasFilter("legacy_id IS NOT NULL");

        // Die Einsatzplanung sucht Mitarbeiter mit einer Funktion.
        builder.HasIndex(qualification => qualification.FunctionId);
    }
}

internal sealed class StaffLeaveConfiguration : IEntityTypeConfiguration<StaffLeave>
{
    public void Configure(EntityTypeBuilder<StaffLeave> builder)
    {
        builder.ToTable("staff_member_leaves");

        builder.HasKey(leave => leave.Id);
        builder.Property(leave => leave.Id).IsGuidId();
        builder.Property(leave => leave.Version).IsRowVersionToken();

        builder.Property(leave => leave.StaffMemberId).HasConversion(new GuidIdConverter<StaffMemberId>()).IsRequired();
        builder.Property(leave => leave.Date).HasColumnName("leave_date").IsRequired();
        builder.Property(leave => leave.TimeFrom);
        builder.Property(leave => leave.TimeTo);

        // Grund der Absenz (Typ 1024): heikle Angabe, nur für Administratoren.
        builder.Property(leave => leave.LeaveReason);

        builder.Property(leave => leave.CreatedBy).HasMaxLength(100).IsRequired();
        builder.Property(leave => leave.ModifiedBy).HasMaxLength(100);
        builder.Property(leave => leave.DeletedBy).HasMaxLength(100);

        builder.Ignore(leave => leave.DomainEvents);
        builder.Ignore(leave => leave.IsWholeDay);

        // Ein gelöschter Mitarbeiter behält seine Absenzen als Historie.
        builder.HasOne<StaffMember>()
            .WithMany()
            .HasForeignKey(leave => leave.StaffMemberId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        // Schlüssel des Altsystems: je Mandant eindeutig, nur für migrierte Zeilen gesetzt.
        builder.HasIndex(leave => new { leave.TenantId, leave.LegacyId })
            .IsUnique()
            .HasFilter("legacy_id IS NOT NULL");

        // Die Maske liest die Absenzen eines Mitarbeiters je Jahr, die Einsatzplanung alle eines Zeitraums.
        builder.HasIndex(leave => new { leave.TenantId, leave.StaffMemberId, leave.Date });
        builder.HasIndex(leave => new { leave.TenantId, leave.Date });
    }
}
