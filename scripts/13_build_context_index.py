"""
Script 13: Maskendefinitionen ("Contexts") aus dem Namespace-Dump auflösen (OFFLINE).

Liest output/sys/<Datenbank>/namespace.json (von Script 12) und bildet lokal nach,
was xsp_SYST_GetContextDescr auf dem Server tut: ausgehend von einem Context werden
alle per refguid referenzierten Befehle, Tabellendefinitionen und Sprachtexte aufgelöst.
Es findet KEIN Datenbankzugriff statt.

Ausgabe in output/sys/<Datenbank>/:
  contexts/<Name>.context.xml    Original-XML, eingerückt
  contexts/<Name>.resolved.xml   wie oben, Sprachtexte (de-DE) und Befehls-/Tabellenziele eingesetzt
  context_index.json             pro Context: Aktionen, Tasks, Befehle, Tabellen, Controls, Verweise
  commands.json                  alle Befehle (SP / Method / Text) mit verwendenden Contexts
  datatables.json                alle Tabellendefinitionen mit Spalten
  langtexts.json                 alle Sprachtexte
  applications.json              Anwendungen mit Start-Context
  sp_usage.json                  Stored Procedure -> Contexts

Aufruf:
  python scripts/13_build_context_index.py --db XS_SYS_V250_Welti
"""

import argparse
import collections
import json
import os
import re
import sys
import xml.etree.ElementTree as ET

sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
from config.db_config import OUTPUT_DIR  # noqa: E402

GUID = r"[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}"
REFGUID_IN_TEXT = re.compile(r"\{refguid\s+(" + GUID + r")\}", re.IGNORECASE)
ANY_GUID = re.compile(GUID)
CONTEXT_PREFIX = "XS.Solution.Context."
PREFERRED_LANGUAGES = ("de-DE", "en-US")
LAYOUT_SKIP = {"Window.Components", "Window.Resources"}


def norm(guid) -> str:
    return str(guid).strip().strip("{}").lower() if guid else ""


def parse(xml_text):
    if not xml_text:
        return None
    try:
        return ET.fromstring(xml_text)
    except ET.ParseError:
        return None


def short_name(namespace: str) -> str:
    name = namespace[len(CONTEXT_PREFIX):] if namespace.startswith(CONTEXT_PREFIX) else namespace
    return re.sub(r"[^A-Za-z0-9_.-]", "_", name)


def write_json(path: str, data) -> None:
    with open(path, "w", encoding="utf-8") as handle:
        json.dump(data, handle, ensure_ascii=False, indent=1, default=str)


