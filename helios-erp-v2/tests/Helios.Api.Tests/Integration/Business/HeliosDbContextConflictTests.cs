using FluentAssertions;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using NSubstitute;

namespace Helios.Api.Tests.Integration.Business;

/// <summary>
/// Grundlage der Nachmeldung S-2 (Vertrag 1.2): <see cref="HeliosDbContext"/> verwirft bei einem
/// Versionskonflikt seine Änderungen, bevor er <see cref="ConcurrencyConflictException"/> meldet. Dann
/// speichert die Befehlsklammer des Aufrufers (z. B. <c>CreateOrder</c> nach gescheitertem
/// <c>MarkOfferOrdered</c>) im selben Ablauf ohne erneuten Konflikt. Die Attrappe
/// <see cref="ModuleStore"/> bildet genau dieses Verhalten nach.
/// </summary>
/// <remarks>
/// Ohne Datenbank: Ein Abfangglied von EF Core meldet beim ersten Speichern den Konflikt und
/// unterdrückt jedes weitere Speichern, sodass keine Verbindung entsteht.
/// </remarks>
public sealed class HeliosDbContextConflictTests
{
    [Fact]
    public async Task Bei_einem_Versionskonflikt_verwirft_der_Kontext_seine_Aenderungen_und_ein_spaeteres_Speichern_hat_nichts_mehr_zu_tun()
    {
        var interceptor = new ConflictOnceInterceptor();
        await using var context = ConflictTestContext.Create(interceptor);
        context.Rows.Add(new ConflictTestRow { Id = Guid.NewGuid(), Name = "Offerte 15" });

        var first = () => context.SaveChangesAsync();

        await first.Should().ThrowAsync<ConcurrencyConflictException>();
        context.ChangeTracker.HasChanges().Should().BeFalse();
        context.ChangeTracker.Entries().Should().BeEmpty();

        var saved = await context.SaveChangesAsync();

        saved.Should().Be(0);
        interceptor.TrackedEntriesPerSave.Should().StartWith(1);
        interceptor.TrackedEntriesPerSave.Skip(1).Should().OnlyContain(count => count == 0);
    }

    [Fact]
    public async Task Nach_dem_Verwerfen_speichert_der_Kontext_neue_Aenderungen_wieder()
    {
        var interceptor = new ConflictOnceInterceptor();
        await using var context = ConflictTestContext.Create(interceptor);
        context.Rows.Add(new ConflictTestRow { Id = Guid.NewGuid(), Name = "veraltet" });
        await FluentActions.Awaiting(() => context.SaveChangesAsync()).Should().ThrowAsync<ConcurrencyConflictException>();

        context.Rows.Add(new ConflictTestRow { Id = Guid.NewGuid(), Name = "neu" });
        var saved = await context.SaveChangesAsync();

        saved.Should().Be(1, "nur die neue Änderung liegt offen");
    }

    /// <summary>Meldet beim ersten Speichern mit Änderungen einen Konflikt; jedes weitere Speichern wird ohne Datenbank beendet.</summary>
    private sealed class ConflictOnceInterceptor : SaveChangesInterceptor
    {
        private bool _conflictReported;

        public List<int> TrackedEntriesPerSave { get; } = [];

        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(eventData);
            var tracked = eventData.Context!.ChangeTracker.Entries().Count(entry => entry.State != EntityState.Unchanged);
            TrackedEntriesPerSave.Add(tracked);
            if (!_conflictReported && tracked > 0)
            {
                _conflictReported = true;
                throw new DbUpdateConcurrencyException("Gleichzeitige Änderung (Test).");
            }

            return ValueTask.FromResult(InterceptionResult<int>.SuppressWithResult(tracked));
        }
    }

    private sealed class ConflictTestRow
    {
        public Guid Id { get; set; }

        public string Name { get; set; } = string.Empty;
    }

    private sealed class ConflictTestContext(DbContextOptions<ConflictTestContext> options, ITenantContext tenantContext)
        : HeliosDbContext(options, tenantContext)
    {
        public DbSet<ConflictTestRow> Rows => Set<ConflictTestRow>();

        protected override string Schema => "v3r_test";

        public static ConflictTestContext Create(ConflictOnceInterceptor interceptor)
        {
            // Wird nie verbunden: Das Abfangglied beendet jedes Speichern vor der Datenbank.
            var options = new DbContextOptionsBuilder<ConflictTestContext>()
                .UseNpgsql("Host=helios-v3r.invalid;Database=v3r_test")
                .AddInterceptors(interceptor)
                .Options;
            return new ConflictTestContext(options, Substitute.For<ITenantContext>());
        }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);
            modelBuilder.Entity<ConflictTestRow>().HasKey(row => row.Id);
        }
    }
}
