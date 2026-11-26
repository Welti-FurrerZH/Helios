"""
Script 01: Datenbank-Schema-Extraktion
Extrahiert Tabellen, Spalten, Datentypen, Primary Keys, Foreign Keys, Constraints.
"""

import sys
import os

sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
from scripts.db_helper import get_connection, execute_query, save_json, print_header


def extract_tables(conn):
    """Extrahiert alle Tabellen mit Metadaten."""
    print("  Extrahiere Tabellen...")
    query = """
    SELECT 
        t.TABLE_SCHEMA AS [schema],
        t.TABLE_NAME AS [table_name],
        t.TABLE_TYPE AS [table_type],
        p.rows AS [row_count],
        CAST(ROUND(((SUM(a.total_pages) * 8) / 1024.00), 2) AS DECIMAL(18,2)) AS [size_mb],
        CAST(ROUND(((SUM(a.used_pages) * 8) / 1024.00), 2) AS DECIMAL(18,2)) AS [used_mb],
        (SELECT COUNT(*) FROM INFORMATION_SCHEMA.COLUMNS c 
         WHERE c.TABLE_SCHEMA = t.TABLE_SCHEMA AND c.TABLE_NAME = t.TABLE_NAME) AS [column_count]
    FROM INFORMATION_SCHEMA.TABLES t
    LEFT JOIN sys.tables st ON st.name = t.TABLE_NAME 
        AND SCHEMA_NAME(st.schema_id) = t.TABLE_SCHEMA
    LEFT JOIN sys.indexes i ON st.object_id = i.object_id AND i.index_id <= 1
    LEFT JOIN sys.partitions p ON i.object_id = p.object_id AND i.index_id = p.index_id
    LEFT JOIN sys.allocation_units a ON p.partition_id = a.container_id
    WHERE t.TABLE_TYPE = 'BASE TABLE'
    GROUP BY t.TABLE_SCHEMA, t.TABLE_NAME, t.TABLE_TYPE, p.rows
    ORDER BY t.TABLE_SCHEMA, t.TABLE_NAME
    """
    return execute_query(conn, query)


def extract_columns(conn):
    """Extrahiert alle Spalten mit Datentypen und Eigenschaften."""
    print("  Extrahiere Spalten...")
    query = """
    SELECT 
        c.TABLE_SCHEMA AS [schema],
        c.TABLE_NAME AS [table_name],
        c.COLUMN_NAME AS [column_name],
        c.ORDINAL_POSITION AS [ordinal_position],
        c.DATA_TYPE AS [data_type],
        c.CHARACTER_MAXIMUM_LENGTH AS [max_length],
        c.NUMERIC_PRECISION AS [numeric_precision],
        c.NUMERIC_SCALE AS [numeric_scale],
        c.IS_NULLABLE AS [is_nullable],
        c.COLUMN_DEFAULT AS [column_default],
        COLUMNPROPERTY(OBJECT_ID(c.TABLE_SCHEMA + '.' + c.TABLE_NAME), c.COLUMN_NAME, 'IsIdentity') AS [is_identity],
        COLUMNPROPERTY(OBJECT_ID(c.TABLE_SCHEMA + '.' + c.TABLE_NAME), c.COLUMN_NAME, 'IsComputed') AS [is_computed],
        (SELECT ep.value FROM sys.extended_properties ep 
         INNER JOIN sys.columns sc ON ep.major_id = sc.object_id AND ep.minor_id = sc.column_id
         WHERE ep.name = 'MS_Description' 
         AND sc.object_id = OBJECT_ID(c.TABLE_SCHEMA + '.' + c.TABLE_NAME)
         AND sc.name = c.COLUMN_NAME) AS [description]
    FROM INFORMATION_SCHEMA.COLUMNS c
    INNER JOIN INFORMATION_SCHEMA.TABLES t 
        ON c.TABLE_SCHEMA = t.TABLE_SCHEMA AND c.TABLE_NAME = t.TABLE_NAME
    WHERE t.TABLE_TYPE = 'BASE TABLE'
    ORDER BY c.TABLE_SCHEMA, c.TABLE_NAME, c.ORDINAL_POSITION
    """
    return execute_query(conn, query)


def extract_primary_keys(conn):
    """Extrahiert alle Primary Keys."""
    print("  Extrahiere Primary Keys...")
    query = """
    SELECT 
        SCHEMA_NAME(t.schema_id) AS [schema],
        t.name AS [table_name],
        kc.name AS [constraint_name],
        c.name AS [column_name],
        ic.key_ordinal AS [key_ordinal],
        i.type_desc AS [index_type]
    FROM sys.key_constraints kc
    INNER JOIN sys.tables t ON kc.parent_object_id = t.object_id
    INNER JOIN sys.index_columns ic ON kc.parent_object_id = ic.object_id 
        AND kc.unique_index_id = ic.index_id
    INNER JOIN sys.columns c ON ic.object_id = c.object_id AND ic.column_id = c.column_id
    INNER JOIN sys.indexes i ON kc.parent_object_id = i.object_id AND kc.unique_index_id = i.index_id
    WHERE kc.type = 'PK'
    ORDER BY SCHEMA_NAME(t.schema_id), t.name, ic.key_ordinal
    """
    return execute_query(conn, query)


