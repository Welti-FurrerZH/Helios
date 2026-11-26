using Helios.Modules.Tablet.Application.Common;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Tablet.Infrastructure.Persistence;

/// <summary>Datenbankkontext des Moduls Tablet (Schema <c>tablet</c>, Entwurf 3.2).</summary>
/// <remarks>
/// Die Entitäten werden über ihre Konfigurationsklassen in dieser Assembly gefunden; der Zugriff
/// erfolgt über <c>Set&lt;T&gt;()</c>. Zwei Sequenzen vergeben die Datei-Nr. (zweite Zahl im
/// Dateinamen, XR-10) und die Lauf-Nr. (Spalte «ID» des Dialogs «Transferstatus»). Beide beginnen über
/// der höchsten alten Protokoll-Nr. (Erhebung an der Ablage: bis 113365); bei der Einführung werden
/// sie nach der letzten Übernahme nachgeführt (7.2 Schritt 3, <c>setval</c>).
/// </remarks>
public sealed class TabletDbContext(DbContextOptions<TabletDbContext> options, ITenantContext tenantContext)
    : HeliosDbContext(options, tenantContext), ITabletUnitOfWork
{
    /// <summary>Schema des Moduls.</summary>
    public const string SchemaName = "tablet";

    /// <summary>Tabelle, in der EF Core die angewendeten Migrationen dieses Moduls führt.</summary>
    public const string MigrationsHistoryTable = "__ef_migrations_history";

    /// <summary>Sequenz der Datei-Nr.</summary>
    public const string FileNumberSequence = "file_number_seq";

    /// <summary>Sequenz der Lauf-Nr.</summary>
    public const string RunNumberSequence = "run_number_seq";

    /// <summary>Erster Wert beider Sequenzen (über der höchsten alten Protokoll-Nr.).</summary>
    public const int SequenceStart = 200_000;

    protected override string Schema => SchemaName;

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        base.OnModelCreating(modelBuilder);

        modelBuilder.HasSequence<int>(FileNumberSequence, SchemaName).StartsAt(SequenceStart).IncrementsBy(1);
        modelBuilder.HasSequence<int>(RunNumberSequence, SchemaName).StartsAt(SequenceStart).IncrementsBy(1);
    }
}
