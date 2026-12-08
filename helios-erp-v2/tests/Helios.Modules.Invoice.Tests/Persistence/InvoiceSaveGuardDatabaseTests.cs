#if HELIOS_INVOICE_INFRASTRUCTURE
using FluentAssertions;
using Helios.Modules.Invoice.Application.Common;
using Helios.Modules.Invoice.Domain.Calculation;
using Helios.Modules.Invoice.Domain.Invoices;
using Helios.Modules.Invoice.Infrastructure.Persistence;
using Helios.Modules.Invoice.Infrastructure.Persistence.Invoices;
using Helios.Modules.Invoice.Tests.Domain;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Pricing;
using Helios.Shared.Domain.Primitives;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

namespace Helios.Modules.Invoice.Tests.Persistence;

/// <summary>
/// Läuft nur mit einer lokalen PostgreSQL, deren Schema «invoice» auf dem Stand der Migrationen ist
/// (Umgebungsvariable <see cref="Variable"/> mit der Verbindungszeichenfolge); sonst wird der Test übersprungen.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class PostgresFactAttribute : FactAttribute
{
    public const string Variable = "HELIOS_TEST_POSTGRES";

    public PostgresFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(Variable)))
        {
            Skip = $"Braucht eine lokale PostgreSQL (Umgebungsvariable {Variable}); Aufruf: scripts/test-postgres.ps1.";
        }
    }
}

/// <summary>
/// Die Abfragen der Sperre gegen Doppelfaktura (R-86, Reg. C-092) gegen eine echte PostgreSQL (Nachprüfung ST,
/// offen 4): <see cref="InvoiceSaveGuard.BilledPeriodsQuery"/> und <see cref="InvoiceSaveGuard.ReleasedPeriodsQuery"/>
/// ergeben dasselbe wie die Regel im Speicher (<c>InvoiceCredits.HeldRentPeriods</c>, geprüft in den StStorno-Tests).
/// Alle Rechnungen sind erfunden, liegen in zwei eigens erzeugten Mandanten und werden in einer Transaktion
/// geschrieben, die am Ende zurückgerollt wird; die Datenbank bleibt unverändert.
/// </summary>
public sealed class InvoiceSaveGuardDatabaseTests
{
    private static readonly CancellationToken None = CancellationToken.None;
    private static readonly DateOnly September1 = new(2026, 9, 1);
    private static readonly DateOnly September30 = new(2026, 9, 30);
    private static readonly DateOnly October1 = new(2026, 10, 1);
    private static readonly DateOnly October15 = new(2026, 10, 15);
    private static readonly DateOnly October31 = new(2026, 10, 31);
    private static readonly Guid OrderId = Guid.NewGuid();

    private long _number = 9_100_000;

