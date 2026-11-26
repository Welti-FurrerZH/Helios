"""
Exportiert Firmen, Benutzer, Rollen, Firmenzuordnungen und Zugriffsrechte für die
Datenübernahme in den Nachbau (helios-erp-v2/tools/Helios.LegacyImport, Befehl «identity»).

Nur lesend (SELECT über den Read-only-Schutz in scripts/db_helper.py).

Bewusst NICHT exportiert werden:
  - tblUser.strPassword   (Passwörter werden nicht übernommen)
  - tblUser.picSignature  (Unterschriftsbild; wird nicht übernommen)
  - tblUser.intSalutationID, strAddress2, intCountryID (im Nachbau noch nicht geführt)

Exportiert werden die Felder der Masken «Benutzer» und «Firmenbenutzer», die der Nachbau führt:
Kürzel, Mitarbeiter-Nummer, Telefon, Telefax, URL, Strasse, PLZ, Ort, Funktion, Kaderstufe,
die Kennzeichen des Benutzers sowie Bereich (intCompDepID) und die drei Drucker der
Firmenzuordnung. Die Dateien enthalten damit Personendaten; sie bleiben ausserhalb der
Versionsverwaltung.

Der Bereich wird als Schlüssel des Altsystems exportiert. Der Import löst ihn über die bereits
übernommenen Bereiche auf (Befehl der Maske «Bereich» zuerst ausführen).

Ziel: output/export/identity/<Tabelle>.json (liegt ausserhalb der Versionsverwaltung)

Aufruf:  python scripts/19_export_identity.py [--db XS_ERP_V250_Welti]
"""

import argparse
import json
import os
import re
import sys

sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
from scripts.db_helper import get_connection, execute_query  # noqa: E402

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))

AUDIT = "intCreatedBy, dtmCreatedDate, intUpdatedBy, dtmUpdatedDate"

# Felder der Maske «Benutzer» (Altsystem -> Nachbau):
#   strState -> Kürzel («Initiale»), intAbacusID -> Mitarbeiter-Nummer, strPhone/strFax/strURL,
#   strAddress1/strZip/strCity, strFunction -> Funktion, strOccupation -> Kaderstufe,
#   IsUserAway -> Aussendienst, IsUserOnline -> Auftragstransfer, IsMiddleman -> Vermittler,
#   IsCanLockCustomer -> Kann Kunde sperren, intEditToolbar -> Valutadatum (Rechnung) mutierbar.
# Der Import erkennt an diesen Spalten, ob der Export zum Werkzeug passt; fehlt eine, meldet er
# «Export ist älter als das Werkzeug».
USER_DETAILS = (
    "intAbacusID, strState, strPhone, strFax, strURL, strAddress1, strZip, strCity, "
    "strFunction, strOccupation, IsUserAway, IsUserOnline, IsMiddleman, IsCanLockCustomer, intEditToolbar"
)

# Felder der Maske «Firmenbenutzer»: Bereich (tblCompanyDepartment.intCompDepID) und 1. bis 3. Drucker.
# Fehlt intCompDepID in einem älteren Export, übernimmt der Import alles andere und meldet
# «Export ist älter als das Werkzeug».
USER_COMPANY_DETAILS = "intCompDepID, strPrinter1, strPrinter2, strPrinter3"

QUERIES = {
    "tblCompany": "SELECT intCompanyID, strCompanyName, IsLoginAllowed, dbStatus FROM tblCompany ORDER BY intCompanyID",
    "xst_Language": "SELECT intLanguageID, strLangCode FROM xst_Language ORDER BY intLanguageID",
    "tblUser": (
        "SELECT intUserID, strUserName, strUserFirstName, strUserLastName, strEMail, IsUserLocked, "
        f"intLanguageID, intWorkLangID, {USER_DETAILS}, dbStatus, {AUDIT} FROM tblUser ORDER BY intUserID"
    ),
    "tblRole": f"SELECT intRoleID, strRoleName, strRoleDesc, intCompanyID, dbStatus, {AUDIT} FROM tblRole ORDER BY intRoleID",
    "tblUserCompany": (
        "SELECT intUserCompanyID, intCompanyID, intUserID, intRoleID, IsAdministrator, "
        f"{USER_COMPANY_DETAILS}, dbStatus, {AUDIT} FROM tblUserCompany ORDER BY intUserCompanyID"
    ),
    "xst_ContextAccess": (
        "SELECT RowID, AppID, intRoleID, ContextID, IsEnabled, IsVisible, IsReadonly, IsDelete, intCompanyID, dbStatus "
        "FROM xst_ContextAccess ORDER BY intRoleID, ContextID"
    ),
}

FORBIDDEN_COLUMNS = {"strpassword", "picsignature"}


def assert_no_forbidden_columns(table: str, query: str) -> None:
    """Bricht ab, bevor eine Abfrage mit gesperrter Spalte oder ohne feste Spaltenliste die Datenbank erreicht."""
    words = {word.lower() for word in re.findall(r"[A-Za-z_][A-Za-z0-9_]*", query)}
    if FORBIDDEN_COLUMNS & words:
        raise SystemExit(f"{table}: gesperrte Spalte in der Abfrage, Export abgebrochen.")
    if "*" in query:
        raise SystemExit(f"{table}: Abfrage ohne feste Spaltenliste (SELECT *), Export abgebrochen.")


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--db", default="XS_ERP_V250_Welti", help="ERP-Datenbank")
    args = parser.parse_args()
    sys.stdout.reconfigure(encoding="utf-8", errors="replace")

    # Alle Abfragen prüfen, bevor die Verbindung geöffnet wird.
    for table, query in QUERIES.items():
        assert_no_forbidden_columns(table, query)

    target = os.path.join(ROOT, "output", "export", "identity")
    os.makedirs(target, exist_ok=True)

    conn = get_connection(args.db)
    try:
        for table, query in QUERIES.items():
            rows = execute_query(conn, query)
            if rows and FORBIDDEN_COLUMNS & {column.lower() for column in rows[0]}:
                raise SystemExit(f"{table}: gesperrte Spalte im Ergebnis, Export abgebrochen.")
            path = os.path.join(target, f"{table}.json")
            with open(path, "w", encoding="utf-8") as handle:
                json.dump(rows, handle, ensure_ascii=False, indent=1, default=str)
            print(f"  {table}: {len(rows)} Zeilen -> {os.path.relpath(path, ROOT)}")
    finally:
        conn.rollback()
        conn.close()
    return 0


if __name__ == "__main__":
    sys.exit(main())
