"""Stellt die Befunde der WMS-Übernahme für den Fachbereich zusammen (vor dem Stichtag im Altsystem zu klären).

  1 Bestand ≠ Seriennummern     je Kundenartikel und Fach (WR-97, Q-WK-8: im Zweifel gilt der Bestand)
  2 Doppelte Nummern            Kundenartikel mit derselben Nummer je Lagerkunde (WR-11)
  3 Artikel ohne Nummer/Name    von der Übernahme abgelehnt
  4 WMS-Benutzer ohne Konto     ohne Helios-Benutzer (Personal-Nr. bzw. Benutzername); Konto von Hand anlegen (Q-WK-6)
  5 Seriennummern ohne Fach     an Lager, aber ohne Fach in Helios
  6 Etappen in Bearbeitung      Zwischenstand mit unbekannter Personal-Nr.; vor dem Stichtag abschliessen
  7 Zweites Preismodell         höchstens ein Preismodell je Lagerkunde
  8 Aufträge ohne ERP-Auftrag   nur im WMS angelegt; Übernahme mit --create-missing im Monatsdossier

Liest nur: die Berichte der Übernahme (output/import), die Exportdateien des WMS (output/export/masterdata) und die
lokale Entwicklungsdatenbank von Helios (COPY in Dateien über helios-erp-v2/scripts/dev-db.ps1). Das Altsystem wird
nicht berührt.

Ergebnis: output/analysis/fachbereich/wms-befunde-<Stand>.xlsx. Die Mappe enthält Kundendaten und bleibt ausserhalb
der Versionsverwaltung (output/ ist ausgeschlossen).

Aufruf:  python -I scripts/22_wms_befunde.py [--stand 2026-12-16]
Voraussetzung: Export und Übernahme der WMS-Befehle sind gelaufen (wms-clients bis wms-check), die
Entwicklungsdatenbank läuft, openpyxl ist installiert.
"""
import argparse
import collections
import csv
import io
import json
import os
import re
import subprocess
import sys
from datetime import date, datetime

from openpyxl import Workbook
from openpyxl.styles import Alignment, Font, PatternFill
from openpyxl.utils import get_column_letter

sys.stdout.reconfigure(encoding="utf-8")

parser = argparse.ArgumentParser(description="Befunde der WMS-Übernahme für den Fachbereich")
parser.add_argument("--stand", default=date.today().isoformat(), help="Datum im Dateinamen der Arbeitsmappe (JJJJ-MM-TT), Vorgabe heute")
ARGS = parser.parse_args()

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
HELIOS = os.path.join(ROOT, "helios-erp-v2")
EXPORT = os.path.join(ROOT, "output", "export", "masterdata")
IMPORT = os.path.join(ROOT, "output", "import")
OUT_DIR = os.path.join(ROOT, "output", "analysis", "fachbereich")
TMP = os.path.join(OUT_DIR, "tmp")
OUT = os.path.join(OUT_DIR, f"wms-befunde-{ARGS.stand}.xlsx")
os.makedirs(TMP, exist_ok=True)


def issue_ids(report, needle, key, required=True):
    """Liest die Schlüssel eines Befunds aus dem Bericht der Übernahme («… (intItemID: 1, 2, 3 …»)."""
    data = json.load(io.open(os.path.join(IMPORT, report), encoding="utf-8"))
    for issue in data.get("Issues") or []:
        text = issue if isinstance(issue, str) else json.dumps(issue, ensure_ascii=False)
        if needle in text:
            match = re.search(r"\(" + key + r": ([0-9, ]+)", text)
            return [int(part) for part in match.group(1).replace(" ", "").split(",") if part]
    if required:
        raise SystemExit(f"Befund nicht gefunden in {report}: {needle}")
    return []


def export(name):
    return json.load(io.open(os.path.join(EXPORT, name), encoding="utf-8"))


