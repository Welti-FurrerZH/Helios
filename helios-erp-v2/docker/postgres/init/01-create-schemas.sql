-- =============================================================================
--  Helios ERP V2 — 01: Extensions & Modul-Schemas
-- =============================================================================
--  Wird beim ERSTEN Start des Postgres-Containers automatisch ausgefuehrt
--  (Verzeichnis /docker-entrypoint-initdb.d, alphabetische Reihenfolge).
--  Datenbank: helios_erp   |   Owner/Login-User: helios
--
--  Muster: Schema-per-Module (Modular Monolith). Jedes Modul besitzt genau ein
--  Schema; Cross-Module-Zugriffe erfolgen ausschliesslich ueber Contracts/Events,
--  niemals ueber direkte Fremdschluessel zwischen Modul-Schemas.
-- =============================================================================

\set ON_ERROR_STOP on

-- -----------------------------------------------------------------------------
-- 1) Extensions
-- -----------------------------------------------------------------------------
CREATE EXTENSION IF NOT EXISTS "uuid-ossp";   -- UUID-Generierung (uuid_generate_v4)
CREATE EXTENSION IF NOT EXISTS pg_trgm;       -- Trigram-Index: Fuzzy-Suche (Adressen, Kunden)
CREATE EXTENSION IF NOT EXISTS unaccent;      -- Diakritik-insensitive Suche (Muller <-> Müller)
CREATE EXTENSION IF NOT EXISTS btree_gin;     -- GIN-Indizes ueber Skalar-Typen (Kombi-Indizes)
CREATE EXTENSION IF NOT EXISTS btree_gist;    -- Ausschluss-Constraints ueber Skalar-Typen (z. B. keine ueberschneidenden Zeitraeume)

-- -----------------------------------------------------------------------------
-- 2) Modul-Schemas (14)
-- -----------------------------------------------------------------------------
CREATE SCHEMA IF NOT EXISTS shared        AUTHORIZATION helios;
CREATE SCHEMA IF NOT EXISTS system_admin  AUTHORIZATION helios;
CREATE SCHEMA IF NOT EXISTS address       AUTHORIZATION helios;
CREATE SCHEMA IF NOT EXISTS customer      AUTHORIZATION helios;
CREATE SCHEMA IF NOT EXISTS item          AUTHORIZATION helios;
CREATE SCHEMA IF NOT EXISTS order_mgmt    AUTHORIZATION helios;  -- "order" ist SQL-Keyword
CREATE SCHEMA IF NOT EXISTS quotation     AUTHORIZATION helios;
CREATE SCHEMA IF NOT EXISTS warehouse     AUTHORIZATION helios;
CREATE SCHEMA IF NOT EXISTS invoice       AUTHORIZATION helios;
CREATE SCHEMA IF NOT EXISTS employee      AUTHORIZATION helios;
CREATE SCHEMA IF NOT EXISTS disposition   AUTHORIZATION helios;
CREATE SCHEMA IF NOT EXISTS document      AUTHORIZATION helios;
CREATE SCHEMA IF NOT EXISTS project       AUTHORIZATION helios;
CREATE SCHEMA IF NOT EXISTS finance       AUTHORIZATION helios;

-- -----------------------------------------------------------------------------
-- 3) Default search_path der Datenbank
-- -----------------------------------------------------------------------------
ALTER DATABASE helios_erp SET search_path TO shared, public;

