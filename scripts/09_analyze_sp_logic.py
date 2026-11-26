"""
Script 09: Business-Logik-Analyse der Stored Procedures
Dokumentiert Zweck, Parameter, Logik und Kategorisierung jeder SP.
"""

import sys
import os
import re
from collections import defaultdict

sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
from scripts.db_helper import load_json, save_json, print_header


def categorize_sp(sp_name, definition):
    """Kategorisiert eine SP basierend auf Name und Inhalt."""
    name_lower = sp_name.lower()
    
    # Primäre Kategorisierung nach Namensmustern
    categories = []
    
    # CRUD-Operationen
    if any(kw in name_lower for kw in ["_insert", "_add", "_create", "_new", "_anlegen"]):
        categories.append("CREATE")
    if any(kw in name_lower for kw in ["_get", "_select", "_read", "_load", "_fetch", "_list", "_search", "_find"]):
        categories.append("READ")
    if any(kw in name_lower for kw in ["_update", "_edit", "_modify", "_change", "_set", "_aendern"]):
        categories.append("UPDATE")
    if any(kw in name_lower for kw in ["_delete", "_remove", "_drop", "_loeschen"]):
        categories.append("DELETE")
    
    # Geschäftsbereiche
    business_area = "Allgemein"
    
    area_patterns = {
        "Artikel/Produkte": ["artikel", "product", "item", "material", "part", "stueckliste", "bom"],
        "Aufträge": ["auftrag", "order", "bestell", "bestellung", "commission"],
        "Kunden": ["kunde", "customer", "client", "debitor"],
        "Lieferanten": ["liefer", "supplier", "vendor", "kreditor"],
        "Lager/Bestand": ["lager", "stock", "inventory", "warehouse", "bestand", "einlager", "auslager"],
        "Rechnungen/Faktura": ["rechnung", "invoice", "faktur", "billing", "gutschrift"],
        "Produktion": ["produktion", "production", "fertigung", "manufacturing", "arbeitsplan"],
        "Einkauf": ["einkauf", "purchase", "beschaffung", "procurement"],
        "Verkauf": ["verkauf", "sale", "vertrieb"],
        "Finanzen/Buchhaltung": ["buchung", "fibu", "konto", "account", "bilanz", "saldo", "zahlung", "payment"],
        "Personal": ["mitarbeiter", "employee", "personal", "lohn", "gehalt"],
        "Versand/Logistik": ["versand", "shipping", "lieferschein", "delivery", "transport", "spedition"],
        "Qualität": ["qualit", "pruef", "test", "reklamation"],
        "Dokumente": ["dokument", "document", "datei", "file", "druck", "print", "report", "bericht"],
        "Konfiguration": ["config", "setting", "parameter", "einstellung", "option", "setup"],
        "System/Admin": ["sys", "admin", "backup", "maintenance", "cleanup", "migration", "import", "export"],
        "Preise/Kalkulation": ["preis", "price", "kalkul", "rabatt", "discount", "tarif"],
        "Adressen": ["adress", "address", "kontakt", "contact", "plz", "ort"],
        "Texte/Sprachen": ["text", "sprach", "language", "uebersetz", "translat"],
        "Disposition": ["dispo", "planung", "plan", "forecast", "bedarf"],
    }
    
    for area, keywords in area_patterns.items():
        if any(kw in name_lower for kw in keywords):
            business_area = area
            break
    
    if not categories:
        # Versuche aus dem Code abzuleiten
        if definition:
            code_upper = definition.upper()
            if "INSERT INTO" in code_upper and "SELECT" not in code_upper[:200].upper():
                categories.append("CREATE")
            if code_upper.count("SELECT") > code_upper.count("INSERT") + code_upper.count("UPDATE") + code_upper.count("DELETE"):
                categories.append("READ")
            if "UPDATE" in code_upper and "SET" in code_upper:
                categories.append("UPDATE")
            if "DELETE FROM" in code_upper or "DELETE " in code_upper:
                categories.append("DELETE")
    
    if not categories:
        categories.append("MIXED/UNKNOWN")
    
    return {
        "crud_operations": categories,
        "business_area": business_area
    }


