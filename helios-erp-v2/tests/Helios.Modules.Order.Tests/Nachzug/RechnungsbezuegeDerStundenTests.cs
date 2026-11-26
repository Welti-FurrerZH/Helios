using FluentAssertions;
using Helios.Modules.Order.Infrastructure.Persistence.Invoicing;
using Helios.Modules.Order.Tests.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Order.Tests.Nachzug;

/// <summary>
/// Nachbesserung N1, offen 1: Der Abgleich der Rechnung (5.10 b) liest die Rechnungsbezüge der Ist-Zeilen
/// von Rückmeldungen im Status 35, damit er auch eine nie gespeicherte Rechnung nur mit Stunden findet.
/// Die Abfrage filtert in der Datenbank, nach Mandant, mit Schonfrist.
/// </summary>
public sealed class RechnungsbezuegeDerStundenTests
{
    private static readonly Guid Tenant = Guid.Parse("0193a5c0-0000-7000-8000-0000000000ab");
    private static readonly DateTimeOffset Cutoff = new(2026, 11, 26, 8, 50, 0, TimeSpan.Zero);

    [Fact]
    public void Bezuege_der_Ist_Zeilen_im_Status_35_mit_Schonfrist_in_der_Datenbank()
    {
        using var context = OrderModelTests.CreateContext(Tenant);

        var sql = new OrderInvoicingStore(context).DraftReportInvoiceIds(Cutoff).ToQueryString();

        sql.Should().Contain("invoice_id IS NOT NULL");
        sql.Should().Contain("status = 35");
        sql.Should().Contain("modified_at >= @", "eine eben geänderte Ist-Zeile gehört womöglich zu einem laufenden Speichern");
        sql.Should().Contain("DISTINCT");
        sql.Should().Contain("tenant_id = @");
    }

    [Fact]
    public void Ohne_Schonfrist_zaehlen_alle_Bezuege()
    {
        using var context = OrderModelTests.CreateContext(Tenant);

        var sql = new OrderInvoicingStore(context).DraftReportInvoiceIds().ToQueryString();

        sql.Should().NotContain("modified_at");
        sql.Should().Contain("DISTINCT");
    }
}
