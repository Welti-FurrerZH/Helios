using Helios.Modules.SystemAdmin.Application.Identity;
using Helios.Modules.SystemAdmin.Application.Identity.Devices;
using Helios.Modules.SystemAdmin.Domain.Identity;
using Helios.Modules.SystemAdmin.Domain.Identity.Devices;
using Helios.Modules.SystemAdmin.Tests.Application;
using Helios.Shared.Application.Security;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.SystemAdmin.Tests.Devices;

/// <summary>
/// Datenzugriff der Handgeräte im Speicher. Benutzer und Sitzungen liegen im
/// <see cref="FakeIdentityStore"/>, wie im echten Speicher im selben Kontext.
/// </summary>
internal sealed class FakeSignInDeviceStore(FakeIdentityStore identity) : ISignInDeviceStore
{
    public List<SignInDevice> Devices { get; } = [];

    /// <summary>Firma, die ein neues Gerät beim Speichern erhält (wie die Infrastruktur aus der Sitzung).</summary>
    public TenantId TenantOnAdd { get; set; }

    public Task<IReadOnlyList<User>> FindUsersByAbacusNumberAsync(int abacusNumber, CancellationToken cancellationToken)
    {
        IReadOnlyList<User> result =
        [
            .. identity.Users
                .Where(user => !user.IsDeleted && user.AbacusNumber == abacusNumber)
                .OrderBy(user => user.IsLocked)
                .Take(ISignInDeviceStore.MaxUsersPerPersonnelNumber),
        ];
        return Task.FromResult(result);
    }

    public Task<SignInDevice?> FindDeviceBySecretHashAsync(string secretHash, CancellationToken cancellationToken) =>
        Task.FromResult(Devices.FirstOrDefault(device => !device.IsDeleted && device.SecretHash == secretHash));

    public Task<SignInDevice?> FindDeviceByEnrollmentHashAsync(string codeHash, CancellationToken cancellationToken) =>
        Task.FromResult(Devices.FirstOrDefault(device => !device.IsDeleted && device.EnrollmentCodeHash == codeHash));

    public Task<SignInDevice?> GetDeviceAsync(SignInDeviceId deviceId, TenantId companyId, CancellationToken cancellationToken) =>
        Task.FromResult(Devices.FirstOrDefault(device =>
            !device.IsDeleted && device.Id == deviceId && device.TenantId == companyId.Value));

    public Task<IReadOnlyList<SignInDevice>> ListDevicesAsync(TenantId companyId, CancellationToken cancellationToken)
    {
        IReadOnlyList<SignInDevice> result =
        [
            .. Devices
                .Where(device => !device.IsDeleted && device.TenantId == companyId.Value)
                .OrderBy(device => device.Name, StringComparer.Ordinal),
        ];
        return Task.FromResult(result);
    }

    public Task AddDeviceAsync(SignInDevice device, CancellationToken cancellationToken)
    {
        device.SetTenant(TenantOnAdd);
        Devices.Add(device);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<Session>> ListOpenSessionsOfDeviceAsync(SignInDeviceId deviceId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        IReadOnlyList<Session> result =
        [
            .. identity.Sessions.Where(session => session.DeviceId == deviceId && session.EndedAt is null && session.ExpiresAt > now),
        ];
        return Task.FromResult(result);
    }

    public Task<IReadOnlyList<Session>> ListOpenDeviceSessionsAsync(UserId userId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        IReadOnlyList<Session> result =
        [
            .. identity.Sessions.Where(session =>
                session.UserId == userId && session.DeviceId is not null && session.EndedAt is null && session.ExpiresAt > now),
        ];
        return Task.FromResult(result);
    }

    public Task<IReadOnlyDictionary<UserId, string>> GetUserNamesAsync(IReadOnlyCollection<UserId> userIds, CancellationToken cancellationToken)
    {
        IReadOnlyDictionary<UserId, string> result = identity.Users
            .Where(user => userIds.Contains(user.Id))
            .ToDictionary(user => user.Id, user => user.UserName);
        return Task.FromResult(result);
    }
}

/// <summary>Angemeldeter Verwalter mit frei wählbarer Id, Firma und Rechten.</summary>
internal sealed class DeviceAdminUser(TenantId tenantId, UserId id, params string[] permissions) : ICurrentUser
{
    private readonly HashSet<string> _permissions = new(permissions, StringComparer.Ordinal);

    public UserId? Id { get; } = id;

    public string? UserName => "a.admin";

    public TenantId? TenantId { get; } = tenantId;

    public bool IsAuthenticated => true;

    public IReadOnlyCollection<string> Permissions => _permissions;

