"""
Exportiert die Altdaten der Stammdaten-Masken für die Datenübernahme in den Nachbau.

Jede Maske des Nachbaus legt ihre Abfragen als Datei ab:
    helios-erp-v2/tools/Helios.LegacyImport/exports/<befehl>.<Tabelle>.sql
Jede Datei enthält genau ein SELECT mit fester Spaltenliste. Dieses Script führt sie
nur lesend aus (Read-only-Schutz in scripts/db_helper.py) und schreibt
    output/export/masterdata/<Tabelle>.json

Abgelehnt werden Abfragen mit «SELECT *» sowie mit Passwort- oder Unterschrifts-Spalten.

Die Zeilen werden blockweise gelesen und fortlaufend geschrieben (eine Zeile je JSON-Objekt in
einer Liste), damit auch grosse Tabellen (Texte der Offerten) nicht ganz im Speicher liegen. Die
Übernahme liest die Dateien als Strom (JsonSerializer.DeserializeAsyncEnumerable).

Aufruf:  python scripts/20_export_masterdata.py [--db XS_ERP_V250_Welti] [--only <befehl>]
"""

import argparse
import glob
import json
import os
import re
import sys

sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
from scripts.db_helper import assert_read_only, get_connection  # noqa: E402

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
SOURCE = os.path.join(ROOT, "helios-erp-v2", "tools", "Helios.LegacyImport", "exports")
TARGET = os.path.join(ROOT, "output", "export", "masterdata")

FORBIDDEN = re.compile(r"password|passwort|picsignature|strpsw|mobilepsw", re.IGNORECASE)


def check(name: str, query: str) -> None:
    """Bricht ab, bevor eine unzulässige Abfrage die Datenbank erreicht."""
    if FORBIDDEN.search(query):
        raise SystemExit(f"{name}: gesperrte Spalte in der Abfrage, Export abgebrochen.")
    if re.search(r"select\s+(\w+\.)?\*", query, re.IGNORECASE) or re.search(r",\s*(\w+\.)?\*", query):
        raise SystemExit(f"{name}: Abfrage ohne feste Spaltenliste (SELECT *), Export abgebrochen.")


BATCH_SIZE = 2000


def stream_rows(conn, name: str, query: str):
    """Liest die Zeilen einer geprüften Abfrage blockweise (Read-only-Schutz wie execute_query)."""
    assert_read_only(query)
    cursor = conn.cursor()
    try:
        cursor.execute(query)
        columns = [desc[0] for desc in cursor.description] if cursor.description else []
        if any(FORBIDDEN.search(column) for column in columns):
            raise SystemExit(f"{name}: gesperrte Spalte im Ergebnis, Export abgebrochen.")
        while True:
            rows = cursor.fetchmany(BATCH_SIZE)
            if not rows:
                break
            for row in rows:
                yield {
                    column: (value.hex() if isinstance(value, (bytes, bytearray)) else value)
                    for column, value in zip(columns, row)
                }
    finally:
        cursor.close()


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--db", default="XS_ERP_V250_Welti", help="ERP-Datenbank")
    parser.add_argument("--only", help="nur die Abfragen dieses Befehls (z. B. vat)")
    args = parser.parse_args()
    sys.stdout.reconfigure(encoding="utf-8", errors="replace")

    # Eine andere Datenbank nur mit --only: Sonst liefen alle ERP-Abfragen gegen sie und ihre Ergebnisse
    # überschrieben die ERP-Exporte gleichen Namens (Gegenprüfung WMS, 26.11.2026).
    if args.db != parser.get_default("db") and not args.only:
        print("  --db ohne --only ist nicht erlaubt: Bitte den Befehl mit --only angeben.")
        return 1

    files = sorted(glob.glob(os.path.join(SOURCE, "*.sql")))
    if args.only:
        files = [path for path in files if os.path.basename(path).split(".")[0] == args.only]
    if not files:
        print("  Keine Abfragen gefunden.")
        return 1

    queries = []
    for path in files:
        name = os.path.basename(path)
        parts = name.split(".")
        if len(parts) != 3:
            raise SystemExit(f"{name}: erwartet wird <befehl>.<Tabelle>.sql")
        with open(path, "r", encoding="utf-8-sig") as handle:
            query = handle.read().strip().rstrip(";")
        check(name, query)
        queries.append((name, parts[1], query))

    os.makedirs(TARGET, exist_ok=True)
    conn = get_connection(args.db)
    try:
        for name, table, query in queries:
            target = os.path.join(TARGET, f"{table}.json")
            partial = target + ".teil"
            count = 0
            with open(partial, "w", encoding="utf-8") as handle:
                handle.write("[")
                for row in stream_rows(conn, name, query):
                    handle.write("\n" if count == 0 else ",\n")
                    handle.write(json.dumps(row, ensure_ascii=False, default=str))
                    count += 1
                handle.write("\n]\n")
            # Erst ein vollständiger Export ersetzt die bisherige Datei.
            os.replace(partial, target)
            print(f"  {name}: {count} Zeilen -> {os.path.relpath(target, ROOT)}")
    finally:
        conn.rollback()
        conn.close()
    return 0


if __name__ == "__main__":
    sys.exit(main())
