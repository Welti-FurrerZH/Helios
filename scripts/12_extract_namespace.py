"""
Script 12: Namespace-Baum einer XS-SYS-Datenbank extrahieren (READ ONLY).

Die SYS-Datenbank hält alle Maskendefinitionen ("Contexts"), Befehle, Tabellen-
definitionen und Sprachtexte als XML in der Baumtabelle xst_Namespace. Dieses
Script liest die Tabelle mit einem einzigen SELECT und speichert sie als JSON.
Die Prozeduren der SYS-Datenbank werden NICHT ausgeführt.

Ausgabe: output/sys/<Datenbank>/namespace.json, language.json, images.json (ohne Binärdaten)

Aufruf:
  python scripts/12_extract_namespace.py --db XS_SYS_V250_Welti
"""

import argparse
import json
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
from scripts.db_helper import get_connection, execute_query, print_header  # noqa: E402
from config.db_config import OUTPUT_DIR  # noqa: E402

NAMESPACE_QUERY = """
SELECT
    RowID,
    ParentID,
    strName,
    strNamespace,
    intSort,
    CAST(xmlContent AS nvarchar(max)) AS xmlContent,
    CAST(xmlInfo AS nvarchar(max)) AS xmlInfo,
    CAST(xmlHelp AS nvarchar(max)) AS xmlHelp,
    dbStatus,
    intCreatedBy,
    dtmCreatedDate,
    intUpdatedBy,
    dtmUpdatedDate
FROM xst_Namespace
ORDER BY strNamespace, RowID
"""

LANGUAGE_QUERY = """
SELECT
    intLanguageID,
    CAST(xmlName AS nvarchar(max)) AS xmlName,
    CAST(xmlAbbr AS nvarchar(max)) AS xmlAbbr,
    strLangCode,
    strLangISO,
    IsActive,
    IsInterface,
    intSort,
    dbStatus
FROM xst_Language
ORDER BY intSort, intLanguageID
"""

IMAGES_QUERY = """
SELECT
    RowID,
    strName,
    DATALENGTH(objImage) AS image_bytes,
    dbStatus,
    dtmUpdatedDate
FROM xst_Images
ORDER BY strName
"""


def run() -> None:
    parser = argparse.ArgumentParser(description="xst_Namespace einer SYS-Datenbank als JSON sichern (nur lesend)")
    parser.add_argument("--db", default="XS_SYS_V250_Welti", help="SYS-Datenbank")
    args = parser.parse_args()

    print_header(f"SCRIPT 12: NAMESPACE-EXTRAKTION {args.db} (READ ONLY)")
    target = os.path.join(OUTPUT_DIR, "sys", args.db)
    os.makedirs(target, exist_ok=True)

    conn = get_connection(args.db)
    try:
        namespace = execute_query(conn, NAMESPACE_QUERY)
        language = execute_query(conn, LANGUAGE_QUERY)
        images = execute_query(conn, IMAGES_QUERY)
    finally:
        conn.rollback()
        conn.close()

    for name, data in (("namespace.json", namespace), ("language.json", language), ("images.json", images)):
        path = os.path.join(target, name)
        with open(path, "w", encoding="utf-8") as handle:
            json.dump(data, handle, ensure_ascii=False, indent=1, default=str)
        print(f"  {len(data):>6} Zeilen -> {path} ({os.path.getsize(path) / 1024 / 1024:.1f} MB)")


if __name__ == "__main__":
    run()
