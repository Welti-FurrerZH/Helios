using Helios.Modules.Warehouse.Domain.Wms.Portal;
using Helios.Modules.Warehouse.Domain.Wms.Portal.Rules;

namespace Helios.Modules.Warehouse.Application.Wms.Portal.Common;

/// <summary>
/// Einstellungen des Kundenportals (Abschnitt <c>Helios:Warehouse:Wms:Portal</c>; Entwurf «Kundenportal» 8.2, 8.8). Der
/// Host liest sie einmal beim Start und prüft sie (<c>PortalSettingsReader</c>).
/// </summary>
public sealed class PortalSettings
{
    /// <summary>Abschnitt in der Konfiguration.</summary>
    public const string SectionName = "Helios:Warehouse:Wms:Portal";

    /// <summary>Name des Portal-Hosts (F-2, V-P4); trägt der Auftraggeber ein.</summary>
    public string PublicHost { get; set; } = string.Empty;

    /// <summary>Anfang der Links in Mails, z. B. <c>https://portal.example.ch</c>; trägt der Auftraggeber ein.</summary>
    public string PublicBaseUrl { get; set; } = string.Empty;

    /// <summary>Sitzung endet nach so vielen Minuten ohne Aktivität (WR-P07, P-F3).</summary>
    public int SessionIdleMinutes { get; set; } = 60;

    /// <summary>Sitzung endet spätestens nach so vielen Stunden (WR-P07, P-F3).</summary>
    public int SessionAbsoluteHours { get; set; } = 12;

    /// <summary>Fehlversuche in Folge bis zur Sperre (WR-P06).</summary>
    public int MaxFailedSignIns { get; set; } = 5;

    /// <summary>Dauer der Sperre in Minuten (WR-P06).</summary>
    public int LockoutMinutes { get; set; } = 15;

    /// <summary>Mindestlänge des Passworts, nie unter 12 (WR-P05).</summary>
    public int PasswordMinLength { get; set; } = PortalLimits.PasswordMinLength;

    /// <summary>Gültigkeit einer Einladung in Stunden (WR-P04).</summary>
    public int InvitationHours { get; set; } = 72;

    /// <summary>Gültigkeit eines Links «Passwort zurücksetzen» in Minuten (WR-P04).</summary>
    public int PasswordResetMinutes { get; set; } = 60;

    /// <summary>Grösste Datei (Bild, Dokument) in MB (WR-P32, WR-P45).</summary>
    public int MaxUploadMegabytes { get; set; } = 10;

    /// <summary>Grösster Anfragekörper mit Dateien in MB (WR-P60).</summary>
    public int MaxRequestMegabytes { get; set; } = 25;

    /// <summary>
    /// Freigegebene Typengruppen (WR-P29): Gruppe → erlaubte Werte, <c>null</c> = alle. Leer: die Vorgabe
    /// (<see cref="PortalTypeGroups.Default"/>, siehe <see cref="TypeGroupsOrDefault"/>).
    /// </summary>
    public Dictionary<int, int[]?> TypeGroups { get; set; } = [];

    /// <summary>Adresse der Disposition für Hinweise und als Ersatz der Bestätigung (WR-P50, P-F2).</summary>
    public string DispositionMail { get; set; } = string.Empty;

    /// <summary>Absender der Portalmails (P-F2).</summary>
    public string MailFrom { get; set; } = string.Empty;

    /// <summary>Rechte des Portal-Systembenutzers <c>portal:&lt;Nr&gt;</c> für die Ports von Teil 1 (B-7, V-P2).</summary>
    public string[] ModulePermissions { get; set; } = [];

    /// <summary>Aufbewahrung des Protokolls in Tagen (WR-P61).</summary>
    public int EventRetentionDays { get; set; } = 365;

    /// <summary>Aufbewahrung beendeter Sitzungen in Tagen (WR-P61).</summary>
    public int SessionRetentionDays { get; set; } = 90;

    /// <summary>Versanddienst der Ausgangsliste (WR-P55).</summary>
    public PortalNotificationSettings Notifications { get; set; } = new();

    public TimeSpan SessionIdleTimeout => TimeSpan.FromMinutes(SessionIdleMinutes);

    public TimeSpan SessionAbsoluteLifetime => TimeSpan.FromHours(SessionAbsoluteHours);

    public TimeSpan LockoutDuration => TimeSpan.FromMinutes(LockoutMinutes);

    /// <summary>Gültigkeit der Einmal-Links.</summary>
    public PortalTokenLifetimes TokenLifetimes() =>
        new(TimeSpan.FromHours(InvitationHours), TimeSpan.FromMinutes(PasswordResetMinutes));

    /// <summary>Die eingestellten Typengruppen; ohne Eintrag die Vorgabe des Entwurfs.</summary>
    public IReadOnlyDictionary<int, int[]?> TypeGroupsOrDefault() =>
        TypeGroups.Count > 0 ? TypeGroups : PortalTypeGroups.Default;
}

/// <summary>Versanddienst der Ausgangsliste (<c>Helios:Warehouse:Wms:Portal:Notifications</c>).</summary>
public sealed class PortalNotificationSettings
{
    /// <summary>Dienst läuft; ohne Eintrag ausserhalb der Entwicklung an, in der Entwicklung aus (wie das Nachfassen).</summary>
    public bool? Enabled { get; set; }

    /// <summary>Abstand der Läufe in Sekunden.</summary>
    public int IntervalSeconds { get; set; } = 60;

    /// <summary>Höchstens so viele Benachrichtigungen je Lauf und Mandant.</summary>
    public int BatchSize { get; set; } = 50;
}
