"""
Read-only Abfrage-Werkzeug.

Führt genau ein SELECT aus (der Read-only-Schutz in db_helper lehnt alles andere ab)
und gibt das Ergebnis als Tabelle aus oder schreibt es als JSON.

Beispiele:
  python scripts/ro_query.py --db XS_SYS_V250_Test --sql "SELECT TOP 5 name FROM sys.tables"
  python scripts/ro_query.py --db master --file abfrage.sql --out output/ergebnis.json
"""

import argparse
import json
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
from scripts.db_helper import get_connection, execute_query  # noqa: E402


def _cell(value, width: int) -> str:
    text = "NULL" if value is None else str(value).replace("\r", " ").replace("\n", " ")
    return text if len(text) <= width else text[: width - 1] + "…"


def main() -> int:
    parser = argparse.ArgumentParser(description="Read-only SELECT gegen den XS:Dispo-SQL-Server")
    parser.add_argument("--db", help="Datenbankname (Standard: DB_NAME aus config/db_config.py)")
    source = parser.add_mutually_exclusive_group(required=True)
    source.add_argument("--sql", help="SELECT-Statement")
    source.add_argument("--file", help="Datei mit einem SELECT-Statement")
    parser.add_argument("--out", help="Ergebnis vollständig als JSON in diese Datei schreiben")
    parser.add_argument("--max-rows", type=int, default=50, help="Zeilen in der Konsolenausgabe")
    parser.add_argument("--max-width", type=int, default=60, help="Maximale Zellenbreite in der Konsole")
    args = parser.parse_args()

    sys.stdout.reconfigure(encoding="utf-8", errors="replace")

    query = args.sql
    if args.file:
        with open(args.file, "r", encoding="utf-8-sig") as handle:
            query = handle.read()

    conn = get_connection(args.db)
    try:
        rows = execute_query(conn, query)
    finally:
        conn.rollback()
        conn.close()

    if args.out:
        os.makedirs(os.path.dirname(os.path.abspath(args.out)), exist_ok=True)
        with open(args.out, "w", encoding="utf-8") as handle:
            json.dump(rows, handle, ensure_ascii=False, indent=2, default=str)
        print(f"  {len(rows)} Zeilen -> {args.out}")
        return 0

    print(f"  {len(rows)} Zeilen")
    if not rows:
        return 0
    columns = list(rows[0].keys())
    shown = rows[: args.max_rows]
    widths = [
        min(args.max_width, max(len(col), *(len(_cell(row[col], args.max_width)) for row in shown)))
        for col in columns
    ]
    print(" | ".join(col.ljust(width) for col, width in zip(columns, widths)))
    print("-+-".join("-" * width for width in widths))
    for row in shown:
        print(" | ".join(_cell(row[col], args.max_width).ljust(width) for col, width in zip(columns, widths)))
    if len(rows) > len(shown):
        print(f"  ... {len(rows) - len(shown)} weitere Zeilen (mit --out vollständig speichern)")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
