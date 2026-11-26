"""
Script 15: Lesekorpus für die Analyse erzeugen (OFFLINE).

Macht die grossen JSON-Dumps einzeln lesbar und durchsuchbar:
  output/db/<ERP-DB>/sql/procedures/<Name>.sql   Definition + Kopf (Parameter, liest/schreibt, Aufrufer)
  output/db/<ERP-DB>/sql/functions|views|triggers/<Name>.sql
  output/db/<ERP-DB>/sql/tables/<Tabelle>.sql    Spalten, Schlüssel, Zeilenzahl, lesende/schreibende Prozeduren
  output/analysis/vocab/*.json                   Vokabular der Masken-Sprache aus allen Contexts

Es findet KEIN Datenbankzugriff statt.

Aufruf:
  python scripts/15_export_reading_corpus.py --erp XS_ERP_V250_Welti --sys XS_SYS_V250_Welti
"""

import argparse
import collections
import glob
import json
import os
import re
import sys
import xml.etree.ElementTree as ET

sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
from config.db_config import BASE_DIR, OUTPUT_DIR  # noqa: E402

PROC_LITERAL = re.compile(r'"\[?((?:xsp|usp|Esp|SDsp2?|FAsp|W8sp|zsp)_[A-Za-z0-9_]+)\]?"')


def load(path):
    with open(path, "r", encoding="utf-8") as handle:
        return json.load(handle)


def safe(name: str) -> str:
    return re.sub(r"[^A-Za-z0-9_.-]", "_", name)


def write(path: str, text: str) -> None:
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "w", encoding="utf-8") as handle:
        handle.write(text)


def client_usage():
    usage = collections.defaultdict(set)
    root = os.path.join(BASE_DIR, "decompiled")
    for path in glob.glob(os.path.join(root, "**", "*.cs"), recursive=True):
        rel = os.path.relpath(path, root).replace(os.sep, "/")
        with open(path, "r", encoding="utf-8", errors="replace") as handle:
            for match in PROC_LITERAL.finditer(handle.read()):
                usage[match.group(1).lower()].add(rel)
    return usage


