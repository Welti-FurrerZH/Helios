using Helios.Shared.Application.Printing;

namespace Helios.Shared.Printing.PaymentSlip;

/// <summary>
/// Prüft einen Zahlteil, bevor etwas dargestellt wird: die Angaben (<see cref="PrintPaymentSlipRules.Validate"/>), den
/// Inhalt des QR-Codes, die Seite und die Stellung im Dokument. Jeder Mangel führt zu einer
/// <see cref="PrintDocumentException"/> mit deutscher Meldung – nie zu einem ungültigen Zahlteil.
/// </summary>
internal static class PaymentSlipChecker
{
    /// <summary>Womit jede Meldung zu den Angaben beginnt.</summary>
    public const string Prefix = "Der Zahlteil ist ungültig: ";

    /// <summary>Nach einem Zahlteil darf nur ein Seitenwechsel folgen: Er steht am Fuss seiner Seite, höchstens einer je Seite.</summary>
    public static void CheckPlacement(IReadOnlyList<PrintBlock> blocks)
    {
        var afterSlip = false;
        foreach (var block in blocks)
        {
            switch (block)
            {
                case null:
                    break;
                case PrintPageBreak:
                    afterSlip = false;
                    break;
                default:
                    if (afterSlip)
                    {
                        throw new PrintDocumentException(
                            "Nach einem Zahlteil darf nur ein Seitenwechsel folgen: Der Zahlteil steht am Fuss seiner Seite.");
                    }

                    afterSlip = block is PrintPaymentSlip;
                    break;
            }
        }
    }

    /// <summary>Prüft die Angaben, den Inhalt des QR-Codes und die Seite.</summary>
    public static void Check(PrintPaymentSlip slip, PrintPageSetup page)
    {
        if (Math.Abs(page.WidthMm - PaymentSlipGeometry.WidthMm) > PaymentSlipGeometry.WidthToleranceMm)
        {
            throw new PrintDocumentException(
                "Der Zahlteil verlangt eine Seite von 210 mm Breite (A4); er ist mit dem Empfangsschein 210 mm breit.");
        }

        if (page.HeightMm - page.MarginTopMm - page.MarginBottomMm < PaymentSlipGeometry.HeightMm)
        {
            throw new PrintDocumentException(
                "Die Seite ist zu niedrig für den Zahlteil: Zwischen dem oberen und dem unteren Rand braucht er 105 mm.");
        }

        Resolve(slip);
    }

    /// <summary>Der Inhalt des QR-Codes zu einem Zahlteil, dessen Angaben gültig sind; sonst die Meldung.</summary>
    /// <exception cref="PrintDocumentException">Die Angaben oder der mitgegebene Inhalt des QR-Codes sind ungültig.</exception>
    public static SwissQrContent Resolve(PrintPaymentSlip slip)
    {
        var findings = new List<string>(PrintPaymentSlipRules.Validate(slip));
        SwissQrContent? content = null;
        if (findings.Count == 0)
        {
            content = SwissQrPayload.Resolve(slip, findings);
        }

        if (findings.Count > 0 || content is null)
        {
            throw new PrintDocumentException(Prefix + string.Join(" ", findings));
        }

        return content;
    }
}
