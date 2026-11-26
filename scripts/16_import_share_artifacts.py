"""
Script 16: Vorlagen, Report-Definitionen und Konfigurationen vom Share X:\\ lokal einlesen (NUR LESEND).

Auf dem Share wird nichts geändert. Lokal entstehen Arbeitskopien, damit die Analyse
ohne Netzlaufwerk und ohne Zugangsdaten auskommt:

  output/x/reports/Reports_Welti/*.lst|*.lbl        List-&-Label-Vorlagen des Dispo-Clients (als UTF-8)
  output/x/reports/XSReporting/<Gruppe>/<Report>/   .xsr-Definitionen und .lst-Vorlagen des Reporting-Programms
  output/x/reports/XSReportingDailyReports/...      dito für den Tagesreport-Dienst
  output/x/configs/<Programm>/...                   Konfigurationsdateien, Geheimnisse maskiert (***)
  output/analysis/xsreporting_index.json            Report -> Prozedur, Parameter, Auswahl-Controls
  output/analysis/ll_templates_index.json           Vorlage -> Tabellen und Felder
  output/analysis/apk_inventory.json                Inhalt der Android-Pakete (nur Dateiliste)

Aufruf:
  python scripts/16_import_share_artifacts.py
"""

import collections
import json
import os
import re
import sys
import zipfile
import xml.etree.ElementTree as ET

sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
from config.db_config import OUTPUT_DIR  # noqa: E402

SHARE = "X:\\"
X_OUT = os.path.join(OUTPUT_DIR, "x")
ANALYSIS = os.path.join(OUTPUT_DIR, "analysis")

CONFIG_SOURCES = {
    "XS_DISPO_v3.4-x64": "XS_DISPO_v3.4-x64",
    "XS_DISPO_v3.4_Test": "XS_DISPO_v3.4_Test",
    "XS_DISPO_v3.4-WMS-x64": "XS_DISPO_v3.4-WMS-x64",
    "XSReporting": "XSReporting",
    "XSReportingDailyReports": "XSReportingDailyReports",
    "XS2.mobileObjectsService": "XS2.mobileObjectsService",
    "XS2.SMSService": "XS2.SMSService",
    "XS_DISPO_WebService": "XS_DISPO_WebService",
    "wmsapi.welti-furrer.ch": "wmsapi.welti-furrer.ch",
    "XSBoxTracking": "XSBoxTracking",
    "TestClient": "TestClient",
    "Welti Furrer Relocation Utility": "Welti Furrer Relocation Utility",
}
CONFIG_NAMES = re.compile(r"(\.config|appsettings.*\.json|\.settings|\.ini|\.cmd|\.bat)$", re.IGNORECASE)
THIRD_PARTY = re.compile(r"^(Telerik|Syncfusion|System\.|Microsoft\.|combit|Newtonsoft|cm[A-Z]{2}|cx[A-Z]{2}|tx\d|Ptv\.)", re.IGNORECASE)

SECRET_NAME = r"(?:pass(?:word|wort)?|pwd|secret|token|api[_-]?key|apikey|licen[sc]e(?:key)?|private[_-]?key|sas|credential|authkey|accesskey|subscription[_-]?key|client[_-]?secret|\bkey\b|smtpuser|username|user id|uid)"
MASKS = [
    # Connection-String-Teile
    (re.compile(r"(?i)\b(password|pwd)\s*=\s*[^;\"'<\r\n]*"), r"\1=***"),
    (re.compile(r"(?i)\b(user id|uid)\s*=\s*[^;\"'<\r\n]*"), r"\1=***"),
    # <add key="..Secret.." value="...">
    (re.compile(r'(?i)(<add\s+(?:key|name)="[^"]*' + SECRET_NAME + r'[^"]*"\s+value=")[^"]*(")'), r"\1***\2"),
    # <setting name="..Secret.."> <value>...</value>
    (re.compile(r'(?is)(<setting\s+name="[^"]*' + SECRET_NAME + r'[^"]*"[^>]*>\s*<value>)[^<]*(</value>)'), r"\1***\2"),
    # JSON "..Secret..": "..."
    (re.compile(r'(?i)("[^"]*' + SECRET_NAME + r'[^"]*"\s*:\s*")[^"]*(")'), r"\1***\2"),
    # userName/password-Attribute (z. B. <network userName= password=>)
    (re.compile(r'(?i)\b(password|userName|user)="[^"]*"'), r'\1="***"'),
    # Elementtext wie <InstrumentationKey>...</InstrumentationKey>
    (re.compile(r"(?i)(<(\w*(?:key|password|secret|token)\w*)>)[^<]+(</\2>)"), r"\1***\3"),
    # Schlüssel in Connection-Strings (AccountKey=, SharedAccessKey=, ...)
    (re.compile(r"(?i)\b(\w*(?:accountkey|accesskey|sharedaccesssignature|sharedsecret))\s*=\s*[^;\"'<\s]+"), r"\1=***"),
]
SUSPICIOUS = re.compile(r"[A-Za-z0-9+/=_-]{40,}")


