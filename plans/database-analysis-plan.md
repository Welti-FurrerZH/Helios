# Helios ERP Datenbank-Analyse Plan

## Übersicht

Vollständige Analyse der **XS_ERP_V250_Welti_Test** Datenbank auf dem Server `HELIOS\SQLXSDISPO`. 
Das Ziel ist ein umfassender Bericht über die gesamte Datenbankstruktur, Business-Logik und Systemarchitektur.

---

## Projektstruktur

```
XS Analyzer/
├── config/
│   └── db_config.py              # Datenbank-Konfiguration (Passwort manuell eintragen)
├── scripts/
│   ├── 01_extract_schema.py      # Tabellen, Spalten, Datentypen, PKs, FKs, Constraints
│   ├── 02_extract_procedures.py  # Stored Procedures extrahieren
│   ├── 03_extract_views.py       # Views extrahieren
│   ├── 04_extract_functions.py   # Functions extrahieren
│   ├── 05_extract_triggers.py    # Triggers extrahieren
│   ├── 06_extract_indexes.py     # Indexe und Performance-Strukturen
│   ├── 07_analyze_relationships.py # FK-Beziehungen und ER-Diagramm generieren
│   ├── 08_analyze_dataflow.py    # Datenfluss: welche SP liest/schreibt welche Tabellen
│   ├── 09_analyze_sp_logic.py    # Business-Logik der Stored Procedures dokumentieren
│   ├── 10_generate_report.py     # Gesamtbericht zusammenstellen
│   └── run_all.py                # Master-Script: alle Schritte nacheinander ausführen
├── output/
│   ├── raw/                      # Rohdaten als JSON
│   │   ├── tables.json
│   │   ├── columns.json
│   │   ├── primary_keys.json
│   │   ├── foreign_keys.json
│   │   ├── constraints.json
│   │   ├── stored_procedures.json
│   │   ├── views.json
│   │   ├── functions.json
│   │   ├── triggers.json
│   │   ├── indexes.json
│   │   └── dependencies.json
│   ├── diagrams/                 # Generierte Diagramme
│   │   ├── er_diagram.mmd        # Mermaid ER-Diagramm
│   │   └── dataflow.mmd          # Mermaid Datenfluss-Diagramm
│   └── report/                   # Finaler Bericht
│       └── helios_erp_report.md  # Vollständiger Analysebericht
├── plans/
│   └── database-analysis-plan.md # Dieser Plan
├── requirements.txt              # Python-Abhängigkeiten
└── README.md                     # Projektbeschreibung und Anleitung
```

---

## Phasen-Detail

### Phase 1: Projekt-Setup und Konfiguration

**Dateien:** `config/db_config.py`, `requirements.txt`, `README.md`

- Python-Projekt mit `pyodbc` für MSSQL-Verbindung
- Konfigurationsdatei mit Platzhalter für Passwort
- `requirements.txt` mit allen Abhängigkeiten
- README mit Anleitung zum Ausführen

**Abhängigkeiten:**
- `pyodbc` - MSSQL-Verbindung via ODBC
- `json` - Datenexport (stdlib)
- `re` - Regex für SP-Analyse (stdlib)
- `os` / `pathlib` - Dateisystem (stdlib)

### Phase 2: Datenbank-Schema-Extraktion

**Script:** `01_extract_schema.py`

Extrahiert über SQL Server System-Views:

| Information | Quelle |
|---|---|
| Alle Tabellen | `INFORMATION_SCHEMA.TABLES` |
| Alle Spalten mit Datentypen | `INFORMATION_SCHEMA.COLUMNS` |
| Primary Keys | `sys.key_constraints` + `sys.index_columns` |
| Foreign Keys | `INFORMATION_SCHEMA.REFERENTIAL_CONSTRAINTS` + `INFORMATION_SCHEMA.KEY_COLUMN_USAGE` |
| Check Constraints | `sys.check_constraints` |
| Default Constraints | `sys.default_constraints` |
| Unique Constraints | `sys.key_constraints WHERE type = 'UQ'` |
| Nullable/Identity Spalten | `sys.columns` |
| Tabellen-Grössen | `sys.dm_db_partition_stats` |

