using FluentResults;
using Helios.Modules.Invoice.Application.Common;
using Helios.Modules.Invoice.Domain.Calculation;
using Helios.Modules.Invoice.Domain.Invoices;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Invoice.Application.Ledger;

/// <summary>Regelnamen und Fehler der Bereitstellung für die Buchhaltung.</summary>
public static class LedgerErrors
{
    /// <summary>Die Rechnung ist nicht definitiv (Status 45).</summary>
    public const string NotFinalRule = "invoice.ledger.not_final";

    /// <summary>Die Rechnung stammt aus dem Altsystem und wird nie erneut übergeben (Entwurf 7.2).</summary>
    public const string LegacyRule = "invoice.ledger.legacy";

    /// <summary>Der definitiven Rechnung fehlt die Momentaufnahme des Debitors.</summary>
    public const string SnapshotMissingRule = "invoice.ledger.snapshot_missing";

    /// <summary>Die Kostenstelle lässt sich nicht bilden (Sparte mit mehr als drei Stellen).</summary>
    public const string CostCenterInvalidRule = "invoice.ledger.cost_center_invalid";

    public static BusinessRuleError Rule(string rule, string message) => InvoiceErrors.Rule(rule, message);

    /// <summary>Erfolg, wenn jemand angemeldet ist (auch der Systembenutzer eines Hintergrunddienstes).</summary>
    public static Result EnsureSignedIn(ICurrentUser currentUser)
    {
        ArgumentNullException.ThrowIfNull(currentUser);
        return currentUser.IsAuthenticated ? Result.Ok() : Result.Fail(new UnauthorizedError());
    }

    /// <summary>Erfolg für Administratoren; sonst «verboten».</summary>
    public static Result EnsureAdministrator(ICurrentUser currentUser)
    {
        ArgumentNullException.ThrowIfNull(currentUser);
        return currentUser.HasPermission(InvoicePermissions.Administrator)
            ? Result.Ok()
            : Result.Fail(ForbiddenError.MissingPermission(InvoicePermissions.Administrator));
    }
}

/// <summary>
/// Bildet den Übergabesatz aus der unveränderlichen Rechnung und ihrer Momentaufnahme (Entwurf 4.13
/// Punkt 2). Reine Funktion: liest keine Stammdaten, damit der Satz sich nicht mehr ändert, wenn sich
/// Kunde, Adresse oder Bereich ändern. Was eine Momentaufnahme nicht führt (Referenzauftrag, Abacus-Nummern
/// von Ersteller und abschliessendem Benutzer), gibt der Aufrufer als <see cref="InvoiceLedgerParties"/>
/// mit; <see cref="GetInvoiceLedgerRecordHandler"/> bildet sie aus gespeicherten Daten.
/// </summary>
/// <remarks>
/// Gegenüber dem Original berichtigt (F-21, je mit Test): Die Positionsnummer zählt die gespeicherten
/// Zeilen in ihrer Reihenfolge; der Kurs trägt alle Stellen; die QR-Referenz wird mitgegeben (Reg.
/// C-002); die Rundung ist ein eigenes Feld und eine eigene, gekennzeichnete Zeile.
/// </remarks>
public static class InvoiceLedgerRecordFactory
{
    public const string RoundingText = LedgerInterfaceRows.RoundingText;

    /// <summary>Kontonummer einer Position ohne Konto: das Original rechnet mit 0 (<c>:1424</c>), also einem Bilanzkonto.</summary>
    private const string EmptyAccountNumber = "0";

    /// <summary>Der Übergabesatz einer definitiven, im Nachbau abgeschlossenen Rechnung, nur aus Rechnung und Momentaufnahme.</summary>
    /// <param name="invoice">Die Rechnung mit ihren Zeilen.</param>
    /// <param name="profitAccountFrom">Erste Kontonummer der Erfolgsrechnung (<c>InvoiceSettings.ProfitAccountFrom</c>).</param>
    public static Result<InvoiceLedgerRecordDto> Create(InvoiceDocument invoice, int profitAccountFrom) =>
        Create(invoice, profitAccountFrom, null);

