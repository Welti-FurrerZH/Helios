using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Helios.Modules.Employee.Infrastructure.Persistence.AgencyResources;

/// <summary>
/// Zähler der gemeinsamen Nummernfolge der Agenturmitarbeiter und Agenturfahrzeuge: je Mandant
/// eine Zeile mit der zuletzt vergebenen Nummer (Tabelle <c>employee.agency_resource_counters</c>).
/// </summary>
/// <remarks>
/// Die Zeile wird nie über EF Core geschrieben, nur über die eine Anweisung in
/// <see cref="AgencyResourceNumberAllocator"/>. Die Klasse steht im Modell, damit die Migration die
/// Tabelle anlegt. Eine PostgreSQL-Sequenz kam nicht in Frage: Sie gälte für alle Mandanten
/// zusammen und kennte die übernommenen Nummern nicht.
/// </remarks>
public sealed class AgencyResourceCounter
{
    /// <summary>Mandant, dem die Folge gehört.</summary>
    public Guid TenantId { get; private set; }

    /// <summary>Die zuletzt vergebene Nummer.</summary>
    public int LastNumber { get; private set; }
}

internal sealed class AgencyResourceCounterConfiguration : IEntityTypeConfiguration<AgencyResourceCounter>
{
    public const string TableName = "agency_resource_counters";

    public void Configure(EntityTypeBuilder<AgencyResourceCounter> builder)
    {
        builder.ToTable(TableName);

        builder.HasKey(counter => counter.TenantId);
        builder.Property(counter => counter.TenantId).ValueGeneratedNever();
        builder.Property(counter => counter.LastNumber).IsRequired();
    }
}