-- -----------------------------------------------------------------------------
-- 4) Dokumentation der Schemas
-- -----------------------------------------------------------------------------
COMMENT ON SCHEMA shared       IS 'Shared Kernel: modulübergreifende Basistypen, Outbox/Inbox, Audit-Log, Nummernkreise, Stammdaten-Enums.';
COMMENT ON SCHEMA system_admin IS 'Systemverwaltung: Benutzer, Rollen, Berechtigungen, Mandanten, Systemparameter, Feature-Flags.';
COMMENT ON SCHEMA address      IS 'Adressen: Anschriften, Länder, Kantone, PLZ-Verzeichnis, Geokoordinaten, Adressvalidierung.';
COMMENT ON SCHEMA customer     IS 'Kunden: Debitoren, Ansprechpartner, Konditionen, Preislisten-Zuordnung, Bonität.';
COMMENT ON SCHEMA item         IS 'Artikel: Artikelstamm, Varianten, Einheiten, Stücklisten, Preise, Kategorien.';
COMMENT ON SCHEMA order_mgmt   IS 'Aufträge: Kundenaufträge, Auftragspositionen, Auftragsstatus, Terminierung.';
COMMENT ON SCHEMA quotation    IS 'Angebote: Angebotserstellung, Kalkulation, Versionierung, Umwandlung in Auftrag.';
COMMENT ON SCHEMA warehouse    IS 'Lager: Lagerorte, Bestände, Bewegungen, Inventur, Chargen/Serien, Reservierungen.';
COMMENT ON SCHEMA invoice      IS 'Rechnungen: Fakturierung, Rechnungspositionen, Zahlungsbedingungen, Mahnwesen, QR-Rechnung.';
COMMENT ON SCHEMA employee     IS 'Mitarbeiter: Personalstamm, Qualifikationen, Arbeitszeiten, Absenzen, Stundensätze.';
COMMENT ON SCHEMA disposition  IS 'Disposition: Einsatzplanung, Ressourcen- und Fahrzeugzuteilung, Tourenplanung, Kapazitäten.';
COMMENT ON SCHEMA document     IS 'Dokumente: Metadaten zu Dateien im Objektspeicher (MinIO/S3), Versionen, Verknüpfungen, Vorlagen.';
COMMENT ON SCHEMA project      IS 'Projekte: Projektstruktur, Phasen, Aufgaben, Budget, Leistungserfassung, Projektcontrolling.';
COMMENT ON SCHEMA finance      IS 'Finanzen: Kontenplan, Buchungen, Kostenstellen, MWST-Sätze, Perioden, Schnittstelle Buchhaltung.';

-- -----------------------------------------------------------------------------
-- 5) Rechte fuer den Login-User "helios" (Owner der Datenbank)
--    Explizit gesetzt, damit die Rechte auch bei spaeteren Owner-Wechseln
--    nachvollziehbar dokumentiert sind.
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
        EXECUTE format('GRANT ALL ON SCHEMA %I TO helios', v_schema);
        EXECUTE format('GRANT ALL ON ALL TABLES IN SCHEMA %I TO helios', v_schema);
        EXECUTE format('GRANT ALL ON ALL SEQUENCES IN SCHEMA %I TO helios', v_schema);
        EXECUTE format('GRANT ALL ON ALL FUNCTIONS IN SCHEMA %I TO helios', v_schema);

        -- Default-Privilegien: gilt auch fuer Objekte, die EF Core Migrations
        -- spaeter in diesen Schemas anlegen.
        EXECUTE format('ALTER DEFAULT PRIVILEGES IN SCHEMA %I GRANT ALL ON TABLES TO helios', v_schema);
        EXECUTE format('ALTER DEFAULT PRIVILEGES IN SCHEMA %I GRANT ALL ON SEQUENCES TO helios', v_schema);
        EXECUTE format('ALTER DEFAULT PRIVILEGES IN SCHEMA %I GRANT ALL ON FUNCTIONS TO helios', v_schema);
    END LOOP;
END
$$;

-- -----------------------------------------------------------------------------
-- 6) Kontrollausgabe im Container-Log
-- -----------------------------------------------------------------------------
DO $$
DECLARE
    v_count int;
BEGIN
    SELECT count(*) INTO v_count
    FROM information_schema.schemata
    WHERE schema_name IN (
        'shared', 'system_admin', 'address', 'customer', 'item', 'order_mgmt',
        'quotation', 'warehouse', 'invoice', 'employee', 'disposition',
        'document', 'project', 'finance'
    );
    RAISE NOTICE '[Helios] Modul-Schemas angelegt: % von 14', v_count;
END
$$;
