"""Stellt die drei Listen für den Fachbereich zusammen, die vor der Schlussübernahme im Altsystem zu bereinigen sind.

  1 Entwürfe ohne Sperre        Mietperioden auf Rechnungsentwürfen, die Helios keiner Zeile zuordnen kann
  2 Entwürfe über Verbuchtem    Entwurfsperioden, deren Zeit schon auf einer verbuchten Rechnung steht
  3 Güter ohne Lagermiete       Kundengüter mit Bestand ohne gültige Lagermiete-Zeile

Liest nur: die Berichte der Übernahme (output/import), die Exportdateien (output/export/masterdata, zeilenweise),
die Prüfung der Mietperioden (output/analysis/mietperioden) und die lokale Entwicklungsdatenbank von Helios
(COPY in Dateien über helios-erp-v2/scripts/dev-db.ps1). Das Altsystem wird nicht berührt.

Ergebnis: output/analysis/fachbereich/listen-fachbereich-<Stand>.xlsx. Die Mappe enthält Kundendaten und bleibt
ausserhalb der Versionsverwaltung (output/ ist ausgeschlossen).

Aufruf:  python -I scripts/21_fachlisten_mietdaten.py [--stand 2026-12-08]
Voraussetzung: Export und Übernahme sind gelaufen (rent-accounts, rent-journal, customer-goods, invoices), die
Periodenprüfung hat verwaiste-perioden.csv geschrieben, die Entwicklungsdatenbank läuft, openpyxl ist installiert.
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

parser = argparse.ArgumentParser(description="Listen für den Fachbereich (Mietdaten, die vor der Übernahme zu bereinigen sind)")
parser.add_argument("--stand", default=date.today().isoformat(), help="Datum im Dateinamen der Arbeitsmappe (JJJJ-MM-TT), Vorgabe heute")
ARGS = parser.parse_args()

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
HELIOS = os.path.join(ROOT, "helios-erp-v2")
EXPORT = os.path.join(ROOT, "output", "export", "masterdata")
IMPORT = os.path.join(ROOT, "output", "import")
OUT_DIR = os.path.join(ROOT, "output", "analysis", "fachbereich")
TMP = os.path.join(OUT_DIR, "tmp")
OUT = os.path.join(OUT_DIR, f"listen-fachbereich-{ARGS.stand}.xlsx")
os.makedirs(TMP, exist_ok=True)


def issue_ids(report, needle, key):
    """Liest die Schlüssel eines Befunds aus dem Bericht der Übernahme («… (intCustGoodsID: 1, 2, 3 …»)."""
    data = json.load(io.open(os.path.join(IMPORT, report), encoding="utf-8"))
    for issue in data["Issues"]:
        text = issue if isinstance(issue, str) else json.dumps(issue, ensure_ascii=False)
        if needle in text:
            match = re.search(r"\(" + key + r": ([0-9, ]+)", text)
            return [int(part) for part in match.group(1).replace(" ", "").split(",") if part]
    raise SystemExit(f"Befund nicht gefunden in {report}: {needle}")


def scan(file, key, wanted):
    """Liest eine Exportdatei zeilenweise und gibt die Zeilen mit den gesuchten Schlüsseln zurück."""
    wanted = {int(value) for value in wanted}
    found = {}
    pattern = re.compile(r'^\{"' + key + r'": (\d+),')
    with io.open(os.path.join(EXPORT, file), encoding="utf-8") as handle:
        for line in handle:
            match = pattern.match(line)
            if match and int(match.group(1)) in wanted:
                found[int(match.group(1))] = json.loads(line.rstrip().rstrip(","))
    return found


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


def ids(values):
    values = sorted({int(value) for value in values})
    return ", ".join(str(value) for value in values) if values else "-1"


def dossier_no(value):
    """Dossier-Nr. in der Schreibweise der Masken («226.11.04.003», wie udf_PROJ_FormatProjectNo)."""
    text = str(value or "").strip()
    if not text or text == "0":
        return ""
    return text if len(text) <= 5 else f"{text[:3]}.{text[3:5]}.{text[5:7]}.{text[7:]}"


def order_no(value):
    text = str(value or "").strip()
    if not text or not text.isdigit() or int(text) == 0:
        return ""
    value = int(text)
    return f"{value // 100000}-{value % 100000:05d}"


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
    """Tag des Exports einer Datei (Änderungsdatum), für den Hinweis zum Stand der Daten."""
    path = os.path.join(EXPORT, file)
    return datetime.fromtimestamp(os.path.getmtime(path)).strftime("%d.%m.%Y") if os.path.exists(path) else "unbekannt"


# ---- Liste 1: Perioden auf Entwürfen, die ihre Zeit nicht sperren ----------------------------------
with io.open(os.path.join(ROOT, "output", "analysis", "mietperioden", "verwaiste-perioden.csv"), encoding="utf-8-sig") as handle:
    orphans = [row for row in csv.DictReader(handle, delimiter=";")
               if row["invoice_state"] == "Entwurf" and row["result"] == "nicht übernommen" and row["reason"].startswith("mehrdeutig")]
periods = scan("tblInvoiceItemPeriod.json", "intInvoiceItemPeriodID", [row["period_legacy_id"] for row in orphans])
invoices = {row["legacy_id"]: row for row in copy("a-rechnungen", f"""
    select i.legacy_id, i.invoice_date, i.period_end_date, i.is_series, i.gross_amount, d.number as dossier_number, d.name1 as dossier_name,
           c.number as customer_number, c.name as customer_name
    from invoice.invoices i left join project.dossiers d on d.id = i.dossier_id left join customer.customers c on c.id = i.customer_id
    where i.is_legacy and i.legacy_id in ({ids(row['invoice_legacy_id'] for row in orphans)})""")}
lines = {row["legacy_id"]: row for row in copy("a-positionen", f"""
    select l.legacy_id, l.order_number, l.task_number, l.dossier_number, it.number as item_number, it.name as item_name,
           l.quantity, l.returned_quantity, l.is_closed, l.is_warehouse_rent, l.legacy_billed_through
    from warehouse.rent_account_lines l left join item.items it on it.id = l.item_id
    where l.legacy_id in ({ids(row['rent_account_line_legacy_id'] for row in orphans if row['rent_account_line_legacy_id'])})""")}

list1 = []
for row in orphans:
    period = periods.get(int(row["period_legacy_id"]), {})
    invoice = invoices.get(row["invoice_legacy_id"], {})
    line = lines.get(row["rent_account_line_legacy_id"], {})
    list1.append([
        dossier_no(invoice.get("dossier_number") or line.get("dossier_number")), invoice.get("dossier_name", ""),
        number(invoice.get("customer_number")), invoice.get("customer_name", ""),
        order_no(line.get("order_number")), number(line.get("task_number")),
        line.get("item_number", ""), line.get("item_name", ""),
        "Lagermiete" if line.get("is_warehouse_rent") == "t" else "Mietartikel" if line else "",
        day(period.get("dtmDateFrom")), day(period.get("dtmDateTo")), number(period.get("decQty")), number(period.get("intPeriod")),
        day(invoice.get("invoice_date")), day(invoice.get("period_end_date")), "ja" if invoice.get("is_series") == "t" else "nein",
        day(line.get("legacy_billed_through")), "geschlossen" if line.get("is_closed") == "t" else "offen" if line else "",
        int(row["invoice_legacy_id"]), int(row["period_legacy_id"]),
        "mehrere gleiche Perioden auf einer Zeile" if "derselben Mietkonto-Position" in row["reason"] else "mehrere passende Zeilen der Rechnung",
    ])
list1.sort(key=lambda r: (r[0], r[4], str(r[6]), r[9] or date.min))
head1 = ["Dossier-Nr.", "Dossier", "Kunden-Nr.", "Kunde", "Auftrag", "Etappe", "Artikel-Nr.", "Artikel", "Art", "Periode von", "Periode bis", "Menge",
         "Perioden", "Datum Entwurf", "Periodenende Entwurf", "Serie", "fakturiert bis (Mietkonto)", "Mietposition", "Entwurf (Alt-ID)", "Periode (Alt-ID)", "Grund"]

# ---- Liste 2: Entwurfsperioden über einer verbuchten Periode ---------------------------------------
overlap_ids = issue_ids("invoices-report.json", "überschneidet eine verbuchte Periode", "intInvoiceItemPeriodID")
raw2 = copy("b-ueberschneidung", f"""
    select p.legacy_id as period_legacy_id, i.legacy_id as draft_legacy_id, i.invoice_date as draft_date, i.is_series,
           d.number as dossier_number, d.name1 as dossier_name, c.number as customer_number, c.name as customer_name,
           rl.order_number, rl.task_number, il.item_number, il.item_name, p.date_from, p.date_to, p.quantity, p.period,
           b.number as booked_number, b.invoice_date as booked_date, bp.date_from as booked_from, bp.date_to as booked_to, bp.quantity as booked_quantity
    from invoice.invoice_line_periods p
    join invoice.invoices i on i.id = p.invoice_id
    join invoice.invoice_lines il on il.id = p.line_id
    left join project.dossiers d on d.id = i.dossier_id
    left join customer.customers c on c.id = i.customer_id
    left join warehouse.rent_account_lines rl on rl.legacy_id = p.legacy_rent_account_line_id and not rl.is_deleted
    left join invoice.invoice_line_periods bp on bp.legacy_rent_account_line_id = p.legacy_rent_account_line_id and bp.id <> p.id and not bp.is_deleted
         and bp.date_from <= p.date_to and bp.date_to >= p.date_from
         and exists (select 1 from invoice.invoices x where x.id = bp.invoice_id and not x.is_deleted and x.status = 45 and x.kind = 1)
    left join invoice.invoices b on b.id = bp.invoice_id
    where p.legacy_id in ({ids(overlap_ids)}) and not p.is_deleted
    order by d.number, rl.order_number, p.date_from, b.number""")
list2 = [[
    dossier_no(r["dossier_number"]), r["dossier_name"], number(r["customer_number"]), r["customer_name"], order_no(r["order_number"]), number(r["task_number"]),
    r["item_number"], r["item_name"], day(r["date_from"]), day(r["date_to"]), number(r["quantity"]), number(r["period"]), day(r["draft_date"]),
    "ja" if r["is_series"] == "t" else "nein", number(r["booked_number"]), day(r["booked_date"]), day(r["booked_from"]), day(r["booked_to"]), number(r["booked_quantity"]),
    int(r["draft_legacy_id"]), int(r["period_legacy_id"]),
] for r in raw2]
head2 = ["Dossier-Nr.", "Dossier", "Kunden-Nr.", "Kunde", "Auftrag", "Etappe", "Artikel-Nr.", "Artikel", "Entwurf von", "Entwurf bis", "Menge", "Perioden",
         "Datum Entwurf", "Serie", "verbuchte Rechnung", "Rechnungsdatum", "verbucht von", "verbucht bis", "verbuchte Menge", "Entwurf (Alt-ID)", "Periode (Alt-ID)"]

# ---- Liste 3: Güter am Lager mit Bestand ohne gültige Lagermiete-Zeile -----------------------------
good_ids = issue_ids("customer-goods-report.json", "ohne gültige Lagermiete-Zeile", "intCustGoodsID")
legacy_goods = scan("tblCustRentGoods.json", "intCustGoodsID", good_ids)
line_ids = [int(g.get("intRentAccountDID") or 0) for g in legacy_goods.values() if int(g.get("intRentAccountDID") or 0) > 0]
legacy_lines = scan("tblCustRentAccountDetail.json", "intRentAccountDID", line_ids)
known = {row["legacy_id"]: row for row in copy("c-zeilen", f"""
    select l.legacy_id, l.is_warehouse_rent, l.is_deleted, l.is_closed, l.order_number, l.item_group_type_number
    from warehouse.rent_account_lines l where l.legacy_id in ({ids(line_ids)})""")}
raw3 = copy("c-gueter", f"""
    select g.legacy_id, c.number as customer_number, c.name as customer_name, g.unique_number, g.label_number, g.description, g.owner,
           g.quantity, g.returned_quantity, g.stored_since,
           concat_ws(' / ', l4.name, l3.name, l2.name, l1.name) as location_path
    from warehouse.customer_goods g
    left join customer.customers c on c.id = g.customer_id
    left join warehouse.storage_locations l1 on l1.id = g.location_id
    left join warehouse.storage_locations l2 on l2.id = l1.parent_id
    left join warehouse.storage_locations l3 on l3.id = l2.parent_id
    left join warehouse.storage_locations l4 on l4.id = l3.parent_id
    where g.legacy_id in ({ids(good_ids)})
    order by c.name, g.unique_number""")
list3 = []
for r in raw3:
    legacy = legacy_goods.get(int(r["legacy_id"]), {})
    line_id = int(legacy.get("intRentAccountDID") or 0)
    line = known.get(str(line_id))
    source = legacy_lines.get(line_id)
    order = order_no(source.get("intOrderNo")) if source else ""
    if line_id == 0:
        finding = "keine Mietkonto-Zeile hinterlegt"
    elif line is not None:
        finding = ("Zeile ist gelöscht" if line["is_deleted"] == "t"
                   else "Zeile ist ein Mietartikel, keine Lagermiete" if line["is_warehouse_rent"] != "t"
                   else "Zeile vorhanden, bitte prüfen")
        order = order_no(line["order_number"])
    elif source is None:
        finding = "Mietkonto-Zeile gibt es im Altsystem nicht mehr"
    elif source.get("dbStatus") == "D":
        finding = "Mietkonto-Zeile ist im Altsystem gelöscht"
    elif source.get("IsOrderMissing"):
        finding = "Auftrag der Mietkonto-Zeile gibt es im Altsystem nicht mehr"
    elif source.get("IsOrderDeleted"):
        finding = "Auftrag der Mietkonto-Zeile ist gelöscht"
    else:
        finding = "Auftrag der Mietkonto-Zeile hat keine Etappe mehr"
    quantity, returned = number(r["quantity"]) or 0, number(r["returned_quantity"]) or 0
    list3.append([number(r["customer_number"]), r["customer_name"], number(r["unique_number"]), number(r["label_number"]), r["description"], r["owner"],
                  quantity, returned, quantity - returned, day(r["stored_since"]), r["location_path"], line_id or None,
                  order, finding, int(r["legacy_id"])])
head3 = ["Kunden-Nr.", "Kunde", "Laufnummer", "Etiketten-Nr.", "Bezeichnung", "Eigentümer", "Menge", "Rücknahme", "Bestand", "eingelagert seit", "Lagerort",
         "Mietkonto-Zeile (Alt-ID)", "Auftrag der Zeile", "Befund", "Gut (Alt-ID)"]

# ---- Liste 4: Serienläufe vom 21./23.01.2026 nachfakturieren (Entscheid C-096, 15.12.2026) ---------
ANALYSIS = os.path.join(ROOT, "output", "analysis", "mietperioden")
JANUARY_RUNS = ("2026-01-21", "2026-01-23")
with io.open(os.path.join(ANALYSIS, "perioden-details-invoice-lines.csv"), encoding="utf-8-sig") as handle:
    check_lines = list(csv.DictReader(handle, delimiter=";"))
with io.open(os.path.join(ANALYSIS, "perioden-details.csv"), encoding="utf-8-sig") as handle:
    check_periods = list(csv.DictReader(handle, delimiter=";"))
check_by_line = {row["invoice_line_legacy_id"]: row for row in check_lines}
january = [row for row in check_lines
           if row["invoice_date"] in JANUARY_RUNS and row["is_series"] == "1" and float(row["chf_difference"] or 0) != 0]
january_positions = {position for row in january for position in row["position_legacy_ids"].split(",") if position}
periods_by_line = collections.defaultdict(list)
for row in check_periods:
    periods_by_line[row["invoice_line_legacy_id"]].append(row)
drafts = [row for row in check_periods if row["invoice_status"] == "35" and row["line_legacy_id"] in january_positions]

invoices4 = {row["legacy_id"]: row for row in copy("d-rechnungen", f"""
    select i.legacy_id, i.number, i.invoice_date, d.number as dossier_number, d.name1 as dossier_name,
           c.number as customer_number, c.name as customer_name
    from invoice.invoices i left join project.dossiers d on d.id = i.dossier_id left join customer.customers c on c.id = i.customer_id
    where i.is_legacy and i.legacy_id in ({ids([row['invoice_legacy_id'] for row in january] + [row['invoice_legacy_id'] for row in drafts])})""")}
positions4 = {row["legacy_id"]: row for row in copy("d-positionen", f"""
    select l.legacy_id, l.order_number, l.task_number, l.dossier_number, it.number as item_number, it.name as item_name,
           l.is_warehouse_rent, l.is_closed, l.legacy_billed_through
    from warehouse.rent_account_lines l left join item.items it on it.id = l.item_id
    where l.legacy_id in ({ids(january_positions)})""")}


def position_of(row_positions):
    first = next((position for position in row_positions.split(",") if position), "")
    return positions4.get(first, {}), first


list4 = []
for row in january:
    invoice = invoices4.get(row["invoice_legacy_id"], {})
    line, position_id = position_of(row["position_legacy_ids"])
    spans = periods_by_line.get(row["invoice_line_legacy_id"], [])
    starts = [day(span["date_from"]) for span in spans if day(span["date_from"])]
    ends = [day(span["date_to"]) for span in spans if day(span["date_to"])]
    quantity = number(row["line_quantity"]) or 0
    difference_chf = round(float(row["chf_difference"]), 2)
    list4.append([
        dossier_no(invoice.get("dossier_number") or line.get("dossier_number")), invoice.get("dossier_name", ""),
        number(invoice.get("customer_number")), invoice.get("customer_name", ""),
        number(invoice.get("number")), day(row["invoice_date"]),
        order_no(line.get("order_number")), number(line.get("task_number")), line.get("item_number", ""), line.get("item_name", ""),
        "Lagermiete" if line.get("is_warehouse_rent") == "t" else "Mietartikel" if line else "",
        min(starts) if starts else None, max(ends) if ends else None,
        quantity, number(row["line_factor"]),
        round(float(row["rebuilt_checked"]) / quantity, 2) if quantity else None,
        number(row["legacy_value"]), number(row["rebuilt_checked"]), number(row["difference"]),
        number(row["chf_per_unit"]), difference_chf,
        "nachfakturieren" if difference_chf > 0 else "nach Regel zu viel verrechnet: prüfen, keine Gutschrift vorgesehen",
        "offen" if line.get("is_closed") == "f" else "geschlossen" if line else "",
        int(row["invoice_legacy_id"]), int(row["invoice_line_legacy_id"]), int(position_id) if position_id else None,
    ])
list4.sort(key=lambda r: (r[0], r[4] or 0, r[6], str(r[8])))
head4 = ["Dossier-Nr.", "Dossier", "Kunden-Nr.", "Kunde", "Rechnung", "Rechnungsdatum", "Auftrag", "Etappe", "Artikel-Nr.", "Artikel", "Art",
         "Periode von", "Periode bis", "Menge", "Faktor verrechnet", "Faktor nach Regel", "Einheiten verrechnet", "Einheiten nach Regel",
         "Differenz Einheiten", "CHF je Einheit", "Differenz CHF", "Zu tun", "Mietposition", "Rechnung (Alt-ID)", "Rechnungszeile (Alt-ID)",
         "Mietposition (Alt-ID)"]

list5 = []
for row in drafts:
    invoice = invoices4.get(row["invoice_legacy_id"], {})
    line = positions4.get(row["line_legacy_id"], {})
    source = check_by_line.get(row["invoice_line_legacy_id"], {})
    units = float(row["legacy_value"] or 0)
    list5.append([
        dossier_no(invoice.get("dossier_number") or line.get("dossier_number")), invoice.get("dossier_name", ""),
        number(invoice.get("customer_number")), invoice.get("customer_name", ""),
        day(row["invoice_date"]), order_no(line.get("order_number")), number(line.get("task_number")),
        line.get("item_number", ""), line.get("item_name", ""), day(row["date_from"]), day(row["date_to"]),
        number(row["legacy_quantity"]), number(row["legacy_period"]), number(row["legacy_value"]),
        number(source.get("chf_per_unit")), round(units * float(source.get("chf_per_unit") or 0), 2),
        int(row["invoice_legacy_id"]), int(row["period_legacy_id"]), int(row["line_legacy_id"]),
    ])
list5.sort(key=lambda r: (r[0], r[5], str(r[7]), r[9] or date.min))
head5 = ["Dossier-Nr.", "Dossier", "Kunden-Nr.", "Kunde", "Datum Entwurf", "Auftrag", "Etappe", "Artikel-Nr.", "Artikel", "Periode von", "Periode bis",
         "Menge", "Perioden", "Einheiten", "CHF je Einheit", "CHF", "Entwurf (Alt-ID)", "Periode (Alt-ID)", "Mietposition (Alt-ID)"]

# ---- Arbeitsmappe ----------------------------------------------------------------------------------
book = Workbook()
intro = book.active
intro.title = "Lies mich"
notes = [
    ("Listen für den Fachbereich", None),
    ("Stand der Daten",
     f"Export aus XS:Dispo: Mietkonti vom {export_day('tblCustRentAccountDetail.json')}, Güter vom {export_day('tblCustRentGoods.json')}, "
     f"Rechnungsperioden vom {export_day('tblInvoiceItemPeriod.json')}. Nach einem neuen Export ändern sich die Listen."),
    ("", None),
    (f"1 Entwürfe ohne Sperre ({len(list1)} Perioden)",
     "Mietperioden auf Rechnungsentwürfen (Status 35), die im Altsystem keiner Rechnungsposition mehr zugeordnet sind und die Helios keiner Zeile eindeutig zuordnen kann. "
     "XS:Dispo zählt diese Zeit als verrechnet. Helios übernimmt die Perioden nicht: Die Zeit ist dort frei und würde beim nächsten Serienlauf noch einmal vorgeschlagen. "
     "Zu tun: je Entwurf entscheiden, ob er noch gebraucht wird. Wird er verrechnet, vor dem Abschliessen in Helios prüfen, dass die Miete nicht ein zweites Mal vorgeschlagen wurde; "
     "wird er nicht gebraucht, im Altsystem löschen."),
    (f"2 Entwürfe über verbuchten Perioden ({len({row[-1] for row in list2})} Perioden)",
     "Mietperioden auf Rechnungsentwürfen, deren Zeit ganz oder zum Teil schon auf einer verbuchten Rechnung steht. Wird der Entwurf abgeschlossen, ist die Zeit doppelt verrechnet. "
     "Zu tun: Entwurf im Altsystem löschen oder die Periode im Entwurf berichtigen. Ohne verbuchte Rechnung in der Zeile liegt die verbuchte Periode ausserhalb der übernommenen Jahre."),
    (f"3 Güter ohne Lagermiete ({len(list3)} Güter)",
     "Kundengüter, die am Lager stehen und Bestand haben, aber an keiner gültigen Lagermiete-Zeile des Mietkontos hängen. In Helios lassen sie sich im Kundenlager nicht auslagern. "
     "Zu tun: im Altsystem bereinigen (Gut der richtigen Lagermiete-Zeile zuordnen oder auslagern), vor der Schlussübernahme."),
    (f"4 Januar-Serien nachfakturieren ({len(list4)} Rechnungszeilen)",
     "Serienläufe vom 21. und 23.01.2026, bei denen der Faktor nach dem Entwurf von Hand gesetzt wurde. Die Spalte «Differenz CHF» ist der Betrag nach der Regel C-078 "
     f"abzüglich des verrechneten Betrags (nachzufakturieren: CHF {sum(r[20] for r in list4 if r[20] > 0):,.2f}). "
     "Entscheid des Auftraggebers vom 15.12.2026: nachfakturieren. Zu tun: die Differenz am einfachsten noch im Altsystem vor dem Stichtag in Rechnung stellen; "
     "in Helios gelten diese Perioden als verrechnet und werden nicht noch einmal vorgeschlagen. Zeilen mit negativer Differenz nur prüfen (keine Gutschrift vorgesehen). "
     "Vorher prüfen, ob ein Betrag anderswo schon verrechnet wurde (Blatt 5)."),
    (f"5 Entwürfe derselben Positionen ({len(list5)} Perioden)",
     "Nie verbuchte Entwurfsperioden (Sommer 2025) der Mietpositionen aus Blatt 4. Zu tun: prüfen, ob diese Zeit mit den Januar-Serien schon abgegolten ist; "
     "dann den Entwurf im Altsystem löschen, sonst die Zeit mit nachfakturieren."),
    ("", None),
    ("Hinweis", "Die Spalten «Alt-ID» sind die Schlüssel aus XS:Dispo (intInvoiceID, intInvoiceItemPeriodID, intCustGoodsID, intRentAccountDID) für Rückfragen. "
                "Die Beträge der Blätter 4 und 5 stammen aus der Prüfung der Mietperioden (Rechnungen Stand 26.11.2026) und gelten nach allen Rabatten."),
]
for index, (title, text) in enumerate(notes, start=1):
    intro.cell(row=index, column=1, value=title).font = Font(bold=True, size=14 if index == 1 else 11)
    if text:
        cell = intro.cell(row=index, column=2, value=text)
        cell.alignment = Alignment(wrap_text=True, vertical="top")
intro.column_dimensions["A"].width = 46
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


sheet("1 Entwürfe ohne Sperre", head1, list1)
sheet("2 Entwürfe über Verbuchtem", head2, list2)
sheet("3 Güter ohne Lagermiete", head3, list3)
sheet("4 Januar-Serien", head4, list4)
sheet("5 Entwürfe Januar-Positionen", head5, list5)
book.save(OUT)

print("Liste 1:", len(list1), "Perioden,", len({row[18] for row in list1}), "Entwürfe; ohne Rechnung in Helios:", sum(1 for row in list1 if row[13] is None),
      "; ohne Mietposition:", sum(1 for row in list1 if not row[4]))
print("Liste 2:", len(list2), "Zeilen,", len({row[-1] for row in list2}), "Perioden von", len(overlap_ids), "; mit verbuchter Rechnung:", sum(1 for row in list2 if row[14]))
print("Liste 3:", len(list3), "Güter von", len(good_ids))
print("  Befunde:", dict(collections.Counter(row[13] for row in list3)))
print("  Bestand gesamt:", sum(row[8] for row in list3), "; Kunden:", len({row[0] for row in list3}))
print("Liste 4:", len(list4), "Rechnungszeilen; nachfakturieren:", sum(1 for r in list4 if r[20] > 0), "Zeilen, CHF",
      round(sum(r[20] for r in list4 if r[20] > 0), 2), "; negativ:", sum(1 for r in list4 if r[20] < 0), "; ohne Rechnung in Helios:", sum(1 for r in list4 if r[4] is None))
print("Liste 5:", len(list5), "Entwurfsperioden, CHF", round(sum(r[15] for r in list5), 2))
print("Datei:", OUT)
