-- Export für «Helios.LegacyImport xslager-desk-rights» (Entwurf WMS Teil 2, 7.4): Rechte der Rollen auf den
-- Masken (Contexts) des Programms XS:Lager, vier Schalter wie die Maske «Zugriffsberechtigung». Dazu AppID und
-- intCompanyID, nach denen das Programm die Rechte liest (xsp_SYST_GetContextAccessList). Nur lesend.
-- Aufruf nur mit --db XS_WMS_DATA_Welti --only xslager-desk-rights; Ergebnis als
-- <Export-Ordner>/WMS_RightsContextAccess.json.
SELECT
    DB_NAME() AS strSourceDb,
    CA.intRoleID,
    CA.ContextID,
    CA.IsEnabled,
    CA.IsVisible,
    CA.IsReadonly,
    CA.IsDelete,
    CA.AppID,
    CA.intCompanyID,
    CA.dbStatus
FROM dbo.xst_ContextAccess AS CA
WHERE DB_NAME() = N'XS_WMS_DATA_Welti'
ORDER BY CA.intRoleID, CA.ContextID, CA.dtmCreatedDate;