**Output:** `output/raw/tables.json`, `columns.json`, `primary_keys.json`, `foreign_keys.json`, `constraints.json`

### Phase 3: Stored Procedures, Functions, Views, Triggers

**Scripts:** `02_extract_procedures.py`, `03_extract_views.py`, `04_extract_functions.py`, `05_extract_triggers.py`

| Objekt | Quelle |
|---|---|
| Stored Procedures - Liste | `sys.procedures` |
| Stored Procedures - Code | `sys.sql_modules` oder `OBJECT_DEFINITION` |
| Views - Liste | `INFORMATION_SCHEMA.VIEWS` |
| Views - Code | `sys.sql_modules` |
| Functions - Liste | `sys.objects WHERE type IN 'FN','IF','TF'` |
| Functions - Code | `sys.sql_modules` |
| Triggers - Liste | `sys.triggers` |
| Triggers - Code | `sys.sql_modules` |
| Parameter von SPs/Functions | `INFORMATION_SCHEMA.PARAMETERS` |

**Output:** `output/raw/stored_procedures.json`, `views.json`, `functions.json`, `triggers.json`

### Phase 4: Index-Analyse

**Script:** `06_extract_indexes.py`

| Information | Quelle |
|---|---|
| Alle Indexe | `sys.indexes` + `sys.index_columns` |
| Index-Typen | Clustered, Non-Clustered, Unique, Filtered |
| Included Columns | `sys.index_columns WHERE is_included_column = 1` |
| Index-Statistiken | `sys.dm_db_index_usage_stats` |

**Output:** `output/raw/indexes.json`

### Phase 5: Beziehungsanalyse und ER-Diagramm

**Script:** `07_analyze_relationships.py`

- Alle Foreign-Key-Beziehungen auswerten
- Beziehungstypen identifizieren (1:1, 1:N, N:M)
- Mermaid ER-Diagramm generieren
- Tabellen nach logischen Gruppen clustern (z.B. Stammdaten, Bewegungsdaten, System)

**Output:** `output/diagrams/er_diagram.mmd`

### Phase 6: Datenfluss-Analyse

**Script:** `08_analyze_dataflow.py`

- Jede Stored Procedure parsen
- `INSERT INTO`, `UPDATE`, `DELETE FROM`, `SELECT FROM`, `MERGE` Statements identifizieren
- Mapping erstellen: SP → Tabellen (Read/Write)
- Abhängigkeiten zwischen SPs erkennen (SP ruft andere SP auf via `EXEC`)
- Auch `sys.sql_expression_dependencies` nutzen für systemseitige Abhängigkeiten
- Mermaid Datenfluss-Diagramm generieren

**Output:** `output/raw/dependencies.json`, `output/diagrams/dataflow.mmd`

### Phase 7: Business-Logik-Dokumentation

**Script:** `09_analyze_sp_logic.py`

Für jede Stored Procedure:
- **Zweck** ableiten aus Name und Inhalt
- **Parameter** dokumentieren (Name, Typ, Richtung)
- **Betroffene Tabellen** (Read/Write)
- **Logik-Zusammenfassung**: Kontrollfluss, Bedingungen, Transaktionen
- **Error Handling**: TRY/CATCH Blöcke
- **Aufgerufene SPs/Functions**
- **Kategorisierung** nach Geschäftsbereich (z.B. Bestellung, Lager, Rechnung, etc.)

**Output:** Wird in den Gesamtbericht integriert

### Phase 8: Gesamtbericht generieren

**Script:** `10_generate_report.py`

Erstellt einen umfassenden Markdown-Bericht mit folgender Struktur:

```
1. Executive Summary
   - Datenbankübersicht (Anzahl Tabellen, SPs, Views, etc.)
   - Systemarchitektur-Überblick

2. Schema-Dokumentation
   - Tabellenübersicht mit Beschreibungen
   - Detaillierte Spaltenliste pro Tabelle
   - Constraints und Validierungen

3. Beziehungen
   - ER-Diagramm (Mermaid)
   - Foreign-Key-Übersicht
   - Beziehungsmatrix

4. Stored Procedures - Vollständige Dokumentation
   - Kategorisiert nach Geschäftsbereich
   - Pro SP: Zweck, Parameter, Logik, betroffene Tabellen

5. Views
   - Zweck und Quell-Tabellen

6. Functions
   - Zweck, Parameter, Rückgabewert

7. Triggers
   - Zugeordnete Tabellen, Auslöser, Logik

8. Indexe und Performance
   - Index-Übersicht
   - Empfehlungen

9. Datenfluss
   - Datenfluss-Diagramm (Mermaid)
   - Abhängigkeitsmatrix

10. Anhang
    - Vollständige Tabellenliste
    - Vollständige SP-Liste mit Code
```

**Output:** `output/report/helios_erp_report.md`

---

## Architektur-Diagramm

```mermaid
flowchart TD
    A[db_config.py - Konfiguration] --> B[01_extract_schema.py]
    A --> C[02_extract_procedures.py]
    A --> D[03_extract_views.py]
    A --> E[04_extract_functions.py]
    A --> F[05_extract_triggers.py]
    A --> G[06_extract_indexes.py]
    
    B --> H[output/raw/tables.json + columns.json + keys.json]
    C --> I[output/raw/stored_procedures.json]
    D --> J[output/raw/views.json]
    E --> K[output/raw/functions.json]
    F --> L[output/raw/triggers.json]
    G --> M[output/raw/indexes.json]
    
    H --> N[07_analyze_relationships.py]
    N --> O[output/diagrams/er_diagram.mmd]
    
    I --> P[08_analyze_dataflow.py]
    P --> Q[output/raw/dependencies.json]
    P --> R[output/diagrams/dataflow.mmd]
    
    I --> S[09_analyze_sp_logic.py]
    S --> T[SP Business-Logik Analyse]
    
    H --> U[10_generate_report.py]
    I --> U
    J --> U
    K --> U
    L --> U
    M --> U
    O --> U
    Q --> U
    R --> U
    T --> U
    
    U --> V[output/report/helios_erp_report.md]
    
    W[run_all.py] --> B
    W --> C
    W --> D
    W --> E
    W --> F
    W --> G
    W --> N
    W --> P
    W --> S
    W --> U
```

---

## Ausführungsreihenfolge

```mermaid
flowchart LR
    S1[Phase 1: Setup] --> S2[Phase 2: Schema]
    S2 --> S3[Phase 3: SPs/Views/Funcs/Triggers]
    S3 --> S4[Phase 4: Indexe]
    S4 --> S5[Phase 5: ER-Diagramm]
    S5 --> S6[Phase 6: Datenfluss]
    S6 --> S7[Phase 7: Business-Logik]
    S7 --> S8[Phase 8: Bericht]
```

**Phase 2-4** können parallel ausgeführt werden, da sie unabhängig voneinander sind.
**Phase 5-7** hängen von den Rohdaten aus Phase 2-4 ab.
**Phase 8** benötigt alle vorherigen Ergebnisse.

---

## Technische Hinweise

- **READ ONLY**: Alle Scripts führen ausschliesslich `SELECT`-Statements aus. Keine Schreiboperationen.
- **Encoding**: UTF-8 für alle Output-Dateien
- **Grosse SPs**: Falls Stored Procedures sehr lang sind, wird `OBJECT_DEFINITION()` verwendet statt `sys.sql_modules.definition`, da letzteres bei sehr langen Definitionen abgeschnitten werden kann.
- **Mermaid-Kompatibilität**: Keine doppelten Anführungszeichen oder Klammern in eckigen Klammern in Mermaid-Diagrammen.
- **Fehlerbehandlung**: Jedes Script hat Try/Catch und loggt Fehler, damit bei Problemen klar ist, wo es hakt.

---

## Nächste Schritte

1. ✅ Plan erstellt und besprochen
2. ⬜ In Code-Modus wechseln
3. ⬜ Alle Scripts implementieren
4. ⬜ User führt `run_all.py` aus (trägt vorher Passwort ein)
5. ⬜ Ergebnisse analysieren und Bericht verfeinern
