using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Helios.Modules.Project.Infrastructure.Persistence.Dossiers;

/// <summary>
/// Zähler der Dossiernummern: je Mandant und Nummernkreis (<c>2JJMMSS</c>) eine Zeile mit der
/// zuletzt vergebenen Laufnummer (Tabelle <c>project.dossier_number_counters</c>; Entwurf 3.6,
/// Vertrag 5, V-06).
/// </summary>
/// <remarks>
/// Die Zeile wird nie über EF Core geschrieben, nur über die eine Anweisung in
/// <see cref="DossierNumberAllocator"/>. Die Klasse steht im Modell, damit die Migration die Tabelle
/// anlegt. Eine PostgreSQL-Sequenz kam nicht in Frage: Sie gälte für alle Mandanten zusammen und
/// kennte weder die Nummernkreise noch die übernommenen Nummern.
/// </remarks>
public sealed class DossierNumberCounter
{
    /// <summary>Mandant, dem der Zähler gehört.</summary>
    public Guid TenantId { get; private set; }

    /// <summary>Nummernkreis: die ersten sieben Ziffern der Dossiernummer.</summary>
    public long Prefix { get; private set; }

    /// <summary>Die zuletzt vergebene Laufnummer.</summary>
    public int LastSerial { get; private set; }
}

internal sealed class DossierNumberCounterConfiguration : IEntityTypeConfiguration<DossierNumberCounter>
{
    public const string TableName = "dossier_number_counters";

    public void Configure(EntityTypeBuilder<DossierNumberCounter> builder)
    {
        builder.ToTable(TableName);

        builder.HasKey(counter => new { counter.TenantId, counter.Prefix });
        builder.Property(counter => counter.TenantId).ValueGeneratedNever();
        builder.Property(counter => counter.Prefix).ValueGeneratedNever();
        builder.Property(counter => counter.LastSerial).IsRequired();
    }
}
