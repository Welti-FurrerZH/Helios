#if HELIOS_INVOICE_INFRASTRUCTURE
using FluentAssertions;
using Helios.Modules.Invoice.Application.Common;
using Helios.Modules.Invoice.Domain.Invoices;
using Helios.Modules.Invoice.Infrastructure.Persistence;
using Helios.Modules.Invoice.Infrastructure.Persistence.Invoices;
using Helios.Modules.Invoice.Tests.Persistence;
using Helios.Shared.Domain.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Helios.Modules.Invoice.Tests.Nachzug;

/// <summary>
/// Nachzug N1 «Rechnung Kern», Teil Persistenz ohne Datenbank: Vermerk der geschätzten Anrechnung im Rest
/// der Akontorechnung (uebernahme/B3), Abfrage der gelöschten Entwürfe für den Abgleich (b) und Schutz
/// des Speicherns (serie/B8). Eine Verbindung wird nie geöffnet.
/// </summary>
public sealed class RechnungKernPersistenzTests
{
    private static readonly Guid Tenant = Guid.Parse("7e000000-0000-0000-0000-0000000000a1");
    private static readonly Guid Chf = Guid.Parse("0193b000-0000-7000-8000-0000000000a7");

    [Fact]
    public void Punkt5_Der_Rest_einer_uebernommenen_Akontorechnung_traegt_den_Vermerk_geschaetzt()
    {
        var legacy = new AdvanceInvoiceHead(InvoiceDocumentId.New(), 1100001, new DateOnly(2024, 3, 1), Chf, 1_000m, 1_000m, IsLegacy: true);
        var own = new AdvanceInvoiceHead(InvoiceDocumentId.New(), 1256001, new DateOnly(2026, 3, 1), Chf, 500m, 500m);

        var rows = AdvanceBalances.Compute([legacy, own], [], [], []);

        rows[0].IsLegacy.Should().BeTrue("die Anrechnung im Altsystem ist geschätzt");
        rows[1].IsLegacy.Should().BeFalse();
    }

    [Fact]
    public void Punkt6_Die_geloeschten_Entwuerfe_kommen_ohne_Loeschfilter_aber_je_Mandant_und_begrenzt()
    {
        using var context = InvoiceModelTests.CreateContext(Tenant);
        var repository = new InvoiceRepository(context, Substitute.For<ICurrentUser>(), Substitute.For<IDateTimeProvider>());
        var now = new DateTimeOffset(2026, 11, 26, 9, 0, 0, TimeSpan.Zero);

        var sql = repository.DeletedDraftIdsQuery(Tenant, now.AddDays(-30), now.AddMinutes(-10), 0, 1000).ToQueryString();

        sql.Should().Contain("FROM invoice.invoices AS i");
        sql.Should().Contain("i.tenant_id =").And.Contain("i.is_deleted").And.Contain("i.deleted_at >=").And.Contain("i.deleted_at <");
        sql.Should().Contain("i.status = 35").And.Contain("LIMIT");
    }

    [Fact]
    public void Nachbesserung5_Die_geloeschten_Entwuerfe_kommen_seitenweise_in_fester_Ordnung()
    {
        using var context = InvoiceModelTests.CreateContext(Tenant);
        var repository = new InvoiceRepository(context, Substitute.For<ICurrentUser>(), Substitute.For<IDateTimeProvider>());
        var now = new DateTimeOffset(2026, 11, 26, 9, 0, 0, TimeSpan.Zero);

        var sql = repository.DeletedDraftIdsQuery(Tenant, now.AddDays(-30), now.AddMinutes(-10), 1000, 1000).ToQueryString();

        sql.Should().Contain("ORDER BY i.deleted_at").And.Contain("LIMIT");
        sql.Should().Contain("OFFSET", "die zweite Seite beginnt nach der ersten (bisher las jeder Lauf dieselben ältesten)");
    }

    [Fact]
    public void Punkt7_Die_Perioden_anderer_Rechnungen_kommen_ueber_die_Mietkonto_Position_mit_den_Filtern_des_Modells()
    {
        using var context = InvoiceModelTests.CreateContext(Tenant);
        var guard = new InvoiceSaveGuard(context);

        var sql = guard.BilledPeriodsQuery([Guid.NewGuid(), Guid.NewGuid()], InvoiceDocumentId.New()).ToQueryString();

        sql.Should().Contain("invoice.invoice_line_periods").And.Contain("rent_account_line_id");
        sql.Should().Contain("INNER JOIN").And.Contain("is_legacy").And.Contain("kind");
        sql.Should().Contain("is_deleted").And.Contain("tenant_id");
    }

    [Fact]
    public void Punkt7_Die_Sperre_je_Auftrag_hat_feste_Werte_in_aufsteigender_Reihenfolge_und_ist_eingetragen()
    {
        var first = Guid.Parse("0193a5c0-0000-7000-8000-0000000000b1");
        var second = Guid.Parse("0193a5c0-0000-7000-8000-0000000000b2");

        var keys = InvoiceSaveGuard.LockKeys([second, first, second, Guid.Empty]);

        keys.Should().HaveCount(2).And.BeInAscendingOrder("feste Reihenfolge: keine Verklemmung zweier Speichervorgänge");
        InvoiceSaveGuard.Key(first).Should().Be(InvoiceSaveGuard.Key(Guid.Parse(first.ToString())), "gleich in jedem Prozess");
        new ServiceCollection().AddInvoiceCore()
            .Should().Contain(descriptor => descriptor.ServiceType == typeof(IInvoiceSaveGuard) && descriptor.ImplementationType == typeof(InvoiceSaveGuard));
    }
}
#endif
