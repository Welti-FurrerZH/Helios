using Helios.Modules.Invoice.Domain.Invoices;

namespace Helios.Modules.Invoice.Domain.Calculation;

/// <summary>Ein Grund, weshalb eine Rechnung nicht abgeschlossen werden kann (R-74).</summary>
/// <param name="Rule">Name der Regel (<see cref="InvoiceRules"/>).</param>
/// <param name="Message">Meldung für den Benutzer.</param>
public sealed record InvoiceFinalizeObstacle(string Rule, string Message);

/// <summary>
/// Statusregeln der Rechnung (Entwurf 3.7, 4.12, R-70, R-74). Übergänge: Vorschlag → 35 (Speichern)
/// → 45 (Abschliessen); kein Weg zurück; Löschen nur aus 35. Das Original schützte definitive
/// Rechnungen nur im Client (F-10).
/// </summary>
public static class InvoiceStatusRules
{
    /// <summary>Nur ein Entwurf (Status 35) ist änderbar.</summary>
    public static bool CanEdit(int status) => status == InvoiceStatus.Draft;

    /// <summary>Nur ein Entwurf (Status 35) ist löschbar.</summary>
    public static bool CanDelete(int status) => status == InvoiceStatus.Draft;

    /// <summary>Gesperrt ab Status 40: weder Ändern noch Löschen.</summary>
    public static bool IsLocked(int status) => status >= InvoiceStatus.LegacyClosed;

    /// <summary>
    /// R-74, R-43: abschliessbar ist ein Entwurf mit mindestens einer Position, in dem jede Position
    /// einen MwSt.-Code trägt und für jeden Code am Stichtag ein Satz gilt.
    /// </summary>
    /// <param name="status">Status der Rechnung.</param>
    /// <param name="amounts">Ergebnis des Rechenwegs.</param>
    public static bool CanFinalize(int status, InvoiceAmountsResult amounts)
    {
        ArgumentNullException.ThrowIfNull(amounts);

        return CanEdit(status)
            && amounts.Lines.Count > 0
            && amounts.LinesWithoutVatCode == 0
            && amounts.GroupsWithoutRate == 0;
    }

    /// <summary>
    /// Alle Gründe aus dem Aggregat selbst, die das Abschliessen verhindern (R-74): Status, keine
    /// Position, Position ohne Kontonummer, ohne MwSt.-Code oder ohne Satz. Sperren von Dossier und
    /// Kunde, Referenz und Versionsmarke prüft der Befehl. Leer = abschliessbar.
    /// </summary>
    /// <param name="invoice">Die Rechnung mit ihren Zeilen.</param>
    /// <param name="amounts">Neu gerechnete Beträge; ohne Angabe werden nur die Zeilen geprüft.</param>
    public static IReadOnlyList<InvoiceFinalizeObstacle> FinalizeObstacles(InvoiceDocument invoice, InvoiceAmountsResult? amounts = null)
    {
        ArgumentNullException.ThrowIfNull(invoice);

        var obstacles = new List<InvoiceFinalizeObstacle>();
        if (!CanEdit(invoice.Status))
        {
            obstacles.Add(new InvoiceFinalizeObstacle(InvoiceRules.NotEditable, "Die Rechnung ist bereits abgeschlossen."));
            return obstacles;
        }

        var lines = invoice.Lines;
        if (lines.Count == 0)
        {
            obstacles.Add(new InvoiceFinalizeObstacle(InvoiceRules.NoLines, "Eine Rechnung ohne Positionen kann nicht abgeschlossen werden."));
            return obstacles;
        }

        var withoutAccount = lines.Count(line => string.IsNullOrWhiteSpace(line.LedgerAccountNumber));
        if (withoutAccount > 0)
        {
            obstacles.Add(new InvoiceFinalizeObstacle(
                InvoiceRules.LineWithoutAccount,
                $"{Positions(withoutAccount)} ohne Konto: Bitte das Konto je Position wählen."));
        }

        var withoutCode = lines.Count(line => line.VatCodeId is null);
        if (withoutCode > 0 || amounts is { LinesWithoutVatCode: > 0 })
        {
            obstacles.Add(new InvoiceFinalizeObstacle(
                InvoiceRules.LineWithoutVatCode,
                $"{Positions(Math.Max(withoutCode, amounts?.LinesWithoutVatCode ?? 0))} ohne MwSt.-Code."));
        }

        var withoutRate = lines.Count(line => line.VatCodeId is not null && line.VatRatePercent is null);
        if (withoutRate > 0 || amounts is { GroupsWithoutRate: > 0 })
        {
            obstacles.Add(new InvoiceFinalizeObstacle(
                InvoiceRules.LineWithoutVatRate,
                "Für mindestens einen MwSt.-Code gilt am Stichtag der Position kein Satz. Bitte Stichtag oder Code prüfen."));
        }

        return obstacles;
    }

    /// <summary>
    /// R-61, R-74: Befunde zum QR-Zahlteil, der mit diesen Momentaufnahmen gedruckt würde
    /// (<see cref="PaymentSlipData.FromSnapshots"/>, geprüft mit <see cref="QrBillPayload.Validate"/>).
    /// Leer, wenn kein Zahlteil fällig ist (<see cref="PaymentSlipData.IsDue"/>) oder die Angaben der
    /// Norm genügen. Zu lange Angaben werden so vor dem Abschliessen erkannt und nie still gekürzt;
    /// <see cref="InvoiceDocument.Finalize"/> lehnt eine Rechnung mit Befund ab.
    /// </summary>
    /// <param name="kind">Rechnungsart.</param>
    /// <param name="slipKind">Art des Zahlteils der Rechnung.</param>
    /// <param name="debtor">Momentaufnahme des Debitors.</param>
    /// <param name="payment">Momentaufnahme der Zahlungsangaben.</param>
    /// <param name="includeReference">
    /// <c>false</c> für die Vorprüfung vor der Nummernvergabe: Die Referenz entsteht erst mit der Nummer.
    /// </param>
    public static IReadOnlyList<InvoiceFinalizeObstacle> PaymentSlipObstacles(
        InvoiceKind kind,
        PaymentSlipKind slipKind,
        InvoiceDebtorSnapshot debtor,
        InvoicePaymentSnapshot payment,
        bool includeReference = true)
    {
        ArgumentNullException.ThrowIfNull(debtor);
        ArgumentNullException.ThrowIfNull(payment);

        if (!PaymentSlipData.IsDue(kind, slipKind, payment))
        {
            return [];
        }

        return
        [
            .. QrBillPayload.Validate(PaymentSlipData.FromSnapshots(debtor, payment), includeReference)
                .Select(finding => new InvoiceFinalizeObstacle(InvoiceRules.PaymentSlipInvalid, "QR-Zahlteil: " + finding)),
        ];
    }

    private static string Positions(int count) => count == 1 ? "1 Position" : $"{count} Positionen";
}
