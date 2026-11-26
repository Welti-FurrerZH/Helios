"""
Script 03: Views Extraktion
Extrahiert alle Views mit Code und Metadaten.
"""

import sys
import os

sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
from scripts.db_helper import get_connection, execute_query, save_json, print_header


def extract_views(conn):
    """Extrahiert alle Views mit Code und Metadaten."""
    print("  Extrahiere Views...")
    query = """
    SELECT
        SCHEMA_NAME(v.schema_id) AS [schema],
        v.name AS [view_name],
        v.create_date AS [created],
        v.modify_date AS [modified],
        sm.definition AS [definition],
        ISNULL(sm.is_schema_bound, 0) AS [is_schema_bound],
        CASE WHEN sm.definition IS NULL THEN 1 ELSE 0 END AS [is_encrypted],
        (SELECT COUNT(*) FROM sys.columns c WHERE c.object_id = v.object_id) AS [column_count]
    FROM sys.views v
    LEFT JOIN sys.sql_modules sm ON v.object_id = sm.object_id
    ORDER BY SCHEMA_NAME(v.schema_id), v.name
    """
    return execute_query(conn, query)


def extract_view_columns(conn):
    """Extrahiert die Spalten aller Views."""
    print("  Extrahiere View-Spalten...")
    query = """
    SELECT 
        SCHEMA_NAME(v.schema_id) AS [schema],
        v.name AS [view_name],
        c.name AS [column_name],
        c.column_id AS [ordinal_position],
        TYPE_NAME(c.user_type_id) AS [data_type],
        c.max_length AS [max_length],
        c.precision AS [precision],
        c.scale AS [scale],
        c.is_nullable AS [is_nullable]
    FROM sys.views v
    INNER JOIN sys.columns c ON v.object_id = c.object_id
    ORDER BY SCHEMA_NAME(v.schema_id), v.name, c.column_id
    """
    return execute_query(conn, query)


def extract_view_dependencies(conn):
    """Extrahiert die Abhängigkeiten der Views (welche Tabellen/Views referenziert werden)."""
    print("  Extrahiere View-Abhängigkeiten...")
    query = """
    SELECT 
        SCHEMA_NAME(v.schema_id) AS [schema],
        v.name AS [view_name],
        COALESCE(SCHEMA_NAME(dep_obj.schema_id), dep.referenced_schema_name) AS [referenced_schema],
        dep.referenced_entity_name AS [referenced_object],
        dep_obj.type_desc AS [referenced_type]
    FROM sys.views v
    CROSS APPLY sys.dm_sql_referenced_entities(SCHEMA_NAME(v.schema_id) + '.' + v.name, 'OBJECT') dep
    LEFT JOIN sys.objects dep_obj ON dep.referenced_id = dep_obj.object_id
    WHERE dep.referenced_entity_name IS NOT NULL
    ORDER BY SCHEMA_NAME(v.schema_id), v.name, dep.referenced_entity_name
    """
    try:
        return execute_query(conn, query)
    except Exception as e:
        print(f"  WARNUNG: View-Abhängigkeiten konnten nicht vollständig extrahiert werden: {e}")
        # Fallback: einfachere Query
        query_fallback = """
        SELECT DISTINCT
            SCHEMA_NAME(v.schema_id) AS [schema],
            v.name AS [view_name],
            OBJECT_SCHEMA_NAME(d.referenced_major_id) AS [referenced_schema],
            OBJECT_NAME(d.referenced_major_id) AS [referenced_object],
            o.type_desc AS [referenced_type]
        FROM sys.views v
        INNER JOIN sys.sql_dependencies d ON v.object_id = d.object_id
        LEFT JOIN sys.objects o ON d.referenced_major_id = o.object_id
        WHERE d.referenced_major_id IS NOT NULL
        ORDER BY SCHEMA_NAME(v.schema_id), v.name
        """
        try:
            return execute_query(conn, query_fallback)
        except Exception as e2:
            print(f"  WARNUNG: Auch Fallback fehlgeschlagen: {e2}")
            return []


def run():
    """Hauptfunktion: Extrahiert alle Views."""
    print_header("PHASE 3b: VIEWS EXTRAKTION")

    conn = get_connection()

    try:
        # Views
        views = extract_views(conn)
        save_json(views, "views.json")

        # View-Spalten
        view_cols = extract_view_columns(conn)
        save_json(view_cols, "view_columns.json")

        # View-Abhängigkeiten
        view_deps = extract_view_dependencies(conn)
        save_json(view_deps, "view_dependencies.json")

        print()
        print(f"  Zusammenfassung:")
        print(f"    Views:              {len(views)}")
        print(f"    View-Spalten:       {len(view_cols)}")
        print(f"    View-Abhängigkeiten:{len(view_deps)}")
        encrypted = sum(1 for v in views if v.get("is_encrypted"))
        print(f"    Verschlüsselt:      {encrypted}")

    finally:
        conn.close()
        print("\n  Verbindung geschlossen.")


if __name__ == "__main__":
    run()