    public bool HasPermission(string permission) => _permissions.Contains(permission);
}

/// <summary>
/// Die Welt der Tests am Handgerät: die <see cref="IdentityWorld"/> (Firma, Rolle mit vollem Zugriff
/// auf «Currency», Benutzer «m.muster»), dazu Personal-Nr. und PIN des Benutzers und ein eingerichtetes
/// Gerät der Firma. Als Recht des Handscanners gilt in diesen Tests das der Maske «Currency», als
/// Bereich am Gerät <c>finance.currencies.</c>; die Maske des Handscanners steht noch nicht im Menükatalog.
/// </summary>
internal sealed class DeviceWorld
{
    public const int PersonnelNumber = 4711;

    /// <summary>Erfundene PIN, die alle Regeln erfüllt.</summary>
    public const string Pin = "381946";

    public const string ScannerPermission = "finance.currencies.view";

    /// <summary>Bereich am Gerät in diesen Tests (an Stelle von <c>warehouse.wms.scanner.</c>).</summary>
    public const string ScannerArea = "finance.currencies.";

    public DeviceWorld()
    {
        Identity.Options.DeviceSignInPermission = ScannerPermission;
        Identity.Options.DevicePermissionPrefixes = [ScannerArea];
        Devices = new FakeSignInDeviceStore(Identity.Store) { TenantOnAdd = Identity.Company.Id };
        User.ChangeEmployment(PersonnelNumber, initials: null, jobFunction: null, managementLevel: null);
        User.SetDevicePin(FakePasswordHasher.Current(Pin), mustChange: false, Clock.UtcNow);
        (Device, DeviceSecret) = AddEnrolledDevice("Scanner Lager 1");
    }

    public IdentityWorld Identity { get; } = new();

    public FakeSignInDeviceStore Devices { get; }

    public FakeIdentityStore Store => Identity.Store;

    public FixedClock Clock => Identity.Clock;

    public AuthOptions Options => Identity.Options;

    public FakePasswordHasher Hasher => Identity.Hasher;

    public User User => Identity.User;

    public Company Company => Identity.Company;

    public SignInDevice Device { get; }

    /// <summary>Geheimnis des Geräte-Cookies von <see cref="Device"/>.</summary>
    public string DeviceSecret { get; }

    /// <summary>Legt ein Gerät an und richtet es ein; liefert das Gerät und sein Geheimnis.</summary>
    public (SignInDevice Device, string Secret) AddEnrolledDevice(string name, Company? company = null)
    {
        var device = AddDevice(name, company);
        var (_, codeHash) = EnrollmentCodes.Create();
        device.IssueEnrollmentCode(codeHash, Clock.UtcNow.AddMinutes(15));
        var (secret, secretHash) = SessionTokens.Create();
        device.Enroll(secretHash, Clock.UtcNow);
        return (device, secret);
    }

    /// <summary>Legt ein Gerät an, das noch nicht eingerichtet ist.</summary>
    public SignInDevice AddDevice(string name, Company? company = null)
    {
        var device = SignInDevice.Create(SignInDeviceId.New(), name, "TC52", "SN-" + name, note: null);
        device.SetTenant((company ?? Company).Id);
        Devices.Devices.Add(device);
        return device;
    }

    /// <summary>Gibt einem Benutzer Personal-Nr. und PIN.</summary>
    public void GivePin(User user, int personnelNumber, string pin = Pin, bool mustChange = false)
    {
        user.ChangeEmployment(personnelNumber, initials: null, jobFunction: null, managementLevel: null);
        user.SetDevicePin(FakePasswordHasher.Current(pin), mustChange, Clock.UtcNow);
    }

    public SessionAuthenticator CreateAuthenticator() => new(Store, Clock, Options, Devices);

    public SignInWithPinHandler CreateSignInHandler() => new(Store, Devices, Hasher, CreateAuthenticator(), Clock, Options);

    public SignInWithPin SignInCommand(int personnelNumber = PersonnelNumber, string pin = Pin) =>
        new(personnelNumber, pin, DeviceSecret, IdentityWorld.ClientAddress, IdentityWorld.UserAgent);

    /// <summary>Meldet am Gerät an und liefert das Ergebnis; wirft, wenn es nicht gelingt.</summary>
    public async Task<DeviceSignInResult> SignInAsync()
    {
        var result = await CreateSignInHandler().Handle(SignInCommand(), CancellationToken.None);
        return result.IsSuccess ? result.Value : throw new InvalidOperationException(result.Errors[0].Message);
    }

    /// <summary>Die Sitzung, die eine Anmeldung am Gerät angelegt hat.</summary>
    public Session SessionOf(DeviceSignInResult result) =>
        Store.Sessions.Single(session => session.TokenHash == SessionTokens.Hash(result.SessionToken));

    /// <summary>Verwalter der Firma mit den genannten Rechten.</summary>
    public DeviceAdminUser Admin(params string[] permissions) => new(Company.Id, UserId.New(), permissions);
}
