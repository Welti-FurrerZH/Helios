"""
Script 02: Stored Procedures Extraktion
Extrahiert alle Stored Procedures mit Code, Parametern und Metadaten.
"""

import sys
import os

sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
from scripts.db_helper import get_connection, execute_query, save_json, print_header


def extract_procedures_list(conn):
    """Extrahiert die Liste aller Stored Procedures."""
    print("  Extrahiere Stored Procedures Liste...")
    query = """
    SELECT
        SCHEMA_NAME(p.schema_id) AS [schema],
        p.name AS [procedure_name],
        p.create_date AS [created],
        p.modify_date AS [modified],
        p.type_desc AS [type],
        CASE WHEN OBJECT_DEFINITION(p.object_id) IS NULL THEN 1 ELSE 0 END AS [is_encrypted]
    FROM sys.procedures p
    ORDER BY SCHEMA_NAME(p.schema_id), p.name
    """
    return execute_query(conn, query)


def extract_procedure_code(conn):
    """Extrahiert den vollständigen Code aller Stored Procedures."""
    print("  Extrahiere Stored Procedures Code...")
    query = """
    SELECT 
        SCHEMA_NAME(p.schema_id) AS [schema],
        p.name AS [procedure_name],
        OBJECT_DEFINITION(p.object_id) AS [definition]
    FROM sys.procedures p
    WHERE OBJECT_DEFINITION(p.object_id) IS NOT NULL
    ORDER BY SCHEMA_NAME(p.schema_id), p.name
    """
    return execute_query(conn, query)


def extract_procedure_parameters(conn):
    """Extrahiert alle Parameter der Stored Procedures."""
    print("  Extrahiere Stored Procedures Parameter...")
    query = """
    SELECT 
        SPECIFIC_SCHEMA AS [schema],
        SPECIFIC_NAME AS [procedure_name],
        PARAMETER_NAME AS [parameter_name],
        ORDINAL_POSITION AS [ordinal_position],
        PARAMETER_MODE AS [parameter_mode],
        DATA_TYPE AS [data_type],
        CHARACTER_MAXIMUM_LENGTH AS [max_length],
        NUMERIC_PRECISION AS [numeric_precision],
        NUMERIC_SCALE AS [numeric_scale],
        PARAMETER_NAME AS [has_default]
    FROM INFORMATION_SCHEMA.PARAMETERS
    WHERE SPECIFIC_NAME IN (SELECT name FROM sys.procedures)
    ORDER BY SPECIFIC_SCHEMA, SPECIFIC_NAME, ORDINAL_POSITION
    """
    return execute_query(conn, query)


def run():
    """Hauptfunktion: Extrahiert alle Stored Procedures."""
    print_header("PHASE 3a: STORED PROCEDURES EXTRAKTION")

    conn = get_connection()

    try:
        # SP-Liste
        sp_list = extract_procedures_list(conn)
        save_json(sp_list, "stored_procedures_list.json")

        # SP-Code
        sp_code = extract_procedure_code(conn)
        save_json(sp_code, "stored_procedures_code.json")

        # SP-Parameter
        sp_params = extract_procedure_parameters(conn)
        save_json(sp_params, "stored_procedures_params.json")

        # Zusammengeführte Daten
        sp_combined = []
        code_map = {(sp["schema"], sp["procedure_name"]): sp.get("definition", "") for sp in sp_code}
        param_map = {}
        for param in sp_params:
            key = (param["schema"], param["procedure_name"])
            if key not in param_map:
                param_map[key] = []
            param_map[key].append(param)

        for sp in sp_list:
            key = (sp["schema"], sp["procedure_name"])
            sp_combined.append({
                **sp,
                "definition": code_map.get(key, None),
                "parameters": param_map.get(key, [])
            })

        save_json(sp_combined, "stored_procedures.json")

        print()
        print(f"  Zusammenfassung:")
        print(f"    Stored Procedures:  {len(sp_list)}")
        print(f"    Davon mit Code:     {len(sp_code)}")
        encrypted = sum(1 for sp in sp_list if sp.get("is_encrypted"))
        print(f"    Verschlüsselt:      {encrypted}")
        print(f"    Parameter gesamt:   {len(sp_params)}")

    finally:
        conn.close()
        print("\n  Verbindung geschlossen.")


if __name__ == "__main__":
    run()
