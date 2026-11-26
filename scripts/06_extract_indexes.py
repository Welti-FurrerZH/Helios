"""
Script 06: Index-Extraktion
Extrahiert alle Indexe mit Typen, Spalten und Statistiken.
"""

import sys
import os

sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
from scripts.db_helper import get_connection, execute_query, save_json, print_header


def extract_indexes(conn):
    """Extrahiert alle Indexe mit Details."""
    print("  Extrahiere Indexe...")
    query = """
    SELECT 
        SCHEMA_NAME(t.schema_id) AS [schema],
        t.name AS [table_name],
        i.name AS [index_name],
        i.type_desc AS [index_type],
        i.is_unique AS [is_unique],
        i.is_primary_key AS [is_primary_key],
        i.is_unique_constraint AS [is_unique_constraint],
        i.is_disabled AS [is_disabled],
        i.fill_factor AS [fill_factor],
        i.has_filter AS [has_filter],
        i.filter_definition AS [filter_definition],
        (SELECT COUNT(*) FROM sys.index_columns ic2 
         WHERE ic2.object_id = i.object_id AND ic2.index_id = i.index_id 
         AND ic2.is_included_column = 0) AS [key_column_count],
        (SELECT COUNT(*) FROM sys.index_columns ic2 
         WHERE ic2.object_id = i.object_id AND ic2.index_id = i.index_id 
         AND ic2.is_included_column = 1) AS [included_column_count]
    FROM sys.indexes i
    INNER JOIN sys.tables t ON i.object_id = t.object_id
    WHERE i.name IS NOT NULL
    ORDER BY SCHEMA_NAME(t.schema_id), t.name, i.name
    """
    return execute_query(conn, query)


def extract_index_columns(conn):
    """Extrahiert die Spalten aller Indexe."""
    print("  Extrahiere Index-Spalten...")
    query = """
    SELECT 
        SCHEMA_NAME(t.schema_id) AS [schema],
        t.name AS [table_name],
        i.name AS [index_name],
        c.name AS [column_name],
        ic.key_ordinal AS [key_ordinal],
        ic.is_included_column AS [is_included],
        ic.is_descending_key AS [is_descending]
    FROM sys.index_columns ic
    INNER JOIN sys.indexes i ON ic.object_id = i.object_id AND ic.index_id = i.index_id
    INNER JOIN sys.tables t ON i.object_id = t.object_id
    INNER JOIN sys.columns c ON ic.object_id = c.object_id AND ic.column_id = c.column_id
    WHERE i.name IS NOT NULL
    ORDER BY SCHEMA_NAME(t.schema_id), t.name, i.name, ic.is_included_column, ic.key_ordinal
    """
    return execute_query(conn, query)


def extract_index_usage_stats(conn):
    """Extrahiert Index-Nutzungsstatistiken (falls verfügbar)."""
    print("  Extrahiere Index-Nutzungsstatistiken...")
    query = """
    SELECT 
        SCHEMA_NAME(t.schema_id) AS [schema],
        t.name AS [table_name],
        i.name AS [index_name],
        i.type_desc AS [index_type],
        ius.user_seeks AS [user_seeks],
        ius.user_scans AS [user_scans],
        ius.user_lookups AS [user_lookups],
        ius.user_updates AS [user_updates],
        ius.last_user_seek AS [last_user_seek],
        ius.last_user_scan AS [last_user_scan],
        ius.last_user_lookup AS [last_user_lookup],
        ius.last_user_update AS [last_user_update]
    FROM sys.indexes i
    INNER JOIN sys.tables t ON i.object_id = t.object_id
    LEFT JOIN sys.dm_db_index_usage_stats ius 
        ON i.object_id = ius.object_id AND i.index_id = ius.index_id
        AND ius.database_id = DB_ID()
    WHERE i.name IS NOT NULL
    ORDER BY SCHEMA_NAME(t.schema_id), t.name, i.name
    """
    try:
        return execute_query(conn, query)
    except Exception as e:
        print(f"  WARNUNG: Index-Statistiken nicht verfügbar: {e}")
        return []


def extract_index_size_stats(conn):
    """Extrahiert Index-Grössen."""
    print("  Extrahiere Index-Grössen...")
    query = """
    SELECT 
        SCHEMA_NAME(t.schema_id) AS [schema],
        t.name AS [table_name],
        i.name AS [index_name],
        i.type_desc AS [index_type],
        CAST(ROUND(((SUM(ps.used_page_count) * 8) / 1024.00), 2) AS DECIMAL(18,2)) AS [size_mb],
        SUM(ps.row_count) AS [row_count]
    FROM sys.indexes i
    INNER JOIN sys.tables t ON i.object_id = t.object_id
    INNER JOIN sys.dm_db_partition_stats ps ON i.object_id = ps.object_id AND i.index_id = ps.index_id
    WHERE i.name IS NOT NULL
    GROUP BY SCHEMA_NAME(t.schema_id), t.name, i.name, i.type_desc
    ORDER BY SCHEMA_NAME(t.schema_id), t.name, i.name
    """
    try:
        return execute_query(conn, query)
    except Exception as e:
        print(f"  WARNUNG: Index-Grössen nicht verfügbar: {e}")
        return []


def run():
    """Hauptfunktion: Extrahiert alle Indexe."""
    print_header("PHASE 4: INDEX-EXTRAKTION")

    conn = get_connection()

    try:
        # Indexe
        indexes = extract_indexes(conn)
        save_json(indexes, "indexes.json")

        # Index-Spalten
        idx_cols = extract_index_columns(conn)
        save_json(idx_cols, "index_columns.json")

        # Nutzungsstatistiken
        usage_stats = extract_index_usage_stats(conn)
        save_json(usage_stats, "index_usage_stats.json")

        # Grössen
        size_stats = extract_index_size_stats(conn)
        save_json(size_stats, "index_size_stats.json")

        print()
        print(f"  Zusammenfassung:")
        print(f"    Indexe gesamt:      {len(indexes)}")
        clustered = sum(1 for i in indexes if "CLUSTERED" in str(i.get("index_type", "")) and "NON" not in str(i.get("index_type", "")))
        nonclustered = sum(1 for i in indexes if "NONCLUSTERED" in str(i.get("index_type", "")))
        unique = sum(1 for i in indexes if i.get("is_unique"))
        pk = sum(1 for i in indexes if i.get("is_primary_key"))
        filtered = sum(1 for i in indexes if i.get("has_filter"))
        print(f"    Clustered:          {clustered}")
        print(f"    Non-Clustered:      {nonclustered}")
        print(f"    Unique:             {unique}")
        print(f"    Primary Key:        {pk}")
        print(f"    Filtered:           {filtered}")

    finally:
        conn.close()
        print("\n  Verbindung geschlossen.")


if __name__ == "__main__":
    run()
