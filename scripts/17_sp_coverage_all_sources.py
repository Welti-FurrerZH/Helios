"""
Script 17: Wer ruft welche Stored Procedure auf? Zuordnung über alle bekannten Quellen (OFFLINE).

Quellen:
  contexts        Masken-Befehle der SYS-Datenbank (output/sys/<SYS>/sp_usage.json)
  dispo           dekompilierter Dispo-Client (decompiled/)
  <Programm>      dekompilierte Satelliten-Programme (decompiled_x/<Programm>/)
  xsr             Report-Definitionen des Reporting-Programms (output/x/reports/**/*.xsr)
  agent-job       SQL-Agent-Jobs (output/inventory/sql_agent_jobs.json)
  trigger/view/function  Definitionen in der ERP-Datenbank
  nested          Aufruf aus einer anderen, selbst erreichbaren Prozedur

Ausgabe: output/analysis/sp_coverage.json

Aufruf:
  python scripts/17_sp_coverage_all_sources.py --db XS_ERP_V250_Welti --sys XS_SYS_V250_Welti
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

IDENT = re.compile(r"\b(?:xsp|usp|Esp|SDsp2?|FAsp|W8sp|zsp|sp|xsf|usf|fn)_?[A-Za-z0-9_]+")
EXEC_CALL = re.compile(r"\bEXEC(?:UTE)?\s+(?:@\w+\s*=\s*)?(?:\[?\w+\]?\.)*\[?(\w+)\]?", re.IGNORECASE)


def load(path):
    with open(path, "r", encoding="utf-8") as handle:
        return json.load(handle)


def identifiers_in_tree(root: str, pattern: str = "*.cs") -> set:
    found = set()
    for path in glob.glob(os.path.join(root, "**", pattern), recursive=True):
        with open(path, "r", encoding="utf-8", errors="replace") as handle:
            found.update(m.group(0).lower() for m in IDENT.finditer(handle.read()))
    return found


def run() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("--db", default="XS_ERP_V250_Welti")
    parser.add_argument("--sys", default="XS_SYS_V250_Welti")
    args = parser.parse_args()
    sys.stdout.reconfigure(encoding="utf-8", errors="replace")

    inventory = load(os.path.join(OUTPUT_DIR, "inventory", f"{args.db}.json"))
    procs = {o["name"].lower(): o["name"] for o in inventory["objects"] if o["type"] == "P"}
    sources = collections.defaultdict(set)

    # Masken
    sp_usage = load(os.path.join(OUTPUT_DIR, "sys", args.sys, "sp_usage.json"))
    for name in sp_usage:
        if name.lower() in procs:
            sources[name.lower()].add("contexts")

    # Programme
    programs = {"dispo": os.path.join(BASE_DIR, "decompiled")}
    satellites = os.path.join(BASE_DIR, "decompiled_x")
    if os.path.isdir(satellites):
        for entry in sorted(os.listdir(satellites)):
            programs[entry] = os.path.join(satellites, entry)
    for label, root in programs.items():
        for ident in identifiers_in_tree(root):
            if ident in procs:
                sources[ident].add(label)

    # Report-Definitionen
    reports_root = os.path.join(OUTPUT_DIR, "x", "reports")
    if os.path.isdir(reports_root):
        for ident in identifiers_in_tree(reports_root, "*.xsr"):
            if ident in procs:
                sources[ident].add("xsr")

    # Excel-Auswertungen (Datenverbindungen der Arbeitsmappen)
    excel_path = os.path.join(OUTPUT_DIR, "analysis", "excel_connections.json")
    if os.path.exists(excel_path):
        for workbook in load(excel_path).values():
            for ident in workbook.get("procedures", []):
                if ident.lower() in procs:
                    sources[ident.lower()].add("excel")

    # SQL-Agent-Jobs
    jobs_path = os.path.join(OUTPUT_DIR, "inventory", "sql_agent_jobs.json")
    if os.path.exists(jobs_path):
        for step in load(jobs_path):
            for ident in IDENT.findall(step.get("command") or ""):
                if ident.lower() in procs:
                    sources[ident.lower()].add("agent-job")

    # Trigger, Views, Funktionen der Datenbank
    raw = os.path.join(OUTPUT_DIR, "db", args.db, "raw")
    for kind, file_name in (("trigger", "triggers.json"), ("view", "views.json"), ("function", "functions.json")):
        path = os.path.join(raw, file_name)
        if not os.path.exists(path):
            continue
        for item in load(path):
            for match in EXEC_CALL.finditer(item.get("definition") or ""):
                if match.group(1).lower() in procs:
                    sources[match.group(1).lower()].add(kind)

    # Verschachtelte Aufrufe
    calls = collections.defaultdict(set)
    code_path = os.path.join(raw, "stored_procedures_code.json")
    if os.path.exists(code_path):
        for proc in load(code_path):
            caller = proc["procedure_name"].lower()
            for match in EXEC_CALL.finditer(proc.get("definition") or ""):
                callee = match.group(1).lower()
                if callee in procs and callee != caller:
                    calls[caller].add(callee)
    reachable = set(sources)
    frontier = list(reachable)
    while frontier:
        current = frontier.pop()
        for callee in calls.get(current, ()):
            if callee not in reachable:
                reachable.add(callee)
                sources[callee].add("nested")
                frontier.append(callee)

    uncovered = sorted(set(procs) - reachable)
    called_only_by_uncovered = sorted(n for n in uncovered if any(n in callees for callees in calls.values()))

    def area(name):
        parts = procs[name].split("_")
        return "_".join(parts[:2]) if len(parts) >= 3 else parts[0]

    by_source = collections.Counter()
    exclusive = collections.Counter()
    for name, labels in sources.items():
        for label in labels:
            by_source[label] += 1
        direct = labels - {"nested"}
        if len(direct) == 1:
            exclusive[next(iter(direct))] += 1

    result = {
        "database": args.db,
        "procedures": len(procs),
        "covered": len(reachable),
        "uncovered": len(uncovered),
        "bySource": dict(by_source.most_common()),
        "exclusiveToSource": dict(exclusive.most_common()),
        "uncoveredByArea": dict(collections.Counter(area(n) for n in uncovered).most_common()),
        "uncoveredNames": [procs[n] for n in uncovered],
        "uncoveredButCalledByUncovered": [procs[n] for n in called_only_by_uncovered],
        "sources": {procs[n]: sorted(labels) for n, labels in sorted(sources.items())},
    }
    os.makedirs(os.path.join(OUTPUT_DIR, "analysis"), exist_ok=True)
    suffix = "" if args.db == "XS_ERP_V250_Welti" else f"_{args.db}"
    with open(os.path.join(OUTPUT_DIR, "analysis", f"sp_coverage{suffix}.json"), "w", encoding="utf-8") as handle:
        json.dump(result, handle, ensure_ascii=False, indent=1)

    print(f"  {args.db}: {len(procs)} Prozeduren, zugeordnet {len(reachable)}, offen {len(uncovered)}")
    print("  je Quelle:        " + ", ".join(f"{k}={v}" for k, v in by_source.most_common()))
    print("  nur diese Quelle: " + ", ".join(f"{k}={v}" for k, v in exclusive.most_common()))
    print("  offen je Bereich: " + ", ".join(f"{k}={v}" for k, v in result["uncoveredByArea"].items()))
    print("  offen (Namen):    " + ", ".join(result["uncoveredNames"]))


if __name__ == "__main__":
    run()
