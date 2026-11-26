namespace Helios.Modules.SystemAdmin.Application.Types;

/// <summary>Berechtigungen der Maske «Typen» (Menükatalog: Maske «TypeMaster»).</summary>
public static class TypePermissions
{
    public const string Prefix = "systemadmin.types";
    public const string View = Prefix + ".view";
    public const string Edit = Prefix + ".edit";
    public const string Delete = Prefix + ".delete";
}

/// <summary>
/// Schlüssel von Typen, auf die sich Programmcode fest bezieht. Es sind die Ids des Altsystems
/// (<c>tblTypeMaster.intTypeID</c>); belegt ist jeweils der Aufruf von
/// <c>usp_COMM_GetTypeMaster</c> mit festem <c>@intParentID</c> im genannten Context.
/// Weitere Schlüssel trägt das Modul ein, das sie braucht.
/// </summary>
public static class TypeGroupKeys
{
    /// <summary>«Artikelgruppentyp» (Context «ItemGroup», <c>@intParentID = 1078</c>).</summary>
    public const int ItemGroupType = 1078;

    /// <summary>«Kontoart» (Context «LedgerAccount», <c>@intParentID = 1152</c>).</summary>
    public const int LedgerAccountType = 1152;
}