def copy(name, sql):
    """Lässt eine Abfrage in der Entwicklungsdatenbank laufen (COPY in eine Datei) und liest das Ergebnis."""
    target = os.path.join(TMP, f"{name}.csv")
    statement = " ".join(f"copy ({sql}) to '{target.replace(os.sep, '/')}' with (format csv, header, delimiter ';', encoding 'UTF8');".split())
    sql_file = os.path.join(TMP, f"{name}.sql")
    with io.open(sql_file, "w", encoding="utf-8") as handle:
        handle.write(statement)
    command = "& '.\\scripts\\dev-db.ps1' psql -Command ((Get-Content -Raw -Encoding UTF8 '{0}').Trim()) 2>&1 | ForEach-Object {{ \"$_\" }}".format(
        sql_file.replace("'", "''"))
    result = subprocess.run(["powershell", "-NoProfile", "-Command", command], cwd=HELIOS,
                            capture_output=True, text=True, encoding="utf-8", errors="replace")
    if "COPY" not in result.stdout:
        raise SystemExit(f"Abfrage {name} fehlgeschlagen: {result.stdout[-600:]} {result.stderr[-600:]}")
    with io.open(target, encoding="utf-8") as handle:
        return list(csv.DictReader(handle, delimiter=";"))


def day(value):
    text = str(value or "").strip()
    if not text or text.startswith("1900"):
        return None
    return datetime.strptime(text[:10], "%Y-%m-%d").date()


def number(value):
    text = str(value or "").strip()
    if not text:
        return None
    value = float(text)
    return int(value) if value == int(value) else value


def export_day(file):
    path = os.path.join(EXPORT, file)
    return datetime.fromtimestamp(os.path.getmtime(path)).strftime("%d.%m.%Y") if os.path.exists(path) else "unbekannt"


clients = {row["intCompDepID"]: row for row in export("WMS_tblCompanyDepartment.json")}


def client_no(comp_dep_id):
    row = clients.get(comp_dep_id)
    return row["intDepNumber"] if row else None


def client_name(comp_dep_id):
    row = clients.get(comp_dep_id)
    return (row["strName"] or row["strAbbr"] or "").strip() if row else f"Lagerkunde {comp_dep_id}"


items = {row["intItemID"]: row for row in export("WMS_tblItem.json")}


def item_client(row):
    return row.get("intCompDepID") or row.get("intGroupCompDepID")


# ---- Liste 1: Bestand ≠ Zahl der Seriennummern je Kundenartikel und Fach (aus Helios nach der Übernahme) --------------
deviation_sql = """
with items as (select id, client_id, number, name from warehouse.wms_items where has_serial_numbers and not is_deleted),
st as (select b.item_id, b.location_id, sum(b.quantity) as q from warehouse.stock_balances b join items i on i.id = b.item_id group by 1, 2),
sn as (select s.item_id, s.location_id, count(*) as c from warehouse.serial_numbers s join items i on i.id = s.item_id
       where not s.is_deleted and s.state in (1, 2) and s.location_id is not null group by 1, 2),
k as (select item_id, location_id from st union select item_id, location_id from sn)
select c.number as client_no, c.name as client_name, i.number as item_no, i.name as item_name,
       coalesce(p.name, '') as rack, l.name as bin, coalesce(st.q, 0) as stock, coalesce(sn.c, 0) as serials, i.id as item_id
from k
left join st on st.item_id = k.item_id and st.location_id = k.location_id
left join sn on sn.item_id = k.item_id and sn.location_id = k.location_id
join items i on i.id = k.item_id
join warehouse.wms_clients c on c.id = i.client_id
left join warehouse.storage_locations l on l.id = k.location_id
left join warehouse.storage_locations p on p.id = l.parent_id
where coalesce(st.q, 0) <> coalesce(sn.c, 0)
order by c.number, i.number, l.name
"""
head1 = ["Lagerkunde Nr.", "Lagerkunde", "Artikel-Nr.", "Artikel", "Gestell", "Fach", "Bestand", "Seriennummern an Lager",
         "Differenz (Bestand - Seriennummern)", "Vorgehen am Stichtag (Q-WK-8: im Zweifel gilt der Bestand)"]
