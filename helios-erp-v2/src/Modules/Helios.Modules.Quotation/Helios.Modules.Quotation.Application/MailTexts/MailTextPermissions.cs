namespace Helios.Modules.Quotation.Application.MailTexts;

/// <summary>
/// Berechtigungen der Maske «Mailtext» (Altsystem: Context <c>MailText</c>). Sie werden in den
/// Handlern auf dem Server geprüft (im Altsystem setzte nur der Client die Zugriffsliste durch).
/// </summary>
public static class MailTextPermissions
{
    /// <summary>Präfix für den Menükatalog; muss dort zum Schlüssel «MailText» eingetragen sein.</summary>
    public const string Prefix = "quotation.mailtexts";

    public const string View = Prefix + ".view";
    public const string Edit = Prefix + ".edit";
    public const string Delete = Prefix + ".delete";
}
