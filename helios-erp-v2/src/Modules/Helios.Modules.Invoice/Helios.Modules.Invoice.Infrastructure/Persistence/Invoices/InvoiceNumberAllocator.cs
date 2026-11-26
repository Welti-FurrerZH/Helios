using Helios.Modules.Invoice.Domain.Invoices;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Invoice.Infrastructure.Persistence.Invoices;

/// <summary>
/// Vergibt die Rechnungsnummer aus der Zählertabelle <c>invoice.invoice_number_counters</c>
/// (Entwurf 4.10, R-60; Muster <c>DossierNumberAllocator</c>, Vertrag 5, V-06).
/// </summary>
/// <remarks>
/// <para>
/// Eine einzige Anweisung liest und erhöht den Zähler <c>INVOICE_NO</c> des Mandanten. Die neue
/// Nummer ist das Grössere aus «Zähler + 1» und «höchste vergebene Nummer + 1» über alle Rechnungen
/// des Mandanten, auch übernommene und gelöschte. Der Zähler braucht deshalb keinen Startwert und
/// holt Nummern ein, die die Übernahme mitbringt. Nie <c>MAX + 1</c> allein.
/// </para>
/// <para>
/// Anders als bei Dossier und Auftrag läuft die Anweisung auf der Verbindung und in der Transaktion
/// des Abschliessens (<c>IInvoiceFinalizeTransaction</c>): PostgreSQL sperrt die Zeile des Zählers bis
/// zum Ende dieser Transaktion, ein zweites Abschliessen wartet so lange. Scheitert das
/// Abschliessen, wird auch der Zähler zurückgenommen: Es entsteht keine Lücke (im Original wurde die
/// Nummer vor dem Speichern gezogen, F-18). Ohne offene Transaktion wird keine Nummer vergeben.
/// </para>
/// </remarks>
internal sealed class InvoiceNumberAllocator(InvoiceDbContext context) : IInvoiceNumberAllocator
{
    // {0} = Mandant, {1} = Schlüssel des Zählers. Tabellen- und Spaltennamen stehen fest (snake_case,
    // Schema des Moduls); sie stammen nicht aus einer Eingabe.
    internal const string Sql =
        "INSERT INTO " + InvoiceDbContext.SchemaName + "." + InvoiceNumberCounterConfiguration.TableName
        + " AS c (tenant_id, \"key\", last_number) "
        + "SELECT {0}, {1}, COALESCE((SELECT MAX(i.number) FROM " + InvoiceDbContext.SchemaName + "." + InvoiceDocumentConfiguration.TableName
        + " i WHERE i.tenant_id = {0}), 0) + 1 "
        + "ON CONFLICT (tenant_id, \"key\") DO UPDATE SET last_number = GREATEST(c.last_number + 1, EXCLUDED.last_number) "
        + "RETURNING c.last_number AS \"Value\"";

    public async Task<long> NextAsync(CancellationToken ct = default)
    {
        var tenantId = context.CurrentTenantId;
        if (tenantId == Guid.Empty)
        {
            throw new InvalidOperationException("Ohne Mandant kann keine Rechnungsnummer vergeben werden.");
        }

        if (context.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException(
                "Die Rechnungsnummer wird nur in der Transaktion des Abschliessens vergeben (IInvoiceFinalizeTransaction).");
        }

        // Nicht weiter zusammensetzen (kein Where, kein First): Die Anweisung ist kein SELECT und
        // muss so, wie sie ist, an die Datenbank gehen.
        var numbers = await context.Database
            .SqlQueryRaw<long>(Sql, tenantId, InvoiceNumberCounter.InvoiceNumberKey)
            .ToListAsync(ct)
            .ConfigureAwait(false);

        return numbers.Count == 1 && numbers[0] > 0
            ? numbers[0]
            : throw new InvalidOperationException("Der Zähler der Rechnungsnummern hat keine Nummer geliefert.");
    }
}
