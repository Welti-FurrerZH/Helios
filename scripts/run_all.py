"""
Master-Script: Führt alle Analyse-Schritte nacheinander aus.

Verwendung:
    python scripts/run_all.py

Voraussetzungen:
    1. Python 3.8+ installiert
    2. pyodbc installiert (pip install pyodbc)
    3. ODBC Driver 17 for SQL Server installiert
    4. Passwort in config/db_config.py eingetragen
"""

import sys
import os
import time

# Projekt-Root zum Pfad hinzufügen
sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__))))


def run_step(step_name, module_name):
    """Führt einen Analyse-Schritt aus und misst die Zeit."""
    print(f"\n{'#' * 70}")
    print(f"# STARTE: {step_name}")
    print(f"{'#' * 70}")

    start = time.time()
    try:
        # importlib verwenden um Submodule korrekt zu laden
        import importlib
        module = importlib.import_module(module_name)
        module.run()
        elapsed = time.time() - start
        print(f"\n  ✅ {step_name} abgeschlossen in {elapsed:.1f}s")
        return True
    except Exception as e:
        elapsed = time.time() - start
        print(f"\n  ❌ FEHLER bei {step_name} nach {elapsed:.1f}s:")
        print(f"     {type(e).__name__}: {e}")
        import traceback
        traceback.print_exc()
        return False


def main():
    """Hauptfunktion: Führt alle Schritte aus."""
    print()
    print("=" * 70)
    print("  HELIOS ERP DATENBANK-ANALYSE")
    print("  XS_ERP_V250_Welti_Test")
    print("=" * 70)
    print()

    # Prüfe ob Passwort gesetzt ist
    try:
        from config.db_config import DB_PASSWORD
        if not DB_PASSWORD:
            print("  ❌ FEHLER: Kein Passwort gesetzt!")
            print("  Bitte tragen Sie Ihr Passwort in config/db_config.py ein.")
            print("  Zeile: DB_PASSWORD = \"\"  <-- Hier Passwort eintragen")
            sys.exit(1)
    except ImportError as e:
        print(f"  ❌ FEHLER beim Import der Konfiguration: {e}")
        sys.exit(1)

    total_start = time.time()
    results = []

    # Phase 2: Schema-Extraktion (benötigt DB-Verbindung)
    steps_db = [
        ("Phase 2: Schema-Extraktion", "scripts.01_extract_schema"),
        ("Phase 3a: Stored Procedures", "scripts.02_extract_procedures"),
        ("Phase 3b: Views", "scripts.03_extract_views"),
        ("Phase 3c: Functions", "scripts.04_extract_functions"),
        ("Phase 3d: Triggers", "scripts.05_extract_triggers"),
        ("Phase 4: Indexe", "scripts.06_extract_indexes"),
    ]

    # Phase 5-7: Analyse (benötigt Rohdaten, teilweise DB)
    steps_analysis = [
        ("Phase 5: Beziehungsanalyse & ER-Diagramm", "scripts.07_analyze_relationships"),
        ("Phase 6: Datenfluss-Analyse", "scripts.08_analyze_dataflow"),
        ("Phase 7: Business-Logik-Analyse", "scripts.09_analyze_sp_logic"),
    ]

    # Phase 8: Bericht (benötigt alle Analysedaten)
    steps_report = [
        ("Phase 8: Gesamtbericht", "scripts.10_generate_report"),
    ]

    all_steps = steps_db + steps_analysis + steps_report

    for step_name, module_name in all_steps:
        success = run_step(step_name, module_name)
        results.append((step_name, success))

        if not success and module_name in [s[1] for s in steps_db]:
            print(f"\n  ⚠️  DB-Extraktionsschritt fehlgeschlagen.")
            print(f"  Nachfolgende Schritte könnten ebenfalls fehlschlagen.")
            # Weiter machen, damit so viel wie möglich analysiert wird

    # Zusammenfassung
    total_elapsed = time.time() - total_start
    print()
    print("=" * 70)
    print("  ZUSAMMENFASSUNG")
    print("=" * 70)
    print()

    success_count = sum(1 for _, s in results if s)
    fail_count = sum(1 for _, s in results if not s)

    for step_name, success in results:
        status = "✅" if success else "❌"
        print(f"  {status} {step_name}")

    print()
    print(f"  Ergebnis: {success_count}/{len(results)} Schritte erfolgreich")
    print(f"  Gesamtdauer: {total_elapsed:.1f}s")
    print()

    if success_count == len(results):
        print("  🎉 Analyse vollständig abgeschlossen!")
        print("  📄 Bericht: output/report/helios_erp_report.md")
        print("  📊 Diagramme: output/diagrams/")
        print("  📦 Rohdaten: output/raw/")
    else:
        print(f"  ⚠️  {fail_count} Schritt(e) fehlgeschlagen.")
        print("  Prüfen Sie die Fehlermeldungen oben.")

    print()


if __name__ == "__main__":
    main()
