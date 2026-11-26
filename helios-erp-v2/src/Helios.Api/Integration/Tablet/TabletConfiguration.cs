using System.Globalization;
using Helios.Modules.Tablet.Application.Common;

namespace Helios.Api.Integration.Tablet;

/// <summary>
/// Liest die Einstellungen der Schnittstelle zum Tablet aus dem Abschnitt <c>Helios:Tablet</c> (Entwurf
/// XOR 3.3; Reg. C-072) nach dem Vorbild <c>DispositionConfiguration</c>. Fehlt ein Wert, gilt die
/// Vorgabe von <see cref="TabletOptions"/> (aus, Probelauf). Eingetragen in
/// <see cref="TabletIntegrationRegistration.AddHeliosTabletIntegration"/> als Singleton.
/// </summary>
/// <remarks>
/// <para>
/// Ein ungültiger Wert bricht den Start ab, statt mit einer falschen Einstellung in eine fremde Ablage
/// zu schreiben. Die Meldungen nennen nur den Namen der Einstellung, nie ihren Wert: Pfade, Konten und
/// Passwörter erscheinen in keinem Protokoll und in keiner Fehlermeldung.
/// </para>
/// <para>
/// Geheimnisse (<c>RootLoginName</c>, <c>RootPassword</c>, <c>ShareUserName</c>, <c>SharePassword</c>)
/// hinterlegt der Auftraggeber im Geheimnisspeicher (Benutzergeheimnisse bzw. Umgebungsvariablen
/// <c>Helios__Tablet__SharePassword</c>), nie in <c>appsettings.json</c>.
/// </para>
/// <para>
/// Pfade müssen vollständig sein, dürfen keine Teile «.» oder «..» und keine unzulässigen Zeichen
/// enthalten und nicht auf denselben Ordner zeigen (<see cref="TabletOptions.Validate"/>): Helios schreibt
/// nur in die konfigurierten Ordner.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// "Tablet": {
///   "Enabled": false, "OutboundEnabled": false, "InboundEnabled": false, "DryRun": true,
///   "OutboundFolder": "\\\\xor-server\\transfer\\Firma\\Dispo2XOR",
///   "InboundFolder": "\\\\xor-server\\transfer\\Firma\\XOR2Dispo",
///   "ArchiveFolder": "D:\\Helios\\Tablet\\Archiv", "ErrorFolder": "D:\\Helios\\Tablet\\Fehler",
///   "DryRunFolder": "D:\\Helios\\Tablet\\Probe", "CompareFolder": "D:\\Helios\\Tablet\\Vergleich",
///   "CompanyFileKey": "1", "PortalCompanyId": 1, "NightlyTime": "18:00",
///   "MasterDataLeadMinutes": 5, "InboundIntervalSeconds": 60, "StuckAfterMinutes": 30,
///   "AutoCloseAfterMonths": 2, "RaiseStatusOnReturn": false, "MaxInboundAttempts": 3, "KeepContentDays": 90,
///   "TenantId": "Id der Firma (GUID); leer: die Dienste laufen nicht"
/// }
/// </code>
/// </example>
public static class TabletConfiguration
{
    private static readonly string[] TimeFormats = ["H:mm", "HH:mm", "H:mm:ss", "HH:mm:ss"];

    /// <summary>Die Einstellungen aus der Konfiguration.</summary>
    /// <param name="configuration">Konfiguration des Hosts.</param>
    /// <exception cref="InvalidOperationException">
    /// Ein Wert ist ungültig (kein Wahrheitswert, keine Zahl, keine Uhrzeit, kein zulässiger Pfad, Zahl
    /// ausserhalb ihrer Grenzen, fehlender Ordner einer eingeschalteten Richtung, Konto ohne Passwort):
    /// Der Start bricht ab.
    /// </exception>
    public static TabletOptions Read(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        var defaults = new TabletOptions();
        var section = configuration.GetSection(TabletOptions.SectionName);
        var problems = new List<string>();

        var options = new TabletOptions
        {
            Enabled = Bool(section, nameof(TabletOptions.Enabled), defaults.Enabled, problems),
            OutboundEnabled = Bool(section, nameof(TabletOptions.OutboundEnabled), defaults.OutboundEnabled, problems),
            InboundEnabled = Bool(section, nameof(TabletOptions.InboundEnabled), defaults.InboundEnabled, problems),
            TenantId = Id(section, nameof(TabletOptions.TenantId), problems),
            DryRun = Bool(section, nameof(TabletOptions.DryRun), defaults.DryRun, problems),
            OutboundFolder = Folder(section, nameof(TabletOptions.OutboundFolder), problems),
            InboundFolder = Folder(section, nameof(TabletOptions.InboundFolder), problems),
            ArchiveFolder = Folder(section, nameof(TabletOptions.ArchiveFolder), problems),
            ErrorFolder = Folder(section, nameof(TabletOptions.ErrorFolder), problems),
            DryRunFolder = Folder(section, nameof(TabletOptions.DryRunFolder), problems),
            CompareFolder = Folder(section, nameof(TabletOptions.CompareFolder), problems),
            CompanyFileKey = Text(section, nameof(TabletOptions.CompanyFileKey)),
            PortalCompanyId = UInt(section, nameof(TabletOptions.PortalCompanyId), defaults.PortalCompanyId, problems),
            RootLoginName = Secret(section, nameof(TabletOptions.RootLoginName)),
            RootPassword = Secret(section, nameof(TabletOptions.RootPassword)),
            ShareUserName = Secret(section, nameof(TabletOptions.ShareUserName)),
            SharePassword = Secret(section, nameof(TabletOptions.SharePassword)),
            NightlyTime = Time(section, nameof(TabletOptions.NightlyTime), defaults.NightlyTime, problems),
            MasterDataLeadMinutes = Int(section, nameof(TabletOptions.MasterDataLeadMinutes), defaults.MasterDataLeadMinutes, problems),
            InboundIntervalSeconds = Int(section, nameof(TabletOptions.InboundIntervalSeconds), defaults.InboundIntervalSeconds, problems),
            StuckAfterMinutes = Int(section, nameof(TabletOptions.StuckAfterMinutes), defaults.StuckAfterMinutes, problems),
            AutoCloseAfterMonths = Int(section, nameof(TabletOptions.AutoCloseAfterMonths), defaults.AutoCloseAfterMonths, problems),
            RaiseStatusOnReturn = Bool(section, nameof(TabletOptions.RaiseStatusOnReturn), defaults.RaiseStatusOnReturn, problems),
            MaxInboundAttempts = Int(section, nameof(TabletOptions.MaxInboundAttempts), defaults.MaxInboundAttempts, problems),
            KeepContentDays = Int(section, nameof(TabletOptions.KeepContentDays), defaults.KeepContentDays, problems),
            DocumentBaseUrl = string.IsNullOrWhiteSpace(section[nameof(TabletOptions.DocumentBaseUrl)])
                ? null
                : section[nameof(TabletOptions.DocumentBaseUrl)]!.Trim(),
        };

        // Die Regeln über mehrere Einstellungen (Grenzen, Ordner je Richtung, Konto mit Passwort) prüft
        // das Modul selbst; die Meldungen dort nennen ebenfalls nur Namen.
        problems.AddRange(options.Validate());
        if (problems.Count > 0)
        {
            throw new InvalidOperationException(
                "Die Einstellungen der Schnittstelle zum Tablet sind ungültig: " + string.Join(" ", problems.Distinct()));
        }

        return options;
    }