def extract_foreign_keys(conn):
    """Extrahiert alle Foreign Keys mit Referenzen."""
    print("  Extrahiere Foreign Keys...")
    query = """
    SELECT 
        SCHEMA_NAME(fk.schema_id) AS [schema],
        OBJECT_NAME(fk.parent_object_id) AS [table_name],
        fk.name AS [constraint_name],
        COL_NAME(fkc.parent_object_id, fkc.parent_column_id) AS [column_name],
        SCHEMA_NAME(rt.schema_id) AS [referenced_schema],
        OBJECT_NAME(fkc.referenced_object_id) AS [referenced_table],
        COL_NAME(fkc.referenced_object_id, fkc.referenced_column_id) AS [referenced_column],
        fk.delete_referential_action_desc AS [on_delete],
        fk.update_referential_action_desc AS [on_update],
        fk.is_disabled AS [is_disabled],
        fkc.constraint_column_id AS [key_ordinal]
    FROM sys.foreign_keys fk
    INNER JOIN sys.foreign_key_columns fkc ON fk.object_id = fkc.constraint_object_id
    INNER JOIN sys.tables rt ON fkc.referenced_object_id = rt.object_id
    ORDER BY SCHEMA_NAME(fk.schema_id), OBJECT_NAME(fk.parent_object_id), fk.name, fkc.constraint_column_id
    """
    return execute_query(conn, query)


def extract_check_constraints(conn):
    """Extrahiert alle Check Constraints."""
    print("  Extrahiere Check Constraints...")
    query = """
    SELECT 
        SCHEMA_NAME(t.schema_id) AS [schema],
        t.name AS [table_name],
        cc.name AS [constraint_name],
        cc.definition AS [definition],
        cc.is_disabled AS [is_disabled],
        COL_NAME(cc.parent_object_id, cc.parent_column_id) AS [column_name]
    FROM sys.check_constraints cc
    INNER JOIN sys.tables t ON cc.parent_object_id = t.object_id
    ORDER BY SCHEMA_NAME(t.schema_id), t.name, cc.name
    """
    return execute_query(conn, query)


def extract_default_constraints(conn):
    """Extrahiert alle Default Constraints."""
    print("  Extrahiere Default Constraints...")
    query = """
    SELECT 
        SCHEMA_NAME(t.schema_id) AS [schema],
        t.name AS [table_name],
        dc.name AS [constraint_name],
        dc.definition AS [definition],
        COL_NAME(dc.parent_object_id, dc.parent_column_id) AS [column_name]
    FROM sys.default_constraints dc
    INNER JOIN sys.tables t ON dc.parent_object_id = t.object_id
    ORDER BY SCHEMA_NAME(t.schema_id), t.name, dc.name
    """
    return execute_query(conn, query)


def extract_unique_constraints(conn):
    """Extrahiert alle Unique Constraints."""
    print("  Extrahiere Unique Constraints...")
    query = """
    SELECT 
        SCHEMA_NAME(t.schema_id) AS [schema],
        t.name AS [table_name],
        kc.name AS [constraint_name],
        c.name AS [column_name],
        ic.key_ordinal AS [key_ordinal]
    FROM sys.key_constraints kc
    INNER JOIN sys.tables t ON kc.parent_object_id = t.object_id
    INNER JOIN sys.index_columns ic ON kc.parent_object_id = ic.object_id 
        AND kc.unique_index_id = ic.index_id
    INNER JOIN sys.columns c ON ic.object_id = c.object_id AND ic.column_id = c.column_id
    WHERE kc.type = 'UQ'
    ORDER BY SCHEMA_NAME(t.schema_id), t.name, kc.name, ic.key_ordinal
    """
    return execute_query(conn, query)


def extract_computed_columns(conn):
    """Extrahiert alle berechneten Spalten."""
    print("  Extrahiere Computed Columns...")
    query = """
    SELECT 
        SCHEMA_NAME(t.schema_id) AS [schema],
        t.name AS [table_name],
        c.name AS [column_name],
        cc.definition AS [definition],
        cc.is_persisted AS [is_persisted]
    FROM sys.computed_columns cc
    INNER JOIN sys.tables t ON cc.object_id = t.object_id
    INNER JOIN sys.columns c ON cc.object_id = c.object_id AND cc.column_id = c.column_id
    ORDER BY SCHEMA_NAME(t.schema_id), t.name, c.name
    """
    return execute_query(conn, query)


def run():
    """Hauptfunktion: Extrahiert das gesamte Schema."""
    print_header("PHASE 2: DATENBANK-SCHEMA-EXTRAKTION")

    conn = get_connection()

    try:
        # Tabellen
        tables = extract_tables(conn)
        save_json(tables, "tables.json")

        # Spalten
        columns = extract_columns(conn)
        save_json(columns, "columns.json")

        # Primary Keys
        pks = extract_primary_keys(conn)
        save_json(pks, "primary_keys.json")

        # Foreign Keys
        fks = extract_foreign_keys(conn)
        save_json(fks, "foreign_keys.json")

        # Check Constraints
        checks = extract_check_constraints(conn)
        save_json(checks, "check_constraints.json")

        # Default Constraints
        defaults = extract_default_constraints(conn)
        save_json(defaults, "default_constraints.json")

        # Unique Constraints
        uniques = extract_unique_constraints(conn)
        save_json(uniques, "unique_constraints.json")

        # Computed Columns
        computed = extract_computed_columns(conn)
        save_json(computed, "computed_columns.json")

        # Zusammenfassung
        print()
        print(f"  Zusammenfassung:")
        print(f"    Tabellen:            {len(tables)}")
        print(f"    Spalten:             {len(columns)}")
        print(f"    Primary Keys:        {len(pks)}")
        print(f"    Foreign Keys:        {len(fks)}")
        print(f"    Check Constraints:   {len(checks)}")
        print(f"    Default Constraints: {len(defaults)}")
        print(f"    Unique Constraints:  {len(uniques)}")
        print(f"    Computed Columns:    {len(computed)}")

    finally:
        conn.close()
        print("\n  Verbindung geschlossen.")


if __name__ == "__main__":
    run()
