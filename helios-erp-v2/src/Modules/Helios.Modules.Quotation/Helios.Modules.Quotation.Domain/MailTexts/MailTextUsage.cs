namespace Helios.Modules.Quotation.Domain.MailTexts;

/// <summary>
/// Verwendung eines Mailtextes (Altsystem: <c>tblMailText.intContextType</c>).
/// </summary>
/// <remarks>
/// Das Altsystem kennt nur einen ausgewerteten Wert: <c>10</c> (Context-Typ der Offerte). Der
/// Dienst «QuotationRecalcService» sucht damit je Bereich den Mailtext, mit dem er offene
/// Offerten nach einer Anzahl Tage neu berechnet und dem Kunden noch einmal zustellt
/// (<c>usp_QUOT_RECA_GetQuotation4Recalculation</c>: <c>M.intContextType = 10</c>). Alle übrigen
/// Mailtexte werden über eine Druckvorlage gewählt (<c>tblTemplate.intMailTextDetailID</c>).
/// </remarks>
public enum MailTextUsage
{
    /// <summary>Allgemeiner Mailtext; er wird über eine Druckvorlage gewählt.</summary>
    General = 0,

    /// <summary>Nachfass-Mail zur Offerte: automatischer Versand nach <c>DaysBack</c> Tagen mit neuem Rabatt.</summary>
    QuotationFollowUp = 10,
}

/// <summary>Schreibweise der Verwendung in der API und Zuordnung zum Wert des Altsystems.</summary>
public static class MailTextUsageCodes
{
    public const string General = "general";
    public const string QuotationFollowUp = "quotationFollowUp";

    public static string ToCode(this MailTextUsage usage) =>
        usage == MailTextUsage.QuotationFollowUp ? QuotationFollowUp : General;

    public static bool TryParse(string? code, out MailTextUsage usage)
    {
        switch (code)
        {
            case General:
                usage = MailTextUsage.General;
                return true;
            case QuotationFollowUp:
                usage = MailTextUsage.QuotationFollowUp;
                return true;
            default:
                usage = MailTextUsage.General;
                return false;
        }
    }

    /// <summary>
    /// Verwendung zum Wert des Altsystems. <c>null</c> und <c>0</c> sind «allgemein», <c>10</c>
    /// die Nachfass-Mail; jeder andere Wert ist unbekannt (<c>false</c>) und gilt als «allgemein».
    /// </summary>
    public static bool TryFromLegacy(int? contextType, out MailTextUsage usage)
    {
        switch (contextType)
        {
            case null or 0:
                usage = MailTextUsage.General;
                return true;
            case 10:
                usage = MailTextUsage.QuotationFollowUp;
                return true;
            default:
                usage = MailTextUsage.General;
                return false;
        }
    }
}
