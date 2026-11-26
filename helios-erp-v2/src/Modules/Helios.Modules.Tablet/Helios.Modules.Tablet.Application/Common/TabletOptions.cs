using System.Text;
using Helios.Modules.Tablet.Domain.Format;

namespace Helios.Modules.Tablet.Application.Common;

/// <summary>
/// Einstellungen der Schnittstelle aus dem Abschnitt <c>Helios:Tablet</c> (Entwurf 3.3; Reg. C-072,
/// C-075). Das Modul trägt die Vorgaben ein (<c>services.TryAddSingleton(new TabletOptions())</c>); der
/// Host ersetzt sie durch die gelesenen Werte (<c>TabletConfiguration.Read</c>, Paket X2). Vorgabe:
/// aus (<see cref="Enabled"/> = <c>false</c>) und Probelauf (<see cref="DryRun"/> = <c>true</c>).
/// </summary>
/// <remarks>
/// Geheimnisse (<see cref="RootLoginName"/>, <see cref="RootPassword"/>, <see cref="ShareUserName"/>,
/// <see cref="SharePassword"/>) gehören in den Geheimnisspeicher, nie in die Datenbank, ein Protokoll
/// oder eine Fehlermeldung; <see cref="object.ToString"/> zeigt sie nicht.
/// </remarks>
/// <example>
/// <code>
/// "Helios": { "Tablet": {
///   "Enabled": false, "OutboundEnabled": false, "InboundEnabled": false, "DryRun": true,
///   "OutboundFolder": "\\\\server\\transfer\\Firma\\Dispo2XOR", "InboundFolder": "\\\\server\\transfer\\Firma\\XOR2Dispo",
///   "ArchiveFolder": "D:\\Helios\\Tablet\\Archiv", "ErrorFolder": "D:\\Helios\\Tablet\\Fehler",
///   "DryRunFolder": "D:\\Helios\\Tablet\\Probe", "CompareFolder": "D:\\Helios\\Tablet\\Vergleich",
///   "CompanyFileKey": "1", "PortalCompanyId": 1, "NightlyTime": "18:00",
///   "TenantId": "00000000-0000-0000-0000-000000000000" } }
/// </code>
/// </example>
public sealed record TabletOptions
{
    /// <summary>Name des Konfigurationsabschnitts.</summary>
    public const string SectionName = "Helios:Tablet";

    /// <summary>Hauptschalter; ohne ihn meldet <c>IMobilePaperTransfer.IsAvailable</c> <c>false</c>. Vorgabe aus.</summary>
    public bool Enabled { get; init; }

    /// <summary>Richtung Hindateien (Einführung 7.2). Vorgabe aus.</summary>
    public bool OutboundEnabled { get; init; }

    /// <summary>Richtung Rückdateien (Einführung 7.2). Vorgabe aus.</summary>
    public bool InboundEnabled { get; init; }

    /// <summary>
    /// Der Mandant (Id der Firma), für den die Schnittstelle arbeitet: Die Ordner, <see cref="CompanyFileKey"/>
    /// und <see cref="PortalCompanyId"/> gehören genau einer Firma. Nur für ihn laufen die Dienste
    /// <c>tablet-outbound</c> und <c>tablet-inbound</c> und gelten die Befehle des Ausgangs; leer (Vorgabe)
    /// laufen sie für keinen Mandanten.
    /// </summary>
    public Guid TenantId { get; init; }

    /// <summary>
    /// Probelauf: Hindateien gehen nach <see cref="DryRunFolder"/>, nie in den echten Ordner;
    /// Rückdateien werden gelesen, aber nicht verschoben und nicht verbucht. Vorgabe an.
    /// </summary>
    public bool DryRun { get; init; } = true;

    /// <summary>Ordner «Dispo2XOR» (Hindateien).</summary>
    public string OutboundFolder { get; init; } = string.Empty;

    /// <summary>Ordner «XOR2Dispo» (Rückdateien).</summary>
    public string InboundFolder { get; init; } = string.Empty;

    /// <summary>Eigene Ablage gelesener Rückdateien (nicht der Ordner <c>Save</c> der XOR-Seite).</summary>
    public string ArchiveFolder { get; init; } = string.Empty;

    /// <summary>Eigene Ablage fehlerhafter Rückdateien.</summary>
    public string ErrorFolder { get; init; } = string.Empty;

    /// <summary>Probeordner für Hindateien im Probelauf.</summary>
    public string DryRunFolder { get; init; } = string.Empty;

    /// <summary>Ordner der Vergleichsläufe (Unterordner «Dispo2XOR» und «XOR2Dispo», 7.3).</summary>
    public string CompareFolder { get; init; } = string.Empty;

    /// <summary>Erste Zahl im Dateinamen (Erhebung: «1»); nur Ziffern und Buchstaben.</summary>
    public string CompanyFileKey { get; init; } = string.Empty;

    /// <summary><c>comp_id</c> der Wurzel; muss in der Rückdatei gleich sein (XR-32).</summary>
    public uint PortalCompanyId { get; init; }

    /// <summary>Geheimnis: <c>loginname</c> der Wurzel (XF-01); Vorgabe leer.</summary>
    public string RootLoginName { get; init; } = string.Empty;

