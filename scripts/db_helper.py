"""
Datenbank-Hilfsfunktionen für alle Analyse-Scripts.
Stellt Verbindung her und bietet Utility-Funktionen.
"""

import json
import os
import re
import sys
import pyodbc

# Projekt-Root zum Pfad hinzufügen
sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
from config.db_config import get_connection_string, RAW_DIR, DIAGRAMS_DIR, REPORT_DIR


# ----------------------------------------------------------------------
# READ-ONLY-SCHUTZ
# Der Login kann mehr als lesen. Deshalb wird jede Abfrage geprüft, bevor
# sie den Server erreicht: genau ein SELECT (oder WITH ... SELECT), kein
# schreibendes oder ausführendes Schlüsselwort, kein SELECT ... INTO.
# ----------------------------------------------------------------------
_FORBIDDEN = re.compile(
    r"\b(INSERT|UPDATE|DELETE|MERGE|TRUNCATE|DROP|ALTER|CREATE|EXEC|EXECUTE|GRANT|REVOKE|DENY|"
    r"BACKUP|RESTORE|SHUTDOWN|DBCC|KILL|RECONFIGURE|INTO|OPENROWSET|OPENQUERY|OPENDATASOURCE|"
    r"BULK|WAITFOR|USE|SET|DECLARE|BEGIN|COMMIT|ROLLBACK|SAVE)\b",
    re.IGNORECASE,
)


def _strip_sql_noise(query: str) -> str:
    """Entfernt Kommentare, String-Literale und [geklammerte] Bezeichner für die Prüfung."""
    q = re.sub(r"/\*.*?\*/", " ", query, flags=re.DOTALL)
    q = re.sub(r"--[^\r\n]*", " ", q)
    q = re.sub(r"N?'(?:[^']|'')*'", "''", q)
    q = re.sub(r"\[[^\]]*\]", "[x]", q)
    return q


def assert_read_only(query: str) -> None:
    """Wirft ValueError, wenn die Abfrage nicht eindeutig ein einzelnes SELECT ist."""
    q = _strip_sql_noise(query).strip().rstrip(";").strip()
    if ";" in q:
        raise ValueError("Read-only-Schutz: nur ein einzelnes Statement erlaubt.")
    if not re.match(r"(?is)^(SELECT|WITH)\b", q):
        raise ValueError("Read-only-Schutz: nur SELECT / WITH ... SELECT erlaubt.")
    hit = _FORBIDDEN.search(q)
    if hit:
        raise ValueError(f"Read-only-Schutz: Schlüsselwort '{hit.group(1).upper()}' ist nicht erlaubt.")


def get_connection(database: str | None = None) -> pyodbc.Connection:
    """Stellt eine nur lesend genutzte Verbindung her. `database` ersetzt DB_NAME aus der Konfiguration."""
    conn_str = get_connection_string(database)
    print(f"  Verbinde mit Datenbank...")
    conn = pyodbc.connect(conn_str, timeout=30, readonly=True, autocommit=False)
    # Feste Sitzungseinstellungen (keine Benutzereingabe): keine Sperren halten,
    # nicht auf Sperren warten, bei Deadlocks freiwillig verlieren.
    cur = conn.cursor()
    cur.execute(
        "SET NOCOUNT ON; SET TRANSACTION ISOLATION LEVEL READ UNCOMMITTED; "
        "SET LOCK_TIMEOUT 5000; SET DEADLOCK_PRIORITY LOW;"
    )
    cur.close()
    print(f"  Verbindung hergestellt.")
    return conn


def execute_query(conn: pyodbc.Connection, query: str, params=None) -> list[dict]:
    """Führt eine Query aus und gibt die Ergebnisse als Liste von Dicts zurück."""
    assert_read_only(query)
    cursor = conn.cursor()
    if params:
        cursor.execute(query, params)
    else:
        cursor.execute(query)

    columns = [desc[0] for desc in cursor.description] if cursor.description else []
    rows = cursor.fetchall()

    results = []
    for row in rows:
        row_dict = {}
        for i, col in enumerate(columns):
            val = row[i]
            # Konvertiere nicht-serialisierbare Typen
            if isinstance(val, bytearray):
                val = val.hex()
            elif isinstance(val, bytes):
                val = val.hex()
            row_dict[col] = val
        results.append(row_dict)

    return results


def save_json(data, filename: str, subdir: str = "raw"):
    """Speichert Daten als JSON-Datei."""
    if subdir == "raw":
        filepath = os.path.join(RAW_DIR, filename)
    elif subdir == "diagrams":
        filepath = os.path.join(DIAGRAMS_DIR, filename)
    elif subdir == "report":
        filepath = os.path.join(REPORT_DIR, filename)
    else:
        filepath = os.path.join(RAW_DIR, filename)

    with open(filepath, "w", encoding="utf-8") as f:
        json.dump(data, f, ensure_ascii=False, indent=2, default=str)

    print(f"  Gespeichert: {filepath} ({len(data) if isinstance(data, list) else 'dict'} Einträge)")
    return filepath


def load_json(filename: str, subdir: str = "raw"):
    """Lädt eine JSON-Datei."""
    if subdir == "raw":
        filepath = os.path.join(RAW_DIR, filename)
    elif subdir == "diagrams":
        filepath = os.path.join(DIAGRAMS_DIR, filename)
    elif subdir == "report":
        filepath = os.path.join(REPORT_DIR, filename)
    else:
        filepath = os.path.join(RAW_DIR, filename)

    with open(filepath, "r", encoding="utf-8") as f:
        return json.load(f)


def save_text(content: str, filename: str, subdir: str = "diagrams"):
    """Speichert Text-Inhalt (z.B. Mermaid-Diagramme)."""
    if subdir == "diagrams":
        filepath = os.path.join(DIAGRAMS_DIR, filename)
    elif subdir == "report":
        filepath = os.path.join(REPORT_DIR, filename)
    else:
        filepath = os.path.join(RAW_DIR, filename)

    with open(filepath, "w", encoding="utf-8") as f:
        f.write(content)

    print(f"  Gespeichert: {filepath}")
    return filepath


def print_header(title: str):
    """Gibt einen formatierten Header aus."""
    print()
    print("=" * 70)
    print(f"  {title}")
    print("=" * 70)
    print()
