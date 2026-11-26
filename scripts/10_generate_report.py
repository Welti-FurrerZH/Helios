"""
Script 10: Gesamtbericht generieren
Erstellt einen umfassenden Markdown-Bericht über die gesamte Datenbankanalyse.
"""

import sys
import os
from datetime import datetime
from collections import defaultdict

sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
from scripts.db_helper import load_json, save_text, print_header
from config.db_config import DB_SERVER, DB_NAME, DIAGRAMS_DIR


def safe_load(filename):
    """Lädt eine JSON-Datei sicher."""
    try:
        return load_json(filename)
    except FileNotFoundError:
        print(f"  WARNUNG: {filename} nicht gefunden, überspringe...")
        return []


def fmt(n):
    """Formatiert eine Zahl mit Tausendertrennzeichen."""
    if n is None:
        return "N/A"
    try:
        return f"{int(n):,}".replace(",", "'")
    except (ValueError, TypeError):
        return str(n)


class ReportGenerator:
    """Generiert den vollständigen Analysebericht."""

    def __init__(self):
        self.lines = []

    def add(self, text=""):
        self.lines.append(text)

    def add_line(self):
        self.lines.append("---")
        self.lines.append("")

    def load_data(self):
        """Lädt alle Analysedaten."""
        print("  Lade alle Analysedaten...")
        self.tables = safe_load("tables.json")
        self.columns = safe_load("columns.json")
        self.primary_keys = safe_load("primary_keys.json")
        self.foreign_keys = safe_load("foreign_keys.json")
        self.check_constraints = safe_load("check_constraints.json")
        self.default_constraints = safe_load("default_constraints.json")
        self.unique_constraints = safe_load("unique_constraints.json")
        self.computed_columns = safe_load("computed_columns.json")

        self.sps = safe_load("stored_procedures.json")
        self.views = safe_load("views.json")
        self.view_columns = safe_load("view_columns.json")
        self.view_deps = safe_load("view_dependencies.json")
        self.functions = safe_load("functions_combined.json")
        if not self.functions:
            self.functions = safe_load("functions.json")
        self.triggers = safe_load("triggers.json")
        self.ddl_triggers = safe_load("ddl_triggers.json")

        self.indexes = safe_load("indexes.json")
        self.index_columns = safe_load("index_columns.json")
        self.index_usage = safe_load("index_usage_stats.json")
        self.index_sizes = safe_load("index_size_stats.json")

        self.relationships = safe_load("relationships.json")
        self.table_categories = safe_load("table_categories.json")

        self.sp_operations = safe_load("sp_operations.json")
        self.sp_call_graph = safe_load("sp_call_graph.json")
        self.table_access = safe_load("table_access_matrix.json")
        self.sys_deps = safe_load("system_dependencies.json")

        self.sp_logic = safe_load("sp_business_logic.json")
        self.sp_areas = safe_load("sp_business_areas.json")

        # Hilfsdaten aufbereiten
        self.columns_by_table = defaultdict(list)
        for col in self.columns:
            key = f"{col['schema']}.{col['table_name']}"
            self.columns_by_table[key].append(col)

        self.pk_by_table = defaultdict(list)
        for pk in self.primary_keys:
            key = f"{pk['schema']}.{pk['table_name']}"
            self.pk_by_table[key].append(pk["column_name"])

        self.fk_by_table = defaultdict(list)
        for fk in self.foreign_keys:
            key = f"{fk['schema']}.{fk['table_name']}"
            self.fk_by_table[key].append(fk)

    def section_header(self):
        """1. Header und Executive Summary."""
        self.add(f"# Helios ERP Datenbankanalyse")
        self.add(f"## {DB_NAME}")
        self.add()
        self.add(f"**Server:** `{DB_SERVER}`  ")
        self.add(f"**Datenbank:** `{DB_NAME}`  ")
        self.add(f"**Analysedatum:** {datetime.now().strftime('%d.%m.%Y %H:%M')}  ")
        self.add()
        self.add_line()

    def section_executive_summary(self):
        """1. Executive Summary."""
        self.add("## 1. Executive Summary")
        self.add()
        self.add("### Datenbankübersicht")
        self.add()
        self.add("| Objekt | Anzahl |")
        self.add("|--------|--------|")
        self.add(f"| Tabellen | {len(self.tables)} |")
        self.add(f"| Spalten (gesamt) | {fmt(len(self.columns))} |")
        self.add(f"| Stored Procedures | {len(self.sps)} |")
        self.add(f"| Views | {len(self.views)} |")
        self.add(f"| Functions | {len(self.functions)} |")
        self.add(f"| DML Triggers | {len(self.triggers)} |")
        self.add(f"| DDL Triggers | {len(self.ddl_triggers)} |")
        self.add(f"| Indexe | {len(self.indexes)} |")
        self.add(f"| Foreign Keys | {len(self.foreign_keys)} |")
        self.add(f"| Check Constraints | {len(self.check_constraints)} |")
        self.add(f"| Default Constraints | {len(self.default_constraints)} |")
        self.add(f"| Unique Constraints | {len(self.unique_constraints)} |")
        self.add(f"| Computed Columns | {len(self.computed_columns)} |")
        self.add()

        total_size = sum(float(t.get("size_mb", 0) or 0) for t in self.tables)
        total_rows = sum(int(t.get("row_count", 0) or 0) for t in self.tables)
        self.add(f"**Gesamtgrösse:** {total_size:.2f} MB  ")
        self.add(f"**Gesamte Datensätze:** {fmt(total_rows)}  ")
        self.add()

        self.add("### Systemarchitektur")
        self.add()
        self.add(f"Das System basiert primär auf **Stored Procedures** als Business-Logik-Schicht. "
                  f"Mit **{len(self.sps)} Stored Procedures** bilden diese das Rückgrat der Anwendungslogik.")
        self.add()

        if self.sp_areas and isinstance(self.sp_areas, dict):
            self.add("#### Geschäftsbereiche (nach SP-Anzahl)")
            self.add()
            self.add("| Geschäftsbereich | Anzahl SPs |")
            self.add("|-----------------|------------|")
            for area, sp_list in sorted(self.sp_areas.items(), key=lambda x: -len(x[1])):
                self.add(f"| {area} | {len(sp_list)} |")
            self.add()

        self.add_line()

    def section_schema(self):
        """2. Schema-Dokumentation."""
        self.add("## 2. Schema-Dokumentation")
        self.add()

        # 2.1 Tabellenübersicht
        self.add("### 2.1 Tabellenübersicht")
        self.add()

        if self.table_categories and isinstance(self.table_categories, dict):
            for category in sorted(self.table_categories.keys()):
                table_names = self.table_categories[category]
                self.add(f"#### Kategorie: {category}")
                self.add()
                self.add("| Tabelle | Spalten | Zeilen | Grösse (MB) |")
                self.add("|---------|---------|--------|-------------|")
                for tname in sorted(table_names):
                    tdata = next((t for t in self.tables if t["table_name"] == tname), None)
                    if tdata:
                        self.add(f"| `{tdata['table_name']}` | {tdata.get('column_count', 'N/A')} | {fmt(tdata.get('row_count'))} | {tdata.get('size_mb', 'N/A')} |")
                self.add()
        else:
            self.add("| Schema | Tabelle | Spalten | Zeilen | Grösse (MB) |")
            self.add("|--------|---------|---------|--------|-------------|")
            for t in sorted(self.tables, key=lambda x: (x.get("schema", ""), x.get("table_name", ""))):
                self.add(f"| {t.get('schema', '')} | `{t['table_name']}` | {t.get('column_count', 'N/A')} | {fmt(t.get('row_count'))} | {t.get('size_mb', 'N/A')} |")
            self.add()

        # 2.2 Detaillierte Tabellendefinitionen
        self.add("### 2.2 Detaillierte Tabellendefinitionen")
        self.add()

        for t in sorted(self.tables, key=lambda x: (x.get("schema", ""), x.get("table_name", ""))):
            full_name = f"{t['schema']}.{t['table_name']}"
            cols = self.columns_by_table.get(full_name, [])
            pks = set(self.pk_by_table.get(full_name, []))
            fks_for_table = self.fk_by_table.get(full_name, [])
            fk_cols = set(fk["column_name"] for fk in fks_for_table)

            self.add(f"#### `{full_name}` ({fmt(t.get('row_count'))} Zeilen, {t.get('size_mb', 'N/A')} MB)")
            self.add()
            self.add("| # | Spalte | Datentyp | Länge | Nullable | PK | FK | Default |")
            self.add("|---|--------|----------|-------|----------|----|----|---------|")

            for col in cols:
                pk_mark = "✅" if col["column_name"] in pks else ""
                fk_mark = "✅" if col["column_name"] in fk_cols else ""
                nullable = "✅" if col.get("is_nullable") == "YES" else "❌"

                dtype = col["data_type"]
                length = ""
                if col.get("max_length") and col["max_length"] != -1:
                    length = str(col["max_length"])
                elif col.get("numeric_precision"):
                    length = f"{col['numeric_precision']}"
                    if col.get("numeric_scale"):
                        length += f",{col['numeric_scale']}"

                default_val = str(col.get("column_default", "") or "")
                if len(default_val) > 30:
                    default_val = default_val[:27] + "..."

                identity = " 🔑ID" if col.get("is_identity") else ""
                computed = " 📐" if col.get("is_computed") else ""

                self.add(f"| {col['ordinal_position']} | `{col['column_name']}`{identity}{computed} | {dtype} | {length} | {nullable} | {pk_mark} | {fk_mark} | {default_val} |")

            if fks_for_table:
                self.add()
                self.add("**Foreign Keys:**")
                for fk in fks_for_table:
                    self.add(f"- `{fk['column_name']}` → `{fk.get('referenced_schema', '')}.{fk['referenced_table']}.{fk['referenced_column']}` "
                             f"(DEL: {fk.get('on_delete', 'N/A')}, UPD: {fk.get('on_update', 'N/A')})")
            self.add()

        # 2.3 Constraints
        self.add("### 2.3 Check Constraints")
        self.add()
        if self.check_constraints:
            self.add("| Tabelle | Constraint | Spalte | Definition |")
            self.add("|---------|-----------|--------|-----------|")
            for cc in self.check_constraints:
                defn = str(cc.get("definition", ""))[:80]
                self.add(f"| `{cc['table_name']}` | `{cc['constraint_name']}` | {cc.get('column_name', '')} | `{defn}` |")
            self.add()
        else:
            self.add("*Keine Check Constraints vorhanden.*")
            self.add()

        # 2.4 Computed Columns
        self.add("### 2.4 Computed Columns")
        self.add()
        if self.computed_columns:
            self.add("| Tabelle | Spalte | Definition | Persisted |")
            self.add("|---------|--------|-----------|-----------|")
            for cc in self.computed_columns:
                defn = str(cc.get("definition", ""))[:80]
                pers = "✅" if cc.get("is_persisted") else "❌"
                self.add(f"| `{cc['table_name']}` | `{cc['column_name']}` | `{defn}` | {pers} |")
            self.add()
        else:
            self.add("*Keine Computed Columns vorhanden.*")
            self.add()

        self.add_line()

    def section_relationships(self):
        """3. Beziehungen und ER-Diagramm."""
        self.add("## 3. Beziehungen und ER-Diagramm")
        self.add()

        self.add("### 3.1 ER-Diagramm")
        self.add()
        self.add("> Vollständiges Diagramm: `output/diagrams/er_diagram_full.mmd`  ")
        self.add("> Vereinfachtes Diagramm: `output/diagrams/er_diagram_simple.mmd`")
        self.add()

        # Eingebettetes Diagramm
        try:
            er_path = os.path.join(DIAGRAMS_DIR, "er_diagram_simple.mmd")
            if os.path.exists(er_path):
                with open(er_path, "r", encoding="utf-8") as f:
                    er_content = f.read()
                if len(er_content) < 15000:
                    self.add("```mermaid")
                    self.add(er_content)
                    self.add("```")
                    self.add()
        except Exception:
            pass

        self.add("### 3.2 Foreign-Key-Übersicht")
        self.add()
        if self.relationships:
            self.add("| Quell-Tabelle | Spalte(n) | → Ziel-Tabelle | Spalte(n) | Typ | ON DELETE |")
            self.add("|--------------|-----------|---------------|-----------|-----|----------|")
            for rel in self.relationships:
                src_cols = ", ".join(c["source_column"] for c in rel.get("columns", []))
                tgt_cols = ", ".join(c["target_column"] for c in rel.get("columns", []))
                self.add(f"| `{rel['source_table']}` | {src_cols} | `{rel['target_table']}` | {tgt_cols} | {rel.get('relationship_type', '')} | {rel.get('on_delete', '')} |")
            self.add()
        else:
            self.add("*Keine FK-Beziehungen gefunden.*")
            self.add()

        self.add_line()

    def section_stored_procedures(self):
        """4. Stored Procedures."""
        self.add("## 4. Stored Procedures - Vollständige Dokumentation")
        self.add()
        self.add(f"**Gesamt: {len(self.sps)} Stored Procedures**")
        self.add()

        if not self.sp_logic:
            self.add("*Keine SP-Analyse-Daten verfügbar.*")
            self.add_line()
            return

        # Gruppiere nach Business Area
        sp_by_area = defaultdict(list)
        for sp in self.sp_logic:
            sp_by_area[sp.get("business_area", "Allgemein")].append(sp)

        # 4.1 Übersicht
        self.add("### 4.1 Übersicht nach Geschäftsbereich")
        self.add()

        for area in sorted(sp_by_area.keys()):
            area_sps = sp_by_area[area]
            self.add(f"#### {area} ({len(area_sps)} SPs)")
            self.add()
            self.add("| Stored Procedure | Param | CRUD | Komplexität | TX | TRY | Zusammenfassung |")
            self.add("|-----------------|-------|------|-------------|----|----|-----------------|")

            for sp in sorted(area_sps, key=lambda x: x["procedure_name"]):
                crud = ", ".join(sp.get("crud_operations", []))
                compl = sp.get("complexity", {}).get("complexity_level", "?")
                tx = "✅" if sp.get("has_transaction") else ""
                tc = "✅" if sp.get("has_try_catch") else ""
                summary = sp.get("summary", "")[:70]
                self.add(f"| `{sp['procedure_name']}` | {sp.get('parameter_count', 0)} | {crud} | {compl} | {tx} | {tc} | {summary} |")
            self.add()

        # 4.2 Detaillierte Dokumentation
        self.add("### 4.2 Detaillierte SP-Dokumentation")
        self.add()

        for sp in sorted(self.sp_logic, key=lambda x: (x.get("business_area", ""), x["procedure_name"])):
            self.add(f"#### `{sp.get('schema', 'dbo')}.{sp['procedure_name']}`")
            self.add()
            self.add(f"- **Bereich:** {sp.get('business_area', 'N/A')}")
            self.add(f"- **CRUD:** {', '.join(sp.get('crud_operations', []))}")
            compl = sp.get("complexity", {})
            self.add(f"- **Komplexität:** {compl.get('complexity_level', '?')} (Score: {compl.get('complexity_score', '?')}, {compl.get('line_count', '?')} Zeilen)")
            self.add(f"- **Erstellt:** {sp.get('created', 'N/A')} | **Geändert:** {sp.get('modified', 'N/A')}")

            # Parameter
            params = sp.get("parameters", [])
            if params:
                self.add()
                self.add("**Parameter:**")
                self.add("| Name | Modus | Datentyp |")
                self.add("|------|-------|----------|")
                for p in params:
                    self.add(f"| `{p.get('name', '')}` | {p.get('mode', '')} | {p.get('data_type', '')} |")

            # Tabellenzugriffe
            reads = sp.get("reads", [])
            writes = sp.get("writes", [])
            if reads or writes:
                self.add()
                self.add("**Tabellenzugriffe:**")
                if reads:
                    self.add(f"- 📖 Liest: {', '.join(f'`{r}`' for r in reads)}")
                if writes:
                    self.add(f"- ✏️ Schreibt: {', '.join(f'`{w}`' for w in writes)}")

            # Aufrufe
            calls = sp.get("exec_calls", [])
            if calls:
                self.add(f"- 🔗 Ruft auf: {', '.join(f'`{c}`' for c in calls)}")

            # Merkmale
            features = []
            if sp.get("has_transaction"):
                features.append("🔒 Transaktion")
            if sp.get("has_try_catch"):
                features.append("🛡️ TRY/CATCH")
            if sp.get("has_cursor"):
                features.append("🔄 Cursor")
            if sp.get("has_dynamic_sql"):
                features.append("⚡ Dynamic SQL")
            if features:
                self.add(f"- **Merkmale:** {' | '.join(features)}")

            self.add()
            self.add(f"**Zusammenfassung:** {sp.get('summary', 'N/A')}")
            self.add()

        self.add_line()

    def section_views(self):
        """5. Views."""
        self.add("## 5. Views")
        self.add()
        self.add(f"**Gesamt: {len(self.views)} Views**")
        self.add()

        if not self.views:
            self.add("*Keine Views vorhanden.*")
            self.add_line()
            return

        self.add("| Schema | View | Spalten | Schema-Bound | Erstellt | Geändert |")
        self.add("|--------|------|---------|-------------|----------|----------|")
        for v in sorted(self.views, key=lambda x: (x.get("schema", ""), x.get("view_name", ""))):
            sb = "✅" if v.get("is_schema_bound") else ""
            self.add(f"| {v.get('schema', '')} | `{v['view_name']}` | {v.get('column_count', 'N/A')} | {sb} | {v.get('created', '')} | {v.get('modified', '')} |")
        self.add()

        self.add("### View-Details")
        self.add()
        for v in sorted(self.views, key=lambda x: (x.get("schema", ""), x.get("view_name", ""))):
            self.add(f"#### `{v.get('schema', 'dbo')}.{v['view_name']}`")
            self.add()

            # Spalten
            v_cols = [vc for vc in self.view_columns if vc.get("view_name") == v["view_name"]]
            if v_cols:
                self.add("| # | Spalte | Datentyp | Nullable |")
                self.add("|---|--------|----------|----------|")
                for vc in v_cols:
                    nullable = "✅" if vc.get("is_nullable") else "❌"
                    self.add(f"| {vc.get('ordinal_position', '')} | `{vc['column_name']}` | {vc.get('data_type', '')} | {nullable} |")
                self.add()

            # Abhängigkeiten
            v_deps = [vd for vd in self.view_deps if vd.get("view_name") == v["view_name"]]
            if v_deps:
                self.add("**Referenziert:** " + ", ".join(f"`{vd.get('referenced_object', '')}`" for vd in v_deps))
                self.add()

            # Code
            defn = v.get("definition", "")
            if defn:
                code_lines = defn.strip().split('\n')
                if len(code_lines) > 50:
                    self.add(f"<details><summary>Code anzeigen ({len(code_lines)} Zeilen)</summary>")
                    self.add()
                    self.add("```sql")
                    self.add(defn.strip())
                    self.add("```")
                    self.add("</details>")
                else:
                    self.add("```sql")
                    self.add(defn.strip())
                    self.add("```")
                self.add()

        self.add_line()

    def section_functions(self):
        """6. Functions."""
        self.add("## 6. Functions")
        self.add()
        self.add(f"**Gesamt: {len(self.functions)} Functions**")
        self.add()

        if not self.functions:
            self.add("*Keine Functions vorhanden.*")
            self.add_line()
            return

        self.add("| Schema | Function | Typ | Schema-Bound |")
        self.add("|--------|----------|-----|-------------|")
        for f in sorted(self.functions, key=lambda x: (x.get("schema", ""), x.get("function_name", ""))):
            sb = "✅" if f.get("is_schema_bound") else ""
            ftype = f.get("function_type", f.get("type_desc", ""))
            self.add(f"| {f.get('schema', '')} | `{f['function_name']}` | {ftype} | {sb} |")
        self.add()

        self.add("### Function-Details")
        self.add()
        for func in sorted(self.functions, key=lambda x: (x.get("schema", ""), x.get("function_name", ""))):
            self.add(f"#### `{func.get('schema', 'dbo')}.{func['function_name']}`")
            self.add()
            self.add(f"- **Typ:** {func.get('function_type', func.get('type_desc', 'N/A'))}")

            params = func.get("parameters", [])
            if params:
                self.add("- **Parameter:** " + ", ".join(
                    f"`{p.get('parameter_name', p.get('name', ''))}` ({p.get('data_type', '')})"
                    for p in params
                ))

            rt = func.get("return_type_info")
            if rt:
                self.add(f"- **Rückgabetyp:** {rt.get('return_type', 'N/A')}")

            defn = func.get("definition", "")
            if defn:
                code_lines = defn.strip().split('\n')
                self.add(f"\n<details><summary>Code anzeigen ({len(code_lines)} Zeilen)</summary>\n")
                self.add("```sql")
                self.add(defn.strip())
                self.add("```")
                self.add("</details>")
            self.add()

        self.add_line()

    def section_triggers(self):
        """7. Triggers."""
        self.add("## 7. Triggers")
        self.add()
        self.add(f"**DML Triggers: {len(self.triggers)} | DDL Triggers: {len(self.ddl_triggers)}**")
        self.add()

        if self.triggers:
            self.add("### DML Triggers")
            self.add()
            self.add("| Tabelle | Trigger | Timing | INSERT | UPDATE | DELETE | Aktiv |")
            self.add("|---------|---------|--------|--------|--------|--------|-------|")
            for tr in sorted(self.triggers, key=lambda x: (x.get("table_name", ""), x.get("trigger_name", ""))):
                ins = "✅" if tr.get("fires_on_insert") else ""
                upd = "✅" if tr.get("fires_on_update") else ""
                dlt = "✅" if tr.get("fires_on_delete") else ""
                active = "❌" if tr.get("is_disabled") else "✅"
                self.add(f"| `{tr['table_name']}` | `{tr['trigger_name']}` | {tr.get('trigger_timing', '')} | {ins} | {upd} | {dlt} | {active} |")
            self.add()

            self.add("### Trigger-Details")
            self.add()
            for tr in sorted(self.triggers, key=lambda x: (x.get("table_name", ""), x.get("trigger_name", ""))):
                events = []
                if tr.get("fires_on_insert"):
                    events.append("INSERT")
                if tr.get("fires_on_update"):
                    events.append("UPDATE")
                if tr.get("fires_on_delete"):
                    events.append("DELETE")

                self.add(f"#### `{tr['trigger_name']}` auf `{tr['table_name']}`")
                self.add()
                self.add(f"- **Timing:** {tr.get('trigger_timing', 'N/A')} | **Events:** {', '.join(events)} | **Aktiv:** {'Nein' if tr.get('is_disabled') else 'Ja'}")

                defn = tr.get("definition", "")
                if defn:
                    code_lines = defn.strip().split('\n')
                    self.add(f"\n<details><summary>Code anzeigen ({len(code_lines)} Zeilen)</summary>\n")
                    self.add("```sql")
                    self.add(defn.strip())
                    self.add("```")
                    self.add("</details>")
                self.add()

        if self.ddl_triggers:
            self.add("### DDL Triggers")
            self.add()
            for tr in self.ddl_triggers:
                self.add(f"#### `{tr['trigger_name']}`")
                self.add(f"- **Aktiv:** {'Nein' if tr.get('is_disabled') else 'Ja'}")
                defn = tr.get("definition", "")
                if defn:
                    self.add("```sql")
                    self.add(defn.strip())
                    self.add("```")
                self.add()

        self.add_line()

    def section_indexes(self):
        """8. Indexe und Performance."""
        self.add("## 8. Indexe und Performance")
        self.add()

        if not self.indexes:
            self.add("*Keine Index-Daten verfügbar.*")
            self.add_line()
            return

        # Statistiken
        clustered = sum(1 for i in self.indexes if "CLUSTERED" in str(i.get("index_type", "")) and "NON" not in str(i.get("index_type", "")))
        nonclustered = sum(1 for i in self.indexes if "NONCLUSTERED" in str(i.get("index_type", "")))
        unique_idx = sum(1 for i in self.indexes if i.get("is_unique"))
        filtered_idx = sum(1 for i in self.indexes if i.get("has_filter"))
        disabled_idx = sum(1 for i in self.indexes if i.get("is_disabled"))

        self.add("### Index-Statistiken")
        self.add()
        self.add("| Metrik | Wert |")
        self.add("|--------|------|")
        self.add(f"| Indexe gesamt | {len(self.indexes)} |")
        self.add(f"| Clustered | {clustered} |")
        self.add(f"| Non-Clustered | {nonclustered} |")
        self.add(f"| Unique | {unique_idx} |")
        self.add(f"| Filtered | {filtered_idx} |")
        self.add(f"| Deaktiviert | {disabled_idx} |")
        self.add()

        # Index-Übersicht pro Tabelle
        self.add("### Index-Übersicht")
        self.add()

        idx_by_table = defaultdict(list)
        for idx in self.indexes:
            key = f"{idx.get('schema', '')}.{idx['table_name']}"
            idx_by_table[key].append(idx)

        for table_name in sorted(idx_by_table.keys()):
            idxs = idx_by_table[table_name]
            self.add(f"#### `{table_name}` ({len(idxs)} Indexe)")
            self.add()
            self.add("| Index | Typ | Unique | PK | Key-Spalten | Included | Filter |")
            self.add("|-------|-----|--------|----|-------------|----------|--------|")
            for idx in idxs:
                uniq = "✅" if idx.get("is_unique") else ""
                pk = "✅" if idx.get("is_primary_key") else ""
                key_cols = idx.get("key_column_count", 0)
                inc_cols = idx.get("included_column_count", 0)
                filt = idx.get("filter_definition", "") or ""
                if len(filt) > 30:
                    filt = filt[:27] + "..."
                self.add(f"| `{idx['index_name']}` | {idx.get('index_type', '')} | {uniq} | {pk} | {key_cols} | {inc_cols} | {filt} |")
            self.add()

        self.add_line()

    def section_dataflow(self):
        """9. Datenfluss."""
        self.add("## 9. Datenfluss-Analyse")
        self.add()

        self.add("> Datenfluss-Diagramm: `output/diagrams/dataflow.mmd`")
        self.add()

        # Eingebettetes Diagramm
        try:
            df_path = os.path.join(DIAGRAMS_DIR, "dataflow.mmd")
            if os.path.exists(df_path):
                with open(df_path, "r", encoding="utf-8") as f:
                    df_content = f.read()
                if len(df_content) < 15000:
                    self.add("```mermaid")
                    self.add(df_content)
                    self.add("```")
                    self.add()
        except Exception:
            pass

        # SP-Aufrufgraph
        if self.sp_call_graph and isinstance(self.sp_call_graph, dict):
            self.add("### 9.1 SP-zu-SP Aufrufgraph")
            self.add()
            self.add("| Stored Procedure | Ruft auf |")
            self.add("|-----------------|----------|")
            for sp_name, calls in sorted(self.sp_call_graph.items()):
                if calls:
                    self.add(f"| `{sp_name}` | {', '.join(f'`{c}`' for c in calls)} |")
            self.add()

        # Tabellen-Zugriffs-Matrix
        if self.table_access and isinstance(self.table_access, dict):
            self.add("### 9.2 Meistgenutzte Tabellen")
            self.add()

            table_usage = []
            for tname, access in self.table_access.items():
                reads = len(access.get("read_by", []))
                writes = len(access.get("written_by", []))
                table_usage.append((tname, reads, writes, reads + writes))

            table_usage.sort(key=lambda x: -x[3])

            self.add("| Tabelle | Gelesen von (SPs) | Geschrieben von (SPs) | Gesamt |")
            self.add("|---------|-------------------|----------------------|--------|")
            for tname, reads, writes, total in table_usage[:30]:
                self.add(f"| `{tname}` | {reads} | {writes} | {total} |")
            self.add()

            # Detail für Top-Tabellen
            self.add("### 9.3 Detail: Top-Tabellen Zugriffe")
            self.add()
            for tname, reads, writes, total in table_usage[:15]:
                access = self.table_access[tname]
                self.add(f"#### `{tname}` ({total} Zugriffe)")
                self.add()
                if access.get("read_by"):
                    self.add(f"- 📖 **Gelesen von:** {', '.join(f'`{s}`' for s in sorted(access['read_by']))}")
                if access.get("written_by"):
                    self.add(f"- ✏️ **Geschrieben von:** {', '.join(f'`{s}`' for s in sorted(access['written_by']))}")
                self.add()

        self.add_line()

    def section_appendix(self):
        """10. Anhang."""
        self.add("## 10. Anhang")
        self.add()

        # Vollständige SP-Liste
        self.add("### 10.1 Vollständige Stored Procedure Liste")
        self.add()
        self.add("| # | Schema | Stored Procedure | Erstellt | Geändert |")
        self.add("|---|--------|-----------------|----------|----------|")
        for i, sp in enumerate(sorted(self.sps, key=lambda x: x.get("procedure_name", "")), 1):
            self.add(f"| {i} | {sp.get('schema', '')} | `{sp['procedure_name']}` | {sp.get('created', '')} | {sp.get('modified', '')} |")
        self.add()

        # Vollständige Tabellenliste
        self.add("### 10.2 Vollständige Tabellenliste")
        self.add()
        self.add("| # | Schema | Tabelle | Spalten | Zeilen |")
        self.add("|---|--------|---------|---------|--------|")
        for i, t in enumerate(sorted(self.tables, key=lambda x: x.get("table_name", "")), 1):
            self.add(f"| {i} | {t.get('schema', '')} | `{t['table_name']}` | {t.get('column_count', '')} | {fmt(t.get('row_count'))} |")
        self.add()

        # System-Abhängigkeiten Zusammenfassung
        if self.sys_deps:
            self.add("### 10.3 System-Abhängigkeiten Zusammenfassung")
            self.add()
            dep_types = defaultdict(int)
            for dep in self.sys_deps:
                ref_type = dep.get("referencing_type", "UNKNOWN")
                dep_types[ref_type] += 1
            self.add("| Referenzierender Typ | Anzahl Abhängigkeiten |")
            self.add("|---------------------|----------------------|")
            for dtype, count in sorted(dep_types.items(), key=lambda x: -x[1]):
                self.add(f"| {dtype} | {count} |")
            self.add()

        self.add_line()
        self.add()
        self.add(f"*Bericht generiert am {datetime.now().strftime('%d.%m.%Y um %H:%M:%S')}*")

    def generate(self):
        """Generiert den vollständigen Bericht."""
        self.load_data()

        print("  Generiere Bericht-Sektionen...")
        self.section_header()
        self.section_executive_summary()
        self.section_schema()
        self.section_relationships()
        self.section_stored_procedures()
        self.section_views()
        self.section_functions()
        self.section_triggers()
        self.section_indexes()
        self.section_dataflow()
        self.section_appendix()

        return "\n".join(self.lines)


def run():
    """Hauptfunktion: Generiert den Gesamtbericht."""
    print_header("PHASE 8: GESAMTBERICHT GENERIEREN")

    generator = ReportGenerator()
    report_content = generator.generate()

    filepath = save_text(report_content, "helios_erp_report.md", subdir="report")

    # Statistik
    line_count = len(report_content.split('\n'))
    size_kb = len(report_content.encode('utf-8')) / 1024

    print()
    print(f"  Bericht erfolgreich generiert!")
    print(f"  Datei: {filepath}")
    print(f"  Zeilen: {fmt(line_count)}")
    print(f"  Grösse: {size_kb:.1f} KB")


if __name__ == "__main__":
    run()