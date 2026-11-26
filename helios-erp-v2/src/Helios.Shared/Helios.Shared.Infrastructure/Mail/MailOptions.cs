using System.Globalization;
using System.Net.Mail;
using Microsoft.Extensions.Configuration;

namespace Helios.Shared.Infrastructure.Mail;

/// <summary>
/// Einstellungen des Mailversands aus dem Abschnitt <c>Helios:Mail</c> (Vorarbeit V-08).
/// </summary>
/// <remarks>
/// <para>
/// Ohne <see cref="Host"/> sendet Helios nicht, sondern hält nur fest, dass gesendet würde
/// (<see cref="RecordingMailSender"/>). Das ist der Stand in der Entwicklung.
/// </para>
/// <para>
/// Das Passwort des Mailkontos gehört nicht hierher: Es steht unter <see cref="PasswordKey"/>
/// ausschliesslich im Geheimnisspeicher (Benutzergeheimnisse in der Entwicklung, im Betrieb die
/// Umgebungsvariable <c>Helios__Mail__Password</c>), nie in einer Datei des Repos (Reg. A-035).
/// Gelesen wird es erst beim Senden; diese Klasse kennt es nicht, damit es in keiner Ausgabe der
/// Einstellungen erscheinen kann.
/// </para>
/// </remarks>
public sealed class MailOptions
{
    /// <summary>Konfigurationsabschnitt.</summary>
    public const string SectionName = "Helios:Mail";

    /// <summary>Schlüssel des Passworts; nur im Geheimnisspeicher.</summary>
    public const string PasswordKey = SectionName + ":Password";

    /// <summary>Vorgabe für den Port: SMTP-Submission mit STARTTLS.</summary>
    public const int DefaultPort = 587;

    /// <summary>Vorgabe für das Zeitlimit eines Versands in Sekunden.</summary>
    public const int DefaultTimeoutSeconds = 30;

    /// <summary>Vorgabe für die Grösse aller Anhänge einer Mail zusammen: 10 MB.</summary>
    public const long DefaultMaxAttachmentBytes = 10L * 1024 * 1024;

    /// <summary>Vorgabe für die Anzahl Empfänger einer Mail.</summary>
    public const int DefaultMaxRecipients = 50;

    /// <summary>Vorgabe für die Anzahl Anhänge einer Mail.</summary>
    public const int DefaultMaxAttachments = 20;

    /// <summary>Port für TLS ab Verbindungsbeginn; <c>System.Net.Mail</c> beherrscht nur STARTTLS.</summary>
    private const int ImplicitTlsPort = 465;

    /// <summary>Name des Mailservers; leer, wenn Helios nicht sendet (Entwicklung).</summary>
    public string Host { get; init; } = string.Empty;

    /// <summary>Port des Mailservers.</summary>
    public int Port { get; init; } = DefaultPort;

    /// <summary>Verschlüsselung über STARTTLS. Mit Benutzername Pflicht.</summary>
    public bool EnableSsl { get; init; } = true;

    /// <summary>Benutzername des Mailkontos; leer, wenn der Server ohne Anmeldung annimmt.</summary>
    public string UserName { get; init; } = string.Empty;

    /// <summary>Absender, wenn die Mail keinen nennt. Er ist immer erlaubt.</summary>
    public string DefaultFrom { get; init; } = string.Empty;

    /// <summary>
    /// Weitere erlaubte Absender: ganze Adressen (<c>offerten@firma.ch</c>) oder Domains
    /// (<c>@firma.ch</c>). Sind weder diese noch <see cref="DefaultFrom"/> eingetragen, gilt jeder
    /// Absender als erlaubt; das ist nur ohne <see cref="Host"/> zulässig.
    /// </summary>
    public IReadOnlyList<string> AllowedFrom { get; init; } = [];

    /// <summary>Zeitlimit eines Versands.</summary>
    public TimeSpan Timeout { get; init; } = TimeSpan.FromSeconds(DefaultTimeoutSeconds);

