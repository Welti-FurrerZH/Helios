using Helios.Modules.SystemAdmin.Domain.Companies;
using Helios.Modules.SystemAdmin.Domain.Identity;
using Helios.Shared.Domain.Primitives;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Helios.Modules.SystemAdmin.Infrastructure.Persistence;

// Hinweis zu den Fremdschlüsseln ohne Navigation (Zuordnung -> Rolle, Zuordnung -> Benutzer,
// Sitzung -> Benutzer): sie sind jeweils in der Konfiguration der Hauptseite (Rolle, Benutzer)
// hinterlegt, unmittelbar nach deren Schlüssel. So hängt das Modell nicht davon ab, in welcher
// Reihenfolge EF Core die Konfigurationen dieser Datei anwendet.

internal sealed class CompanyConfiguration : IEntityTypeConfiguration<Company>
{
    public void Configure(EntityTypeBuilder<Company> builder)
    {
        builder.ToTable("companies");

        builder.HasKey(company => company.Id);
        builder.Property(company => company.Id).IsGuidId();
        builder.Property(company => company.Version).IsRowVersionToken();

        builder.Property(company => company.Name).HasMaxLength(Company.NameMaxLength).IsRequired();

        // Die Preisliste gehört zum Modul Artikel (anderes Schema): bewusst ohne Fremdschlüssel.
        builder.Property(company => company.PriceListId);

        // Angaben der Maske «Firma». Texte sind nie NULL; leer bedeutet «nicht erfasst».
        builder.Property(company => company.Business).HasMaxLength(Company.BusinessMaxLength).IsRequired();
        builder.Property(company => company.VatNumber).HasMaxLength(Company.VatNumberMaxLength).IsRequired();
        builder.Property(company => company.QrIban).HasMaxLength(Iban.MaxLength).IsRequired();
        builder.Property(company => company.PostAccountDisplay).HasMaxLength(Company.PostAccountDisplayMaxLength).IsRequired();
        builder.Property(company => company.PaymentReferencePrefix).HasMaxLength(Company.PaymentReferencePrefixMaxLength).IsRequired();
        builder.Property(company => company.AdvertisementText).HasMaxLength(Company.AdvertisementTextMaxLength).IsRequired();
        builder.Property(company => company.RedPaperPrinter).HasMaxLength(Company.PrinterMaxLength).IsRequired();
        builder.Property(company => company.BluePaperPrinter).HasMaxLength(Company.PrinterMaxLength).IsRequired();
        builder.Property(company => company.InvoicePrinter).HasMaxLength(Company.PrinterMaxLength).IsRequired();
        builder.Property(company => company.DocumentPath).HasMaxLength(Company.PathMaxLength).IsRequired();
        builder.Property(company => company.TemplatePath).HasMaxLength(Company.PathMaxLength).IsRequired();
        builder.Property(company => company.SavePath).HasMaxLength(Company.PathMaxLength).IsRequired();
        builder.Property(company => company.ContactPerson).HasMaxLength(Company.ContactPersonMaxLength).IsRequired();
        builder.Property(company => company.Street).HasMaxLength(Company.StreetMaxLength).IsRequired();
        builder.Property(company => company.HouseNumber).HasMaxLength(Company.HouseNumberMaxLength).IsRequired();
        builder.Property(company => company.PostalCode).HasMaxLength(Company.PostalCodeMaxLength).IsRequired();
        builder.Property(company => company.City).HasMaxLength(Company.CityMaxLength).IsRequired();
        builder.Property(company => company.State).HasMaxLength(Company.StateMaxLength).IsRequired();
        builder.Property(company => company.Phone).HasMaxLength(Company.PhoneMaxLength).IsRequired();
        builder.Property(company => company.Phone2).HasMaxLength(Company.PhoneMaxLength).IsRequired();
        builder.Property(company => company.Mobile).HasMaxLength(Company.PhoneMaxLength).IsRequired();
        builder.Property(company => company.Fax).HasMaxLength(Company.PhoneMaxLength).IsRequired();
        builder.Property(company => company.Email).HasMaxLength(Company.EmailMaxLength).IsRequired();
        builder.Property(company => company.Website).HasMaxLength(Company.WebsiteMaxLength).IsRequired();

        builder.Property(company => company.CreatedBy).HasMaxLength(100).IsRequired();
        builder.Property(company => company.ModifiedBy).HasMaxLength(100);
        builder.Property(company => company.DeletedBy).HasMaxLength(100);

        builder.Ignore(company => company.DomainEvents);

        // Schlüssel des Altsystems: eindeutig, nur für migrierte Zeilen gesetzt.
        builder.HasIndex(company => company.LegacyId)
            .IsUnique()
            .HasFilter("legacy_id IS NOT NULL");
    }
}