def build(db: str) -> dict:
    base = os.path.join(OUTPUT_DIR, "sys", db)
    with open(os.path.join(base, "namespace.json"), "r", encoding="utf-8") as handle:
        rows = json.load(handle)

    by_id = {}
    for row in rows:
        row["_id"] = norm(row["RowID"])
        row["_root"] = parse(row["xmlContent"])
        row["_type"] = row["_root"].get("type") if row["_root"] is not None else None
        by_id[row["_id"]] = row
    live = [row for row in rows if row.get("dbStatus") != "D"]

    # ---- Sprachtexte ----
    langtexts = {}
    for row in live:
        if row["_type"] != "LangText":
            continue
        texts = {t.get("lang"): t.get("value") for t in row["_root"].iter("Text") if t.get("lang")}
        langtexts[row["_id"]] = {"namespace": row["strNamespace"], "texts": texts}

    def text_of(guid: str):
        entry = langtexts.get(norm(guid))
        if not entry:
            return None
        for lang in PREFERRED_LANGUAGES:
            if entry["texts"].get(lang):
                return entry["texts"][lang]
        return next(iter(entry["texts"].values()), None)

    def resolve_text(value: str) -> str:
        return REFGUID_IN_TEXT.sub(lambda m: text_of(m.group(1)) or m.group(0), value) if value else value

    # ---- Tabellendefinitionen ----
    datatables = {}
    for row in live:
        if row["_type"] != "DataTable":
            continue
        root = row["_root"]
        datatables[row["_id"]] = {
            "guid": row["_id"],
            "namespace": row["strNamespace"],
            "name": root.get("name"),
            "lastchange": root.get("lastchange"),
            "columns": [
                {**{k: v for k, v in col.attrib.items() if k != "text"}, "text": resolve_text(col.get("text"))}
                for col in root.iter("DataColumn")
            ],
            "usedBy": [],
        }

    # ---- Befehle ----
    commands = {}
    for row in live:
        if row["_type"] != "Command":
            continue
        root = row["_root"]
        commands[row["_id"]] = {
            "guid": row["_id"],
            "namespace": row["strNamespace"],
            "commandtype": root.get("commandtype") or "Sql Procedure",
            "text": root.get("text"),
            "provider": root.get("provider"),
            "lastchange": root.get("lastchange"),
            "usedBy": [],
        }

    context_rows = {row["_id"]: row for row in live if row["_type"] == "Context"}

    # ---- Contexts ----
    os.makedirs(os.path.join(base, "contexts"), exist_ok=True)
    index = []
    sp_usage = collections.defaultdict(list)
    for row in sorted(context_rows.values(), key=lambda r: r["strNamespace"]):
        root = row["_root"]
        name = short_name(row["strNamespace"])

        declared = []
        for cmd in root.iter("Command"):
            guid = norm(cmd.get("refguid"))
            if not guid:
                continue
            target = commands.get(guid)
            entry = {
                "name": cmd.get("name"),
                "connection": cmd.get("connection") or "Data",
                "refguid": guid,
                "namespace": target["namespace"] if target else None,
                "commandtype": target["commandtype"] if target else None,
                "text": target["text"] if target else None,
                "resolved": target is not None,
            }
            declared.append(entry)
            if target:
                target["usedBy"].append({"context": name, "as": cmd.get("name")})
                if target["commandtype"] == "Sql Procedure" and target["text"]:
                    sp_usage[target["text"].strip().strip("[]")].append({"context": name, "command": cmd.get("name")})
        command_by_name = {entry["name"]: entry for entry in declared}

        tables = []
        for table in root.iter("DataTable"):
            guid = norm(table.get("refguid"))
            if not guid:
                continue
            target = datatables.get(guid)
            tables.append(
                {
                    "alias": table.get("alias"),
                    "refguid": guid,
                    "namespace": target["namespace"] if target else None,
                    "name": target["name"] if target else None,
                    "columns": len(target["columns"]) if target else None,
                    "resolved": target is not None,
                }
            )
            if target:
                target["usedBy"].append({"context": name, "alias": table.get("alias")})

        actions = []
        for action in root.findall("./Controller/Actions/Action"):
            tasks = []
            for task in action.findall("Task"):
                refs = [c.get("ref") for c in task.iter("Command") if c.get("ref")]
                tasks.append(
                    {
                        "name": task.get("name"),
                        "alias": task.get("alias"),
                        "commands": refs,
                        "procedures": [
                            command_by_name[r]["text"]
                            for r in refs
                            if r in command_by_name and command_by_name[r]["commandtype"] == "Sql Procedure"
                        ],
                        "methods": [
                            command_by_name[r]["text"]
                            for r in refs
                            if r in command_by_name and command_by_name[r]["commandtype"] == "Method"
                        ],
                        "tables": [t.get("ref") or t.get("alias") for t in task.iter("DataTable")],
                        "hasCondition": bool(task.get("condition")),
                        "hasValidate": bool(task.get("validate")),
                    }
                )
            actions.append({"name": action.get("name"), "tasks": tasks})

        window = root.find("Window")
        controls = collections.Counter()
        if window is not None:
            stack = [child for child in window if child.tag not in LAYOUT_SKIP]
            while stack:
                element = stack.pop()
                controls[element.tag] += 1
                stack.extend(list(element))
        components = collections.Counter(
            element.tag for element in root.findall("./Window/Window.Components/*/*")
        )

        xml_text = row["xmlContent"]
        referenced = sorted(
            {
                short_name(context_rows[g]["strNamespace"])
                for g in (norm(m) for m in ANY_GUID.findall(xml_text))
                if g in context_rows and g != row["_id"]
            }
        )
        event_actions = collections.Counter()
        for element in root.iter():
            for match in re.finditer(r"'(\w+)'\s+'(\w+)'", element.get("events") or ""):
                event_actions[match.group(2)] += 1

        index.append(
            {
                "context": name,
                "namespace": row["strNamespace"],
                "guid": row["_id"],
                "title": resolve_text(window.get("text")) if window is not None else None,
                "version": root.get("version"),
                "lastchange": root.get("lastchange"),
                "dbStatus": row.get("dbStatus"),
                "updated": row.get("dtmUpdatedDate"),
                "xmlBytes": len(xml_text),
                "actions": actions,
                "commands": declared,
                "dataTables": tables,
                "relations": [dict(rel.attrib) for rel in root.iter("Relation")],
                "parameters": [dict(p.attrib) for p in root.findall("./Controller/Parameters/Parameter")],
                "conditions": [c.get("name") for c in root.findall("./Controller/Conditions/Condition")],
                "triggers": [t.get("name") for t in root.findall("./Controller/Triggers/Trigger")],
                "ranges": [r.get("name") for r in root.findall("./Controller/Ranges/Range")],
                "controls": dict(controls.most_common()),
                "components": dict(components.most_common()),
                "eventActions": dict(event_actions.most_common()),
                "referencedContexts": referenced,
                "langTextRefs": len(set(norm(m) for m in REFGUID_IN_TEXT.findall(xml_text))),
            }
        )

        # Original, eingerückt
        ET.indent(root, space="  ")
        with open(os.path.join(base, "contexts", f"{name}.context.xml"), "w", encoding="utf-8") as handle:
            handle.write(ET.tostring(root, encoding="unicode"))

        # Aufgelöste Lesefassung
        resolved = ET.fromstring(xml_text)
        for element in resolved.iter():
            for key, value in list(element.attrib.items()):
                if "refguid" in value:
                    element.set(key, resolve_text(value))
            guid = norm(element.get("refguid"))
            if element.tag == "Command" and guid in commands:
                element.set("_commandtype", commands[guid]["commandtype"])
                element.set("_text", commands[guid]["text"] or "")
            elif element.tag == "DataTable" and guid in datatables:
                element.set("_table", datatables[guid]["name"] or "")
                element.set("_namespace", datatables[guid]["namespace"] or "")
        ET.indent(resolved, space="  ")
        with open(os.path.join(base, "contexts", f"{name}.resolved.xml"), "w", encoding="utf-8") as handle:
            handle.write(ET.tostring(resolved, encoding="unicode"))

    # ---- Anwendungen ----
    applications = []
    for row in live:
        if row["_type"] != "Application":
            continue
        root = row["_root"]
        start = norm(root.get("context"))
        applications.append(
            {
                "namespace": row["strNamespace"],
                "guid": row["_id"],
                "version": root.get("version"),
                "lastchange": root.get("lastchange"),
                "startContext": short_name(context_rows[start]["strNamespace"]) if start in context_rows else start,
                "attributes": {k: v for k, v in root.attrib.items() if k not in ("type",)},
                "sections": [child.tag for child in root],
            }
        )

    type_counts = collections.Counter(row["_type"] or "(none)" for row in live)
    write_json(os.path.join(base, "context_index.json"), index)
    write_json(os.path.join(base, "commands.json"), sorted(commands.values(), key=lambda c: c["namespace"]))
    write_json(os.path.join(base, "datatables.json"), sorted(datatables.values(), key=lambda t: t["namespace"]))
    write_json(os.path.join(base, "langtexts.json"), langtexts)
    write_json(os.path.join(base, "applications.json"), applications)
    write_json(os.path.join(base, "sp_usage.json"), dict(sorted(sp_usage.items())))

    unresolved_cmd = sum(1 for c in index for cmd in c["commands"] if not cmd["resolved"])
    unresolved_tbl = sum(1 for c in index for t in c["dataTables"] if not t["resolved"])
    return {
        "database": db,
        "rows": len(rows),
        "deleted": len(rows) - len(live),
        "types": dict(type_counts.most_common()),
        "contexts": len(index),
        "actions": sum(len(c["actions"]) for c in index),
        "tasks": sum(len(a["tasks"]) for c in index for a in c["actions"]),
        "commands": len(commands),
        "commandsUnused": sum(1 for c in commands.values() if not c["usedBy"]),
        "commandTypes": dict(collections.Counter(c["commandtype"] for c in commands.values())),
        "dataTables": len(datatables),
        "dataTablesUnused": sum(1 for t in datatables.values() if not t["usedBy"]),
        "langTexts": len(langtexts),
        "distinctProcedures": len(sp_usage),
        "unresolvedCommandRefs": unresolved_cmd,
        "unresolvedTableRefs": unresolved_tbl,
        "applications": [f"{a['namespace']} -> {a['startContext']}" for a in applications],
    }


def run() -> None:
    parser = argparse.ArgumentParser(description="Contexts aus dem Namespace-Dump auflösen (offline)")
    parser.add_argument("--db", default="XS_SYS_V250_Welti")
    args = parser.parse_args()
    sys.stdout.reconfigure(encoding="utf-8", errors="replace")
    summary = build(args.db)
    write_json(os.path.join(OUTPUT_DIR, "sys", args.db, "summary.json"), summary)
    for key, value in summary.items():
        print(f"  {key:<24} {value}")


if __name__ == "__main__":
    run()