def export_sql(erp: str, sys_db: str) -> dict:
    raw = os.path.join(OUTPUT_DIR, "db", erp, "raw")
    out = os.path.join(OUTPUT_DIR, "db", erp, "sql")
    sp_usage = {k.lower(): v for k, v in load(os.path.join(OUTPUT_DIR, "sys", sys_db, "sp_usage.json")).items()}
    literals = client_usage()
    operations = {o["procedure_name"]: o for o in load(os.path.join(raw, "sp_operations.json"))}

    called_by = collections.defaultdict(set)
    for name, op in operations.items():
        for callee in op.get("exec_calls") or []:
            callee_name = callee if isinstance(callee, str) else str(callee)
            called_by[callee_name.split(".")[-1].strip("[]").lower()].add(name)

    counts = collections.Counter()
    for proc in load(os.path.join(raw, "stored_procedures.json")):
        name = proc["procedure_name"]
        op = operations.get(name, {})
        header = [f"-- PROCEDURE {name}", f"-- Datenbank: {erp}  |  geändert: {proc.get('modified')}"]
        for param in proc.get("parameters") or []:
            length = f"({param.get('max_length')})" if param.get("max_length") not in (None, "") else ""
            header.append(
                f"--   {param.get('parameter_name')} {param.get('data_type')}{length} {param.get('parameter_mode') or ''}".rstrip()
            )
        header.append("-- liest:     " + ", ".join(map(str, op.get("reads") or [])))
        header.append("-- schreibt:  " + ", ".join(map(str, op.get("writes") or [])))
        header.append("-- ruft auf:  " + ", ".join(map(str, op.get("exec_calls") or [])))
        header.append("-- aufgerufen von Prozeduren: " + ", ".join(sorted(called_by.get(name.lower(), []))))
        contexts = sp_usage.get(name.lower(), [])
        header.append(
            "-- verwendet in Contexts:     " + ", ".join(sorted({f"{u['context']}.{u['command']}" for u in contexts}))
        )
        header.append("-- verwendet im Client-Code:  " + ", ".join(sorted(literals.get(name.lower(), []))))
        write(os.path.join(out, "procedures", f"{safe(name)}.sql"), "\n".join(header) + "\n\n" + (proc.get("definition") or "-- (keine Definition)") + "\n")
        counts["procedures"] += 1

    for kind, file_name, key in (("functions", "functions.json", "function_name"), ("views", "views.json", "view_name"), ("triggers", "triggers.json", "trigger_name")):
        for item in load(os.path.join(raw, file_name)):
            name = item[key]
            extra = f"  |  Tabelle: {item.get('table_name')}" if kind == "triggers" else ""
            write(
                os.path.join(out, kind, f"{safe(name)}.sql"),
                f"-- {kind[:-1].upper()} {name}{extra}\n-- Datenbank: {erp}  |  geändert: {item.get('modified')}\n\n{item.get('definition') or '-- (keine Definition)'}\n",
            )
            counts[kind] += 1

    columns = collections.defaultdict(list)
    for col in load(os.path.join(raw, "columns.json")):
        columns[col["table_name"]].append(col)
    keys = collections.defaultdict(list)
    for key in load(os.path.join(raw, "primary_keys.json")):
        keys[key["table_name"]].append(key)
    access = load(os.path.join(raw, "table_access_matrix.json"))
    access_ci = {k.lower(): v for k, v in access.items()}
    triggers = collections.defaultdict(list)
    for trigger in load(os.path.join(raw, "triggers.json")):
        triggers[trigger.get("table_name")].append(trigger["trigger_name"])

    for table in load(os.path.join(raw, "tables.json")):
        name = table["table_name"]
        lines = [
            f"-- TABLE {name}",
            f"-- Datenbank: {erp}  |  Zeilen: {table.get('row_count')}  |  Grösse: {table.get('size_mb')} MB",
        ]
        pk = [k["column_name"] for k in sorted(keys.get(name, []), key=lambda k: k.get("key_ordinal") or 0)]
        lines.append("-- Primärschlüssel: " + (", ".join(pk) if pk else "(keiner)"))
        info = access_ci.get(name.lower(), {})
        lines.append("-- gelesen von:     " + ", ".join(info.get("read_by") or []))
        lines.append("-- geschrieben von: " + ", ".join(info.get("written_by") or []))
        if triggers.get(name):
            lines.append("-- Trigger:         " + ", ".join(triggers[name]))
        lines.append(f"CREATE TABLE [{name}] (")
        for col in sorted(columns.get(name, []), key=lambda c: c.get("ordinal_position") or 0):
            dtype = col["data_type"]
            if col.get("max_length") not in (None, "") and dtype in ("varchar", "nvarchar", "char", "nchar", "varbinary", "binary"):
                dtype += f"({'max' if int(col['max_length']) == -1 else col['max_length']})"
            elif dtype in ("decimal", "numeric"):
                dtype += f"({col.get('numeric_precision')},{col.get('numeric_scale')})"
            flags = []
            if col.get("is_identity"):
                flags.append("IDENTITY")
            flags.append("NULL" if str(col.get("is_nullable")).upper() in ("YES", "1", "TRUE") else "NOT NULL")
            if col.get("column_default"):
                flags.append(f"DEFAULT {col['column_default']}")
            lines.append(f"    [{col['column_name']}] {dtype} {' '.join(flags)},")
        lines.append(");")
        write(os.path.join(out, "tables", f"{safe(name)}.sql"), "\n".join(lines) + "\n")
        counts["tables"] += 1
    return dict(counts)


