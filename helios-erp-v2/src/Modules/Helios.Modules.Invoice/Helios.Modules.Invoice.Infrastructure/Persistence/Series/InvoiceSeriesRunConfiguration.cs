using Helios.Modules.Invoice.Domain.Series;
using Helios.Modules.Invoice.Infrastructure.Persistence.Invoices;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Helios.Modules.Invoice.Infrastructure.Persistence.Series;

/// <summary>Tabelle <c>invoice.invoice_series_runs</c> (Entwurf 3.4).</summary>
internal sealed class InvoiceSeriesRunConfiguration : IEntityTypeConfiguration<InvoiceSeriesRun>
{
    public const string TableName = "invoice_series_runs";

    /// <summary>Je Dossier und Periodenende höchstens ein offener, nicht gelöschter Lauf.</summary>
    public const string OpenRunIndexName = "ux_invoice_series_runs_open";

    public const string OpenRunFilter = "state = 0 AND is_deleted = false";

    public void Configure(EntityTypeBuilder<InvoiceSeriesRun> builder)
    {
        builder.ConfigureRow<InvoiceSeriesRun, InvoiceSeriesRunId>(TableName);

        builder.Property(run => run.DossierId).IsRequired();
        builder.Property(run => run.PeriodEndDate).IsRequired();
        builder.Property(run => run.VatCodeId).IsRequired();
        builder.Property(run => run.ResponsibleUserId).IsRequired();
        builder.Property(run => run.State).IsRequired();
        builder.Property(run => run.FinalizedAt);
        builder.Property(run => run.LegacyId);
        builder.Property(run => run.Revision).IsRequired();

        // Die Zeilen gehören zum Lauf und werden immer mitgeladen.
        builder.HasMany(run => run.Items)
            .WithOne()
            .HasForeignKey(item => item.RunId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(run => run.Items)
            .UsePropertyAccessMode(PropertyAccessMode.Field)
            .AutoInclude();

        builder.HasIndex(run => new { run.TenantId, run.DossierId, run.PeriodEndDate }, OpenRunIndexName)
            .IsUnique()
            .HasFilter(OpenRunFilter);

        // Suche nach Dossier und Zeitraum (5.9).
        builder.HasIndex(run => new { run.TenantId, run.DossierId, run.PeriodEndDate });
        builder.HasIndex(run => new { run.TenantId, run.PeriodEndDate });

        builder.HasIndex(run => new { run.TenantId, run.LegacyId })
            .IsUnique()
            .HasFilter(InvoiceModelBuilding.LegacyIdFilter);
    }
}
