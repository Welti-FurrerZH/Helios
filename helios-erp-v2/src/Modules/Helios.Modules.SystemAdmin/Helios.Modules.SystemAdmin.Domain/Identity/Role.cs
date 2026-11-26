using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.SystemAdmin.Domain.Identity;

/// <summary>
/// Rechte einer Rolle auf einer Maske. Entspricht den vier Schaltern der Maske
/// «Zugriffsberechtigung» des Altsystems (<c>xst_ContextAccess</c>).
/// </summary>
/// <param name="IsEnabled">«Berechtigt»: die Maske darf geöffnet werden.</param>
/// <param name="IsVisible">«Sichtbar»: der Menüpunkt wird angezeigt.</param>
/// <param name="IsReadOnly">«Nur Lesen»: Neu, Speichern und Löschen sind gesperrt.</param>
/// <param name="CanDelete">«Löschen»: Datensätze dürfen gelöscht werden.</param>
public readonly record struct AccessRights(bool IsEnabled, bool IsVisible, bool IsReadOnly, bool CanDelete)
{
    /// <summary>Kein Zugriff. Gilt für jede Maske, für die eine Rolle keinen Eintrag hat.</summary>
    public static AccessRights None => new(false, false, false, false);

    /// <summary>Voller Zugriff; Vorgabe des Altsystems für neu angelegte Einträge.</summary>
    public static AccessRights Full => new(true, true, false, true);

    public bool MayView => IsEnabled;

    public bool MayEdit => IsEnabled && !IsReadOnly;

    /// <summary>Löschen setzt Schreibrecht voraus: eine schreibgeschützte Maske löscht nichts.</summary>
    public bool MayDelete => IsEnabled && !IsReadOnly && CanDelete;
}

/// <summary>Rechte-Eintrag einer Rolle für eine Maske.</summary>
public sealed class ScreenAccess : Entity<ScreenAccessId>
{
    public const int ScreenKeyMaxLength = 100;

    internal ScreenAccess(ScreenAccessId id, string screenKey, AccessRights rights)
        : base(id)
    {
        ScreenKey = screenKey;
        Apply(rights);
    }

    private ScreenAccess()
    {
        ScreenKey = string.Empty;
    }

    /// <summary>Schlüssel der Maske im Menükatalog, z. B. «Currency».</summary>
    public string ScreenKey { get; private set; }

    public bool IsEnabled { get; private set; }

    public bool IsVisible { get; private set; }

    public bool IsReadOnly { get; private set; }

    public bool CanDelete { get; private set; }

    public AccessRights Rights => new(IsEnabled, IsVisible, IsReadOnly, CanDelete);

    internal void Apply(AccessRights rights)
    {
        IsEnabled = rights.IsEnabled;
        IsVisible = rights.IsVisible;
        IsReadOnly = rights.IsReadOnly;
        CanDelete = rights.CanDelete;
    }
}

/// <summary>
/// Rolle einer Firma mit ihren Rechten je Maske.
/// </summary>
/// <remarks>
/// Altsystem: <c>tblRole</c> und <c>xst_ContextAccess</c>. Dort bedeutete ein fehlender
/// Eintrag vollen Zugriff; hier bedeutet er keinen Zugriff. Die Datenübernahme legt die
/// im Altsystem fehlenden Einträge deshalb ausdrücklich an.
/// </remarks>
public sealed class Role : AuditableEntity<RoleId>
{
    public const int NameMaxLength = 100;
    public const int DescriptionMaxLength = 500;

    private readonly List<ScreenAccess> _access = [];

    private Role(RoleId id)
        : base(id)
    {
        Name = string.Empty;
        Description = string.Empty;
    }

    private Role()
    {
        Name = string.Empty;
        Description = string.Empty;
    }

    public string Name { get; private set; }

    public string Description { get; private set; }

    /// <summary>Schlüssel im Altsystem (<c>tblRole.intRoleID</c>), nur für migrierte Zeilen.</summary>
    public int? LegacyId { get; private set; }

