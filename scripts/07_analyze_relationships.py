"""
Script 07: Beziehungsanalyse und ER-Diagramm-Generierung
Analysiert Foreign-Key-Beziehungen und generiert ein Mermaid ER-Diagramm.
"""

import sys
import os
import re

sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
from scripts.db_helper import load_json, save_json, save_text, print_header


def sanitize_mermaid_name(name: str) -> str:
    """Bereinigt einen Namen für Mermaid-Kompatibilität."""
    # Entferne Sonderzeichen, ersetze Leerzeichen/Punkte durch Unterstriche
    clean = re.sub(r'[^a-zA-Z0-9_]', '_', name)
    # Stelle sicher, dass der Name nicht mit einer Zahl beginnt
    if clean and clean[0].isdigit():
        clean = "T_" + clean
    return clean


def analyze_relationships():
    """Analysiert die Beziehungen zwischen Tabellen."""
    print("  Lade Foreign Keys...")
    fks = load_json("foreign_keys.json")
    tables = load_json("tables.json")
    columns = load_json("columns.json")
    pks = load_json("primary_keys.json")

    # Tabellen-Set erstellen
    table_set = set()
    for t in tables:
        table_set.add(f"{t['schema']}.{t['table_name']}")

    # FK-Beziehungen gruppieren
    relationships = {}
    for fk in fks:
        key = fk["constraint_name"]
        if key not in relationships:
            relationships[key] = {
                "constraint_name": key,
                "source_schema": fk["schema"],
                "source_table": fk["table_name"],
                "target_schema": fk["referenced_schema"],
                "target_table": fk["referenced_table"],
                "on_delete": fk.get("on_delete", "NO_ACTION"),
                "on_update": fk.get("on_update", "NO_ACTION"),
                "columns": []
            }
        relationships[key]["columns"].append({
            "source_column": fk["column_name"],
            "target_column": fk["referenced_column"]
        })

    # PK-Spalten pro Tabelle
    pk_columns = {}
    for pk in pks:
        key = f"{pk['schema']}.{pk['table_name']}"
        if key not in pk_columns:
            pk_columns[key] = []
        pk_columns[key].append(pk["column_name"])

    # Spalten pro Tabelle
    table_columns = {}
    for col in columns:
        key = f"{col['schema']}.{col['table_name']}"
        if key not in table_columns:
            table_columns[key] = []
        table_columns[key].append(col)

    # Beziehungstypen bestimmen
    relationship_list = []
    for rel in relationships.values():
        source_key = f"{rel['source_schema']}.{rel['source_table']}"
        target_key = f"{rel['target_schema']}.{rel['target_table']}"

        # Prüfe ob die FK-Spalten auch PK-Spalten sind (1:1 vs 1:N)
        source_pk_cols = set(pk_columns.get(source_key, []))
        fk_cols = set(c["source_column"] for c in rel["columns"])

        if fk_cols == source_pk_cols:
            rel_type = "1:1"
        else:
            rel_type = "1:N"

        relationship_list.append({
            **rel,
            "relationship_type": rel_type,
            "source_full": source_key,
            "target_full": target_key
        })

    return relationship_list, table_columns, pk_columns


def categorize_tables(tables, columns, fks):
    """Kategorisiert Tabellen nach logischen Gruppen basierend auf Namensmustern."""
    categories = {}

    for t in tables:
        name = t["table_name"].lower()
        schema = t["schema"]
        full_name = f"{schema}.{t['table_name']}"

        # Heuristik-basierte Kategorisierung
        category = "Sonstige"

        # Stammdaten-Muster
        if any(kw in name for kw in ["artikel", "product", "item", "material", "part"]):
            category = "Artikel/Produkte"
        elif any(kw in name for kw in ["kunde", "customer", "client", "debitor"]):
            category = "Kunden"
        elif any(kw in name for kw in ["liefer", "supplier", "vendor", "kreditor"]):
            category = "Lieferanten"
        elif any(kw in name for kw in ["adress", "address", "kontakt", "contact"]):
            category = "Adressen/Kontakte"
        elif any(kw in name for kw in ["mitarbeiter", "employee", "personal", "user", "benutzer"]):
            category = "Personal/Benutzer"
        # Bewegungsdaten
        elif any(kw in name for kw in ["auftrag", "order", "bestell", "bestellung"]):
            category = "Aufträge/Bestellungen"
        elif any(kw in name for kw in ["rechnung", "invoice", "faktur", "billing"]):
            category = "Rechnungen"
        elif any(kw in name for kw in ["lager", "stock", "inventory", "warehouse", "bestand"]):
            category = "Lager/Bestand"
        elif any(kw in name for kw in ["lieferschein", "delivery", "versand", "shipping"]):
            category = "Lieferung/Versand"
        elif any(kw in name for kw in ["produktion", "production", "fertigung", "manufacturing"]):
            category = "Produktion"
        elif any(kw in name for kw in ["buchung", "booking", "posting", "journal"]):
            category = "Buchungen"
        # System/Konfiguration
        elif any(kw in name for kw in ["config", "setting", "parameter", "einstellung", "option"]):
            category = "Konfiguration"
        elif any(kw in name for kw in ["log", "history", "protokoll", "audit"]):
            category = "Protokoll/Log"
        elif any(kw in name for kw in ["sys", "system", "meta"]):
            category = "System"
        elif any(kw in name for kw in ["temp", "tmp", "staging"]):
            category = "Temporär"
        # Weitere ERP-spezifische Muster
        elif any(kw in name for kw in ["preis", "price", "tarif"]):
            category = "Preise/Tarife"
        elif any(kw in name for kw in ["zahlung", "payment", "kasse"]):
            category = "Zahlungen"
        elif any(kw in name for kw in ["dokument", "document", "datei", "file", "blob"]):
            category = "Dokumente"
        elif any(kw in name for kw in ["text", "bemerkung", "note", "comment"]):
            category = "Texte/Bemerkungen"
        elif any(kw in name for kw in ["status", "state"]):
            category = "Status"
        elif any(kw in name for kw in ["code", "typ", "type", "art", "gruppe", "group", "kategorie"]):
            category = "Stammdaten-Codes"

        if category not in categories:
            categories[category] = []
        categories[category].append(t)

    return categories


