"""
Script 05: Triggers Extraktion
Extrahiert alle Triggers mit Code, zugeordneten Tabellen und Metadaten.
"""

import sys
import os

sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
from scripts.db_helper import get_connection, execute_query, save_json, print_header


def extract_triggers(conn):
    """Extrahiert alle Triggers mit vollständigen Metadaten."""
    print("  Extrahiere Triggers...")
    query = """
    SELECT
        SCHEMA_NAME(t.schema_id) AS [schema],
        tr.name AS [trigger_name],
        t.name AS [table_name],
        tr.type_desc AS [type],
        CASE WHEN tr.is_instead_of_trigger = 1 THEN 'INSTEAD OF' ELSE 'AFTER' END AS [trigger_timing],
        tr.is_disabled AS [is_disabled],
        tr.is_not_for_replication AS [is_not_for_replication],
        tr.create_date AS [created],
        tr.modify_date AS [modified],
        sm.definition AS [definition],
        CASE WHEN sm.definition IS NULL THEN 1 ELSE 0 END AS [is_encrypted],
        OBJECTPROPERTY(tr.object_id, 'ExecIsInsertTrigger') AS [fires_on_insert],
        OBJECTPROPERTY(tr.object_id, 'ExecIsUpdateTrigger') AS [fires_on_update],
        OBJECTPROPERTY(tr.object_id, 'ExecIsDeleteTrigger') AS [fires_on_delete]
    FROM sys.triggers tr
    INNER JOIN sys.tables t ON tr.parent_id = t.object_id
    LEFT JOIN sys.sql_modules sm ON tr.object_id = sm.object_id
    ORDER BY SCHEMA_NAME(t.schema_id), t.name, tr.name
    """
    return execute_query(conn, query)


def extract_ddl_triggers(conn):
    """Extrahiert DDL-Triggers (Datenbank-Level)."""
    print("  Extrahiere DDL-Triggers...")
    query = """
    SELECT
        tr.name AS [trigger_name],
        tr.type_desc AS [type],
        tr.create_date AS [created],
        tr.modify_date AS [modified],
        tr.is_disabled AS [is_disabled],
        sm.definition AS [definition],
        CASE WHEN sm.definition IS NULL THEN 1 ELSE 0 END AS [is_encrypted]
    FROM sys.triggers tr
    LEFT JOIN sys.sql_modules sm ON tr.object_id = sm.object_id
    WHERE tr.parent_class_desc = 'DATABASE'
    ORDER BY tr.name
    """
    return execute_query(conn, query)


def run():
    """Hauptfunktion: Extrahiert alle Triggers."""
    print_header("PHASE 3d: TRIGGERS EXTRAKTION")

    conn = get_connection()

    try:
        # DML Triggers
        triggers = extract_triggers(conn)
        save_json(triggers, "triggers.json")

        # DDL Triggers
        ddl_triggers = extract_ddl_triggers(conn)
        save_json(ddl_triggers, "ddl_triggers.json")

        print()
        print(f"  Zusammenfassung:")
        print(f"    DML Triggers:       {len(triggers)}")
        print(f"    DDL Triggers:       {len(ddl_triggers)}")
        disabled = sum(1 for t in triggers if t.get("is_disabled"))
        print(f"    Deaktiviert:        {disabled}")

        # Trigger-Events aufschlüsseln
        insert_triggers = sum(1 for t in triggers if t.get("fires_on_insert"))
        update_triggers = sum(1 for t in triggers if t.get("fires_on_update"))
        delete_triggers = sum(1 for t in triggers if t.get("fires_on_delete"))
        print(f"    INSERT Triggers:    {insert_triggers}")
        print(f"    UPDATE Triggers:    {update_triggers}")
        print(f"    DELETE Triggers:    {delete_triggers}")

    finally:
        conn.close()
        print("\n  Verbindung geschlossen.")


if __name__ == "__main__":
    run()
