using Helios.Modules.Invoice.Domain.Invoices;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Helios.Modules.Invoice.Infrastructure.Persistence.Invoices;

/// <summary>Tabelle <c>invoice.invoices</c> (Entwurf 3.1, 3.5).</summary>
internal sealed class InvoiceDocumentConfiguration : IEntityTypeConfiguration<InvoiceDocument>
{
    public const string TableName = "invoices";

    /// <summary>Eindeutige Nummer je Mandant für nicht übernommene Rechnungen.</summary>
    public const string UniqueNumberIndexName = "ux_invoices_tenant_id_number";

    /// <summary>Alle Nummern je Mandant, auch übernommene: Suche und Zähler (höchste vergebene Nummer).</summary>
    public const string NumberIndexName = "ix_invoices_tenant_id_number";

    public const string UniqueNumberFilter = "number IS NOT NULL AND is_legacy = false";

    public void Configure(EntityTypeBuilder<InvoiceDocument> builder)
    {
        builder.ConfigureRow<InvoiceDocument, InvoiceDocumentId>(TableName);

        builder.ToTable(TableName, table =>
        {
            table.HasCheckConstraint("ck_invoices_number", "number IS NULL OR number > 0");
            table.HasCheckConstraint("ck_invoices_status", "status IN (35, 40, 45)");
        });

        builder.Property(invoice => invoice.Number);
        builder.Property(invoice => invoice.Kind).IsRequired();
        builder.Property(invoice => invoice.Status).IsRequired();

        // Dossier, Bereich, Sparte, Benutzer, Kunde, Adresse, Kontakt, Währung, MwSt.-Code und Bank
        // gehören anderen Modulen (andere Schemas): bewusst ohne Fremdschlüssel (Entwurf 3.5). Bei
        // übernommenen Rechnungen darf ein Pflicht-Verweis die leere Id tragen (7.4).
        builder.Property(invoice => invoice.DossierId).IsRequired();
        builder.Property(invoice => invoice.TargetDossierId);
        builder.Property(invoice => invoice.DepartmentId).IsRequired();
        builder.Property(invoice => invoice.BranchId);
        builder.Property(invoice => invoice.ResponsibleUserId).IsRequired();
        builder.Property(invoice => invoice.CustomerId).IsRequired();
        builder.Property(invoice => invoice.InvoiceAddressId);
        builder.Property(invoice => invoice.InvoiceContactId);
        builder.Property(invoice => invoice.AddressText).IsText(InvoiceValues.AddressTextMaxLength);
        builder.Property(invoice => invoice.Language).IsText(InvoiceValues.LanguageMaxLength);

        builder.Property(invoice => invoice.InvoiceDate).IsRequired();
        builder.Property(invoice => invoice.ValueDate);
        builder.Property(invoice => invoice.PeriodEndDate).IsRequired();
        builder.Property(invoice => invoice.PaymentTermNumber).IsRequired();
        builder.Property(invoice => invoice.CurrencyId).IsRequired();
        builder.Property(invoice => invoice.ExchangeRate).HasPrecision(InvoiceValues.RatePrecision, InvoiceValues.RateScale).IsRequired();
        builder.Property(invoice => invoice.VatCodeId).IsRequired();
        builder.Property(invoice => invoice.BankId).IsRequired();
        builder.Property(invoice => invoice.PaymentSlipKind).IsRequired();
        builder.Property(invoice => invoice.PaymentReferenceType).IsRequired();
        builder.Property(invoice => invoice.PaymentReference).IsText(InvoiceValues.PaymentReferenceMaxLength);

        builder.Property(invoice => invoice.DiscountPercent).IsPercent();
        builder.Property(invoice => invoice.Discount2Percent).IsPercent();
        builder.Property(invoice => invoice.Discount3Percent).IsPercent();
        builder.Property(invoice => invoice.Discount4Percent).IsPercent();

        // Formatierte Texte: Spaltentyp text, die Länge prüft die Domäne.
        builder.Property(invoice => invoice.HeaderText).IsRequired();
        builder.Property(invoice => invoice.FooterText).IsRequired();

        builder.Property(invoice => invoice.NetAmount).IsMoney();
        builder.Property(invoice => invoice.DiscountAmount).IsMoney();
        builder.Property(invoice => invoice.VatAmount).IsMoney();
        builder.Property(invoice => invoice.GrossAmount).IsMoney();
        builder.Property(invoice => invoice.AdvanceAmount).IsMoney();
        builder.Property(invoice => invoice.NetAmountForeign).IsMoney();
        builder.Property(invoice => invoice.DiscountAmountForeign).IsMoney();
        builder.Property(invoice => invoice.VatAmountForeign).IsMoney();
        builder.Property(invoice => invoice.GrossAmountForeign).IsMoney();
        builder.Property(invoice => invoice.AdvanceAmountForeign).IsMoney();
        builder.Property(invoice => invoice.RoundingDifference).IsPercent();

        builder.Property(invoice => invoice.IsSeries).IsRequired();
        builder.Property(invoice => invoice.SeriesRunId);
        builder.Property(invoice => invoice.SourceInvoiceId);
        builder.Property(invoice => invoice.FinalizedAt);
        builder.Property(invoice => invoice.FinalizedByUserId);
        builder.Property(invoice => invoice.DebtorSnapshot).IsJsonSnapshot();
        builder.Property(invoice => invoice.PaymentSnapshot).IsJsonSnapshot();
        builder.Property(invoice => invoice.LedgerExportState).IsRequired();
        builder.Property(invoice => invoice.LedgerExportedAt);
        builder.Property(invoice => invoice.IsLegacy).IsRequired();
        builder.Property(invoice => invoice.LegacyId);
        builder.Property(invoice => invoice.Revision).IsRequired();

        builder.Ignore(invoice => invoice.IsDraft);
        builder.Ignore(invoice => invoice.IsFinal);
        builder.Ignore(invoice => invoice.IsLocked);
        builder.Ignore(invoice => invoice.PayableAmount);
        builder.Ignore(invoice => invoice.PayableAmountForeign);
        builder.Ignore(invoice => invoice.ReservedOrderPositionIds);

        // Unterzeilen gehören zum Aggregat. Geladen werden sie nur auf Verlangen
        // (IInvoiceRepository.GetWithLinesAsync); eine aus der Liste entfernte Zeile wird beim Speichern
        // weich gelöscht (AuditingInterceptor).
        builder.HasMany(invoice => invoice.Lines)
            .WithOne()
            .HasForeignKey(line => line.InvoiceId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(invoice => invoice.Lines).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasMany(invoice => invoice.VatTotals)
            .WithOne()
            .HasForeignKey(total => total.InvoiceId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(invoice => invoice.VatTotals).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasMany(invoice => invoice.AdvanceDeductions)
            .WithOne()
            .HasForeignKey(deduction => deduction.InvoiceId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(invoice => invoice.AdvanceDeductions).UsePropertyAccessMode(PropertyAccessMode.Field);

        // Das Journal wird nie mit der Rechnung geladen; neue Einträge werden angefügt.
        builder.HasMany(invoice => invoice.Journal)
            .WithOne()
            .HasForeignKey(entry => entry.InvoiceId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(invoice => invoice.Journal).UsePropertyAccessMode(PropertyAccessMode.Field);

        // Der Übergabesatz (höchstens einer) wird immer mitgeladen.
        builder.HasOne(invoice => invoice.LedgerExport)
            .WithOne()
            .HasForeignKey<InvoiceLedgerExport>(export => export.InvoiceId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(invoice => invoice.LedgerExport).AutoInclude();

        // R-60: Die Nummer ist je Mandant eindeutig. Ausgenommen sind übernommene Rechnungen: Doppelte
        // Nummern der Altdaten bleiben erhalten und stehen im Bericht der Übernahme (7.4).
        builder.HasIndex(invoice => new { invoice.TenantId, invoice.Number }, UniqueNumberIndexName)
            .IsUnique()
            .HasFilter(UniqueNumberFilter);

        // Suche nach Nummer und «höchste vergebene Nummer» des Zählers, auch über übernommene.
        builder.HasIndex(invoice => new { invoice.TenantId, invoice.Number }, NumberIndexName);

        builder.HasIndex(invoice => new { invoice.TenantId, invoice.LegacyId })
            .IsUnique()
            .HasFilter(InvoiceModelBuilding.LegacyIdFilter);

        builder.HasIndex(invoice => new { invoice.TenantId, invoice.DossierId });
        builder.HasIndex(invoice => new { invoice.TenantId, invoice.CustomerId });
        builder.HasIndex(invoice => new { invoice.TenantId, invoice.Status });
        builder.HasIndex(invoice => new { invoice.TenantId, invoice.InvoiceDate });
        builder.HasIndex(invoice => new { invoice.TenantId, invoice.SeriesRunId });

        // Suche: Wer nicht Administrator ist, sucht immer in seinem Bereich (5.1); neueste Nummer zuerst.
        builder.HasIndex(invoice => new { invoice.TenantId, invoice.DepartmentId, invoice.Number });

        // Abgleich (5.10): die seit einem Zeitpunkt abgeschlossenen Rechnungen.
        builder.HasIndex(invoice => new { invoice.TenantId, invoice.FinalizedAt });

        // Gutschriften einer Rechnung (R-76).
        builder.HasIndex(invoice => new { invoice.TenantId, invoice.SourceInvoiceId });

        // Löschprüfung der Stammdaten (IsCurrencyUsed, IsBankUsed, IsVatCodeUsed).
        builder.HasIndex(invoice => new { invoice.TenantId, invoice.CurrencyId });
        builder.HasIndex(invoice => new { invoice.TenantId, invoice.BankId });
        builder.HasIndex(invoice => new { invoice.TenantId, invoice.VatCodeId });
    }
}
