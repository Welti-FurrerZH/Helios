using Helios.Modules.Address.Domain.Addresses;
using Helios.Modules.Address.Domain.Countries;
using Helios.Modules.Address.Domain.Salutations;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Helios.Modules.Address.Infrastructure.Persistence.Addresses;

internal sealed class AddressEntryConfiguration : IEntityTypeConfiguration<AddressEntry>
{
    public void Configure(EntityTypeBuilder<AddressEntry> builder)
    {
        builder.ToTable("addresses", table =>
            table.HasCheckConstraint("ck_addresses_number", "number >= 0"));

        builder.HasKey(address => address.Id);
        builder.Property(address => address.Id).IsGuidId();
        builder.Property(address => address.Version).IsRowVersionToken();

        builder.Property(address => address.SalutationId).HasConversion(new GuidIdConverter<SalutationId>());
        builder.Property(address => address.CountryId).HasConversion(new GuidIdConverter<CountryId>());

        builder.Property(address => address.Title).HasMaxLength(AddressEntry.TitleMaxLength).IsRequired();
        builder.Property(address => address.Name).HasMaxLength(AddressEntry.NameMaxLength).IsRequired();
        builder.Property(address => address.FirstName).HasMaxLength(AddressEntry.FirstNameMaxLength).IsRequired();
        builder.Property(address => address.ShortName).HasMaxLength(AddressEntry.ShortNameMaxLength).IsRequired();
        builder.Property(address => address.AddressLine1).HasMaxLength(AddressEntry.LineMaxLength).IsRequired();
        builder.Property(address => address.AddressLine2).HasMaxLength(AddressEntry.LineMaxLength).IsRequired();
        builder.Property(address => address.Street).HasMaxLength(AddressEntry.LineMaxLength).IsRequired();
        builder.Property(address => address.HouseNumber).HasMaxLength(AddressEntry.HouseNumberMaxLength).IsRequired();
        builder.Property(address => address.LegacyStreetLine).HasMaxLength(AddressEntry.LineMaxLength).IsRequired();
        builder.Property(address => address.PostBox).HasMaxLength(AddressEntry.LineMaxLength).IsRequired();
        builder.Property(address => address.AddressLine5).HasMaxLength(AddressEntry.LineMaxLength).IsRequired();
        builder.Property(address => address.Zip).HasMaxLength(AddressEntry.ZipMaxLength).IsRequired();
        builder.Property(address => address.City).HasMaxLength(AddressEntry.CityMaxLength).IsRequired();
        builder.Property(address => address.Language).HasMaxLength(2).IsRequired();
        builder.Property(address => address.Phone1).HasMaxLength(AddressEntry.PhoneMaxLength).IsRequired();
        builder.Property(address => address.Phone2).HasMaxLength(AddressEntry.PhoneMaxLength).IsRequired();
        builder.Property(address => address.Fax).HasMaxLength(AddressEntry.PhoneMaxLength).IsRequired();
        builder.Property(address => address.Mobile).HasMaxLength(AddressEntry.PhoneMaxLength).IsRequired();
        builder.Property(address => address.Email).HasMaxLength(AddressEntry.EmailMaxLength).IsRequired();
        builder.Property(address => address.Web).HasMaxLength(AddressEntry.WebMaxLength).IsRequired();
        builder.Property(address => address.Remarks).HasMaxLength(AddressEntry.RemarksMaxLength).IsRequired();

        // Die Filterbegriffe stehen als Liste von Ids in der Zeile (PostgreSQL uuid[]). Das
        // Altsystem führt sie als Text der Form ;12;34;.
        builder.Property(address => address.CategoryTermIds).HasColumnType("uuid[]").IsRequired();
        builder.Property(address => address.LineOfBusinessTermIds).HasColumnType("uuid[]").IsRequired();

        builder.Property(address => address.CreatedBy).HasMaxLength(100).IsRequired();
        builder.Property(address => address.ModifiedBy).HasMaxLength(100);
        builder.Property(address => address.DeletedBy).HasMaxLength(100);

        builder.Ignore(address => address.ActiveContacts);
        builder.Ignore(address => address.DisplayName);
        builder.Ignore(address => address.StreetAndNumber);
        builder.Ignore(address => address.HasStreetDifference);
        builder.Ignore(address => address.DomainEvents);

        // Anrede und Land liegen im selben Modul: echte Verweise. Gelöschte Anreden und Länder
        // bleiben als Zeilen erhalten, der Verweis bleibt gültig.
        builder.HasOne<Salutation>()
            .WithMany()
            .HasForeignKey(address => address.SalutationId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Country>()
            .WithMany()
            .HasForeignKey(address => address.CountryId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(address => address.Contacts)
            .WithOne()
            .HasForeignKey(AddressContactConfiguration.AddressIdProperty)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        // Die Kontaktpersonen gehören zum Aggregat; das Repository lädt sie mit, wo die ganze
        // Adresse gebraucht wird, nicht aber für die Liste.
        builder.Navigation(address => address.Contacts)
            .UsePropertyAccessMode(PropertyAccessMode.Field);

        // Die Adressnummer ist unter den nicht gelöschten Adressen eines Mandanten eindeutig;
        // 0 heisst «ohne Nummer» und darf mehrfach vorkommen.
        builder.HasIndex(address => new { address.TenantId, address.Number })
            .IsUnique()
            .HasFilter("is_deleted = false AND number > 0");

        // Für die Liste: sortiert nach Name und Vorname.
        builder.HasIndex(address => new { address.TenantId, address.Name, address.FirstName });

        // Schlüssel des Altsystems: je Mandant eindeutig, nur für migrierte Zeilen gesetzt.
        builder.HasIndex(address => new { address.TenantId, address.LegacyId })
            .IsUnique()
            .HasFilter("legacy_id IS NOT NULL");
    }
}

internal sealed class AddressContactConfiguration : IEntityTypeConfiguration<AddressContact>
{
    /// <summary>Fremdschlüssel auf die Adresse; im Domänenmodell nicht als Eigenschaft sichtbar.</summary>
    public const string AddressIdProperty = "AddressEntryId";

    public void Configure(EntityTypeBuilder<AddressContact> builder)
    {
        builder.ToTable("address_contacts");

        builder.HasKey(contact => contact.Id);
        builder.Property(contact => contact.Id).IsGuidId();
        builder.Property<AddressEntryId>(AddressIdProperty).HasConversion(new GuidIdConverter<AddressEntryId>());

        builder.Property(contact => contact.SalutationId).HasConversion(new GuidIdConverter<SalutationId>());

        builder.Property(contact => contact.Title).HasMaxLength(AddressContact.TitleMaxLength).IsRequired();
        builder.Property(contact => contact.Name).HasMaxLength(AddressContact.NameMaxLength).IsRequired();
        builder.Property(contact => contact.FirstName).HasMaxLength(AddressContact.FirstNameMaxLength).IsRequired();
        builder.Property(contact => contact.Phone).HasMaxLength(AddressContact.PhoneMaxLength).IsRequired();
        builder.Property(contact => contact.Mobile).HasMaxLength(AddressContact.PhoneMaxLength).IsRequired();
        builder.Property(contact => contact.Fax).HasMaxLength(AddressContact.PhoneMaxLength).IsRequired();
        builder.Property(contact => contact.Email).HasMaxLength(AddressContact.EmailMaxLength).IsRequired();
        builder.Property(contact => contact.Department).HasMaxLength(AddressContact.DepartmentMaxLength).IsRequired();
        builder.Property(contact => contact.Function).HasMaxLength(AddressContact.FunctionMaxLength).IsRequired();
        builder.Property(contact => contact.CategoryTermIds).HasColumnType("uuid[]").IsRequired();

        builder.Property(contact => contact.CreatedBy).HasMaxLength(100).IsRequired();
        builder.Property(contact => contact.ModifiedBy).HasMaxLength(100);
        builder.Property(contact => contact.DeletedBy).HasMaxLength(100);

        builder.Ignore(contact => contact.DisplayName);
        builder.Ignore(contact => contact.DomainEvents);

        builder.HasOne<Salutation>()
            .WithMany()
            .HasForeignKey(contact => contact.SalutationId)
            .OnDelete(DeleteBehavior.Restrict);

        // Bewusst kein Löschfilter (die Entität ist nicht ISoftDeletable): Gelöschte
        // Kontaktpersonen werden mit ihrer Adresse geladen, weil Dokumente auf sie verweisen.
        // Der Mandantenfilter gilt wie bei der Adresse.
        //
        // Die Kontaktnummer ist bewusst nicht eindeutig: Das Altsystem vergab sie nach einem
        // Löschen doppelt, und die Übernahme ändert sie nicht.
        builder.HasIndex(AddressIdProperty, nameof(AddressContact.Number));

        // Schlüssel des Altsystems: je Mandant eindeutig, nur für migrierte Zeilen gesetzt.
        builder.HasIndex(contact => new { contact.TenantId, contact.LegacyId })
            .IsUnique()
            .HasFilter("legacy_id IS NOT NULL");
    }
}