    /// <summary>Höchstgrösse aller Anhänge einer Mail zusammen in Bytes.</summary>
    public long MaxAttachmentBytes { get; init; } = DefaultMaxAttachmentBytes;

    /// <summary>Höchstzahl der Empfänger einer Mail.</summary>
    public int MaxRecipients { get; init; } = DefaultMaxRecipients;

    /// <summary>Höchstzahl der Anhänge einer Mail.</summary>
    public int MaxAttachments { get; init; } = DefaultMaxAttachments;

    /// <summary><c>true</c>, wenn ein Mailserver eingetragen ist und Helios wirklich sendet.</summary>
    public bool HasServer => Host.Length > 0;

    /// <summary>
    /// Liest und prüft die Einstellungen. Das Passwort wird nur daraufhin angesehen, ob es
    /// vorhanden ist.
    /// </summary>
    /// <param name="configuration">Konfiguration des Hosts.</param>
    /// <returns>Die geprüften Einstellungen.</returns>
    /// <exception cref="InvalidOperationException">Ein Wert ist unzulässig; die Meldung nennt den Schlüssel, nie den Wert.</exception>
    public static MailOptions FromConfiguration(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        var section = configuration.GetSection(SectionName);
        var options = new MailOptions
        {
            Host = Text(section, nameof(Host)),
            Port = (int)Number(section, nameof(Port), DefaultPort, 1, 65535),
            EnableSsl = Flag(section, nameof(EnableSsl), defaultValue: true),
            UserName = Text(section, nameof(UserName)),
            DefaultFrom = Text(section, nameof(DefaultFrom)),
            AllowedFrom = List(section, nameof(AllowedFrom)),
            Timeout = TimeSpan.FromSeconds(Number(section, "TimeoutSeconds", DefaultTimeoutSeconds, 1, 600)),
            MaxAttachmentBytes = Number(section, nameof(MaxAttachmentBytes), DefaultMaxAttachmentBytes, 1, 100L * 1024 * 1024),
            MaxRecipients = (int)Number(section, nameof(MaxRecipients), DefaultMaxRecipients, 1, 500),
            MaxAttachments = (int)Number(section, nameof(MaxAttachments), DefaultMaxAttachments, 1, 100),
        };

        options.Validate(hasPassword: !string.IsNullOrEmpty(configuration[PasswordKey]));
        return options;
    }

    /// <summary>Prüft die Einstellungen untereinander.</summary>
    /// <param name="hasPassword"><c>true</c>, wenn im Geheimnisspeicher ein Passwort steht.</param>
    /// <exception cref="InvalidOperationException">Ein Wert ist unzulässig; die Meldung nennt den Schlüssel, nie den Wert.</exception>
    public void Validate(bool hasPassword)
    {
        if (Host.Any(character => char.IsWhiteSpace(character) || char.IsControl(character)))
        {
            throw Invalid($"{SectionName}:{nameof(Host)} enthält Leer- oder Steuerzeichen.");
        }

        if (DefaultFrom.Length > 0 && !MailAddressRules.TryParse(DefaultFrom, out _))
        {
            throw Invalid($"{SectionName}:{nameof(DefaultFrom)} ist keine gültige Mailadresse.");
        }

        if (AllowedFrom.Any(entry => !IsValidAllowedEntry(entry)))
        {
            throw Invalid(
                $"{SectionName}:{nameof(AllowedFrom)} enthält einen Eintrag, der weder eine Mailadresse noch eine Domain der Form «@firma.ch» ist.");
        }

        if (!HasServer)
        {
            return;
        }

        if (Port == ImplicitTlsPort)
        {
            throw Invalid(
                $"{SectionName}:{nameof(Port)} {ImplicitTlsPort} (TLS ab Verbindungsbeginn) wird nicht unterstützt; Helios sendet mit STARTTLS, üblich über Port {DefaultPort}.");
        }

        if (DefaultFrom.Length == 0 && AllowedFrom.Count == 0)
        {
            throw Invalid(
                $"Für den Versand über {SectionName}:{nameof(Host)} braucht es einen Vorgabe-Absender ({nameof(DefaultFrom)}) oder erlaubte Absender ({nameof(AllowedFrom)}).");
        }

        if (UserName.Length > 0 && !EnableSsl)
        {
            throw Invalid(
                $"Mit {SectionName}:{nameof(UserName)} ist {nameof(EnableSsl)} Pflicht: Das Passwort ginge sonst unverschlüsselt über das Netz.");
        }

        if (UserName.Length > 0 && !hasPassword)
        {
            throw Invalid(
                $"Für {SectionName}:{nameof(UserName)} fehlt das Passwort. Es gehört in den Geheimnisspeicher ({PasswordKey}, als Umgebungsvariable Helios__Mail__Password).");
        }
    }

