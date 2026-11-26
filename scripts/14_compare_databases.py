"""
Script 14: Datenbankstände vergleichen und SP-Abdeckung berechnen (OFFLINE).

Liest nur bereits extrahierte Dateien:
  output/inventory/*.json                         (Script 11)
  output/sys/<SYS-DB>/sp_usage.json, commands.json (Script 13)
  output/db/<ERP-DB>/raw/stored_procedures_code.json (Scripts 01-06 mit XS_DB_NAME)
  decompiled/**/*.cs                              (ILSpy)

Ausgabe: output/analysis/db_comparison.json

Aufruf:
  python scripts/14_compare_databases.py
"""

import argparse
import collections
import glob
import json
import os
import re
import sys

sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
from config.db_config import BASE_DIR, OUTPUT_DIR  # noqa: E402

PROC_LITERAL = re.compile(r'"\[?((?:xsp|usp|Esp|SDsp2?|FAsp|W8sp|zsp)_[A-Za-z0-9_]+)\]?"')
EXEC_CALL = re.compile(r"\bEXEC(?:UTE)?\s+(?:@\w+\s*=\s*)?(?:\[?\w+\]?\.)?\[?(\w+)\]?", re.IGNORECASE)
TYPE_LABEL = {"U": "tables", "V": "views", "P": "procedures", "FN": "functions", "IF": "functions", "TF": "functions", "TR": "triggers"}


def load(path):
    with open(path, "r", encoding="utf-8") as handle:
        return json.load(handle)


def inventory(db):
    path = os.path.join(OUTPUT_DIR, "inventory", f"{db}.json")
    return load(path) if os.path.exists(path) else None


def diff(left_db, right_db):
    left, right = inventory(left_db), inventory(right_db)
    if not left or not right:
        return None
    result = {"left": left_db, "right": right_db}
    for label in ("tables", "views", "procedures", "functions", "triggers"):
        lmap = {o["name"].lower(): o for o in left["objects"] if TYPE_LABEL[o["type"]] == label}
        rmap = {o["name"].lower(): o for o in right["objects"] if TYPE_LABEL[o["type"]] == label}
        only_left = sorted(lmap[k]["name"] for k in lmap.keys() - rmap.keys())
        only_right = sorted(rmap[k]["name"] for k in rmap.keys() - lmap.keys())
        changed = sorted(
            lmap[k]["name"]
            for k in lmap.keys() & rmap.keys()
            if lmap[k].get("definition_sha256") != rmap[k].get("definition_sha256")
        )
        result[label] = {
            "left": len(lmap),
            "right": len(rmap),
            "onlyLeft": only_left,
            "onlyRight": only_right,
            "changedDefinition": changed if label != "tables" else [],
        }
    return result


def client_literals():
    found = collections.defaultdict(set)
    root = os.path.join(BASE_DIR, "decompiled")
    for path in glob.glob(os.path.join(root, "**", "*.cs"), recursive=True):
        assembly = os.path.relpath(path, root).split(os.sep)[0]
        with open(path, "r", encoding="utf-8", errors="replace") as handle:
            for match in PROC_LITERAL.finditer(handle.read()):
                found[match.group(1)].add(assembly)
    return found


