"""
Script 04: Functions Extraktion
Extrahiert alle User-Defined Functions mit Code, Parametern und Metadaten.
"""

import sys
import os

sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
from scripts.db_helper import get_connection, execute_query, save_json, print_header


def extract_functions(conn):
    """Extrahiert alle User-Defined Functions."""
    print("  Extrahiere Functions...")
    query = """
    SELECT
        SCHEMA_NAME(o.schema_id) AS [schema],
        o.name AS [function_name],
        o.type AS [type_code],
        o.type_desc AS [type_desc],
        CASE o.type
            WHEN 'FN' THEN 'Scalar Function'
            WHEN 'IF' THEN 'Inline Table-Valued Function'
            WHEN 'TF' THEN 'Table-Valued Function'
            WHEN 'AF' THEN 'Aggregate Function (CLR)'
            WHEN 'FS' THEN 'Scalar Function (CLR)'
            WHEN 'FT' THEN 'Table-Valued Function (CLR)'
            ELSE o.type_desc
        END AS [function_type],
        o.create_date AS [created],
        o.modify_date AS [modified],
        sm.definition AS [definition],
        CASE WHEN sm.definition IS NULL THEN 1 ELSE 0 END AS [is_encrypted],
        ISNULL(sm.is_schema_bound, 0) AS [is_schema_bound]
    FROM sys.objects o
    LEFT JOIN sys.sql_modules sm ON o.object_id = sm.object_id
    WHERE o.type IN ('FN', 'IF', 'TF', 'AF', 'FS', 'FT')
    ORDER BY SCHEMA_NAME(o.schema_id), o.name
    """
    return execute_query(conn, query)


def extract_function_parameters(conn):
    """Extrahiert alle Parameter der Functions."""
    print("  Extrahiere Function-Parameter...")
    query = """
    SELECT 
        SCHEMA_NAME(o.schema_id) AS [schema],
        o.name AS [function_name],
        p.name AS [parameter_name],
        p.parameter_id AS [ordinal_position],
        TYPE_NAME(p.user_type_id) AS [data_type],
        p.max_length AS [max_length],
        p.precision AS [precision],
        p.scale AS [scale],
        p.is_output AS [is_output],
        p.has_default_value AS [has_default],
        p.default_value AS [default_value]
    FROM sys.objects o
    INNER JOIN sys.parameters p ON o.object_id = p.object_id
    WHERE o.type IN ('FN', 'IF', 'TF', 'AF', 'FS', 'FT')
    ORDER BY SCHEMA_NAME(o.schema_id), o.name, p.parameter_id
    """
    return execute_query(conn, query)


def extract_function_return_types(conn):
    """Extrahiert die Rückgabetypen der Scalar Functions."""
    print("  Extrahiere Function-Rückgabetypen...")
    query = """
    SELECT 
        SCHEMA_NAME(o.schema_id) AS [schema],
        o.name AS [function_name],
        o.type AS [type_code],
        p.name AS [return_parameter],
        TYPE_NAME(p.user_type_id) AS [return_type],
        p.max_length AS [max_length],
        p.precision AS [precision],
        p.scale AS [scale]
    FROM sys.objects o
    INNER JOIN sys.parameters p ON o.object_id = p.object_id
    WHERE o.type IN ('FN', 'FS')
    AND p.parameter_id = 0  -- Return value
    ORDER BY SCHEMA_NAME(o.schema_id), o.name
    """
    return execute_query(conn, query)


def run():
    """Hauptfunktion: Extrahiert alle Functions."""
    print_header("PHASE 3c: FUNCTIONS EXTRAKTION")

    conn = get_connection()

    try:
        # Functions
        functions = extract_functions(conn)
        save_json(functions, "functions.json")

        # Function-Parameter
        func_params = extract_function_parameters(conn)
        save_json(func_params, "function_parameters.json")

        # Rückgabetypen
        return_types = extract_function_return_types(conn)
        save_json(return_types, "function_return_types.json")

        # Zusammengeführte Daten
        param_map = {}
        for param in func_params:
            key = (param["schema"], param["function_name"])
            if key not in param_map:
                param_map[key] = []
            param_map[key].append(param)

        return_map = {}
        for rt in return_types:
            key = (rt["schema"], rt["function_name"])
            return_map[key] = rt

        functions_combined = []
        for func in functions:
            key = (func["schema"], func["function_name"])
            functions_combined.append({
                **func,
                "parameters": param_map.get(key, []),
                "return_type_info": return_map.get(key, None)
            })

        save_json(functions_combined, "functions_combined.json")

        print()
        print(f"  Zusammenfassung:")
        scalar = sum(1 for f in functions if f.get("type_code") == "FN")
        inline_tvf = sum(1 for f in functions if f.get("type_code") == "IF")
        tvf = sum(1 for f in functions if f.get("type_code") == "TF")
        print(f"    Functions gesamt:          {len(functions)}")
        print(f"    Scalar Functions (FN):     {scalar}")
        print(f"    Inline Table-Valued (IF):  {inline_tvf}")
        print(f"    Table-Valued (TF):         {tvf}")
        print(f"    Parameter gesamt:          {len(func_params)}")

    finally:
        conn.close()
        print("\n  Verbindung geschlossen.")


if __name__ == "__main__":
    run()