    /// <summary>
    /// <c>true</c>, wenn <paramref name="address"/> als Absender erlaubt ist: der Vorgabe-Absender,
    /// eine der erlaubten Adressen oder eine Adresse einer erlaubten Domain. Gross- und
    /// Kleinschreibung zählen nicht.
    /// </summary>
    /// <param name="address">Der Absender.</param>
    /// <returns><c>true</c>, wenn der Absender erlaubt ist.</returns>
    public bool IsAllowedSender(MailAddress address)
    {
        ArgumentNullException.ThrowIfNull(address);

        if (DefaultFrom.Length == 0 && AllowedFrom.Count == 0)
        {
            return true;
        }

        if (MailAddressRules.TryParse(DefaultFrom, out var defaultFrom)
            && string.Equals(defaultFrom.Address, address.Address, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        foreach (var entry in AllowedFrom)
        {
            if (entry.StartsWith('@'))
            {
                if (string.Equals(entry[1..], address.Host, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            else if (MailAddressRules.TryParse(entry, out var allowed)
                && string.Equals(allowed.Address, address.Address, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsValidAllowedEntry(string entry) =>
        entry.StartsWith('@')
            ? entry.Length > 1 && MailAddressRules.TryParse("absender" + entry, out _)
            : MailAddressRules.TryParse(entry, out _);

    private static string Text(IConfigurationSection section, string key) => section[key]?.Trim() ?? string.Empty;

    private static bool Flag(IConfigurationSection section, string key, bool defaultValue)
    {
        var value = section[key];
        if (string.IsNullOrWhiteSpace(value))
        {
            return defaultValue;
        }

        return bool.TryParse(value.Trim(), out var parsed)
            ? parsed
            : throw Invalid($"{SectionName}:{key} muss true oder false sein.");
    }

    private static long Number(IConfigurationSection section, string key, long defaultValue, long minimum, long maximum)
    {
        var value = section[key];
        if (string.IsNullOrWhiteSpace(value))
        {
            return defaultValue;
        }

        return long.TryParse(value.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed)
            && parsed >= minimum
            && parsed <= maximum
                ? parsed
                : throw Invalid($"{SectionName}:{key} muss eine ganze Zahl von {minimum} bis {maximum} sein.");
    }

    /// <summary>Eine Liste als Folge von Einträgen oder als ein Text mit «;» oder «,» dazwischen.</summary>
    private static IReadOnlyList<string> List(IConfigurationSection section, string key)
    {
        var list = section.GetSection(key);
        var entries = list.GetChildren().Select(child => child.Value);
        if (!string.IsNullOrWhiteSpace(list.Value))
        {
            entries = entries.Concat(list.Value.Split([';', ',']));
        }

        return [.. entries
            .Select(entry => entry?.Trim() ?? string.Empty)
            .Where(entry => entry.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)];
    }

    private static InvalidOperationException Invalid(string message) => new(message);
}