    [PostgresFact]
    public async Task Sperre_und_Freigabe_ergeben_in_PostgreSQL_dasselbe_wie_die_Regel_im_Speicher()
    {
        var tenant = Guid.NewGuid();
        var otherTenant = Guid.NewGuid();
        var current = tenant;
        var tenantContext = Substitute.For<ITenantContext>();
        tenantContext.HasTenant.Returns(true);
        tenantContext.CurrentTenant.Returns(_ => new TenantId(current));
        var clock = Substitute.For<IDateTimeProvider>();
        clock.UtcNow.Returns(InvoiceTestData.Now);
        var user = Substitute.For<ICurrentUser>();
        user.UserName.Returns("datenbankprobe");
        var options = new DbContextOptionsBuilder<InvoiceDbContext>()
            .UseNpgsql(Environment.GetEnvironmentVariable(PostgresFactAttribute.Variable))
            .AddInterceptors(new AuditingInterceptor(user, clock, tenantContext))
            .Options;

        await using var context = new InvoiceDbContext(options, tenantContext);
        await using var transaction = await context.Database.BeginTransactionAsync(None);
        try
        {
            // Je Fall eine eigene Mietkonto-Position.
            Guid full = Guid.NewGuid(), partFreed = Guid.NewGuid(), partKept = Guid.NewGuid(), draftNote = Guid.NewGuid(),
                deletedNote = Guid.NewGuid(), goodwill = Guid.NewGuid(), legacyNote = Guid.NewGuid(), foreignNote = Guid.NewGuid(),
                twice = Guid.NewGuid(), legacySource = Guid.NewGuid(), legacyDraft = Guid.NewGuid(), otherPeriod = Guid.NewGuid(),
                otherInvoice = Guid.NewGuid();

            var sourceFull = Final(Rent(full, October1, October31));
            var sourcePart = Final(Rent(partFreed, October1, October31), Rent(partKept, October1, October31, sequence: 2));
            var sourceDraftNote = Final(Rent(draftNote, October1, October31));
            var sourceDeletedNote = Final(Rent(deletedNote, October1, October31));
            var sourceGoodwill = Final(Rent(goodwill, October1, October31));
            var sourceLegacyNote = Final(Rent(legacyNote, October1, October31));
            var sourceForeignNote = Final(Rent(foreignNote, October1, October31));
            var sourceSeptember = Final(Rent(twice, September1, September30));
            var sourceOctober = Final(Rent(twice, October1, October31));
            var sourceLegacy = Final(Rent(legacySource, October1, October31));
            var draftLegacy = InvoiceTestData.Draft(Rent(legacyDraft, October1, October31));
            var sourceOtherPeriod = Final(Rent(otherPeriod, October1, October31));
            var sourceOtherInvoice = Final(Rent(otherInvoice, October1, October31));
            var unrelated = Final(Rent(Guid.NewGuid(), October1, October31));
            context.AddRange(
                sourceFull, sourcePart, sourceDraftNote, sourceDeletedNote, sourceGoodwill, sourceLegacyNote, sourceForeignNote,
                sourceSeptember, sourceOctober, sourceLegacy, draftLegacy, sourceOtherPeriod, sourceOtherInvoice, unrelated);
            MarkLegacy(context, sourceLegacy);
            MarkLegacy(context, draftLegacy);
            await context.SaveChangesAsync(None);

            var noteDeleted = FinalNote(sourceDeletedNote, Rent(deletedNote, October1, October31));
            var noteLegacy = FinalNote(sourceLegacyNote, Rent(legacyNote, October1, October31));
            context.AddRange(
                FinalNote(sourceFull, Rent(full, October1, October31)),
                FinalNote(sourcePart, Rent(partFreed, October1, October31)),
                Note(sourceDraftNote, Rent(draftNote, October1, October31)),
                noteDeleted,
                FinalNote(sourceGoodwill, Rent(goodwill, October1, October31, price: 60m)),
                noteLegacy,
                FinalNote(sourceSeptember, Rent(twice, September1, September30)),
                FinalNote(sourceOctober, Rent(twice, October1, October31)),
                FinalNote(sourceLegacy, Rent(legacySource, October1, October31)),
                FinalNote(sourceOtherPeriod, Rent(otherPeriod, October1, October15)),
                // Gleiche Periode, aber die Gutschrift einer anderen Rechnung.
                FinalNote(unrelated, Rent(otherInvoice, October1, October31)));
            MarkLegacy(context, noteLegacy);
            await context.SaveChangesAsync(None);

            context.Entry(noteDeleted).Property(nameof(InvoiceDocument.IsDeleted)).CurrentValue = true;
            await context.SaveChangesAsync(None);

            current = otherTenant;
            context.Add(FinalNote(sourceForeignNote, Rent(foreignNote, October1, October31)));
            await context.SaveChangesAsync(None);
            current = tenant;
            context.ChangeTracker.Clear();

            var guard = new InvoiceSaveGuard(context);
            var all = new[]
            {
                full, partFreed, partKept, draftNote, deletedNote, goodwill, legacyNote, foreignNote, twice, legacySource, legacyDraft,
                otherPeriod, otherInvoice,
            };

            await guard.LockOrdersAsync([OrderId, Guid.NewGuid()], None);
            var billed = await guard.ListBilledRentPeriodsAsync(all, Guid.Empty, None);
            var released = await guard.ListReleasedRentPeriodsAsync(all, None);

            billed.Should().BeEquivalentTo(
            [
                Billed(sourcePart, partKept, October1, October31),
                Billed(sourceDraftNote, draftNote, October1, October31),
                Billed(sourceDeletedNote, deletedNote, October1, October31),
                Billed(sourceGoodwill, goodwill, October1, October31),
                Billed(sourceLegacyNote, legacyNote, October1, October31),
                Billed(sourceForeignNote, foreignNote, October1, October31),
                Billed(draftLegacy, legacyDraft, October1, October31),
                Billed(sourceOtherPeriod, otherPeriod, October1, October31),
                Billed(sourceOtherInvoice, otherInvoice, October1, October31),
            ]);
            released.Should().BeEquivalentTo(
            [
                new ReleasedRentPeriodRow(sourceFull.Id.Value, full, October1, October31, false),
                new ReleasedRentPeriodRow(sourcePart.Id.Value, partFreed, October1, October31, false),
                new ReleasedRentPeriodRow(sourceSeptember.Id.Value, twice, September1, September30, false),
                new ReleasedRentPeriodRow(sourceOctober.Id.Value, twice, October1, October31, false),
                new ReleasedRentPeriodRow(sourceLegacy.Id.Value, legacySource, October1, October31, true),
            ]);

            // Die eigene Rechnung zählt nicht gegen sich selbst.
            (await guard.ListBilledRentPeriodsAsync([draftNote], sourceDraftNote.Id.Value, None)).Should().BeEmpty();

            // Im anderen Mandanten ist nichts davon sichtbar.
            current = otherTenant;
            (await guard.ListBilledRentPeriodsAsync(all, Guid.Empty, None)).Should().BeEmpty();
            (await guard.ListReleasedRentPeriodsAsync(all, None)).Should().BeEmpty();
        }
        finally
        {
            await transaction.RollbackAsync(None);
        }
    }

