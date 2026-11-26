namespace Helios.Modules.SystemAdmin.Application;

/// <summary>Markiert die Assembly für die Registrierung von Handlern und Validatoren.</summary>
public sealed class AssemblyMarker
{
    private AssemblyMarker()
    {
    }
}

/// <summary>Berechtigungen des Moduls Systemverwaltung.</summary>
public static class SystemAdminPermissions
{
    /// <summary>
    /// Kennzeichen «Administrator» der Firmenzuordnung. Schaltet einzelne Funktionen frei,
    /// ersetzt aber nicht die Rechte der Rolle.
    /// </summary>
    public const string Administrator = "system.administrator";

    /// <summary>Maske «Benutzer».</summary>
    public static class Users
    {
        public const string Prefix = "systemadmin.users";
        public const string View = Prefix + ".view";
        public const string Edit = Prefix + ".edit";
        public const string Delete = Prefix + ".delete";
    }

    /// <summary>Maske «Rolle».</summary>
    public static class Roles
    {
        public const string Prefix = "systemadmin.roles";
        public const string View = Prefix + ".view";
        public const string Edit = Prefix + ".edit";
        public const string Delete = Prefix + ".delete";
    }

    /// <summary>Maske «Firmenbenutzer».</summary>
    public static class Memberships
    {
        public const string Prefix = "systemadmin.memberships";
        public const string View = Prefix + ".view";
        public const string Edit = Prefix + ".edit";
        public const string Delete = Prefix + ".delete";
    }

    /// <summary>Maske «Zugriffsberechtigung».</summary>
    public static class Access
    {
        public const string Prefix = "systemadmin.access";
        public const string View = Prefix + ".view";
        public const string Edit = Prefix + ".edit";
        public const string Delete = Prefix + ".delete";
    }
}