def run() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("--erp", default="XS_ERP_V250_Welti")
    parser.add_argument("--sys", default="XS_SYS_V250_Welti")
    args = parser.parse_args()
    sys.stdout.reconfigure(encoding="utf-8", errors="replace")

    summary = load(os.path.join(OUTPUT_DIR, "inventory", "summary.json"))
    databases = [entry["database"] for entry in summary if "error" not in entry]
    procs_by_db = {}
    for db in databases:
        inv = inventory(db)
        procs_by_db[db] = {o["name"].lower() for o in inv["objects"] if o["type"] == "P"}

    pairs = [
        ("XS_ERP_V250_Welti", "XS_ERP_V250_Welti_Test"),
        ("XS_ERP_V250_Welti", "XS_ERP_V250_FineArt"),
        ("XS_ERP_V250_FineArt", "XS_ERP_V250_FineArt_Test"),
        ("XS_ERP_V250_Welti", "ZZZ"),
        ("XS_ERP_V250_Welti", "XS_WMS_DATA_Welti"),
        ("XS_WMS_DATA_Welti", "XS_WMS_DATA_Welti_Test"),
        ("XS_SYS_V250_Welti", "XS_SYS_V250_Test"),
        ("XS_SYS_V250_Welti", "XS_WMS_SYS_Welti"),
    ]
    diffs = [d for d in (diff(a, b) for a, b in pairs) if d]

    # ---- Wo liegen die im Client benannten Prozeduren? ----
    literals = client_literals()
    location = {}
    for name, assemblies in sorted(literals.items()):
        location[name] = {
            "assemblies": sorted(assemblies),
            "databases": [db for db in databases if name.lower() in procs_by_db[db]],
        }
    nowhere = sorted(name for name, info in location.items() if not info["databases"])

    # ---- Abdeckung der ERP-Prozeduren ----
    erp_inv = inventory(args.erp)
    erp_procs = {o["name"].lower(): o["name"] for o in erp_inv["objects"] if o["type"] == "P"}
    sp_usage = load(os.path.join(OUTPUT_DIR, "sys", args.sys, "sp_usage.json"))
    via_context = {name.lower() for name in sp_usage}
    via_client = {name.lower() for name in literals}

    code_path = os.path.join(OUTPUT_DIR, "db", args.erp, "raw", "stored_procedures_code.json")
    calls = collections.defaultdict(set)
    if os.path.exists(code_path):
        for proc in load(code_path):
            caller = proc["procedure_name"].lower()
            for match in EXEC_CALL.finditer(proc.get("definition") or ""):
                callee = match.group(1).lower()
                if callee in erp_procs and callee != caller:
                    calls[caller].add(callee)

    entry = (via_context | via_client) & erp_procs.keys()
    reachable = set(entry)
    frontier = list(entry)
    while frontier:
        current = frontier.pop()
        for callee in calls.get(current, ()):
            if callee not in reachable:
                reachable.add(callee)
                frontier.append(callee)
    called_by_any = {callee for callees in calls.values() for callee in callees}

    def group(names):
        counter = collections.Counter()
        for name in names:
            parts = erp_procs[name].split("_")
            counter["_".join(parts[:2]) if len(parts) >= 3 else parts[0]] += 1
        return dict(counter.most_common())

    uncovered = sorted(erp_procs.keys() - reachable)
    coverage = {
        "database": args.erp,
        "procedures": len(erp_procs),
        "viaContextCommands": len(via_context & erp_procs.keys()),
        "viaClientCode": len(via_client & erp_procs.keys()),
        "onlyViaContext": len((via_context - via_client) & erp_procs.keys()),
        "entryPoints": len(entry),
        "reachableIncludingNestedCalls": len(reachable),
        "uncovered": len(uncovered),
        "uncoveredButCalledBySomeProcedure": len(set(uncovered) & called_by_any),
        "uncoveredByArea": group(uncovered),
        "uncoveredNames": [erp_procs[name] for name in uncovered],
        "contextProceduresMissingInDatabase": sorted(n for n in sp_usage if n.lower() not in erp_procs),
    }

    result = {
        "databases": summary,
        "diffs": diffs,
        "clientProcedureLiterals": {
            "count": len(literals),
            "inNoDatabase": nowhere,
            "byDatabase": {db: sum(1 for info in location.values() if db in info["databases"]) for db in databases},
            "locations": location,
        },
        "coverage": coverage,
    }
    target = os.path.join(OUTPUT_DIR, "analysis")
    os.makedirs(target, exist_ok=True)
    with open(os.path.join(target, "db_comparison.json"), "w", encoding="utf-8") as handle:
        json.dump(result, handle, ensure_ascii=False, indent=1, default=str)

    print("=== Vergleiche (nur links / nur rechts / Definition geändert) ===")
    for d in diffs:
        parts = []
        for label in ("tables", "procedures", "functions", "views", "triggers"):
            info = d[label]
            parts.append(f"{label} {len(info['onlyLeft'])}/{len(info['onlyRight'])}/{len(info['changedDefinition'])}")
        print(f"  {d['left']} vs {d['right']}: " + " | ".join(parts))
    print()
    print(f"=== Im Client benannte Prozeduren: {len(literals)}; in keiner Datenbank: {len(nowhere)} ===")
    print("  je Datenbank: " + ", ".join(f"{db}={n}" for db, n in result['clientProcedureLiterals']['byDatabase'].items() if n))
    print("  nirgends: " + ", ".join(nowhere))
    print()
    print(f"=== Abdeckung {args.erp} ===")
    for key in (
        "procedures", "viaContextCommands", "viaClientCode", "onlyViaContext", "entryPoints",
        "reachableIncludingNestedCalls", "uncovered", "uncoveredButCalledBySomeProcedure",
    ):
        print(f"  {key:<34} {coverage[key]}")
    print("  uncoveredByArea: " + ", ".join(f"{k}={v}" for k, v in list(coverage["uncoveredByArea"].items())[:30]))
    print("  contextProceduresMissingInDatabase: " + ", ".join(coverage["contextProceduresMissingInDatabase"]))


if __name__ == "__main__":
    run()
