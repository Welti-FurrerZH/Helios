# Helios ERP V2 — Development Setup

Diese Anleitung beschreibt, wie die lokale Entwicklungsumgebung für Helios ERP V2
aufgesetzt wird. Die komplette Infrastruktur (Datenbank, Cache, Objektspeicher,
Message Bus, Logging) läuft in Docker-Containern; die Anwendung selbst wird
lokal über das .NET SDK gestartet.

---

## 1. Voraussetzungen

| Werkzeug | Version | Prüfbefehl | Bezug |
|----------|---------|------------|-------|
| Docker Desktop | 4.30+ (Compose V2) | `docker --version` und `docker compose version` | <https://www.docker.com/products/docker-desktop/> |
| .NET SDK | 9.0.x | `dotnet --version` | <https://dotnet.microsoft.com/download/dotnet/9.0> |
| Node.js | 22 LTS oder neuer | `node --version` | <https://nodejs.org/> |
| Git | 2.40+ | `git --version` | <https://git-scm.com/> |

Empfohlen:

- **WSL2-Backend** für Docker Desktop (deutlich bessere I/O-Performance unter Windows).
- Mindestens **8 GB RAM** für Docker freigegeben (6 Container).
- Freie Ports: `5432`, `6379`, `9000`, `9001`, `5672`, `15672`, `5341`, `8081`
  sowie optional `5050`.

> **Hinweis:** Docker Desktop muss laufen, bevor `docker compose`-Befehle
> ausgeführt werden. Andernfalls erscheint der Fehler
> `error during connect: ... The system cannot find the file specified.`

---

## 2. Schritt-für-Schritt

### 2.1 Repository vorbereiten

```powershell
cd helios-erp-v2
dotnet restore
```

### 2.2 `.env` erstellen

Die Passwörter der Infrastruktur werden aus einer `.env`-Datei gelesen. Diese ist
**nicht** versioniert (siehe `.gitignore`) und muss einmalig aus der Vorlage
erzeugt werden:

```powershell
Copy-Item .env.example .env
```

Für die lokale Entwicklung können die Default-Werte (`helios_dev_pwd`)
unverändert übernommen werden. Bei Abweichungen müssen die Connection-Strings in
[`appsettings.Development.json`](../src/Helios.Api/appsettings.Development.json)
entsprechend angepasst werden. Diese Datei enthält lokale Passwörter und liegt seit dem
26.11.2026 nicht mehr im Git-Repository (`.gitignore`); sie bleibt nur auf dem Entwicklungsrechner.

### 2.3 Infrastruktur starten

```powershell
docker compose up -d
```

Der erste Start lädt die Images herunter (ca. 1–2 GB) und dauert einige Minuten.
Beim **ersten** Start von PostgreSQL werden automatisch die Init-Scripts aus
`docker/postgres/init/` ausgeführt (Extensions, 14 Modul-Schemas, App-Rolle).

Optional inklusive pgAdmin:

```powershell
docker compose --profile tools up -d
```

### 2.4 Healthchecks verifizieren

```powershell
docker compose ps
```

Erwartetes Ergebnis: Alle Services im Status `Up` und — soweit ein Healthcheck
definiert ist — `(healthy)`. RabbitMQ und Seq benötigen ca. 30–60 Sekunden bis
zum Status `healthy`.

Einzelprüfungen:

```powershell
# PostgreSQL
docker compose exec postgres pg_isready -U helios -d helios_erp

# Schemas auflisten (erwartet: 14 Modul-Schemas + public)
docker compose exec postgres psql -U helios -d helios_erp -c "\dn"

# Extensions prüfen
docker compose exec postgres psql -U helios -d helios_erp -c "\dx"

# Redis
docker compose exec redis redis-cli -a helios_dev_pwd ping

# RabbitMQ
docker compose exec rabbitmq rabbitmq-diagnostics -q ping
```

### 2.5 MinIO-Bucket anlegen