def extract_sp_summary(sp_name, definition):
    """Erstellt eine Zusammenfassung der SP-Logik."""
    if not definition:
        return "Kein Code verfügbar (möglicherweise verschlüsselt)"
    
    summary_parts = []
    code = definition
    code_upper = code.upper()
    
    # Zähle Codezeilen
    lines = [l for l in code.split('\n') if l.strip()]
    summary_parts.append(f"Codezeilen: {len(lines)}")
    
    # Hauptoperationen identifizieren
    insert_count = len(re.findall(r'\bINSERT\s+INTO\b', code, re.IGNORECASE))
    update_count = len(re.findall(r'\bUPDATE\b.*?\bSET\b', code, re.IGNORECASE | re.DOTALL))
    delete_count = len(re.findall(r'\bDELETE\s+(?:FROM\s+)?\[?\w', code, re.IGNORECASE))
    select_count = len(re.findall(r'\bSELECT\b', code, re.IGNORECASE))
    
    ops = []
    if select_count > 0:
        ops.append(f"{select_count}x SELECT")
    if insert_count > 0:
        ops.append(f"{insert_count}x INSERT")
    if update_count > 0:
        ops.append(f"{update_count}x UPDATE")
    if delete_count > 0:
        ops.append(f"{delete_count}x DELETE")
    
    if ops:
        summary_parts.append(f"Operationen: {', '.join(ops)}")
    
    # Kontrollfluss
    if_count = len(re.findall(r'\bIF\b', code_upper))
    while_count = len(re.findall(r'\bWHILE\b', code_upper))
    cursor_count = len(re.findall(r'\bDECLARE\b.*?\bCURSOR\b', code_upper))
    
    flow = []
    if if_count > 0:
        flow.append(f"{if_count}x IF-Bedingungen")
    if while_count > 0:
        flow.append(f"{while_count}x WHILE-Schleifen")
    if cursor_count > 0:
        flow.append(f"{cursor_count}x Cursor")
    
    if flow:
        summary_parts.append(f"Kontrollfluss: {', '.join(flow)}")
    
    # Transaktionen
    if "BEGIN TRAN" in code_upper:
        summary_parts.append("Verwendet Transaktionen")
    if "BEGIN TRY" in code_upper:
        summary_parts.append("Hat TRY/CATCH Error-Handling")
    if "RAISERROR" in code_upper or "THROW" in code_upper:
        summary_parts.append("Wirft Fehler (RAISERROR/THROW)")
    
    # Variablen zählen
    var_count = len(re.findall(r'\bDECLARE\s+@', code, re.IGNORECASE))
    if var_count > 0:
        summary_parts.append(f"Deklariert {var_count} Variablen")
    
    # Temp-Tabellen
    temp_tables = re.findall(r'CREATE\s+TABLE\s+(#\w+)', code, re.IGNORECASE)
    if temp_tables:
        summary_parts.append(f"Erstellt Temp-Tabellen: {', '.join(temp_tables)}")
    
    return "; ".join(summary_parts)


def analyze_sp_complexity(definition):
    """Bewertet die Komplexität einer SP."""
    if not definition:
        return {"complexity_score": 0, "complexity_level": "Unbekannt"}
    
    code_upper = definition.upper()
    score = 0
    
    # Codezeilen
    lines = len([l for l in definition.split('\n') if l.strip()])
    if lines > 200:
        score += 3
    elif lines > 100:
        score += 2
    elif lines > 50:
        score += 1
    
    # Kontrollfluss-Komplexität
    score += min(len(re.findall(r'\bIF\b', code_upper)), 5)
    score += min(len(re.findall(r'\bWHILE\b', code_upper)) * 2, 4)
    score += min(len(re.findall(r'\bCURSOR\b', code_upper)) * 3, 6)
    
    # Verschachtelung
    if "BEGIN TRY" in code_upper:
        score += 1
    if "BEGIN TRAN" in code_upper:
        score += 1
    
    # Dynamic SQL
    if "SP_EXECUTESQL" in code_upper or "EXEC(" in code_upper:
        score += 2
    
    # Anzahl Tabellen-Operationen
    table_ops = (
        len(re.findall(r'\bINSERT\s+INTO\b', code_upper)) +
        len(re.findall(r'\bUPDATE\b', code_upper)) +
        len(re.findall(r'\bDELETE\b', code_upper)) +
        len(re.findall(r'\bMERGE\b', code_upper))
    )
    score += min(table_ops, 5)
    
    # Komplexitätslevel
    if score >= 15:
        level = "Sehr hoch"
    elif score >= 10:
        level = "Hoch"
    elif score >= 5:
        level = "Mittel"
    elif score >= 2:
        level = "Niedrig"
    else:
        level = "Trivial"
    
    return {
        "complexity_score": score,
        "complexity_level": level,
        "line_count": lines
    }