def read_text(path: str) -> str:
    with open(path, "rb") as handle:
        raw = handle.read()
    if raw[:2] in (b"\xff\xfe", b"\xfe\xff"):
        return raw.decode("utf-16", errors="replace")
    if raw[:3] == b"\xef\xbb\xbf":
        return raw[3:].decode("utf-8", errors="replace")
    try:
        return raw.decode("utf-8")
    except UnicodeDecodeError:
        return raw.decode("cp1252", errors="replace")


def write_text(path: str, text: str) -> None:
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "w", encoding="utf-8", newline="") as handle:
        handle.write(text)


def sanitize(text: str):
    count = 0
    for pattern, replacement in MASKS:
        text, n = pattern.subn(replacement, text)
        count += n
    return text, count


def import_configs() -> dict:
    stats = {}
    for label, folder in CONFIG_SOURCES.items():
        base = os.path.join(SHARE, folder)
        if not os.path.isdir(base):
            continue
        files = masked = suspicious = 0
        for current, dirs, names in os.walk(base):
            depth = os.path.relpath(current, base).count(os.sep)
            if depth >= 3:
                dirs[:] = []
            for name in names:
                if not CONFIG_NAMES.search(name) or THIRD_PARTY.match(name):
                    continue
                source = os.path.join(current, name)
                if os.path.getsize(source) > 400_000:
                    continue
                text, count = sanitize(read_text(source))
                suspicious += len(SUSPICIOUS.findall(text))
                write_text(os.path.join(X_OUT, "configs", label, os.path.relpath(source, base)), text)
                files += 1
                masked += count
        stats[label] = {"files": files, "maskedValues": masked, "longTokenLikeStringsLeft": suspicious}
    return stats


def parse_lst(text: str) -> dict:
    tables = sorted(set(re.findall(r"\[Table:([^\]]+)\]", text)))
    fields = collections.Counter(re.findall(r"\b(tbl\w+)\.(\w+)", text))
    described = re.search(r"^\s*Text=(.*)$", text, re.MULTILINE)
    modified = re.search(r"^\s*LastModified=(.*)$", text, re.MULTILINE)
    by_table = collections.defaultdict(list)
    for (table, field), _ in fields.most_common():
        by_table[table].append(field)
    return {
        "description": described.group(1).strip() if described else None,
        "lastModified": modified.group(1).strip() if modified else None,
        "rootTable": (re.search(r"^\s*RootTable=(.*)$", text, re.MULTILINE) or [None, None])[1],
        "tables": tables,
        "fieldsByTable": {table: sorted(names) for table, names in sorted(by_table.items())},
        "sumVariables": sorted(set(re.findall(r"^\s*@?(Sum\w+)=", text, re.MULTILINE)))[:60],
    }


def import_ll_templates() -> dict:
    index = {}
    base = os.path.join(SHARE, "Reports_Welti")
    for name in sorted(os.listdir(base)):
        if os.path.splitext(name)[1].lower() not in (".lst", ".lbl", ".crd"):
            continue
        source = os.path.join(base, name)
        text = read_text(source)
        write_text(os.path.join(X_OUT, "reports", "Reports_Welti", name), text)
        info = parse_lst(text)
        info["bytes"] = os.path.getsize(source)
        index[name] = info
    return index


