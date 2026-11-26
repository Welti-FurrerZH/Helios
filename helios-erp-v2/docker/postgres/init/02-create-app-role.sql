-- =============================================================================
--  Helios ERP V2 — 02: Applikationsrolle "helios_app"
-- =============================================================================
--  Zweck
--  -----
--  "helios_app" ist eine reine GRUPPENROLLE (NOLOGIN). Sie buendelt die
--  Laufzeit-Rechte der Anwendung und dient spaeter als Ziel-Rolle fuer
--  Row-Level Security (RLS).
--
--  Warum eine separate Rolle?
--  --------------------------
--  Der Owner-User "helios" besitzt BYPASSRLS-aehnliches Verhalten, da
--  Tabellen-Owner RLS-Policies standardmaessig umgehen. Fuer echte
--  Mandanten-/Berechtigungstrennung muss die Anwendung daher mit einer Rolle
--  arbeiten, die NICHT Owner ist. "helios_app" ist die Basis dafuer.
--
--  WICHTIG — was hier NICHT passiert:
--  ----------------------------------
--  * Es werden KEINE RLS-Policies angelegt. Diese folgen in EF Core Migrations
--    (siehe Phase 2+, Shared.Infrastructure -> Migrations), damit sie
--    versioniert, reviewbar und pro Umgebung reproduzierbar sind.
--  * Es wird KEIN Login-User erzeugt. Ein Login-User (z. B. "helios_svc")
--    wird pro Umgebung ausserhalb dieses Dev-Scripts provisioniert und
--    erhaelt dann: GRANT helios_app TO helios_svc;
--  * ALTER TABLE ... ENABLE ROW LEVEL SECURITY sowie
--    CREATE POLICY ... USING (tenant_id = current_setting('helios.tenant_id')::uuid)
--    werden ebenfalls per Migration gesetzt.
-- =============================================================================

\set ON_ERROR_STOP on

-- -----------------------------------------------------------------------------
-- 1) Gruppenrolle idempotent anlegen
-- -----------------------------------------------------------------------------
DO $$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'helios_app') THEN
        CREATE ROLE helios_app NOLOGIN NOINHERIT;
        RAISE NOTICE '[Helios] Rolle helios_app erstellt.';
    ELSE
        RAISE NOTICE '[Helios] Rolle helios_app existiert bereits — uebersprungen.';
    END IF;
END
$$;

COMMENT ON ROLE helios_app IS
    'Applikations-Gruppenrolle (NOLOGIN). Traeger der Laufzeit-Rechte und Ziel-Rolle fuer Row-Level-Security-Policies. RLS-Policies werden per EF Core Migration definiert.';

-- -----------------------------------------------------------------------------
-- 2) Connect-Recht auf die Datenbank
-- -----------------------------------------------------------------------------
GRANT CONNECT ON DATABASE helios_erp TO helios_app;

-- -----------------------------------------------------------------------------
-- 3) USAGE auf allen 14 Modul-Schemas + DML-Rechte (inkl. Default-Privilegien
--    fuer Objekte, die EF Core Migrations spaeter erzeugen)
-- -----------------------------------------------------------------------------
DO $$
DECLARE
    v_schema text;
    v_schemas text[] := ARRAY[
        'shared', 'system_admin', 'address', 'customer', 'item', 'order_mgmt',
        'quotation', 'warehouse', 'invoice', 'employee', 'disposition',
        'document', 'project', 'finance'
    ];
BEGIN
    FOREACH v_schema IN ARRAY v_schemas LOOP
        EXECUTE format('GRANT USAGE ON SCHEMA %I TO helios_app', v_schema);

        -- Bestehende Objekte (bei Erstinitialisierung noch leer)
        EXECUTE format('GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA %I TO helios_app', v_schema);
        EXECUTE format('GRANT USAGE, SELECT ON ALL SEQUENCES IN SCHEMA %I TO helios_app', v_schema);
        EXECUTE format('GRANT EXECUTE ON ALL FUNCTIONS IN SCHEMA %I TO helios_app', v_schema);

        -- Kuenftige Objekte, die vom User "helios" (Migrations-Runner) angelegt werden
        EXECUTE format('ALTER DEFAULT PRIVILEGES FOR ROLE helios IN SCHEMA %I GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO helios_app', v_schema);
        EXECUTE format('ALTER DEFAULT PRIVILEGES FOR ROLE helios IN SCHEMA %I GRANT USAGE, SELECT ON SEQUENCES TO helios_app', v_schema);
        EXECUTE format('ALTER DEFAULT PRIVILEGES FOR ROLE helios IN SCHEMA %I GRANT EXECUTE ON FUNCTIONS TO helios_app', v_schema);
    END LOOP;

    RAISE NOTICE '[Helios] Rechte fuer helios_app auf 14 Modul-Schemas gesetzt.';
END
$$;

-- -----------------------------------------------------------------------------
-- 4) Dev-Komfort: In der lokalen Umgebung verbindet sich die Anwendung mit
--    dem User "helios". Damit die spaeteren RLS-Policies auch lokal getestet
--    werden koennen, wird "helios" Mitglied von helios_app.
--    In PROD gilt: eigener Login-User, KEIN Owner-Recht.
-- -----------------------------------------------------------------------------
GRANT helios_app TO helios;
