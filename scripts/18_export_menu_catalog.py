"""
Erzeugt den Menükatalog des Nachbaus aus dem Hauptmenü des Originals.

Quelle:  output/sys/<SYS-DB>/contexts/Dispo.resolved.xml (MenuStrip mnuMain)
         output/sys/<SYS-DB>/context_index.json (GUID -> Context-Name)
Ziel:    helios-erp-v2/src/Modules/Helios.Modules.SystemAdmin/
         Helios.Modules.SystemAdmin.Application/Navigation/menu.json

Übernommen werden die Menüs mit Masken (Stammdaten, Geschäft, Extra, Hilfe). Die Menüs
Datei, Bearbeiten, Ansicht und Fenster steuern im Original das Windows-Fenster und haben
im Web keine Entsprechung.

Liest nur lokale Dateien; kein Datenbankzugriff.

ACHTUNG: Seit 25.11.2026 wird menu.json von Hand nachgeführt (ohne «Anhänge verwalten»,
Reg. D-033; neu «Drucklayout» unter Offerte Einstellungen, Reg. A-073). Ein neuer Lauf
überschreibt das; danach beides von Hand wieder eintragen.

Aufruf:  python scripts/18_export_menu_catalog.py [--sys XS_SYS_V250_Welti]
"""

import argparse
import json
import os
import re
import sys
import xml.etree.ElementTree as ET

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
TARGET = os.path.join(
    ROOT, "helios-erp-v2", "src", "Modules", "Helios.Modules.SystemAdmin",
    "Helios.Modules.SystemAdmin.Application", "Navigation", "menu.json")

# Menüs ohne Masken (Fenstermechanik des Windows-Clients).
SKIPPED_MENUS = {"mnuFile", "mnuEdit", "mnuView", "mnuWindow"}

EVENT = re.compile(r"'Click'\s+'(?P<action>\w+)'\s+\{'(?P<guid>[0-9a-fA-F-]{36})'\}")


def clean(text: str) -> str:
    """Entfernt die Kennzeichnung der Zugriffstaste (&)."""
    return (text or "").replace("&", "").strip()


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--sys", default="XS_SYS_V250_Welti", help="Name der SYS-Datenbank unter output/sys")
    args = parser.parse_args()
    sys.stdout.reconfigure(encoding="utf-8", errors="replace")

    base = os.path.join(ROOT, "output", "sys", args.sys)
    with open(os.path.join(base, "context_index.json"), encoding="utf-8") as handle:
        contexts = {entry["guid"].lower(): entry for entry in json.load(handle)}

    tree = ET.parse(os.path.join(base, "contexts", "Dispo.resolved.xml"))
    menu_strip = next(node for node in tree.iter("MenuStrip") if node.get("name") == "mnuMain")
    version = tree.getroot().get("version", "")

    screens: dict[str, dict] = {}

    def convert(item: ET.Element) -> dict | None:
        if item.tag == "MenuSeparator":
            return {"separator": True}
        if item.tag != "MenuItem":
            return None

        title = clean(item.get("text"))
        children = [node for node in (convert(child) for child in item) if node]
        match = EVENT.search(item.get("events") or "")

        if match:
            guid = match.group("guid").lower()
            context = contexts.get(guid)
            key = context["context"] if context else item.get("name", "")[3:]
            if key in screens and screens[key]["legacyContextId"] != guid:
                raise SystemExit(f"Schlüssel {key} ist nicht eindeutig.")
            screens[key] = {
                "key": key,
                "title": title,
                "legacyContextId": guid,
                "legacyMenuItem": item.get("name"),
                "legacyAction": match.group("action"),
            }
            return {"title": title, "screen": key}

        if children:
            # Trennlinien am Rand und doppelte Trennlinien entfernen.
            while children and children[0].get("separator"):
                children.pop(0)
            while children and children[-1].get("separator"):
                children.pop()
            return {"title": title, "children": children}

        return None

    menu = []
    for top in menu_strip:
        if top.tag == "MenuItem" and top.get("name") not in SKIPPED_MENUS:
            node = convert(top)
            if node:
                menu.append(node)

    catalog = {
        "source": f"Context Dispo {version} aus {args.sys}",
        "menu": menu,
        "screens": sorted(screens.values(), key=lambda screen: screen["key"].lower()),
    }

    os.makedirs(os.path.dirname(TARGET), exist_ok=True)
    with open(TARGET, "w", encoding="utf-8", newline="\n") as handle:
        json.dump(catalog, handle, ensure_ascii=False, indent=2)
        handle.write("\n")

    by_action: dict[str, int] = {}
    for screen in screens.values():
        by_action[screen["legacyAction"]] = by_action.get(screen["legacyAction"], 0) + 1
    print(f"  {len(screens)} Menüpunkte mit Maske ({by_action}), {len(menu)} Hauptmenüs -> {os.path.relpath(TARGET, ROOT)}")
    unknown = [screen["key"] for screen in screens.values() if screen["legacyContextId"] not in contexts]
    if unknown:
        print(f"  Ohne Eintrag im Context-Index: {', '.join(unknown)}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