Der Bucket `helios-documents` wird nicht automatisch erzeugt. Einmalig via
Console (<http://localhost:9001>) anlegen oder per CLI:

```powershell
docker compose exec minio mc alias set local http://localhost:9000 helios helios_dev_pwd
docker compose exec minio mc mb --ignore-existing local/helios-documents
```

### 2.6 API starten

```powershell
dotnet run --project src/Helios.Api
```

Swagger UI: die in
[`launchSettings.json`](../src/Helios.Api/Properties/launchSettings.json)
konfigurierte URL, Pfad `/swagger`.

---

## 3. Service-URLs und Zugangsdaten

Alle Zugangsdaten gelten **ausschliesslich für die lokale Entwicklung**.
Standard-Passwort überall: `helios_dev_pwd` (überschreibbar via `.env`).

| Service | URL / Endpoint | Benutzer | Passwort | Zweck |
|---------|----------------|----------|----------|-------|
| PostgreSQL | `localhost:5432` (DB `helios_erp`) | `helios` | `${POSTGRES_PASSWORD}` | Primäre Datenbank |
| Redis | `localhost:6379` | – | `${REDIS_PASSWORD}` | Cache, Sessions, Rate Limiting |
| MinIO API | <http://localhost:9000> | `helios` | `${MINIO_PASSWORD}` | S3-Endpoint für Dokumente |
| MinIO Console | <http://localhost:9001> | `helios` | `${MINIO_PASSWORD}` | Web-Oberfläche Objektspeicher |
| RabbitMQ AMQP | `amqp://localhost:5672` | `helios` | `${RABBITMQ_PASSWORD}` | Message Bus (MassTransit) |
| RabbitMQ Management | <http://localhost:15672> | `helios` | `${RABBITMQ_PASSWORD}` | Queue-Monitoring |
| Seq Ingestion | <http://localhost:5341> | – | – | Serilog-Sink |
| Seq UI | <http://localhost:8081> | – | – | Log-Analyse |
| pgAdmin *(Profile `tools`)* | <http://localhost:5050> | `admin@helios.local` | `${PGADMIN_PASSWORD}` | DB-Verwaltung |

Container-interne Kommunikation läuft über die Service-Namen im Netzwerk
`helios-net` (z. B. `postgres:5432`, `redis:6379`, `rabbitmq:5672`). Von der
lokal gestarteten API aus wird hingegen `localhost` verwendet.

---

## 4. Nützliche Befehle

```powershell
# Logs eines Services live verfolgen
docker compose logs -f postgres
docker compose logs -f rabbitmq

# Logs aller Services (letzte 100 Zeilen)
docker compose logs --tail=100

# Status inkl. Healthcheck
docker compose ps

# Compose-Datei validieren (kein Start)
docker compose config

# Einzelnen Service neu starten
docker compose restart redis

# Stoppen, Container behalten
docker compose stop

# Stoppen und Container entfernen (Daten bleiben in den Volumes)
docker compose down

# ACHTUNG: Stoppen und ALLE Daten löschen (Volumes werden entfernt)
docker compose down -v

# Optionale Tools (pgAdmin) mitstarten
docker compose --profile tools up -d

# Interaktive psql-Session
docker compose exec postgres psql -U helios -d helios_erp

# Images aktualisieren
docker compose pull ; docker compose up -d
```

> **Wann `down -v`?** Die Init-Scripts unter `docker/postgres/init/` laufen nur
> bei einem **leeren** Datenverzeichnis. Nach Änderungen an diesen Scripts ist
> daher `docker compose down -v ; docker compose up -d` erforderlich — dabei
> gehen alle lokalen Daten verloren.

---

## 5. Die 14 PostgreSQL-Schemas

Helios ERP V2 ist ein Modular Monolith und folgt dem Muster
**Schema-per-Module**: jedes Modul besitzt genau ein eigenes Schema. Es gibt
**keine** Fremdschlüssel über Schema-Grenzen hinweg — modulübergreifende
Kommunikation erfolgt ausschliesslich über Contracts (synchron) bzw.
Domain-/Integration-Events über RabbitMQ (asynchron).

| # | Schema | Modul | Inhalt |
|---|--------|-------|--------|
| 1 | `shared` | Shared Kernel | Basistypen, Outbox/Inbox, Audit-Log, Nummernkreise |
| 2 | `system_admin` | Systemverwaltung | Benutzer, Rollen, Berechtigungen, Systemparameter |
| 3 | `address` | Adressen | Anschriften, Länder/Kantone, PLZ, Geokoordinaten |
| 4 | `customer` | Kunden | Debitoren, Ansprechpartner, Konditionen |
| 5 | `item` | Artikel | Artikelstamm, Varianten, Einheiten, Stücklisten |
| 6 | `order_mgmt` | Aufträge | Kundenaufträge, Positionen, Status, Terminierung |
| 7 | `quotation` | Angebote | Angebote, Kalkulation, Versionierung |
| 8 | `warehouse` | Lager | Lagerorte, Bestände, Bewegungen, Inventur |
| 9 | `invoice` | Rechnungen | Fakturierung, Zahlungsbedingungen, Mahnwesen |
| 10 | `employee` | Mitarbeiter | Personalstamm, Qualifikationen, Arbeitszeiten |
| 11 | `disposition` | Disposition | Einsatzplanung, Ressourcen, Tourenplanung |
| 12 | `document` | Dokumente | Metadaten zu Dateien in MinIO, Versionen, Vorlagen |
| 13 | `project` | Projekte | Projektstruktur, Phasen, Budget, Leistungserfassung |
| 14 | `finance` | Finanzen | Kontenplan, Buchungen, Kostenstellen, MWST |

> `order` ist ein reserviertes SQL-Keyword — das Auftragsmodul verwendet daher
> das Schema `order_mgmt`.

**Default `search_path`:** `shared, public` (gesetzt via
`ALTER DATABASE helios_erp`). EF Core adressiert die Modul-Schemas explizit über
`modelBuilder.HasDefaultSchema(...)` pro Modul-DbContext.

### Aktivierte Extensions

| Extension | Zweck |
|-----------|-------|
| `uuid-ossp` | UUID-Generierung in der Datenbank |
| `pg_trgm` | Trigram-Indizes für Fuzzy-Suche (Adressen, Kunden, Artikel) |
| `unaccent` | Diakritik-insensitive Suche (`Muller` findet `Müller`) |
| `btree_gin` | GIN-Indizes über Skalartypen für kombinierte Indizes |

### Applikationsrolle `helios_app`

Das Script `docker/postgres/init/02-create-app-role.sql` erstellt die
NOLOGIN-Gruppenrolle `helios_app` mit `USAGE` auf allen 14 Schemas. Sie ist die
Ziel-Rolle für **Row-Level Security**. Die RLS-Policies selbst werden nicht hier,
sondern in **EF Core Migrations** definiert, damit sie versioniert und pro
Umgebung reproduzierbar sind.

---

## 6. Troubleshooting

| Symptom | Ursache / Lösung |
|---------|------------------|
| `error during connect: ... cannot find the file specified` | Docker Desktop läuft nicht — starten und erneut versuchen. |
| `Ports are not available: ... 5432` | Lokale PostgreSQL-Instanz belegt den Port. Dienst stoppen oder Port-Mapping in `docker-compose.yml` ändern (z. B. `15432:5432`). |
| Schemas fehlen nach dem Start | Init-Scripts laufen nur bei leerem Volume: `docker compose down -v ; docker compose up -d`. |
| `postgres` bleibt `unhealthy` | Logs prüfen: `docker compose logs postgres`. Häufig ein Syntaxfehler in einem Init-Script. |
| `rabbitmq` bleibt lange `starting` | Normal; `start_period` beträgt 30 s. Erst nach ca. 1 Minute als Fehler bewerten. |
| Seq-UI nicht erreichbar | Seq lauscht im Container auf Port 80, gemappt auf Host-Port **8081**. |
| MinIO meldet Passwortfehler | `MINIO_ROOT_PASSWORD` muss mindestens 8 Zeichen haben. |

---

## 7. Ohne Docker: lokale Datenbank, API und Oberfläche

Für Rechner ohne Docker Desktop. Gebraucht wird nur PostgreSQL; Redis, MinIO, RabbitMQ und
Seq verwendet der heutige Stand noch nicht.

### 7.1 Datenbank

`scripts/dev-db.ps1` startet eine portable PostgreSQL-17-Instanz, die nur auf `localhost`
hört. Die Binaries liegen ausserhalb des Repositorys unter `<Arbeitsordner>\.tools\pg17\pgsql`
(oder im Ordner aus `HELIOS_PG_HOME`), die Daten unter `<Arbeitsordner>\.tools\pgdata17`.
Benutzer, Datenbank und Passwort entsprechen der Docker-Variante.

```powershell
./scripts/dev-db.ps1 init     # einmalig: Datenverzeichnis, Datenbank, Init-Scripts
./scripts/dev-db.ps1 start
./scripts/dev-db.ps1 status
./scripts/dev-db.ps1 stop
```

### 7.2 Bauen, Migration, Tests

```powershell
dotnet build Helios.sln --disable-build-servers -p:UseSharedCompilation=false -p:NuGetAudit=false
dotnet test Helios.sln --no-build
dotnet ef database update --no-build --project src/Modules/Helios.Modules.Finance/Helios.Modules.Finance.Infrastructure --startup-project src/Helios.Api
```

> Ohne `--disable-build-servers -p:UseSharedCompilation=false` kann der Build auf diesem
> Rechner an einem hängengebliebenen Compiler-Dienst (`VBCSCompiler`) stehen bleiben.
> `dotnet ef` liegt als lokales Werkzeug unter `<Arbeitsordner>\.tools\dotnet-ef.exe`.

### 7.3 API und Oberfläche starten

```powershell
dotnet run --project src/Helios.Api --no-build --launch-profile http   # http://localhost:5143
npm --prefix web install                                               # einmalig
npm --prefix web run dev                                               # http://localhost:5173
```

Die Oberfläche leitet `/api` an die API weiter. In der Umgebung `Development` legt die API
beim Start einen Benutzer mit allen Rechten an; Name und Passwort stehen im Abschnitt
`Helios:DevelopmentSeed` von `appsettings.Development.json`. Das Passwort gilt nur lokal.

Jedes Modul hat eigene Migrationen. Für die Systemverwaltung:

```powershell
dotnet ef database update --no-build --context SystemAdminDbContext --project src/Modules/Helios.Modules.SystemAdmin/Helios.Modules.SystemAdmin.Infrastructure --startup-project src/Helios.Api
```

Vor dem Bauen muss die laufende API gestoppt sein, sonst sind ihre Dateien gesperrt.

### 7.4 Altdaten übernehmen

Die Übernahme liest exportierte JSON-Dateien, nie die Altdatenbank selbst.

```powershell
dotnet tools/Helios.LegacyImport/bin/Debug/net9.0/Helios.LegacyImport.dll currencies `
  --file ..\output\export\tblCurrency.json `
  --tenant a0000000-0000-4000-8000-000000000001 `
  --settings src\Helios.Api\appsettings.Development.json --report
```

Mit `--dry-run` wird nur geprüft und nichts geschrieben.

Benutzer, Rollen, Rechte und Firmenzuordnungen (ohne Passwörter). Der Export
`python scripts/19_export_identity.py` im Arbeitsordner schreibt die Dateien nach
`output/export/identity`:

```powershell
dotnet tools/Helios.LegacyImport/bin/Debug/net9.0/Helios.LegacyImport.dll identity `
  --dir ..\output\export\identity `
  --tenant a0000000-0000-4000-8000-000000000001 `
  --settings src\Helios.Api\appsettings.Development.json `
  --report ..\output\import\identity-report.json
```