def generate_er_diagram(relationship_list, table_columns, pk_columns, tables):
    """Generiert ein Mermaid ER-Diagramm."""
    print("  Generiere ER-Diagramm...")

    lines = ["erDiagram"]

    # Sammle alle Tabellen die in Beziehungen vorkommen
    tables_in_relations = set()
    for rel in relationship_list:
        tables_in_relations.add(rel["source_full"])
        tables_in_relations.add(rel["target_full"])

    # Tabellen mit ihren PK-Spalten definieren
    table_names_map = {}
    for t in tables:
        full_name = f"{t['schema']}.{t['table_name']}"
        safe_name = sanitize_mermaid_name(t['table_name'])
        table_names_map[full_name] = safe_name

        if full_name in tables_in_relations:
            lines.append(f"    {safe_name} {{")
            cols = table_columns.get(full_name, [])
            pk_col_names = set(pk_columns.get(full_name, []))

            # Maximal 10 Spalten pro Tabelle im Diagramm (sonst wird es unübersichtlich)
            shown = 0
            for col in cols:
                if shown >= 10:
                    lines.append(f"        string _mehr_spalten_ \"...\"")
                    break
                dtype = col["data_type"]
                cname = sanitize_mermaid_name(col["column_name"])
                pk_marker = " PK" if col["column_name"] in pk_col_names else ""
                fk_marker = ""
                # Prüfe ob FK
                for rel in relationship_list:
                    for c in rel["columns"]:
                        if rel["source_full"] == full_name and c["source_column"] == col["column_name"]:
                            fk_marker = " FK"
                            break
                lines.append(f"        {dtype} {cname}\"{pk_marker}{fk_marker}\"")
                shown += 1

            lines.append(f"    }}")

    # Beziehungen
    for rel in relationship_list:
        source = table_names_map.get(rel["source_full"], sanitize_mermaid_name(rel["source_table"]))
        target = table_names_map.get(rel["target_full"], sanitize_mermaid_name(rel["target_table"]))

        if rel["relationship_type"] == "1:1":
            arrow = "||--||"
        else:
            arrow = "}o--||"

        col_info = ", ".join(f"{c['source_column']}->{c['target_column']}" for c in rel["columns"])
        label = rel["constraint_name"]
        # Kürze Label falls zu lang
        if len(label) > 40:
            label = label[:37] + "..."

        lines.append(f"    {target} {arrow} {source} : \"{label}\"")

    return "\n".join(lines)


def generate_simplified_er_diagram(relationship_list, tables):
    """Generiert ein vereinfachtes ER-Diagramm (nur Beziehungen, keine Spalten)."""
    print("  Generiere vereinfachtes ER-Diagramm...")

    lines = ["erDiagram"]

    table_names_map = {}
    for t in tables:
        full_name = f"{t['schema']}.{t['table_name']}"
        safe_name = sanitize_mermaid_name(t['table_name'])
        table_names_map[full_name] = safe_name

    for rel in relationship_list:
        source = table_names_map.get(rel["source_full"], sanitize_mermaid_name(rel["source_table"]))
        target = table_names_map.get(rel["target_full"], sanitize_mermaid_name(rel["target_table"]))

        if rel["relationship_type"] == "1:1":
            arrow = "||--||"
        else:
            arrow = "}o--||"

        col_info = ", ".join(f"{c['source_column']}" for c in rel["columns"])
        lines.append(f"    {target} {arrow} {source} : \"{col_info}\"")

    return "\n".join(lines)


def run():
    """Hauptfunktion: Analysiert Beziehungen und generiert ER-Diagramme."""
    print_header("PHASE 5: BEZIEHUNGSANALYSE UND ER-DIAGRAMM")

    # Daten laden und analysieren
    relationship_list, table_columns, pk_columns = analyze_relationships()
    tables = load_json("tables.json")
    columns = load_json("columns.json")
    fks = load_json("foreign_keys.json")

    # Beziehungen speichern
    save_json(relationship_list, "relationships.json")

    # Tabellen kategorisieren
    categories = categorize_tables(tables, columns, fks)
    save_json({k: [t["table_name"] for t in v] for k, v in categories.items()}, "table_categories.json")

    # ER-Diagramm generieren (vollständig)
    er_full = generate_er_diagram(relationship_list, table_columns, pk_columns, tables)
    save_text(er_full, "er_diagram_full.mmd")

    # ER-Diagramm generieren (vereinfacht)
    er_simple = generate_simplified_er_diagram(relationship_list, tables)
    save_text(er_simple, "er_diagram_simple.mmd")

    print()
    print(f"  Zusammenfassung:")
    print(f"    Beziehungen gesamt:  {len(relationship_list)}")
    one_to_one = sum(1 for r in relationship_list if r["relationship_type"] == "1:1")
    one_to_n = sum(1 for r in relationship_list if r["relationship_type"] == "1:N")
    print(f"    1:1 Beziehungen:     {one_to_one}")
    print(f"    1:N Beziehungen:     {one_to_n}")
    print(f"    Tabellen-Kategorien: {len(categories)}")
    for cat, tbls in sorted(categories.items(), key=lambda x: -len(x[1])):
        print(f"      {cat}: {len(tbls)} Tabellen")


if __name__ == "__main__":
    run()
