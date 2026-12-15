using Helios.Modules.SystemAdmin.Domain.Identity;
using Helios.Modules.SystemAdmin.Domain.Identity.Devices;
using Helios.Shared.Domain.Primitives;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Helios.Modules.SystemAdmin.Infrastructure.Persistence;

// Hinweis zu den Fremdschlüsseln ohne Navigation (Zuordnung -> Rolle, Zuordnung -> Benutzer,
// Sitzung -> Benutzer): sie sind jeweils in der Konfiguration der Hauptseite (Rolle, Benutzer)
// hinterlegt, unmittelbar nach deren Schlüssel. So hängt das Modell nicht davon ab, in welcher
// Reihenfolge EF Core die Konfigurationen dieser Datei anwendet.

internal sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> builder)
    {
        builder.ToTable("users");

        builder.HasKey(user => user.Id);
        builder.Property(user => user.Id).IsGuidId();
        builder.Property(user => user.Version).IsRowVersionToken();

        builder.Property(user => user.UserName).HasMaxLength(User.UserNameMaxLength).IsRequired();
        builder.Property(user => user.NormalizedUserName).HasMaxLength(User.UserNameMaxLength).IsRequired();
        builder.Property(user => user.FirstName).HasMaxLength(User.NameMaxLength).IsRequired();
        builder.Property(user => user.LastName).HasMaxLength(User.NameMaxLength).IsRequired();
        builder.Property(user => user.Email).HasMaxLength(User.EmailMaxLength).IsRequired();
        builder.Property(user => user.LanguageCode).HasMaxLength(User.LanguageCodeMaxLength).IsRequired();
        builder.Property(user => user.WorkLanguageCode).HasMaxLength(User.LanguageCodeMaxLength).IsRequired();

        // Angaben der Maske «Benutzer». Texte sind nie NULL; «nicht erfasst» ist die leere Zeichenkette.
        builder.Property(user => user.Initials).HasMaxLength(User.InitialsMaxLength).IsRequired();
        builder.Property(user => user.AbacusNumber).IsRequired(false);
        builder.Property(user => user.Phone).HasMaxLength(User.PhoneMaxLength).IsRequired();
        builder.Property(user => user.Fax).HasMaxLength(User.PhoneMaxLength).IsRequired();
        builder.Property(user => user.Website).HasMaxLength(User.WebsiteMaxLength).IsRequired();
        builder.Property(user => user.Street).HasMaxLength(User.StreetMaxLength).IsRequired();
        builder.Property(user => user.PostalCode).HasMaxLength(User.PostalCodeMaxLength).IsRequired();
        builder.Property(user => user.City).HasMaxLength(User.CityMaxLength).IsRequired();
        builder.Property(user => user.JobFunction).HasMaxLength(User.JobFunctionMaxLength).IsRequired();
        builder.Property(user => user.ManagementLevel).HasMaxLength(User.ManagementLevelMaxLength).IsRequired();

        // Der Hash trägt Verfahren, Parameter und Salz in sich; seine Länge ist nicht begrenzt.
        builder.Property(user => user.PasswordHash).IsRequired(false);

        // PIN für Handgeräte (C-095): nur der Hash, wie beim Passwort.
        builder.Property(user => user.DevicePinHash).IsRequired(false);

        builder.Property(user => user.CreatedBy).HasMaxLength(100).IsRequired();
        builder.Property(user => user.ModifiedBy).HasMaxLength(100);
        builder.Property(user => user.DeletedBy).HasMaxLength(100);

        builder.Ignore(user => user.HasPassword);
        builder.Ignore(user => user.HasDevicePin);
        builder.Ignore(user => user.DisplayName);
        builder.Ignore(user => user.Flags);
        builder.Ignore(user => user.DomainEvents);

        // Zuordnungen und Sitzungen verweisen auf den Benutzer. Benutzer werden nur logisch
        // gelöscht; ein physisches Löschen mit abhängigen Zeilen ist ausgeschlossen.
        builder.HasMany<Membership>()
            .WithOne()
            .HasForeignKey(membership => membership.UserId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany<Session>()
            .WithOne()
            .HasForeignKey(session => session.UserId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        // Ein Handgerät nennt den Benutzer, der sich zuletzt angemeldet hat.
        builder.HasMany<SignInDevice>()
            .WithOne()
            .HasForeignKey(device => device.LastUserId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        // Ein Anmeldename kommt unter den nicht gelöschten Benutzern nur einmal vor.
        builder.HasIndex(user => user.NormalizedUserName)
            .IsUnique()
            .HasFilter("is_deleted = false");

        // Schlüssel des Altsystems: eindeutig, nur für migrierte Zeilen gesetzt.
        builder.HasIndex(user => user.LegacyId)
            .IsUnique()
            .HasFilter("legacy_id IS NOT NULL");

        // Anmeldung am Handgerät: der Benutzer wird über die Personal-Nr. gefunden (WR-S01).
        builder.HasIndex(user => user.AbacusNumber)
            .HasFilter("abacus_number IS NOT NULL");
    }
}