    private static InvoiceLineData Rent(Guid rentLine, DateOnly from, DateOnly to, decimal price = 100m, int sequence = 1) =>
        InvoiceTestData.Line(sequence, quantity: 2m, price: price, kind: PriceLineKind.Rent, origin: InvoiceLineOrigin.RentAccount) with
        {
            OrderId = OrderId,
            Periods =
            [
                new InvoiceLinePeriodData
                {
                    OrderId = OrderId,
                    ItemId = InvoiceTestData.ItemId,
                    RentAccountLineId = rentLine,
                    Period = 1m,
                    Quantity = 2m,
                    DateFrom = from,
                    DateTo = to,
                },
            ],
        };

    private InvoiceDocument Final(params InvoiceLineData[] lines) =>
        InvoiceTestData.FinalizeDraft(InvoiceTestData.Draft(lines), _number++);

    /// <summary>Gutschrift-Entwurf zur Rechnung; die Zeilen sind Abschriften.</summary>
    private static InvoiceDocument Note(InvoiceDocument source, params InvoiceLineData[] lines) =>
        InvoiceTestData.Draft(
            InvoiceTestData.Header(InvoiceKind.CreditNote) with { SourceInvoiceId = source.Id.Value },
            [.. lines.Select(line => line with { Origin = InvoiceLineOrigin.Copy })]);

    /// <summary>Definitive Gutschrift: ohne Zahlteil und ohne Zahlungsreferenz.</summary>
    private InvoiceDocument FinalNote(InvoiceDocument source, params InvoiceLineData[] lines)
    {
        var note = Note(source, lines);
        var amounts = InvoiceAmounts.Calculate(note.ToAmountsInput(roundTotalsToFiveCentimes: true), InvoiceTestData.Options);
        note.Finalize(_number++, InvoiceTestData.Today, PaymentReferenceType.None, string.Empty, InvoiceTestData.Debtor(),
            InvoiceTestData.Payment(string.Empty), amounts, InvoiceTestData.ClerkId, InvoiceTestData.Now, true);
        return note;
    }

    private static void MarkLegacy(InvoiceDbContext context, InvoiceDocument invoice) =>
        context.Entry(invoice).Property(nameof(InvoiceDocument.IsLegacy)).CurrentValue = true;

    private static BilledRentPeriodRow Billed(InvoiceDocument invoice, Guid rentLine, DateOnly from, DateOnly to) =>
        new(invoice.Id.Value, invoice.Number, rentLine, from, to);
}
#endif
