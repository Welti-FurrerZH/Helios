# Helios ERP Datenbank-Analyzer

Vollständige Analyse der **XS_ERP_V250_Welti_Test** Datenbank auf dem Server `HELIOS\SQLXSDISPO`.

## Voraussetzungen

1. **Python 3.8+** installiert
2. **ODBC Driver 17 for SQL Server** installiert
3. Netzwerkzugriff auf den Datenbankserver

## Installation

```powershell
# Virtual Environment erstellen (bereits erstellt)
python -m venv .venv

# Virtual Environment aktivieren
.venv\Scripts\activate

# Abhängigkeiten installieren
pip install -r requirements.txt
```

## Konfiguration

**WICHTIG:** Tragen Sie Ihr Datenbankpasswort ein:

1. Öffnen Sie `config/db_config.py`
2. Setzen Sie `DB_PASSWORD = "IHR_PASSWORT"`
3. Speichern Sie die Datei

## Ausführung

### Alles auf einmal ausführen (empfohlen)

```powershell
python scripts/run_all.py
```

### Einzelne Schritte ausführen

```powershell
# Phase 2: Schema-Extraktion
python scripts/01_extract_schema.py

# Phase 3: Stored Procedures, Views, Functions, Triggers
python scripts/02_extract_procedures.py
python scripts/03_extract_views.py
python scripts/04_extract_functions.py
python scripts/05_extract_triggers.py

# Phase 4: Indexe
python scripts/06_extract_indexes.py

# Phase 5: Beziehungsanalyse (benötigt Phase 2)
python scripts/07_analyze_relationships.py

# Phase 6: Datenfluss-Analyse (benötigt Phase 2 + 3)
python scripts/08_analyze_dataflow.py

# Phase 7: Business-Logik (benötigt Phase 3 + 6)
python scripts/09_analyze_sp_logic.py

# Phase 8: Gesamtbericht (benötigt alle vorherigen)
python scripts/10_generate_report.py
```

### Weitere Datenbanken und SYS-Datenbank (Scripts 11–15)

Der Server ist `SRVXS01\SQLXSDISPO`. Alle Zugriffe laufen über `scripts/db_helper.py`; dessen
Read-only-Schutz lässt genau ein `SELECT` zu und lehnt alles andere ab, bevor es den Server erreicht.
Stored Procedures des Herstellers werden nie ausgeführt.

```powershell
# Einzelne Abfrage (nur SELECT)
python scripts/ro_query.py --db XS_SYS_V250_Welti --sql "SELECT TOP 5 strNamespace FROM xst_Namespace"

# Katalog-Inventar aller XS-Datenbanken -> output/inventory/
python scripts/11_db_inventory.py --like "XS_*"

# Masken-Metadaten: SYS-Datenbank sichern und offline auflösen -> output/sys/<DB>/
python scripts/12_extract_namespace.py --db XS_SYS_V250_Welti
python scripts/13_build_context_index.py --db XS_SYS_V250_Welti

# Scripts 01–10 gegen eine andere Datenbank laufen lassen -> output/db/<DB>/
$env:XS_DB_NAME = "XS_ERP_V250_Welti"; $env:XS_OUTPUT_DIR = "output\db\XS_ERP_V250_Welti"
python scripts/run_all.py

# Vergleich der Datenbankstände und SP-Abdeckung -> output/analysis/db_comparison.json
python scripts/14_compare_databases.py

# Lesekorpus: eine SQL-Datei pro Objekt, Vokabular der Masken-Sprache
python scripts/15_export_reading_corpus.py

# Vorlagen, Report-Definitionen und Konfigurationen vom Share X:\ lokal einlesen
# (nur lesend; Zugangsdaten werden in den Kopien durch *** ersetzt) -> output/x/
python scripts/16_import_share_artifacts.py

# Wer ruft welche Stored Procedure auf? -> output/analysis/sp_coverage.json
python scripts/17_sp_coverage_all_sources.py

# Hauptmenü des Originals als Menükatalog für den Nachbau (liest nur lokale Dateien)
python scripts/18_export_menu_catalog.py

# Firma, Benutzer, Rollen, Zuordnungen und Rechte für die Datenübernahme
# (nur lesend, ohne Passwörter) -> output/export/identity/
python scripts/19_export_identity.py
```

Dekompilierter Code liegt in `decompiled/` (Dispo-Client) und `decompiled_x/` (Zusatzprogramme vom Share),
erzeugt mit `.tools\ilspycmd.cmd`. Beide Ordner sind in `.gitignore`.

## Ergebnisse

Nach der Ausführung finden Sie:

| Pfad | Beschreibung |
|------|-------------|
| `output/report/helios_erp_report.md` | **Vollständiger Analysebericht** |
| `output/diagrams/er_diagram_full.mmd` | ER-Diagramm (vollständig, Mermaid) |
| `output/diagrams/er_diagram_simple.mmd` | ER-Diagramm (vereinfacht, Mermaid) |
| `output/diagrams/dataflow.mmd` | Datenfluss-Diagramm (Mermaid) |
| `output/raw/*.json` | Rohdaten aller Extraktionen |

### Mermaid-Diagramme anzeigen

Die `.mmd` Dateien können Sie anzeigen mit:
- **VS Code**: Extension "Mermaid Preview" installieren
- **Online**: [mermaid.live](https://mermaid.live) - Inhalt einfügen
- **GitHub/GitLab**: Werden automatisch gerendert in Markdown

## Projektstruktur

```
XS Analyzer/
├── config/
│   ├── __init__.py
│   └── db_config.py              # DB-Konfiguration (Passwort hier eintragen!)
├── scripts/
│   ├── __init__.py
│   ├── db_helper.py              # Datenbank-Hilfsfunktionen
│   ├── 01_extract_schema.py      # Tabellen, Spalten, PKs, FKs, Constraints
│   ├── 02_extract_procedures.py  # Stored Procedures
│   ├── 03_extract_views.py       # Views
│   ├── 04_extract_functions.py   # Functions
│   ├── 05_extract_triggers.py    # Triggers
│   ├── 06_extract_indexes.py     # Indexe
│   ├── 07_analyze_relationships.py # FK-Beziehungen & ER-Diagramm
│   ├── 08_analyze_dataflow.py    # Datenfluss-Analyse
│   ├── 09_analyze_sp_logic.py    # Business-Logik der SPs
│   ├── 10_generate_report.py     # Gesamtbericht
│   └── run_all.py                # Master-Script
├── output/
│   ├── raw/                      # JSON-Rohdaten
│   ├── diagrams/                 # Mermaid-Diagramme
│   └── report/                   # Finaler Bericht
├── plans/
│   └── database-analysis-plan.md # Analyse-Plan
├── requirements.txt
└── README.md
```

## Sicherheitshinweis

⚠️ **Alle Scripts führen ausschliesslich READ-ONLY Operationen aus (SELECT).** Es werden keine Daten in der Datenbank verändert.

⚠️ **Passwort:** Das Passwort wird lokal in `config/db_config.py` gespeichert. Committen Sie diese Datei **NICHT** in ein Git-Repository!