def parse_xsr(text: str) -> dict:
    root = ET.fromstring(text)
    report = root.find("ReportTable")
    get = lambda node, tag: (node.findtext(tag) or "").strip() if node is not None else ""  # noqa: E731
    controls = []
    for control in root.findall("ControllTable"):
        entry = {
            "type": get(control, "Type"),
            "name": get(control, "Name"),
            "text": get(control, "Text"),
            "parameter": get(control, "MainProcParameterName"),
            "commandType": get(control, "CommandType"),
            "command": get(control, "CommandName"),
            "valueMember": get(control, "ValueMember"),
            "displayMember": get(control, "DisplayMember"),
        }
        if entry["type"] != "Label" or entry["parameter"]:
            controls.append(entry)
    return {
        "name": get(report, "Name"),
        "type": get(report, "Typ"),
        "mode": get(report, "Modus"),
        "device": get(report, "Device"),
        "mainProcedure": get(report, "MainProcedure"),
        "commandType": get(report, "CommandType"),
        "reportFile": get(report, "ReportFile"),
        "projectType": get(report, "ReportProjectType"),
        "changed": get(report, "Geaendert"),
        "extra": {child.tag: (child.text or "").strip() for child in (report if report is not None else []) if child.tag not in ("Name", "Typ", "Modus", "Device", "MainProcedure", "CommandType", "ReportFile", "ReportProjectType", "Geaendert", "Erstellt", "Benutzer", "Height", "Width", "Left", "Top", "ProjectPath")},
        "parameters": [c for c in controls if c["parameter"]],
        "otherControls": [c for c in controls if not c["parameter"]],
    }


def import_xsreporting() -> dict:
    index = {}
    for program in ("XSReporting", "XSReportingDailyReports"):
        base = os.path.join(SHARE, program)
        for current, _dirs, names in os.walk(base):
            for name in names:
                extension = os.path.splitext(name)[1].lower()
                if extension not in (".xsr", ".lst", ".lbl"):
                    continue
                source = os.path.join(current, name)
                relative = os.path.relpath(source, base)
                text = read_text(source)
                write_text(os.path.join(X_OUT, "reports", program, relative), text)
                key = f"{program}/{relative}".replace("\\", "/")
                if extension == ".xsr":
                    try:
                        index[key] = parse_xsr(text)
                    except ET.ParseError as error:
                        index[key] = {"error": str(error)}
                    template = os.path.splitext(source)[0] + ".lst"
                    if os.path.exists(template):
                        index[key]["template"] = parse_lst(read_text(template))
    return index


def apk_inventory() -> dict:
    result = {}
    base = os.path.join(SHARE, "Apk")
    for name in sorted(os.listdir(base)):
        if not name.lower().endswith(".apk"):
            continue
        with zipfile.ZipFile(os.path.join(base, name)) as archive:
            entries = archive.infolist()
        top = collections.Counter(entry.filename.split("/")[0] for entry in entries)
        libs = sorted({entry.filename for entry in entries if entry.filename.startswith("lib/")})
        assemblies = sorted(entry.filename for entry in entries if entry.filename.startswith("assemblies/"))
        result[name] = {
            "entries": len(entries),
            "uncompressedMB": round(sum(entry.file_size for entry in entries) / 1024 / 1024, 1),
            "topLevel": dict(top.most_common(15)),
            "dexFiles": sorted(entry.filename for entry in entries if entry.filename.endswith(".dex")),
            "nativeLibs": libs[:80],
            "assemblies": assemblies[:400],
            "framework": (
                "Xamarin/.NET (assemblies/)" if assemblies
                else "Xamarin/.NET (libmonodroid)" if any("libmonodroid" in lib or "libxamarin" in lib for lib in libs)
                else "Flutter" if any("libflutter" in lib for lib in libs)
                else "React Native" if any("libreactnative" in lib or "libhermes" in lib for lib in libs)
                else "native Android (dex)"
            ),
        }
    return result


def lz4_block_decompress(data: bytes, expected: int) -> bytes:
    """LZ4-Blockformat in reinem Python (für XALZ-komprimierte Xamarin-Assemblies)."""
    out = bytearray()
    pos, end = 0, len(data)
    while pos < end:
        token = data[pos]
        pos += 1
        literal = token >> 4
        if literal == 15:
            while True:
                extra = data[pos]
                pos += 1
                literal += extra
                if extra != 255:
                    break
        out += data[pos:pos + literal]
        pos += literal
        if pos >= end:
            break
        offset = data[pos] | (data[pos + 1] << 8)
        pos += 2
        length = token & 15
        if length == 15:
            while True:
                extra = data[pos]
                pos += 1
                length += extra
                if extra != 255:
                    break
        length += 4
        start = len(out) - offset
        for i in range(length):
            out.append(out[start + i])
    if expected and len(out) != expected:
        raise ValueError(f"LZ4: {len(out)} statt {expected} Bytes")
    return bytes(out)