list1 = []
for row in copy("wms_abweichungen", deviation_sql):
    stock, serials = number(row["stock"]) or 0, number(row["serials"]) or 0
    diff = stock - serials
    action = ("fehlende Seriennummern werden angelegt" if diff > 0 else "überzählige Seriennummern werden ausgebucht") if stock >= 0 \
        else "negativer Bestand: als 0 behandelt, Seriennummern werden ausgebucht"
    list1.append([number(row["client_no"]), row["client_name"], row["item_no"], row["item_name"], row["rack"], row["bin"],
                  stock, serials, diff, action])

# ---- Liste 2: doppelte Nummern je Lagerkunde (WR-11) ----------------------------------------------------------------
groups = collections.defaultdict(list)
for row in items.values():
    if row.get("dbStatus") == "D" or not item_client(row):
        continue
    key = (item_client(row), (row.get("strItemNo") or "").strip().upper())
    if key[1]:
        groups[key].append(row)
head2 = ["Lagerkunde Nr.", "Lagerkunde", "Artikel-Nr.", "Artikel", "Artikel-Id (alt)", "angelegt", "Anzahl gleiche Nummer"]
list2 = []
for (client, _), rows in sorted(groups.items(), key=lambda pair: (client_no(pair[0][0]) or 0, pair[0][1])):
    if len(rows) < 2:
        continue
    for row in sorted(rows, key=lambda r: r["intItemID"]):
        list2.append([client_no(client), client_name(client), (row.get("strItemNo") or "").strip(), (row.get("strNameDe") or "").strip(),
                      row["intItemID"], day(row.get("dtmCreatedDate")), len(rows)])

# ---- Liste 3: Kundenartikel ohne Nummer oder Namen (abgelehnt) -----------------------------------------------------
head3 = ["Lagerkunde Nr.", "Lagerkunde", "Artikel-Nr.", "Artikel", "Artikel-Id (alt)", "angelegt", "Befund"]
list3 = []
for needle, text in (("wms.item.number_required", "ohne Nummer; nicht übernommen"), ("wms.item.name_required", "ohne Namen; nicht übernommen")):
    for item_id in issue_ids("wms-items-report.json", needle, "intItemID", required=False):
        row = items.get(item_id, {})
        list3.append([client_no(item_client(row)), client_name(item_client(row)), (row.get("strItemNo") or "").strip(),
                      (row.get("strNameDe") or row.get("strNameFr") or "").strip(), item_id, day(row.get("dtmCreatedDate")), text])

# ---- Liste 4: WMS-Benutzer ohne Helios-Konto (Q-WK-6) ---------------------------------------------------------------
users = {row["intUserID"]: row for row in export("WMS_tblUser.json")}
booked = set(issue_ids("wms-check-report.json", "WMS-Benutzer mit Buchungen im Journal", "intUserID", required=False))
head4 = ["Benutzername", "Personal-Nr. (Abacus)", "Standort", "Buchungen im Lagerjournal", "Vorgehen"]
list4 = []
for user_id in issue_ids("wms-clients-report.json", "kein Helios-Benutzer", "intUserID"):
    row = users.get(user_id, {})
    list4.append([(row.get("strUserName") or "").strip(), row.get("intAbacusID") or None, (row.get("strOccupation") or "").strip(),
                  "ja" if user_id in booked else "nein",
                  "Konto in Helios anlegen, wenn die Person weiter am Scanner arbeitet (Personal-Nr. erfassen)"])
list4.sort(key=lambda r: (r[3] != "ja", r[0].lower()))

# ---- Liste 5: Seriennummern an Lager ohne Fach (aus Helios) --------------------------------------------------------
nobin_sql = """
select c.number as client_no, c.name as client_name, i.number as item_no, i.name as item_name, s.number as serial, s.state, s.legacy_id
from warehouse.serial_numbers s
join warehouse.wms_items i on i.id = s.item_id
join warehouse.wms_clients c on c.id = i.client_id
where not s.is_deleted and s.state in (1, 2) and s.location_id is null and s.client_id is not null
order by c.number, i.number, s.number
"""
head5 = ["Lagerkunde Nr.", "Lagerkunde", "Artikel-Nr.", "Artikel", "Seriennummer", "Zustand", "Seriennummer-Id (alt)"]
states = {"1": "an Lager", "2": "an Lager über Auftrag"}
list5 = [[number(r["client_no"]), r["client_name"], r["item_no"], r["item_name"], r["serial"], states.get(r["state"], r["state"]), number(r["legacy_id"])]
         for r in copy("wms_ohne_fach", nobin_sql)]