    /// <summary>Geheimnis: <c>password</c> der Wurzel (XF-01); Vorgabe leer.</summary>
    public string RootPassword { get; init; } = string.Empty;

    /// <summary>
    /// Geheimnis: Dienstkonto für die Übergabeordner (Reg. C-072), z. B. «FIRMA\dienst». Gesetzt verbindet
    /// sich Helios vor jedem Zugriff mit diesem Konto; leer gilt das Konto des Prozesses.
    /// </summary>
    public string ShareUserName { get; init; } = string.Empty;

    /// <summary>Geheimnis: Passwort des Dienstkontos; hinterlegt der Auftraggeber selbst.</summary>
    public string SharePassword { get; init; } = string.Empty;

    /// <summary>Uhrzeit des Abendlaufs, Schweizer Zeit (Reg. C-059: gegen 18 Uhr). Vorgabe 18:00.</summary>
    public TimeOnly NightlyTime { get; init; } = new(18, 0);

    /// <summary>Abstand zwischen Listen und Aufträgen in Minuten (XR-06, XF-11). Vorgabe 5.</summary>
    public int MasterDataLeadMinutes { get; init; } = 5;

    /// <summary>Takt des Einlesens in Sekunden. Vorgabe 60.</summary>
    public int InboundIntervalSeconds { get; init; } = 60;

    /// <summary>Ab wann eine nicht abgeholte Hindatei «hängt», in Minuten. Vorgabe 30.</summary>
    public int StuckAfterMinutes { get; init; } = 30;

    /// <summary>Frist für «automatisch schliessen» in Monaten (XR-14). Vorgabe 2.</summary>
    public int AutoCloseAfterMonths { get; init; } = 2;

    /// <summary>Etappe nach der Rückmeldung auf 30 heben (XR-27). Vorgabe nein (Reg. C-075).</summary>
    public bool RaiseStatusOnReturn { get; init; }

    /// <summary>Versuche je Rückdatei, dann Fehlerordner (XF-08). Vorgabe 3.</summary>
    public int MaxInboundAttempts { get; init; } = 3;

    /// <summary>Tage, die der Inhalt geschriebener Hindateien gespeichert bleibt. Vorgabe 90.</summary>
    public int KeepContentDays { get; init; } = 90;

    /// <summary>Adresse für <c>ORDER_SUPPLEMENT</c> (XR-09); leer: keine Zusätze.</summary>
    public string? DocumentBaseUrl { get; init; }

    /// <summary>Hindateien werden geschrieben (Hauptschalter und Richtung).</summary>
    public bool IsOutboundActive => Enabled && OutboundEnabled;

    /// <summary>Rückdateien werden gelesen (Hauptschalter und Richtung).</summary>
    public bool IsInboundActive => Enabled && InboundEnabled;

    /// <summary>Ein Dienstkonto für die Ablage ist gesetzt (Reg. C-072).</summary>
    public bool HasShareAccount => !string.IsNullOrWhiteSpace(ShareUserName);

    /// <summary>Ein Mandant ist eingestellt (<see cref="TenantId"/>).</summary>
    public bool HasTenant => TenantId != Guid.Empty;

    /// <summary>Ordner, in den Hindateien gehen: im Probelauf der Probeordner, nie «Dispo2XOR» (7.2).</summary>
    public TabletFolderKind OutboundTarget => DryRun ? TabletFolderKind.DryRun : TabletFolderKind.Outbound;

    /// <summary>Wurzel der <c>IMPORT</c>-Dateien im Ordner «Dispo2XOR» (mit den Zugangsdaten, falls gesetzt).</summary>
    public TabletFileHeader FileHeader => new(PortalCompanyId, RootLoginName ?? string.Empty, RootPassword ?? string.Empty);

    /// <summary>
    /// Wurzel des gespeicherten Inhalts (<c>outbound_files.content</c>): immer ohne Zugangsdaten (XF-01).
    /// Die Zugangsdaten kommen erst beim Schreiben in den Ordner dazu.
    /// </summary>
    public TabletFileHeader ContentFileHeader => TabletFileHeader.WithoutCredentials(PortalCompanyId);

    /// <summary><c>true</c>, wenn <paramref name="tenantId"/> der eingestellte Mandant ist; ohne Einstellung nie.</summary>
    public bool IsTenant(Guid tenantId) => HasTenant && tenantId == TenantId;

