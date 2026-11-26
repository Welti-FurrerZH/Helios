"""
Script 11: Datenbank-Inventar über alle XS-Datenbanken des Servers (READ ONLY).

Liest pro Datenbank nur Katalog-Metadaten:
  - Objekte (Tabellen, Views, Prozeduren, Funktionen, Trigger) mit Änderungsdatum
    und einem SHA-256 über die Definition (für den Vergleich zwischen Datenbanken)
  - Zeilenzahlen der Tabellen aus sys.partitions (keine Tabellenzugriffe)

Ausgabe: output/inventory/<Datenbank>.json und output/inventory/summary.json

Aufruf:
  python scripts/11_db_inventory.py                 # alle XS_*-Datenbanken
  python scripts/11_db_inventory.py --like "XS_%" --like "s[bi][in]%"
"""

import argparse
import json
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
from scripts.db_helper import get_connection, execute_query, print_header  # noqa: E402
from config.db_config import OUTPUT_DIR  # noqa: E402

INVENTORY_DIR = os.path.join(OUTPUT_DIR, "inventory")

SYSTEM_DATABASES = {"master", "model", "msdb", "tempdb"}

OBJECTS_QUERY = """
SELECT
    SCHEMA_NAME(o.schema_id) AS [schema],
    o.name AS [name],
    RTRIM(o.type) AS [type],
    o.type_desc AS [type_desc],
    o.create_date AS [created],
    o.modify_date AS [modified],
    CASE WHEN m.definition IS NULL THEN NULL
         ELSE CONVERT(varchar(64), HASHBYTES('SHA2_256', m.definition), 2) END AS [definition_sha256],
    LEN(m.definition) AS [definition_length]
FROM sys.objects o
LEFT JOIN sys.sql_modules m ON m.object_id = o.object_id
WHERE o.is_ms_shipped = 0
  AND o.type IN ('U', 'V', 'P', 'FN', 'IF', 'TF', 'TR')
ORDER BY o.type, o.name
"""

ROWCOUNT_QUERY = """
SELECT
    SCHEMA_NAME(t.schema_id) AS [schema],
    t.name AS [name],
    SUM(p.rows) AS [row_count]
FROM sys.tables t
JOIN sys.partitions p ON p.object_id = t.object_id AND p.index_id IN (0, 1)
WHERE t.is_ms_shipped = 0
GROUP BY t.schema_id, t.name
ORDER BY t.name
"""


def list_databases(patterns: list[str]) -> list[str]:
    conn = get_connection("master")
    try:
        rows = execute_query(conn, "SELECT name FROM sys.databases WHERE state_desc = 'ONLINE' ORDER BY name")
    finally:
        conn.rollback()
        conn.close()
    names = [row["name"] for row in rows if row["name"] not in SYSTEM_DATABASES]
    if not patterns:
        return [name for name in names if name.upper().startswith("XS_")]
    import fnmatch

    selected = []
    for name in names:
        if any(fnmatch.fnmatchcase(name.upper(), pattern.upper()) for pattern in patterns):
            selected.append(name)
    return selected


def inventory_database(name: str) -> dict:
    conn = get_connection(name)
    try:
        objects = execute_query(conn, OBJECTS_QUERY)
        row_counts = execute_query(conn, ROWCOUNT_QUERY)
    finally:
        conn.rollback()
        conn.close()
    counts: dict[str, int] = {}
    for obj in objects:
        counts[obj["type"]] = counts.get(obj["type"], 0) + 1
    return {
        "database": name,
        "object_counts": counts,
        "total_rows": sum(int(row["row_count"] or 0) for row in row_counts),
        "objects": objects,
        "table_row_counts": row_counts,
    }


def run() -> None:
    parser = argparse.ArgumentParser(description="Katalog-Inventar aller XS-Datenbanken (nur lesend)")
    parser.add_argument("--like", action="append", default=[], help="Namensmuster (fnmatch), mehrfach möglich")
    args = parser.parse_args()

    print_header("SCRIPT 11: DATENBANK-INVENTAR (READ ONLY)")
    os.makedirs(INVENTORY_DIR, exist_ok=True)

    databases = list_databases(args.like)
    summary = []
    for name in databases:
        print(f"  -> {name}")
        try:
            result = inventory_database(name)
        except Exception as error:  # noqa: BLE001 - eine nicht lesbare DB soll den Lauf nicht abbrechen
            print(f"     FEHLER: {error}")
            summary.append({"database": name, "error": str(error)})
            continue
        with open(os.path.join(INVENTORY_DIR, f"{name}.json"), "w", encoding="utf-8") as handle:
            json.dump(result, handle, ensure_ascii=False, indent=2, default=str)
        summary.append(
            {"database": name, "object_counts": result["object_counts"], "total_rows": result["total_rows"]}
        )

    with open(os.path.join(INVENTORY_DIR, "summary.json"), "w", encoding="utf-8") as handle:
        json.dump(summary, handle, ensure_ascii=False, indent=2, default=str)

    print()
    print(f"  {'Datenbank':<28} {'Tab':>5} {'View':>5} {'Proc':>5} {'Func':>5} {'Trig':>5} {'Zeilen':>14}")
    for entry in summary:
        if "error" in entry:
            print(f"  {entry['database']:<28} FEHLER")
            continue
        counts = entry["object_counts"]
        functions = counts.get("FN", 0) + counts.get("IF", 0) + counts.get("TF", 0)
        print(
            f"  {entry['database']:<28} {counts.get('U', 0):>5} {counts.get('V', 0):>5} "
            f"{counts.get('P', 0):>5} {functions:>5} {counts.get('TR', 0):>5} {entry['total_rows']:>14,}"
        )


if __name__ == "__main__":
    run()