    /// <summary>Der Übergabesatz einer definitiven, im Nachbau abgeschlossenen Rechnung.</summary>
    /// <param name="invoice">Die Rechnung mit ihren Zeilen.</param>
    /// <param name="profitAccountFrom">Erste Kontonummer der Erfolgsrechnung (<c>InvoiceSettings.ProfitAccountFrom</c>).</param>
    /// <param name="parties">
    /// Aus gespeicherten Daten gebildete Werte (uebernahme/B2). Referenzauftrag, Bereich des Kunden und
    /// abschliessender Benutzer gelten aus der Momentaufnahme, wenn sie sie führt. Den Ersteller nimmt der
    /// Satz aus <paramref name="parties"/>: Ältere Momentaufnahmen tragen dort den abschliessenden Benutzer.
    /// </param>
    public static Result<InvoiceLedgerRecordDto> Create(InvoiceDocument invoice, int profitAccountFrom, InvoiceLedgerParties? parties)
    {
        ArgumentNullException.ThrowIfNull(invoice);
        if (invoice.IsLegacy || invoice.LedgerExportState == LedgerExportState.LegacyAssumed)
        {
            return Result.Fail<InvoiceLedgerRecordDto>(LedgerErrors.Rule(
                LedgerErrors.LegacyRule,
                "Eine übernommene Rechnung wird nicht erneut an die Buchhaltung übergeben."));
        }

        if (invoice.Status != InvoiceStatus.Final || invoice.Number is not { } number || number <= 0)
        {
            return Result.Fail<InvoiceLedgerRecordDto>(LedgerErrors.Rule(
                LedgerErrors.NotFinalRule,
                "Nur eine definitive Rechnung mit Nummer wird an die Buchhaltung übergeben."));
        }

        if (invoice.DebtorSnapshot is not { } debtor)
        {
            return Result.Fail<InvoiceLedgerRecordDto>(LedgerErrors.Rule(
                LedgerErrors.SnapshotMissingRule,
                "Der Rechnung fehlt die Momentaufnahme des Debitors; sie lässt sich nicht übergeben."));
        }

        int costCenter;
        try
        {
            // Ohne Sparte schreibt das Original nur den Bereich (die Sparte fehlt, :1430-1442), nicht Bereich × 1000.
            costCenter = debtor.BranchNumber is null
                ? debtor.DepartmentNumber
                : LedgerCostCenter.Compose(debtor.DepartmentNumber, debtor.BranchNumber, debtor.DossierNumber);
        }
        catch (ArgumentOutOfRangeException exception)
        {
            return Result.Fail<InvoiceLedgerRecordDto>(LedgerErrors.Rule(LedgerErrors.CostCenterInvalidRule, exception.Message));
        }

        var lines = new List<InvoiceLedgerLineDto>(invoice.Lines.Count + 1);
        var position = 0;
        foreach (var line in invoice.Lines)
        {
            position++;
            lines.Add(Line(invoice, debtor, line, position, costCenter, profitAccountFrom));
        }

        // Rundung nur in Hauswährung und nur, wenn es eine Position gibt, deren Konto, Kostenstelle
        // und MwSt.-Code die Zeile übernimmt (usp_INVO_SaveInvoice.sql:1560-1630).
        if (invoice.RoundingDifference != 0m && debtor.IsBaseCurrency && lines.Count > 0)
        {
            var first = lines[0];
            lines.Add(first with
            {
                PositionNumber = position + 1,
                GrossAmount = invoice.RoundingDifference,
                GrossAmountForeign = invoice.RoundingDifference,
                VatAmount = 0m,
                VatAmountForeign = 0m,
                Text = RoundingText,
                IsAdvance = false,
                IsRounding = true,
            });
        }

        var grossHome = invoice.Lines.Sum(line => line.GrossAmount) + (debtor.IsBaseCurrency ? invoice.RoundingDifference : 0m);
        var grossForeign = invoice.Lines.Sum(line => line.GrossAmountForeign);
        var finalizedAt = invoice.FinalizedAt ?? invoice.CreatedAt;
        return Result.Ok(new InvoiceLedgerRecordDto(
            invoice.Id.Value,
            number,
            invoice.Kind,
            invoice.InvoiceDate,
            invoice.ValueDate,
            debtor.CustomerNumber,
            debtor.CustomerAddressNumber,
            debtor.InvoiceAddressNumber,
            debtor.InvoiceContactNumber,
            debtor.AccountProposalNumber,
            debtor.CustomerName,
            debtor.DossierNumber,
            debtor.TargetDossierNumber,
            debtor.DepartmentNumber,
            debtor.BranchNumber,
            invoice.PaymentTermNumber,
            debtor.CurrencyIsoCode,
            debtor.IsBaseCurrency,
            invoice.ExchangeRate,
            grossHome,
            grossForeign,
            invoice.RoundingDifference,
            invoice.AdvanceAmount,
            invoice.PaymentReferenceType,
            invoice.PaymentReference,
            invoice.FinalizedByUserId ?? invoice.ResponsibleUserId,
            finalizedAt,
            lines)
        {
            PaymentSlipKind = invoice.PaymentSlipKind,
            HasOrderLines = invoice.Lines.Any(line => line.OrderPositionId is not null || line.OrderId is not null),
            CostCenter = costCenter,
            ProfitAccountFrom = profitAccountFrom,
            CreatedAt = invoice.CreatedAt,
            CreatorLedgerNumber = parties?.CreatorLedgerNumber ?? debtor.CreatorLedgerNumber,
            FinalizerLedgerNumber = debtor.FinalizerLedgerNumber ?? parties?.FinalizerLedgerNumber,
            ReferenceOrderDossierNumber = debtor.ReferenceOrderDossierNumber ?? parties?.ReferenceOrderDossierNumber,
            CustomerDepartmentNumber = debtor.CustomerDepartmentNumber ?? parties?.CustomerDepartmentNumber,
        });
    }

