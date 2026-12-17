using System.Globalization;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;
using Helios.Shared.Domain.Text;

namespace Helios.Modules.Warehouse.Domain.Wms.Portal;

/// <summary>
/// Portal-Einstellungen eines Lagerkunden (Tabelle <c>wms_portal_client_settings</c>; einzige Quelle dieser Felder, A-P20;
/// Original: Felder der Maske «Mandant» mit fremden Spaltennamen <c>strOtherPagesTray</c>, <c>intPriceID</c>). Ohne Freigabe
/// keine Anmeldung (WR-P06).
/// </summary>
public sealed class PortalClientSettings : AuditableEntity<PortalClientSettingsId>
{
    /// <summary>Trennzeichen der Empfänger in der Spalte (wie im Original).</summary>
    public const char RecipientSeparator = ';';

    private List<string> _confirmationRecipients = [];

    private PortalClientSettings(PortalClientSettingsId id)
        : base(id)
    {
    }

    private PortalClientSettings()
    {
    }

    public Guid WmsClientId { get; private set; }

    /// <summary>Portal freigegeben.</summary>
    public bool IsEnabled { get; private set; }

    /// <summary>«E-Mail für Bestätigung»: bis 5 Adressen; leer heisst Disposition (WR-P50).</summary>
    public IReadOnlyList<string> ConfirmationRecipients
    {
        get => _confirmationRecipients.AsReadOnly();
        private set => _confirmationRecipients = [.. value];
    }

    /// <summary>
    /// «Text für E-Mail Bestätigung» als formatierter Text (<c>RichText</c>, geprüft); <c>null</c>: der kurze feste Text
    /// (WR-P53).
    /// </summary>
    public string? ConfirmationText { get; private set; }

    /// <summary>Preise je Artikel im Portal anzeigen (WR-P34; Original <c>intPriceID = 1</c>).</summary>
    public bool ShowItemPrices { get; private set; }

    /// <summary>Altsystem <c>intCompDepID</c>.</summary>
    public int? LegacyId { get; private set; }

    /// <summary>Einstellungen eines Lagerkunden: gesperrt, ohne Empfänger, ohne Text, ohne Preise.</summary>
    public static PortalClientSettings Create(Guid wmsClientId, int? legacyId = null)
    {
        if (wmsClientId == Guid.Empty)
        {
            throw new ArgumentException("Der Lagerkunde muss angegeben sein.", nameof(wmsClientId));
        }

        return new PortalClientSettings(PortalClientSettingsId.New()) { WmsClientId = wmsClientId, LegacyId = legacyId };
    }

    /// <summary>
    /// Ändert alle Felder. Empfänger: höchstens 5 gültige Adressen ohne Doppel; der Text wird geprüft und normalisiert
    /// (<see cref="RichText.Sanitize"/>), ohne sichtbares Zeichen gilt «kein Text».
    /// </summary>
    public void Update(bool isEnabled, IReadOnlyList<string> confirmationRecipients, string? confirmationText, bool showItemPrices)
    {
        var recipients = Recipients(confirmationRecipients);
        var text = RichText.Sanitize(confirmationText);

        IsEnabled = isEnabled;
        _confirmationRecipients = recipients;
        ConfirmationText = RichText.IsEmpty(text) ? null : text;
        ShowItemPrices = showItemPrices;
    }

    /// <summary>Die Empfänger aus der gespeicherten Form «a@b.ch;c@d.ch» (Übernahme von <c>strOtherPagesTray</c>).</summary>
    public static IReadOnlyList<string> SplitRecipients(string? value) =>
        (value ?? string.Empty)
            .Split(new[] { RecipientSeparator, ',' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToList();

    private static List<string> Recipients(IReadOnlyList<string>? values)
    {
        var result = new List<string>();
        foreach (var value in values ?? [])
        {
            var text = PortalText.Clean(value);
            if (text.Length == 0)
            {
                continue;
            }

            if (!PortalText.IsEmail(text))
            {
                throw new BusinessRuleViolationException(
                    PortalRuleNames.RecipientsInvalid,
                    $"«{PortalText.Shorten(text, PortalLimits.EmailMaxLength)}» ist keine gültige E-Mail-Adresse.");
            }

            if (!result.Contains(text, StringComparer.OrdinalIgnoreCase))
            {
                result.Add(text);
            }
        }

        if (result.Count > PortalLimits.MaxRecipients
            || string.Join(RecipientSeparator, result).Length > PortalLimits.RecipientsMaxLength)
        {
            throw new BusinessRuleViolationException(
                PortalRuleNames.RecipientsInvalid,
                string.Create(CultureInfo.InvariantCulture, $"Höchstens {PortalLimits.MaxRecipients} Adressen für die Bestätigung."));
        }

        return result;
    }
}