# ---- Liste 6: Etappen in Bearbeitung mit unbekannter Personal-Nr. --------------------------------------------------
orders = {row["intOrderID"]: row for row in export("WMS_tblOrder.json")}
tasks = {row["intOrderTaskID"]: row for row in export("WMS_tblOrderTask.json")}
head6 = ["Lagerkunde Nr.", "Lagerkunde", "Auftrag (WMS)", "Auftragstitel", "Etappe", "Datum", "Personal-Nr. in Bearbeitung", "Vorgehen"]
list6 = []
for task_id in issue_ids("wms-orders-report.json", "Etappe in Bearbeitung", "intOrderTaskID", required=False):
    task = tasks.get(task_id, {})
    order = orders.get(task.get("intOrderID"), {})
    client = task.get("intCompDepID") or order.get("intCompDepID")
    list6.append([client_no(client), client_name(client), order.get("intOrderNo"), (order.get("strOrderTitle") or "").strip(), task.get("intTaskNumber"),
                  day(task.get("dtmDateFrom")), task.get("intStatusTransfer"), "am Scanner abschliessen oder freigeben (offener Zwischenstand)"])

# ---- Liste 7: zweites Preismodell je Lagerkunde --------------------------------------------------------------------
models = {row["intItemPriceModelID"]: row for row in export("WMS_tblItemPriceModel.json")}
head7 = ["Lagerkunde Nr.", "Lagerkunde", "Preismodell (nicht übernommen)", "Preismodell-Id (alt)", "geändert", "übernommenes Preismodell desselben Lagerkunden"]
list7 = []
for model_id in issue_ids("wms-pricing-report.json", "schon ein Preismodell", "intItemPriceModelID", required=False):
    row = models.get(model_id, {})
    others = [m for m in models.values() if m["intCompDepID"] == row.get("intCompDepID") and m["intItemPriceModelID"] != model_id and m.get("dbStatus") != "D"]
    list7.append([client_no(row.get("intCompDepID")), client_name(row.get("intCompDepID")), (row.get("strDescription") or "").strip(), model_id,
                  day(row.get("dtmUpdatedDate")), ", ".join((m.get("strDescription") or "").strip() for m in others)])

# ---- Liste 8: WMS-Aufträge ohne ERP-Auftrag (nur im WMS) ------------------------------------------------------------
head8 = ["Lagerkunde Nr.", "Lagerkunde", "Auftrag (WMS)", "Auftragstitel", "Auftragsdatum", "angelegt", "Status (WMS)"]
list8 = []
for row in orders.values():
    if row.get("dbStatus") == "D" or row.get("intReferenceOrderID"):
        continue
    client = row.get("intCompDepID")
    list8.append([client_no(client), client_name(client), row.get("intOrderNo"), (row.get("strOrderTitle") or "").strip(),
                  day(row.get("dtmOrderDate")), day(row.get("dtmCreatedDate")), row.get("intOrderStatus")])
list8.sort(key=lambda r: (r[0] or 0, r[5] or date.min))

