using System.Globalization;
using Helios.Modules.Warehouse.Application.Wms.Portal.Common;
using Helios.Modules.Warehouse.Domain.Wms.Portal;
using Microsoft.Extensions.Configuration;

namespace Helios.Modules.Warehouse.Infrastructure.Persistence.Wms.Portal;

/// <summary>
/// Liest den Abschnitt <c>Helios:Warehouse:Wms:Portal</c> einmal und prüft ihn. Fehlende Schlüssel erhalten die Vorgaben;
/// ein unzulässiger Wert verhindert den Start mit einer Meldung, die den Schlüssel nennt, nie den Wert.
/// </summary>
public static class PortalSettingsReader
{
    /// <summary>Liest die Einstellungen; ohne Konfiguration die Vorgaben.</summary>
    /// <exception cref="InvalidOperationException">Ein Wert ist unzulässig.</exception>
    public static PortalSettings Read(IConfiguration? configuration)
    {
        var settings = new PortalSettings();
        if (configuration is null)
        {
            return settings;
        }

        var section = configuration.GetSection(PortalSettings.SectionName);
        settings.PublicHost = Text(section, nameof(PortalSettings.PublicHost));
        settings.PublicBaseUrl = Url(section, nameof(PortalSettings.PublicBaseUrl));
        settings.SessionIdleMinutes = Number(section, nameof(PortalSettings.SessionIdleMinutes), settings.SessionIdleMinutes, 1, 24 * 60);
        settings.SessionAbsoluteHours = Number(section, nameof(PortalSettings.SessionAbsoluteHours), settings.SessionAbsoluteHours, 1, 7 * 24);
        settings.MaxFailedSignIns = Number(section, nameof(PortalSettings.MaxFailedSignIns), settings.MaxFailedSignIns, 1, 100);
        settings.LockoutMinutes = Number(section, nameof(PortalSettings.LockoutMinutes), settings.LockoutMinutes, 1, 24 * 60);
        settings.PasswordMinLength = Number(
            section, nameof(PortalSettings.PasswordMinLength), settings.PasswordMinLength, PortalLimits.PasswordMinLength, PortalLimits.PasswordMaxLength);
        settings.InvitationHours = Number(section, nameof(PortalSettings.InvitationHours), settings.InvitationHours, 1, 30 * 24);
        settings.PasswordResetMinutes = Number(section, nameof(PortalSettings.PasswordResetMinutes), settings.PasswordResetMinutes, 5, 24 * 60);
        settings.MaxUploadMegabytes = Number(section, nameof(PortalSettings.MaxUploadMegabytes), settings.MaxUploadMegabytes, 1, 50);
        settings.MaxRequestMegabytes = Number(
            section, nameof(PortalSettings.MaxRequestMegabytes), settings.MaxRequestMegabytes, settings.MaxUploadMegabytes, 100);
        settings.TypeGroups = TypeGroups(section.GetSection(nameof(PortalSettings.TypeGroups)));
        settings.DispositionMail = Email(section, nameof(PortalSettings.DispositionMail));
        settings.MailFrom = Email(section, nameof(PortalSettings.MailFrom));
        settings.ModulePermissions = List(section.GetSection(nameof(PortalSettings.ModulePermissions)));
        settings.EventRetentionDays = Number(section, nameof(PortalSettings.EventRetentionDays), settings.EventRetentionDays, 30, 3650);
        settings.SessionRetentionDays = Number(section, nameof(PortalSettings.SessionRetentionDays), settings.SessionRetentionDays, 1, 3650);

        var notifications = section.GetSection(nameof(PortalSettings.Notifications));
        settings.Notifications = new PortalNotificationSettings
        {
            Enabled = Flag(notifications, nameof(PortalNotificationSettings.Enabled)),
            IntervalSeconds = Number(notifications, nameof(PortalNotificationSettings.IntervalSeconds), settings.Notifications.IntervalSeconds, 10, 3600),
            BatchSize = Number(notifications, nameof(PortalNotificationSettings.BatchSize), settings.Notifications.BatchSize, 1, 500),
        };
        return settings;
    }

    private static string Text(IConfigurationSection section, string key) => (section[key] ?? string.Empty).Trim();

    private static int Number(IConfigurationSection section, string key, int fallback, int min, int max)
    {
        var text = Text(section, key);
        if (text.Length == 0)
        {
            return fallback;
        }

        return int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) && value >= min && value <= max
            ? value
            : throw Invalid(section, key, string.Create(CultureInfo.InvariantCulture, $"eine ganze Zahl von {min} bis {max} sein"));
    }

    private static bool? Flag(IConfigurationSection section, string key)
    {
        var text = Text(section, key);
        if (text.Length == 0)
        {
            return null;
        }

        return bool.TryParse(text, out var value) ? value : throw Invalid(section, key, "true oder false sein");
    }

    private static string Email(IConfigurationSection section, string key)
    {
        var text = Text(section, key);
        return text.Length == 0 || PortalText.IsEmail(text) ? text : throw Invalid(section, key, "eine E-Mail-Adresse sein");
    }

    private static string Url(IConfigurationSection section, string key)
    {
        var text = Text(section, key).TrimEnd('/');
        return text.Length == 0
            || (Uri.TryCreate(text, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttps || uri.IsLoopback) && string.IsNullOrEmpty(uri.Query))
            ? text
            : throw Invalid(section, key, "eine absolute https-Adresse ohne Abfrageteil sein");
    }

    private static string[] List(IConfigurationSection section) =>
        section.GetChildren()
            .Select(child => (child.Value ?? string.Empty).Trim())
            .Where(value => value.Length > 0)
            .Distinct(StringComparer.Ordinal)
            .ToArray();

    // JSON { "1092": [14, 15], "1072": null }: Gruppe mit Kindern = Werteliste; JSON null (Wert "") = alle Werte; eine leere
    // Liste (Wert null, ohne Kinder) = kein Wert. Ohne Abschnitt gilt die Vorgabe (PortalSettings.TypeGroupsOrDefault).
    private static Dictionary<int, int[]?> TypeGroups(IConfigurationSection section)
    {
        var result = new Dictionary<int, int[]?>();
        foreach (var group in section.GetChildren())
        {
            if (!int.TryParse(group.Key, NumberStyles.Integer, CultureInfo.InvariantCulture, out var key) || key <= 0)
            {
                throw Invalid(section, group.Key, "eine Gruppennummer ab 1 sein");
            }

            var children = group.GetChildren().ToList();
            if (children.Count == 0)
            {
                result[key] = group.Value is null ? [] : null;
                continue;
            }

            var values = new List<int>();
            foreach (var child in children)
            {
                if (!int.TryParse((child.Value ?? string.Empty).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) || value < 0)
                {
                    throw Invalid(group, child.Key, "eine Typnummer ab 0 sein");
                }

                values.Add(value);
            }

            result[key] = [.. values.Distinct()];
        }

        return result;
    }

    private static InvalidOperationException Invalid(IConfigurationSection section, string key, string expectation) =>
        new($"Die Einstellung {section.Path}:{key} muss {expectation}.");
}