    /// <summary>
    /// Prüft die Einstellungen; leer, wenn sie gültig sind. Die Meldungen nennen nur Namen von
    /// Einstellungen, nie Werte. Ohne <see cref="Enabled"/> werden nur die Zahlen geprüft.
    /// </summary>
    public IReadOnlyList<string> Validate()
    {
        var problems = new List<string>();
        Range(problems, nameof(MasterDataLeadMinutes), MasterDataLeadMinutes, 0, 240);
        Range(problems, nameof(InboundIntervalSeconds), InboundIntervalSeconds, 10, 3600);
        Range(problems, nameof(StuckAfterMinutes), StuckAfterMinutes, 1, 1440);
        Range(problems, nameof(AutoCloseAfterMonths), AutoCloseAfterMonths, 1, 120);
        Range(problems, nameof(MaxInboundAttempts), MaxInboundAttempts, 1, 50);
        Range(problems, nameof(KeepContentDays), KeepContentDays, 1, 3650);

        if (HasShareAccount && string.IsNullOrEmpty(SharePassword))
        {
            problems.Add($"{SectionName}:{nameof(SharePassword)} fehlt zum gesetzten {nameof(ShareUserName)} (Geheimnisspeicher).");
        }

        if (!string.IsNullOrWhiteSpace(DocumentBaseUrl)
            && (!Uri.TryCreate(DocumentBaseUrl, UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp)))
        {
            problems.Add($"{SectionName}:{nameof(DocumentBaseUrl)} ist keine gültige Adresse (http oder https).");
        }

        var folders = new (string Name, string Value)[]
        {
            (nameof(OutboundFolder), OutboundFolder),
            (nameof(InboundFolder), InboundFolder),
            (nameof(ArchiveFolder), ArchiveFolder),
            (nameof(ErrorFolder), ErrorFolder),
            (nameof(DryRunFolder), DryRunFolder),
            (nameof(CompareFolder), CompareFolder),
        };
        foreach (var (name, value) in folders)
        {
            if (!string.IsNullOrWhiteSpace(value) && !Path.IsPathFullyQualified(value))
            {
                problems.Add($"{SectionName}:{name} muss ein vollständiger Pfad sein.");
            }
        }

        var used = folders.Where(folder => !string.IsNullOrWhiteSpace(folder.Value)).ToList();
        foreach (var group in used.GroupBy(folder => Normalize(folder.Value), StringComparer.OrdinalIgnoreCase).Where(group => group.Count() > 1))
        {
            problems.Add($"{SectionName}: {string.Join(", ", group.Select(folder => folder.Name))} zeigen auf denselben Ordner.");
        }

        if (!Enabled)
        {
            return problems;
        }

        if (string.IsNullOrWhiteSpace(CompanyFileKey) || !CompanyFileKey.All(char.IsAsciiLetterOrDigit) || CompanyFileKey.Length > 20)
        {
            problems.Add($"{SectionName}:{nameof(CompanyFileKey)} muss aus Ziffern und Buchstaben bestehen.");
        }

        if (PortalCompanyId == 0)
        {
            problems.Add($"{SectionName}:{nameof(PortalCompanyId)} fehlt.");
        }

        if (OutboundEnabled)
        {
            Required(problems, DryRun ? nameof(DryRunFolder) : nameof(OutboundFolder), DryRun ? DryRunFolder : OutboundFolder);
        }

        if (InboundEnabled)
        {
            Required(problems, nameof(InboundFolder), InboundFolder);
            Required(problems, nameof(ArchiveFolder), ArchiveFolder);
            Required(problems, nameof(ErrorFolder), ErrorFolder);
        }

        return problems;
    }

    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("Enabled = ").Append(Enabled)
            .Append(", OutboundEnabled = ").Append(OutboundEnabled)
            .Append(", InboundEnabled = ").Append(InboundEnabled)
            .Append(", DryRun = ").Append(DryRun)
            .Append(", TenantId = ").Append(TenantId)
            .Append(", CompanyFileKey = ").Append(CompanyFileKey)
            .Append(", PortalCompanyId = ").Append(PortalCompanyId)
            .Append(", NightlyTime = ").Append(NightlyTime.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture))
            .Append(", RootCredentials = ").Append(string.IsNullOrEmpty(RootLoginName) && string.IsNullOrEmpty(RootPassword) ? "(leer)" : "***")
            .Append(", ShareAccount = ").Append(HasShareAccount ? "***" : "(leer)");
        return true;
    }

    private static void Range(List<string> problems, string name, int value, int min, int max)
    {
        if (value < min || value > max)
        {
            problems.Add($"{SectionName}:{name} muss zwischen {min} und {max} liegen.");
        }
    }

    private static void Required(List<string> problems, string name, string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            problems.Add($"{SectionName}:{name} fehlt.");
        }
    }

    private static string Normalize(string path) => path.Trim().TrimEnd('\\', '/');
}

/// <summary>Berechtigungen der Schnittstelle (Entwurf 5.6). Geprüft wird auf dem Server.</summary>
public static class TabletPermissions
{
    /// <summary>Präfix (Menüschlüssel <c>ExportMaster</c>).</summary>
    public const string Prefix = "tablet.transfer";

    /// <summary>Protokoll und Dialog «Transferstatus» sehen.</summary>
    public const string View = Prefix + ".view";

    /// <summary>«Transfer manuell», Listen senden, zurückziehen, neu senden, erneut verbuchen.</summary>
    public const string Send = Prefix + ".send";

    /// <summary>Einführung: Zähler der Schlüssel, Vergleichsläufe, Werte im Vergleich sehen.</summary>
    public const string Admin = Prefix + ".admin";

    /// <summary>Nur die Systembenutzer <c>system:tablet-outbound</c> und <c>system:tablet-inbound</c>.</summary>
    public const string Run = Prefix + ".run";
}
