using Helios.Modules.SystemAdmin.Domain.Departments;
using Helios.Modules.SystemAdmin.Domain.Identity;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.SystemAdmin.Application.Identity;

/// <summary>Einstellungen der Anmeldung. Der Host füllt sie aus dem Abschnitt <c>Helios:Auth</c>.</summary>
public sealed class AuthOptions
{
    public const string SectionName = "Helios:Auth";

    /// <summary>Fehlversuche in Folge, nach denen die Anmeldung vorübergehend gesperrt wird.</summary>
    public int MaxFailedSignIns { get; set; } = 5;

    /// <summary>Dauer der vorübergehenden Sperre in Minuten.</summary>
    public int LockoutMinutes { get; set; } = 15;

    /// <summary>Eine Sitzung endet nach so vielen Minuten ohne Aktivität.</summary>
    public int SessionIdleMinutes { get; set; } = 12 * 60;

    /// <summary>Eine Sitzung endet spätestens nach so vielen Tagen, auch bei Aktivität.</summary>
    public int SessionAbsoluteDays { get; set; } = 7;

    /// <summary>
    /// Ein vom Administrator gesetztes Startpasswort gilt so viele Tage. Danach ist die
    /// Anmeldung damit nicht mehr möglich und es muss ein neues gesetzt werden.
    /// </summary>
    public int StartPasswordValidDays { get; set; } = 7;

    /// <summary>Mindestlänge eines Passworts.</summary>
    public int PasswordMinLength { get; set; } = 12;

    /// <summary>Kennzeichnung der Umgebung in der Oberfläche, z. B. «Test». Leer in der Produktion.</summary>
    public string EnvironmentLabel { get; set; } = string.Empty;

    public TimeSpan LockoutDuration => TimeSpan.FromMinutes(LockoutMinutes);

    public TimeSpan SessionIdleTimeout => TimeSpan.FromMinutes(SessionIdleMinutes);

    public TimeSpan SessionAbsoluteLifetime => TimeSpan.FromDays(SessionAbsoluteDays);
}

/// <summary>Ergebnis einer Passwortprüfung.</summary>
/// <param name="Succeeded">Das Passwort stimmt.</param>
/// <param name="NeedsRehash">Der gespeicherte Hash verwendet veraltete Parameter und soll ersetzt werden.</param>
public readonly record struct PasswordVerification(bool Succeeded, bool NeedsRehash);

/// <summary>Einweg-Hash für Passwörter.</summary>
public interface IPasswordHasher
{
    string Hash(string password);

    PasswordVerification Verify(string passwordHash, string password);

    /// <summary>
    /// Führt eine Prüfung mit gleichem Rechenaufwand aus, wenn es keinen Hash zu prüfen gibt.
    /// So verrät die Antwortzeit nicht, ob ein Anmeldename existiert.
    /// </summary>
    void VerifyAgainstNothing(string password);
}

/// <summary>
/// Datenzugriff der Anmeldung. Arbeitet über Firmen hinweg: vor der Anmeldung steht die
/// Firma der Anfrage noch nicht fest, deshalb nennt jede Methode die Firma ausdrücklich.
/// </summary>
public interface IIdentityStore
{
    Task<IReadOnlyList<Company>> ListLoginCompaniesAsync(CancellationToken cancellationToken);

    Task<Company?> GetCompanyAsync(TenantId companyId, CancellationToken cancellationToken);

    Task<User?> FindUserByNameAsync(string normalizedUserName, CancellationToken cancellationToken);

    Task<User?> GetUserAsync(UserId userId, CancellationToken cancellationToken);

    Task<Membership?> FindMembershipAsync(UserId userId, TenantId companyId, CancellationToken cancellationToken);

    /// <summary>Alle Firmenzuordnungen eines Benutzers, über alle Firmen hinweg.</summary>
    Task<IReadOnlyList<Membership>> ListMembershipsAsync(UserId userId, CancellationToken cancellationToken);

    Task<Role?> GetRoleAsync(RoleId roleId, TenantId companyId, CancellationToken cancellationToken);

    /// <summary>
    /// Die Angaben eines Bereichs der Firma, die eine Sitzung braucht; <c>null</c>, wenn es ihn
    /// in der Firma nicht (mehr) gibt. Nur zum Lesen und ohne Sparten und Standorte.
    /// </summary>
    Task<SessionDepartmentData?> FindSessionDepartmentAsync(DepartmentId departmentId, TenantId companyId, CancellationToken cancellationToken);

    Task AddSessionAsync(Session session, CancellationToken cancellationToken);

    Task<Session?> FindSessionByTokenHashAsync(string tokenHash, CancellationToken cancellationToken);

    Task<Session?> GetSessionAsync(SessionId sessionId, CancellationToken cancellationToken);

    /// <summary>Alle noch nicht beendeten Sitzungen eines Benutzers.</summary>
    Task<IReadOnlyList<Session>> ListOpenSessionsAsync(UserId userId, CancellationToken cancellationToken);

    /// <summary>Liest den Benutzer neu aus der Datenbank, nachdem ein anderer Vorgang ihn geändert hat.</summary>
    Task ReloadAsync(User user, CancellationToken cancellationToken);