    private static InvoiceLedgerLineDto Line(
        InvoiceDocument invoice,
        InvoiceDebtorSnapshot debtor,
        InvoiceLine line,
        int position,
        int costCenter,
        int profitAccountFrom)
    {
        var accountNumber = line.LedgerAccountNumber.Trim();
        var (project, lineCostCenter) = LedgerCostCenter.Project(
            debtor.DossierNumber,
            costCenter,
            accountNumber.Length == 0 ? EmptyAccountNumber : accountNumber,
            profitAccountFrom);
        return new InvoiceLedgerLineDto(
            position,
            accountNumber,
            lineCostCenter,
            project,
            line.GrossAmount,
            line.GrossAmountForeign,
            line.VatAmount,
            line.VatAmountForeign,
            line.VatKey,
            line.VatRatePercent ?? 0m,
            ServiceDate(invoice, line),
            InvoiceValues.Truncate(line.ItemName.Trim(), LedgerInterfaceRows.PositionTextMaxLength),
            line.IsAdvance,
            IsRounding: false);
    }

    /// <summary>
    /// Lieferdatum: der Stichtag, an dem der Satz der Position gewählt wurde (R-41, wie
    /// <c>InvoiceComposer</c>): Stichtag der Position, sonst Valutadatum, sonst Periodendatum. Damit
    /// liegt es in der Gültigkeit des Satzes, was das Original nachträglich erzwingt (<c>:1480-1491</c>).
    /// </summary>
    private static DateOnly ServiceDate(InvoiceDocument invoice, InvoiceLine line) =>
        line.ServiceDate
        ?? invoice.ValueDate
        ?? (invoice.PeriodEndDate != default ? invoice.PeriodEndDate : invoice.InvoiceDate);
}