    private static string Key(string name) => $"{TabletOptions.SectionName}:{name}";

    private static bool Bool(IConfigurationSection section, string name, bool fallback, List<string> problems)
    {
        var value = section[name];
        if (string.IsNullOrWhiteSpace(value))
        {
            return fallback;
        }

        if (bool.TryParse(value.Trim(), out var parsed))
        {
            return parsed;
        }

        problems.Add($"{Key(name)} muss true oder false sein.");
        return fallback;
    }

    private static int Int(IConfigurationSection section, string name, int fallback, List<string> problems)
    {
        var value = section[name];
        if (string.IsNullOrWhiteSpace(value))
        {
            return fallback;
        }

        if (int.TryParse(value.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed))
        {
            return parsed;
        }

        problems.Add($"{Key(name)} muss eine ganze Zahl sein.");
        return fallback;
    }

    private static uint UInt(IConfigurationSection section, string name, uint fallback, List<string> problems)
    {
        var value = section[name];
        if (string.IsNullOrWhiteSpace(value))
        {
            return fallback;
        }

        if (uint.TryParse(value.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var parsed))
        {
            return parsed;
        }

        problems.Add($"{Key(name)} muss eine ganze Zahl ab 0 sein.");
        return fallback;
    }

    private static TimeOnly Time(IConfigurationSection section, string name, TimeOnly fallback, List<string> problems)
    {
        var value = section[name];
        if (string.IsNullOrWhiteSpace(value))
        {
            return fallback;
        }

        if (TimeOnly.TryParseExact(value.Trim(), TimeFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
        {
            return parsed;
        }

        problems.Add($"{Key(name)} ist keine Uhrzeit (erwartet z. B. 18:00).");
        return fallback;
    }

    private static string Text(IConfigurationSection section, string name) => section[name]?.Trim() ?? string.Empty;

    /// <summary>Die Id einer Firma (Mandant); leer ergibt <see cref="Guid.Empty"/> (die Dienste laufen dann nicht).</summary>
    private static Guid Id(IConfigurationSection section, string name, List<string> problems)
    {
        var value = section[name];
        if (string.IsNullOrWhiteSpace(value))
        {
            return Guid.Empty;
        }

        if (Guid.TryParse(value.Trim(), out var parsed))
        {
            return parsed;
        }

        problems.Add($"{Key(name)} muss die Id einer Firma sein (GUID).");
        return Guid.Empty;
    }

    /// <summary>Ein Geheimnis wird nur gelesen, nie gekürzt, verändert oder in einer Meldung genannt.</summary>
    private static string Secret(IConfigurationSection section, string name) => section[name] ?? string.Empty;

    /// <summary>
    /// Ein Ordner: leer oder ein Pfad ohne unzulässige Zeichen und ohne Teile «.» und «..» (kein Ausweichen
    /// aus dem konfigurierten Ordner). Ob er vollständig ist, prüft <see cref="TabletOptions.Validate"/>.
    /// </summary>
    private static string Folder(IConfigurationSection section, string name, List<string> problems)
    {
        var value = section[name]?.Trim() ?? string.Empty;
        if (value.Length == 0)
        {
            return value;
        }

        var parts = value.Split(['\\', '/'], StringSplitOptions.RemoveEmptyEntries);
        if (value.IndexOfAny(Path.GetInvalidPathChars()) >= 0 || parts.Any(part => part is "." or ".."))
        {
            problems.Add($"{Key(name)} ist kein zulässiger Pfad (keine Teile «.» oder «..», keine unzulässigen Zeichen).");
        }

        return value;
    }
}