# ---- Arbeitsmappe ---------------------------------------------------------------------------------------------------
book = Workbook()
intro = book.active
intro.title = "Übersicht"
lines = [
    ("Befunde der WMS-Übernahme (XS:Lager → Helios)", ""),
    ("Stand der Daten", f"Export des WMS vom {export_day('WMS_tblItem.json')}, Übernahme in die Entwicklungsumgebung von Helios."),
    ("Zweck", "Diese Punkte klärt der Fachbereich vor dem Stichtag im Altsystem (XS:Lager, am Scanner) oder bestätigt sie. "
              "Am Stichtag läuft die Übernahme erneut; was hier bereinigt ist, erscheint dann nicht mehr."),
    ("1 Bestand ≠ Seriennummern", f"{len(list1)} Fächer. Am Desktop von XS:Lager gebuchte Bestände ändern keine Seriennummer. Entscheid Q-WK-8: "
                                  "Nach der Klärung richtet der Abgleich des Administrators den Rest nach dem Bestand."),
    ("2 Doppelte Nummern", f"{len(list2)} Kundenartikel mit gleicher Nummer beim selben Lagerkunden; übernommen, bitte eine Nummer ändern."),
    ("3 Artikel ohne Nummer/Name", f"{len(list3)} Kundenartikel; nicht übernommen, bis Nummer und Name erfasst sind."),
    ("4 WMS-Benutzer ohne Konto", f"{len(list4)} Benutzer des WMS ohne Helios-Konto, davon {sum(1 for r in list4 if r[3] == 'ja')} mit Buchungen im Lagerjournal. "
                                  "Wer weiter am Scanner arbeitet, braucht ein Konto mit Personal-Nr. (von Hand, Q-WK-6)."),
    ("5 Seriennummern ohne Fach", f"{len(list5)} Seriennummern an Lager ohne Fach; bitte am Scanner einem Fach zuordnen oder ausbuchen."),
    ("6 Etappen in Bearbeitung", f"{len(list6)} Etappen mit offenem Zwischenstand einer Personal-Nr. ohne Helios-Konto; vor dem Stichtag abschliessen."),
    ("7 Zweites Preismodell", f"{len(list7)} Preismodell; Helios führt eines je Lagerkunde. Bitte entscheiden, welches gilt."),
    ("8 Aufträge ohne ERP-Auftrag", f"{len(list8)} Aufträge nur im WMS. Zur Kenntnis: Helios übernimmt sie im Monatsdossier des Lagerkunden."),
    ("Datenschutz", "Die Mappe enthält Kunden- und Personendaten; nur intern verwenden."),
]
for index, (title, text) in enumerate(lines, start=1):
    intro.cell(row=index, column=1, value=title).font = Font(bold=True, size=14 if index == 1 else 11)
    if text:
        cell = intro.cell(row=index, column=2, value=text)
        cell.alignment = Alignment(wrap_text=True, vertical="top")
intro.column_dimensions["A"].width = 32
intro.column_dimensions["B"].width = 120


def sheet(title, head, rows):
    ws = book.create_sheet(title)
    ws.append(head)
    for row in rows:
        ws.append(row)
    fill = PatternFill("solid", fgColor="7A1F2B")
    for column, name in enumerate(head, start=1):
        cell = ws.cell(row=1, column=column)
        cell.font = Font(bold=True, color="FFFFFF")
        cell.fill = fill
        cell.alignment = Alignment(wrap_text=True, vertical="center")
        width = max([len(str(name))] + [len(str(row[column - 1])) for row in rows if row[column - 1] is not None])
        ws.column_dimensions[get_column_letter(column)].width = min(max(width + 2, 9), 48)
    for row in ws.iter_rows(min_row=2):
        for cell in row:
            if isinstance(cell.value, date):
                cell.number_format = "DD.MM.YYYY"
    ws.freeze_panes = "A2"
    ws.auto_filter.ref = ws.dimensions


sheet("1 Bestand ≠ Seriennummern", head1, list1)
sheet("2 Doppelte Nummern", head2, list2)
sheet("3 Ohne Nummer oder Name", head3, list3)
sheet("4 Benutzer ohne Konto", head4, list4)
sheet("5 Seriennummern ohne Fach", head5, list5)
sheet("6 Etappen in Bearbeitung", head6, list6)
sheet("7 Zweites Preismodell", head7, list7)
sheet("8 Aufträge ohne ERP", head8, list8)
book.save(OUT)

for title, rows in (("1", list1), ("2", list2), ("3", list3), ("4", list4), ("5", list5), ("6", list6), ("7", list7), ("8", list8)):
    print(f"Liste {title}: {len(rows)} Zeilen")
print("Datei:", OUT)
