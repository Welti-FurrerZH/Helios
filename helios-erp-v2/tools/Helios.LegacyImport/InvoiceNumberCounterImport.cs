using System.Globalization;
using System.Text.Json;
using Helios.Modules.Invoice.Infrastructure.Persistence;
using Helios.Modules.Invoice.Infrastructure.Persistence.Invoices;
using Helios.Modules.SystemAdmin.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.LegacyImport;

/// <summary>Nummer, Firma und Löschkennzeichen einer Rechnung: mehr braucht der Zähler nicht.</summary>
public sealed record LegacyInvoiceNumberRow(int Id, int CompanyId, int Number)
{
    public static LegacyInvoiceNumberRow Parse(JsonElement row) => new(
        LegacyJson.ReadRequiredInt(row, "intInvoiceID"),
        OrderJson.Key(row, "intCompanyID"),
        OrderJson.Int(row, "intInvoiceNo"));
}

/// <summary>
/// Setzt den Zähler der Rechnungsnummern (Befehl <c>invoice-number-counter</c>; Entwurf Rechnung 7.3,
/// R-60; Register C-019). Nach «invoices».
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// Neuer Stand = das Grösste aus dem Zähler <c>INVOICE_NO</c> des Altsystems (<c>xst_AutoId.json</c>),
/// der höchsten Rechnungsnummer des Exports <c>tblInvoice.json</c> (alle Jahre, auch gelöschte
/// Rechnungen und solche vor dem Stichjahr: ihre Nummern kennt die Buchhaltung) und dem heutigen
/// Stand im neuen System. Fehlt <c>tblInvoice.json</c>, zählen nur die beiden anderen.
/// </item>
/// <item>Der Zähler wird nie gesenkt; der Befehl ist beliebig wiederholbar.</item>
/// <item>Der Bericht nennt nur Zählerstände, keine Rechnungen.</item>
/// </list>
/// </remarks>
public static class InvoiceNumberCounterImport
{
    public const string Command = "invoice-number-counter";

    public const string CounterFile = "xst_AutoId.json";

    public const int BlockSize = 5000;

    public static Task<int> RunAsync(
        IServiceProvider services,
        string exportDirectory,
        Guid tenantId,
        bool dryRun,
        string? reportPath,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(exportDirectory);
        return OrderImportRunner.RunAsync(
            reportPath,
            () => ImportAsync(services, exportDirectory, tenantId, dryRun, cancellationToken),
            cancellationToken);
    }

    /// <summary>Die höchste Rechnungsnummer der Firma im Export der Rechnungen (auch gelöschter); 0 ohne.</summary>
    internal static async Task<(long Highest, int Rows)> HighestNumberAsync(string invoicePath, int legacyCompanyId, CancellationToken cancellationToken)
    {
        var highest = 0L;
        var rows = 0;
        await foreach (var block in OrderRowReader.ReadBlocksAsync(invoicePath, LegacyInvoiceNumberRow.Parse, BlockSize, null, cancellationToken))
        {
            rows += block.Count;
            foreach (var row in block)
            {
                if ((row.CompanyId <= 0 || row.CompanyId == legacyCompanyId) && row.Number > highest)
                {
                    highest = row.Number;
                }
            }
        }

        return (highest, rows);
    }

    private static async Task<OrderImportReport> ImportAsync(
        IServiceProvider services,
        string exportDirectory,
        Guid tenantId,
        bool dryRun,
        CancellationToken cancellationToken)
    {
        OrderImportRunner.RequireTenant(tenantId);
        var counterPath = OrderImportRunner.RequireFile(exportDirectory, CounterFile);
        var systemAdmin = services.GetRequiredService<SystemAdminDbContext>();
        var (legacyCompanyId, _) = await OrderLegacyCompany.FindAsync(systemAdmin, tenantId, cancellationToken);
        var report = new OrderImportReport
        {
            Command = Command,
            Tables = "xst_AutoId (INVOICE_NO), tblInvoice (höchste Nummer)",
            DryRun = dryRun,
            LegacyCompanyId = legacyCompanyId,
        };

        var legacyCounter = await InvoiceExports.ReadCounterAsync(counterPath, cancellationToken);
        report.SourceRows = 1;
        if (legacyCounter is null)
        {
            report.Issues.Add("xst_AutoId.json nennt keinen Zähler INVOICE_NO; es zählen die höchste Rechnungsnummer des Exports und der Stand im neuen System.");
        }

        var highestLegacy = 0L;
        var invoicePath = Path.Combine(Path.GetFullPath(exportDirectory), InvoiceImport.InvoiceFile);
        if (File.Exists(invoicePath))
        {
            (highestLegacy, var rows) = await HighestNumberAsync(invoicePath, legacyCompanyId, cancellationToken);
            report.SourceRows += rows;
        }
        else
        {
            report.Issues.Add($"Die Datei '{InvoiceImport.InvoiceFile}' fehlt; die höchste Rechnungsnummer des Altsystems ist nicht geprüft.");
        }

        var context = services.GetRequiredService<InvoiceDbContext>();
        var highestHere = await InvoiceImportStore.HighestNumberAsync(context, tenantId, cancellationToken);
        var current = await context.Set<InvoiceNumberCounter>()
            .AsNoTracking()
            .Where(counter => counter.TenantId == tenantId && counter.Key == InvoiceNumberCounter.InvoiceNumberKey)
            .Select(counter => (long?)counter.LastNumber)
            .FirstOrDefaultAsync(cancellationToken);

        var target = InvoiceLegacyValues.CounterValue(legacyCounter, Math.Max(highestLegacy, highestHere), current ?? 0L);
        if (current is null)
        {
            report.Imported = 1;
        }
        else if (target > current)
        {
            report.Updated = 1;
        }
        else
        {
            report.Unchanged = 1;
        }

        if (!dryRun && (current is null || target > current))
        {
            // Die Zeile des Zählers schreibt sonst nur die Nummernvergabe; darum eine Anweisung, die nie senkt.
            await context.Database.ExecuteSqlInterpolatedAsync(
                $"""
                INSERT INTO invoice.invoice_number_counters (tenant_id, key, last_number)
                VALUES ({tenantId}, {InvoiceNumberCounter.InvoiceNumberKey}, {target})
                ON CONFLICT (tenant_id, key) DO UPDATE
                SET last_number = GREATEST(invoice.invoice_number_counters.last_number, EXCLUDED.last_number)
                """,
                cancellationToken);
        }

        report.Batches = 1;
        report.Issues.Add(string.Create(
            CultureInfo.InvariantCulture,
            $"Zähler INVOICE_NO: Altsystem {(legacyCounter is { } value ? value.ToString(CultureInfo.InvariantCulture) : "fehlt")}, " +
            $"höchste Rechnungsnummer im Export {highestLegacy}, im neuen System {highestHere}, bisheriger Stand {(current is { } before ? before.ToString(CultureInfo.InvariantCulture) : "keiner")}; " +
            $"neuer Stand {target} (nächste Rechnung {target + 1})."));
        if (legacyCounter is { } counterValue && highestLegacy > counterValue)
        {
            report.Issues.Add("Die höchste Rechnungsnummer des Exports liegt über dem Zähler des Altsystems; massgebend ist die höhere Zahl.");
        }

        return report;
    }
}