def run():
    """Hauptfunktion: Analysiert die Business-Logik aller SPs."""
    print_header("PHASE 7: BUSINESS-LOGIK-ANALYSE")
    
    # Daten laden
    print("  Lade Daten...")
    sps = load_json("stored_procedures.json")
    sp_operations = load_json("sp_operations.json")
    
    # Operations-Map erstellen
    ops_map = {}
    for op in sp_operations:
        ops_map[op["procedure_name"]] = op
    
    # Jede SP analysieren
    print(f"  Analysiere Business-Logik von {len(sps)} Stored Procedures...")
    sp_analysis = []
    business_areas = defaultdict(list)
    complexity_distribution = defaultdict(int)
    
    for i, sp in enumerate(sps):
        if (i + 1) % 50 == 0:
            print(f"    ... {i + 1}/{len(sps)} analysiert")
        
        name = sp["procedure_name"]
        definition = sp.get("definition", "")
        params = sp.get("parameters", [])
        ops = ops_map.get(name, {})
        
        # Kategorisierung
        category = categorize_sp(name, definition)
        
        # Zusammenfassung
        summary = extract_sp_summary(name, definition)
        
        # Komplexität
        complexity = analyze_sp_complexity(definition)
        
        analysis = {
            "schema": sp["schema"],
            "procedure_name": name,
            "created": sp.get("created"),
            "modified": sp.get("modified"),
            "is_encrypted": sp.get("is_encrypted", False),
            "parameter_count": len(params),
            "parameters": [
                {
                    "name": p.get("parameter_name", ""),
                    "mode": p.get("parameter_mode", ""),
                    "data_type": p.get("data_type", ""),
                    "max_length": p.get("max_length")
                }
                for p in params
            ],
            "business_area": category["business_area"],
            "crud_operations": category["crud_operations"],
            "reads": ops.get("reads", []),
            "writes": ops.get("writes", []),
            "exec_calls": ops.get("exec_calls", []),
            "temp_tables": ops.get("temp_tables", []),
            "has_transaction": ops.get("has_transaction", False),
            "has_try_catch": ops.get("has_try_catch", False),
            "has_error_handling": ops.get("has_error_handling", False),
            "has_cursor": ops.get("has_cursor", False),
            "has_dynamic_sql": ops.get("has_dynamic_sql", False),
            "complexity": complexity,
            "summary": summary
        }
        
        sp_analysis.append(analysis)
        business_areas[category["business_area"]].append(name)
        complexity_distribution[complexity["complexity_level"]] += 1
    
    # Speichern
    save_json(sp_analysis, "sp_business_logic.json")
    save_json(dict(business_areas), "sp_business_areas.json")
    
    # Zusammenfassung
    print()
    print(f"  Zusammenfassung:")
    print(f"    Analysierte SPs: {len(sp_analysis)}")
    print()
    print(f"  Geschäftsbereiche:")
    for area, sps_in_area in sorted(business_areas.items(), key=lambda x: -len(x[1])):
        print(f"    {area}: {len(sps_in_area)} SPs")
    print()
    print(f"  Komplexitätsverteilung:")
    for level in ["Trivial", "Niedrig", "Mittel", "Hoch", "Sehr hoch", "Unbekannt"]:
        count = complexity_distribution.get(level, 0)
        if count > 0:
            print(f"    {level}: {count} SPs")


if __name__ == "__main__":
    run()