    public IReadOnlyCollection<ScreenAccess> Access => _access.AsReadOnly();

    public static Role Create(RoleId id, string? name, string? description, int? legacyId = null)
    {
        if (id.IsEmpty)
        {
            throw new ArgumentException("Die Id der Rolle darf nicht leer sein.", nameof(id));
        }

        var role = new Role(id) { LegacyId = legacyId };
        role.Change(name, description);
        return role;
    }

    public void Change(string? name, string? description)
    {
        Name = Text.Required(name, NameMaxLength, "systemadmin.role.name_invalid", "Der Name der Rolle");
        Description = Text.Limit(description, DescriptionMaxLength, "systemadmin.role.description_too_long", "Die Beschreibung");
    }

    /// <summary>Rechte der Rolle auf einer Maske; ohne Eintrag kein Zugriff.</summary>
    public AccessRights AccessFor(string? screenKey)
    {
        var key = (screenKey ?? string.Empty).Trim();
        return _access.FirstOrDefault(entry => string.Equals(entry.ScreenKey, key, StringComparison.Ordinal))?.Rights
            ?? AccessRights.None;
    }

    /// <summary>Setzt die Rechte der Rolle auf einer Maske.</summary>
    public void SetAccess(string screenKey, AccessRights rights)
    {
        var key = Text.Required(screenKey, ScreenAccess.ScreenKeyMaxLength, "systemadmin.role.screen_key_invalid", "Der Schlüssel der Maske");
        var existing = _access.FirstOrDefault(entry => string.Equals(entry.ScreenKey, key, StringComparison.Ordinal));
        if (existing is null)
        {
            _access.Add(new ScreenAccess(ScreenAccessId.New(), key, rights));
        }
        else
        {
            existing.Apply(rights);
        }
    }

    /// <summary>
    /// Entfernt alle Rechte-Einträge der Rolle: danach hat sie auf keiner Maske Zugriff
    /// («kein Eintrag = kein Zugriff»).
    /// </summary>
    /// <returns>Schlüssel der Masken, deren Eintrag entfernt wurde, in der bisherigen Reihenfolge.</returns>
    public IReadOnlyList<string> RemoveAllAccess()
    {
        var removed = _access.Select(entry => entry.ScreenKey).ToList();
        _access.Clear();
        return removed;
    }

    /// <summary>
    /// Setzt die Rechte der Rolle auf mehreren Masken in einem Schritt (Maske «Zugriffsberechtigung»).
    /// </summary>
    /// <remarks>
    /// Alle Schlüssel werden geprüft, bevor der erste Eintrag geändert wird: nach einem Fehler
    /// ist die Rolle unverändert. Angaben, die dem heutigen Stand entsprechen, ändern nichts;
    /// insbesondere entsteht für «kein Zugriff» auf einer Maske ohne Eintrag kein leerer Eintrag.
    /// </remarks>
    /// <returns>Schlüssel der Masken, deren Rechte sich geändert haben, in der Reihenfolge der Angaben.</returns>
    public IReadOnlyList<string> SetAccessRange(IEnumerable<(string ScreenKey, AccessRights Rights)> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);

        var requested = new List<(string Key, AccessRights Rights)>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (screenKey, rights) in entries)
        {
            var key = Text.Required(screenKey, ScreenAccess.ScreenKeyMaxLength, "systemadmin.role.screen_key_invalid", "Der Schlüssel der Maske");
            if (!seen.Add(key))
            {
                throw new Helios.Shared.Domain.Exceptions.BusinessRuleViolationException(
                    "systemadmin.role.screen_key_duplicate",
                    $"Die Maske «{key}» ist mehrfach angegeben.");
            }

            requested.Add((key, rights));
        }

        var changed = new List<string>();
        foreach (var (key, rights) in requested)
        {
            if (AccessFor(key) == rights)
            {
                continue;
            }

            SetAccess(key, rights);
            changed.Add(key);
        }

        return changed;
    }
}
