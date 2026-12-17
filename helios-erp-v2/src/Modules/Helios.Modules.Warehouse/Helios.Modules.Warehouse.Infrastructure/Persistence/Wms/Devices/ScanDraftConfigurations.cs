using Helios.Modules.Warehouse.Domain.Wms.Devices;
using Helios.Modules.Warehouse.Domain.Wms.Devices.Rules;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Helios.Modules.Warehouse.Infrastructure.Persistence.Wms.Devices;

// Tabellen der Scanner-App (Schema warehouse; Entwurf «Scanner-App» 3.2, 3.3). Namen in snake_case und die
// Abfragefilter (Mandant, gelöscht) setzt HeliosDbContext; die Migration WarehouseWmsDevicesPortal legt sie an.

/// <summary><c>wms_scan_drafts</c>: hart gelöscht, Zeilen über Fremdschlüssel mit Löschweitergabe.</summary>
internal sealed class ScanDraftConfiguration : IEntityTypeConfiguration<ScanDraft>
{
    /// <summary>Filter «eine offene Liste je Benutzer und freier Funktion».</summary>
    public const string FreeFilter = "task_id IS NULL";

    /// <summary>Filter «eine Liste je Etappe und Richtung».</summary>
    public const string TaskFilter = "task_id IS NOT NULL";

    public void Configure(EntityTypeBuilder<ScanDraft> builder)
    {
        builder.ToTable("wms_scan_drafts");
        builder.HasKey(draft => draft.Id);
        builder.Property(draft => draft.Id).IsGuidId();
        builder.Property(draft => draft.Version).IsRowVersionToken();
        builder.Property(draft => draft.Function).HasConversion<short>().IsRequired();
        builder.Property(draft => draft.TargetCode).IsWmsText(DraftLimits.TargetCodeMaxLength);
        builder.ConfigureAppendAudit();
        builder.Ignore(draft => draft.DomainEvents);

        builder.HasMany(draft => draft.Lines)
            .WithOne()
            .HasForeignKey(line => line.DraftId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(draft => draft.Lines).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasIndex(draft => new { draft.TenantId, draft.UserId, draft.Function })
            .IsUnique()
            .HasFilter(FreeFilter);
        builder.HasIndex(draft => new { draft.TenantId, draft.TaskId, draft.Function })
            .IsUnique()
            .HasFilter(TaskFilter);
    }
}

/// <summary><c>wms_scan_draft_lines</c>: Kennung des Scans und Seriennummer je Liste eindeutig (WR-S21, WR-S23).</summary>
internal sealed class ScanDraftLineConfiguration : IEntityTypeConfiguration<ScanDraftLine>
{
    /// <summary>Filter «nur Serienartikel».</summary>
    public const string SerialFilter = "is_serial";

    public void Configure(EntityTypeBuilder<ScanDraftLine> builder)
    {
        builder.ToTable("wms_scan_draft_lines");
        builder.HasKey(line => line.Id);
        builder.Property(line => line.Id).ValueGeneratedNever();
        builder.Property(line => line.DraftId).IsWmsReference();
        builder.Property(line => line.Code).IsWmsText(DraftLimits.CodeMaxLength);
        builder.Property(line => line.TargetCode).IsWmsText(DraftLimits.TargetCodeMaxLength);
        builder.Property(line => line.SourceCode).IsWmsText(DraftLimits.TargetCodeMaxLength);
        builder.Property(line => line.Quantity).IsWmsQuantity();
        builder.Ignore(line => line.DomainEvents);

        builder.HasIndex(line => new { line.DraftId, line.ScanId }).IsUnique();
        builder.HasIndex(line => new { line.DraftId, line.Code }).IsUnique().HasFilter(SerialFilter);
    }
}

/// <summary><c>wms_barcode_rules</c>: weich gelöscht, Lagerkunde leer = alle.</summary>
internal sealed class BarcodeRuleConfiguration : IEntityTypeConfiguration<BarcodeRule>
{
    public void Configure(EntityTypeBuilder<BarcodeRule> builder)
    {
        builder.ConfigureWmsGuidRow("wms_barcode_rules");
        builder.Property(rule => rule.MatchKind).HasConversion<short>().IsRequired();
        builder.Property(rule => rule.Transform).HasConversion<short>().IsRequired();
        builder.Property(rule => rule.Pattern).IsWmsText(BarcodeRule.PatternMaxLength);
        builder.Property(rule => rule.Note).IsWmsText(BarcodeRule.NoteMaxLength);

        builder.HasIndex(rule => new { rule.TenantId, rule.ClientId, rule.SortOrder })
            .HasFilter(WmsModelBuilding.NotDeletedFilter);
    }
}