def build_vocab(sys_db: str) -> dict:
    base = os.path.join(OUTPUT_DIR, "sys", sys_db)
    out = os.path.join(OUTPUT_DIR, "analysis", "vocab")
    os.makedirs(out, exist_ok=True)

    def bucket():
        return {"count": 0, "contexts": set(), "attributes": collections.Counter(), "examples": []}

    tasks = collections.defaultdict(bucket)
    tags = collections.defaultdict(bucket)
    components = collections.defaultdict(bucket)
    controller_items = collections.defaultdict(bucket)
    events = collections.Counter()
    event_examples = {}
    expr_functions = collections.Counter()
    expr_examples = {}
    params = collections.Counter()
    variables = collections.Counter()
    functions = collections.Counter()

    def add(target, key, element, context, example_attr=None):
        entry = target[key]
        entry["count"] += 1
        entry["contexts"].add(context)
        entry["attributes"].update(element.attrib.keys())
        if len(entry["examples"]) < 3:
            text = ET.tostring(element, encoding="unicode") if example_attr is None else element.get(example_attr) or ""
            entry["examples"].append(f"[{context}] " + re.sub(r"\s+", " ", text)[:420])

    for path in sorted(glob.glob(os.path.join(base, "contexts", "*.context.xml"))):
        context = os.path.basename(path)[: -len(".context.xml")]
        root = ET.parse(path).getroot()
        controller = root.find("Controller")
        if controller is not None:
            for task in controller.iter("Task"):
                add(tasks, task.get("name") or "(ohne Name)", task, context)
            for section in controller:
                for item in section:
                    if item.tag != "Action":
                        add(controller_items, item.tag, item, context)
        window = root.find("Window")
        if window is not None:
            comps = window.find("Window.Components")
            if comps is not None:
                for group in comps:
                    for item in group:
                        add(components, f"{group.tag}/{item.tag}", item, context)
            stack = [child for child in window if child.tag not in ("Window.Components", "Window.Resources")]
            while stack:
                element = stack.pop()
                add(tags, element.tag, element, context)
                stack.extend(list(element))
        for element in root.iter():
            for key, value in element.attrib.items():
                if key == "events":
                    for match in re.finditer(r"\{'(\w+)'\s+'(\w+)'", value):
                        events[match.group(1)] += 1
                        event_examples.setdefault(match.group(1), f"[{context}] {value[:300]}")
                for match in re.finditer(r"\{expr\s+(\w+)", value):
                    expr_functions[match.group(1)] += 1
                    expr_examples.setdefault(match.group(1), f"[{context}] {element.tag}@{key} = {value[:360]}")
                for match in re.finditer(r"\{param\s+(\w+)", value):
                    params[match.group(1)] += 1
                for match in re.finditer(r"%(\w+)%", value):
                    variables[match.group(1)] += 1
                for match in re.finditer(r"\b([A-Za-z]\w+)\(", value):
                    functions[match.group(1)] += 1

    def dump(target):
        return {
            key: {
                "count": entry["count"],
                "contexts": len(entry["contexts"]),
                "attributes": dict(entry["attributes"].most_common()),
                "examples": entry["examples"],
            }
            for key, entry in sorted(target.items(), key=lambda kv: -kv[1]["count"])
        }

    commands = load(os.path.join(base, "commands.json"))
    methods = [
        {"method": c["text"], "namespace": c["namespace"], "provider": c["provider"], "usedBy": c["usedBy"]}
        for c in commands
        if c["commandtype"] == "Method"
    ]
    files = {
        "tasks.json": dump(tasks),
        "controls.json": dump(tags),
        "components.json": dump(components),
        "controller_items.json": dump(controller_items),
        "events.json": {k: {"count": v, "example": event_examples.get(k)} for k, v in events.most_common()},
        "expression_functions.json": {k: {"count": v, "example": expr_examples.get(k)} for k, v in expr_functions.most_common()},
        "expression_misc.json": {
            "params": dict(params.most_common()),
            "variables": dict(variables.most_common()),
            "functionCalls": dict(functions.most_common()),
        },
        "method_commands.json": methods,
    }
    for name, data in files.items():
        with open(os.path.join(out, name), "w", encoding="utf-8") as handle:
            json.dump(data, handle, ensure_ascii=False, indent=1)
    return {
        "taskTypes": len(tasks),
        "controlTags": len(tags),
        "components": len(components),
        "controllerItems": list(controller_items.keys()),
        "events": len(events),
        "expressionFunctions": len(expr_functions),
        "params": len(params),
        "variables": len(variables),
        "methodCommands": len(methods),
    }


def run() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("--erp", default="XS_ERP_V250_Welti")
    parser.add_argument("--sys", default="XS_SYS_V250_Welti")
    parser.add_argument("--no-vocab", action="store_true", help="output/analysis/vocab nicht neu schreiben")
    args = parser.parse_args()
    sys.stdout.reconfigure(encoding="utf-8", errors="replace")
    print("  SQL-Dateien:", export_sql(args.erp, args.sys))
    if not args.no_vocab:
        print("  Vokabular:  ", build_vocab(args.sys))


if __name__ == "__main__":
    run()