def extract_apk_assemblies(names=("XSLagerApp.dll", "XSLagerApp.Android.dll")) -> dict:
    """Legt die herstellereigenen Assemblies eines APK lokal ab (output/x/apk/<Paket>/), damit ILSpy sie lesen kann."""
    result = {}
    base = os.path.join(SHARE, "Apk")
    for apk in sorted(os.listdir(base)):
        if not apk.lower().endswith(".apk"):
            continue
        target = os.path.join(X_OUT, "apk", os.path.splitext(apk)[0])
        os.makedirs(target, exist_ok=True)
        with zipfile.ZipFile(os.path.join(base, apk)) as archive:
            for name in names:
                try:
                    raw = archive.read(f"assemblies/{name}")
                except KeyError:
                    result[f"{apk}:{name}"] = "nicht enthalten"
                    continue
                state = "unkomprimiert"
                if raw[:4] == b"XALZ":
                    size = int.from_bytes(raw[8:12], "little")
                    raw = lz4_block_decompress(raw[12:], size)
                    state = "XALZ entpackt"
                with open(os.path.join(target, name), "wb") as handle:
                    handle.write(raw)
                result[f"{apk}:{name}"] = f"{state}, {len(raw)} Bytes, PE={'ja' if raw[:2] == b'MZ' else 'nein'}"
    return result


def word_field_reference() -> dict:
    """Feldnamen aus den beiden Referenzvorlagen 'alle Felder' (reine Vorlagen ohne Kundendaten)."""
    result = {}
    for name in ("Mailmerge alle Felder.dot", "Offerte alle Felder.dot"):
        path = os.path.join(SHARE, name)
        if not os.path.exists(path):
            continue
        with open(path, "rb") as handle:
            raw = handle.read()
        fields = set()
        for text in (raw.decode("utf-16-le", errors="ignore"), raw.decode("latin-1", errors="ignore")):
            fields.update(re.findall(r"MERGEFIELD\s+\"?([A-Za-z_][\w.]*)", text))
            fields.update(re.findall(r"DOCVARIABLE\s+\"?([A-Za-z_][\w.]*)", text))
        result[name] = sorted(fields)
    return result


def run() -> None:
    sys.stdout.reconfigure(encoding="utf-8", errors="replace")
    os.makedirs(ANALYSIS, exist_ok=True)

    for key, state in extract_apk_assemblies().items():
        print(f"  APK-Assembly {key}: {state}")
    words = word_field_reference()
    with open(os.path.join(ANALYSIS, "word_field_reference.json"), "w", encoding="utf-8") as handle:
        json.dump(words, handle, ensure_ascii=False, indent=1)
    for name, fields in words.items():
        print(f"  Word-Referenzvorlage {name}: {len(fields)} Felder")

    configs = import_configs()
    print("  Konfigurationen (Datei / maskierte Werte / verbliebene lange Zeichenketten):")
    for label, stats in configs.items():
        print(f"    {label:<34} {stats['files']:>3} / {stats['maskedValues']:>3} / {stats['longTokenLikeStringsLeft']:>3}")

    templates = import_ll_templates()
    with open(os.path.join(ANALYSIS, "ll_templates_index.json"), "w", encoding="utf-8") as handle:
        json.dump(templates, handle, ensure_ascii=False, indent=1)
    print(f"  List-&-Label-Vorlagen (Reports_Welti): {len(templates)}")

    reports = import_xsreporting()
    with open(os.path.join(ANALYSIS, "xsreporting_index.json"), "w", encoding="utf-8") as handle:
        json.dump(reports, handle, ensure_ascii=False, indent=1)
    procedures = collections.Counter(r.get("mainProcedure") for r in reports.values() if r.get("mainProcedure"))
    types = collections.Counter(r.get("commandType") for r in reports.values())
    print(f"  XSReporting-Definitionen: {len(reports)}; CommandType: {dict(types)}; verschiedene Hauptprozeduren: {len(procedures)}")

    apks = apk_inventory()
    with open(os.path.join(ANALYSIS, "apk_inventory.json"), "w", encoding="utf-8") as handle:
        json.dump(apks, handle, ensure_ascii=False, indent=1)
    for name, info in apks.items():
        print(f"  APK {name}: {info['entries']} Einträge, {info['uncompressedMB']} MB, {info['framework']}, dex={len(info['dexFiles'])}, assemblies={len(info['assemblies'])}")


if __name__ == "__main__":
    run()