    /// <summary>Speichert sofort; nötig, wo ein fehlgeschlagener Befehl dennoch etwas festhalten muss.</summary>
    Task SaveChangesAsync(CancellationToken cancellationToken);
}

/// <summary>Was die Anmeldung von einem Bereich liest.</summary>
/// <param name="SavePath">Verzeichnis für gespeicherte Dokumente des Bereichs; leer, wenn keines eingetragen ist.</param>
public sealed record SessionDepartmentData(DepartmentId Id, int Number, string Abbreviation, string Name, string SavePath);

/// <summary>Der Bereich, in dem der angemeldete Benutzer in der Firma arbeitet.</summary>
/// <param name="Number">Nummer des Bereichs; Teil der Auftrags- und der Rechnungsnummer.</param>
/// <param name="Abbreviation">Abkürzung; Beginn der Offertnummer.</param>
public sealed record SessionDepartment(DepartmentId Id, int Number, string Abbreviation, string Name);

/// <summary>Alles, was über die angemeldete Sitzung einer Anfrage bekannt ist.</summary>
/// <remarks>
/// Die Angaben nach den Rechten entsprechen dem, was das Altsystem nach der Anmeldung aus
/// <c>xsp_Authenticate</c> in die Umgebung übernahm (<c>%COMPANYDEPARTMENT%</c>,
/// <c>%CURRENCYID%</c>, <c>%ISWORKFLOW%</c>, <c>%PERIODCLOSINGDATE%</c>, <c>%PRT1%</c> bis
/// <c>%PRT3%</c>, <c>%EXPORTPATH%</c>). Sie sind wahlfrei, damit von Hand zusammengestellte
/// Sitzungen (Tests) sie weglassen können.
/// </remarks>
public sealed record SessionPrincipal(
    SessionId SessionId,
    UserId UserId,
    string UserName,
    string DisplayName,
    TenantId CompanyId,
    string CompanyName,
    RoleId RoleId,
    string RoleName,
    bool IsAdministrator,
    bool MustChangePassword,
    string LanguageCode,
    string WorkLanguageCode,
    DateTimeOffset ExpiresAt,
    IReadOnlySet<string> Permissions,
    IReadOnlyDictionary<string, AccessRights> ScreenAccess)
{
    /// <summary>
    /// Bereich des Benutzers in dieser Firma; <c>null</c>, wenn die Zuordnung keinen hat oder
    /// der eingetragene Bereich gelöscht ist.
    /// </summary>
    public SessionDepartment? Department { get; init; }

    /// <summary>Hauswährung der Firma (Id einer Währung der Finanz-Stammdaten); <c>null</c>, wenn keine eingetragen ist.</summary>
    public Guid? CurrencyId { get; init; }

    /// <summary>Schalter der Firma «Valutadatum änderbar» (Altsystem: <c>tblCompany.IsWorkFlow</c>).</summary>
    public bool IsInvoiceValueDateEditable { get; init; }

    /// <summary>Datum des Periodenabschlusses der Firma; <c>null</c>, wenn keines eingetragen ist.</summary>
    public DateOnly? PeriodClosingDate { get; init; }

    /// <summary>
    /// Wirksamer «1. Drucker»: der der Zuordnung, sonst der Drucker der Firma für rotes Papier.
    /// Leer, wenn beide leer sind.
    /// </summary>
    public string Printer1 { get; init; } = string.Empty;

    /// <summary>Wirksamer «2. Drucker»: der der Zuordnung, sonst der Drucker der Firma für blaues Papier.</summary>
    public string Printer2 { get; init; } = string.Empty;

    /// <summary>Wirksamer «3. Drucker»: der der Zuordnung, sonst der Rechnungsdrucker der Firma.</summary>
    public string Printer3 { get; init; } = string.Empty;

    /// <summary>
    /// Verzeichnis für gespeicherte Dokumente: das des Bereichs, sonst das der Firma. Ein Pfad
    /// im Dateisystem des Servers; er bleibt auf dem Server und geht nie an die Oberfläche.
    /// </summary>
    public string ExportPath { get; init; } = string.Empty;
}

/// <summary>
/// Hält die Sitzung der laufenden Anfrage. Gesetzt wird sie von der Authentifizierung des
/// Hosts, nachdem das Sitzungs-Token geprüft ist.
/// </summary>
public sealed class SessionContext
{
    public SessionPrincipal? Current { get; private set; }

    public void Set(SessionPrincipal principal) => Current = principal ?? throw new ArgumentNullException(nameof(principal));

    public void Clear() => Current = null;
}

/// <summary>Der angemeldete Benutzer der laufenden Anfrage, gelesen aus der geprüften Sitzung.</summary>
public sealed class SessionCurrentUser(SessionContext sessionContext) : ICurrentUser
{
    public UserId? Id => sessionContext.Current?.UserId;

    public string? UserName => sessionContext.Current?.UserName;

    public TenantId? TenantId => sessionContext.Current?.CompanyId;

    public bool IsAuthenticated => sessionContext.Current is not null;

    public IReadOnlyCollection<string> Permissions =>
        sessionContext.Current is { } principal ? [.. principal.Permissions] : [];

    public bool HasPermission(string permission) =>
        sessionContext.Current?.Permissions.Contains(permission) ?? false;
}
