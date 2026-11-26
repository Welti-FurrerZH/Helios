"""
Script 08: Datenfluss-Analyse
Analysiert welche Stored Procedures welche Tabellen lesen/schreiben,
und welche SPs andere SPs aufrufen.
"""

import sys
import os
import re
from collections import defaultdict

sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
from scripts.db_helper import get_connection, execute_query, load_json, save_json, save_text, print_header


def extract_system_dependencies(conn):
    """Extrahiert Abhängigkeiten über sys.sql_expression_dependencies."""
    print("  Extrahiere System-Abhängigkeiten...")
    query = """
    SELECT 
        SCHEMA_NAME(o.schema_id) AS [referencing_schema],
        o.name AS [referencing_name],
        o.type_desc AS [referencing_type],
        COALESCE(dep.referenced_schema_name, SCHEMA_NAME(ro.schema_id)) AS [referenced_schema],
        dep.referenced_entity_name AS [referenced_name],
        COALESCE(ro.type_desc, dep.referenced_class_desc) AS [referenced_type],
        dep.is_caller_dependent AS [is_caller_dependent],
        dep.is_ambiguous AS [is_ambiguous]
    FROM sys.sql_expression_dependencies dep
    INNER JOIN sys.objects o ON dep.referencing_id = o.object_id
    LEFT JOIN sys.objects ro ON dep.referenced_id = ro.object_id
    WHERE dep.referenced_entity_name IS NOT NULL
    ORDER BY o.type_desc, SCHEMA_NAME(o.schema_id), o.name, dep.referenced_entity_name
    """
    return execute_query(conn, query)


def parse_sp_for_table_operations(sp_name, definition):
    """Parst eine Stored Procedure Definition und identifiziert Tabellenoperationen."""
    if not definition:
        return {"reads": [], "writes": [], "exec_calls": [], "temp_tables": []}

    # Normalisiere den Code (entferne Kommentare)
    code = remove_sql_comments(definition)
    code_upper = code.upper()

    reads = set()
    writes = set()
    exec_calls = set()
    temp_tables = set()

    # ---- WRITE-Operationen ----

    # INSERT INTO [schema.]table
    for match in re.finditer(
        r'\bINSERT\s+INTO\s+(?:\[?(\w+)\]?\.)?\[?(\w+)\]?',
        code, re.IGNORECASE
    ):
        schema, table = match.group(1), match.group(2)
        if table.startswith('#') or table.startswith('@'):
            temp_tables.add(table)
        else:
            writes.add(table)

    # UPDATE [schema.]table
    for match in re.finditer(
        r'\bUPDATE\s+(?:TOP\s*\(\d+\)\s+)?(?:\[?(\w+)\]?\.)?\[?(\w+)\]?\s+SET\b',
        code, re.IGNORECASE
    ):
        schema, table = match.group(1), match.group(2)
        if table and not table.startswith('#') and not table.startswith('@'):
            writes.add(table)

    # DELETE FROM [schema.]table
    for match in re.finditer(
        r'\bDELETE\s+(?:FROM\s+)?(?:\[?(\w+)\]?\.)?\[?(\w+)\]?',
        code, re.IGNORECASE
    ):
        schema, table = match.group(1), match.group(2)
        if table and not table.startswith('#') and not table.startswith('@'):
            # Stelle sicher, dass es kein Alias ist
            if table.upper() not in ('WHERE', 'FROM', 'SET', 'OUTPUT', 'TOP'):
                writes.add(table)

    # MERGE INTO [schema.]table
    for match in re.finditer(
        r'\bMERGE\s+(?:INTO\s+)?(?:\[?(\w+)\]?\.)?\[?(\w+)\]?',
        code, re.IGNORECASE
    ):
        schema, table = match.group(1), match.group(2)
        if table and not table.startswith('#') and not table.startswith('@'):
            writes.add(table)
            reads.add(table)  # MERGE liest auch

    # TRUNCATE TABLE
    for match in re.finditer(
        r'\bTRUNCATE\s+TABLE\s+(?:\[?(\w+)\]?\.)?\[?(\w+)\]?',
        code, re.IGNORECASE
    ):
        schema, table = match.group(1), match.group(2)
        if table:
            writes.add(table)

    # ---- READ-Operationen ----

    # FROM [schema.]table (SELECT, JOIN)
    for match in re.finditer(
        r'\bFROM\s+(?:\[?(\w+)\]?\.)?\[?(\w+)\]?',
        code, re.IGNORECASE
    ):
        schema, table = match.group(1), match.group(2)
        if table and not table.startswith('#') and not table.startswith('@'):
            if table.upper() not in ('SELECT', 'WHERE', 'SET', 'OPENQUERY', 'OPENROWSET', 'INSERTED', 'DELETED'):
                reads.add(table)

    # JOIN [schema.]table
    for match in re.finditer(
        r'\bJOIN\s+(?:\[?(\w+)\]?\.)?\[?(\w+)\]?',
        code, re.IGNORECASE
    ):
        schema, table = match.group(1), match.group(2)
        if table and not table.startswith('#') and not table.startswith('@'):
            reads.add(table)

    # ---- EXEC-Aufrufe ----

    # EXEC/EXECUTE [schema.]procedure
    for match in re.finditer(
        r'\b(?:EXEC|EXECUTE)\s+(?:\[?(\w+)\]?\.)?\[?(\w+)\]?',
        code, re.IGNORECASE
    ):
        schema, proc = match.group(1), match.group(2)
        if proc and proc.upper() not in ('SP_EXECUTESQL', 'SP_XML_PREPAREDOCUMENT', 'SP_XML_REMOVEDOCUMENT'):
            exec_calls.add(proc)

    # sp_executesql mit dynamischem SQL (markieren)
    if 'SP_EXECUTESQL' in code_upper:
        exec_calls.add('[DYNAMIC_SQL]')

    # ---- Temp-Tabellen ----
    for match in re.finditer(
        r'\bCREATE\s+TABLE\s+(#\w+)',
        code, re.IGNORECASE
    ):
        temp_tables.add(match.group(1))

    # SQL-Keywords aus den Ergebnissen entfernen
    sql_keywords = {
        'SELECT', 'FROM', 'WHERE', 'SET', 'INTO', 'VALUES', 'NULL', 'NOT',
        'AND', 'OR', 'IN', 'EXISTS', 'BETWEEN', 'LIKE', 'IS', 'AS', 'ON',
        'INNER', 'LEFT', 'RIGHT', 'OUTER', 'CROSS', 'FULL', 'GROUP', 'ORDER',
        'BY', 'HAVING', 'UNION', 'ALL', 'DISTINCT', 'TOP', 'WITH', 'NOLOCK',
        'BEGIN', 'END', 'IF', 'ELSE', 'WHILE', 'RETURN', 'DECLARE', 'CURSOR',
        'OPEN', 'CLOSE', 'FETCH', 'NEXT', 'DEALLOCATE', 'CASE', 'WHEN', 'THEN',
        'CAST', 'CONVERT', 'ISNULL', 'COALESCE', 'OUTPUT', 'INSERTED', 'DELETED',
        'TRANSACTION', 'COMMIT', 'ROLLBACK', 'TRY', 'CATCH', 'THROW', 'RAISERROR',
        'PRINT', 'TABLE', 'INDEX', 'VIEW', 'PROCEDURE', 'FUNCTION', 'TRIGGER',
        'ALTER', 'CREATE', 'DROP', 'ADD', 'COLUMN', 'CONSTRAINT', 'PRIMARY', 'KEY',
        'FOREIGN', 'REFERENCES', 'CHECK', 'DEFAULT', 'UNIQUE', 'CLUSTERED',
        'NONCLUSTERED', 'ASC', 'DESC', 'IDENTITY', 'SCOPE_IDENTITY', 'NEWID',
        'GETDATE', 'GETUTCDATE', 'DATEADD', 'DATEDIFF', 'DATEPART', 'YEAR',
        'MONTH', 'DAY', 'HOUR', 'MINUTE', 'SECOND', 'LEN', 'SUBSTRING',
        'REPLACE', 'LTRIM', 'RTRIM', 'UPPER', 'LOWER', 'CHARINDEX', 'STUFF',
        'ROW_NUMBER', 'OVER', 'PARTITION', 'RANK', 'DENSE_RANK', 'COUNT',
        'SUM', 'AVG', 'MIN', 'MAX', 'ABS', 'CEILING', 'FLOOR', 'ROUND',
        'OBJECT_ID', 'SCHEMA_NAME', 'DB_NAME', 'SUSER_SNAME', 'SYSTEM_USER',
        'NOCOUNT', 'XACT_ABORT', 'ANSI_NULLS', 'QUOTED_IDENTIFIER',
        'ERROR_MESSAGE', 'ERROR_NUMBER', 'ERROR_SEVERITY', 'ERROR_STATE',
        'ERROR_LINE', 'ERROR_PROCEDURE'
    }

    reads = {r for r in reads if r.upper() not in sql_keywords}
    writes = {w for w in writes if w.upper() not in sql_keywords}
    exec_calls = {e for e in exec_calls if e.upper() not in sql_keywords and e != sp_name}

    return {
        "reads": sorted(reads),
        "writes": sorted(writes),
        "exec_calls": sorted(exec_calls),
        "temp_tables": sorted(temp_tables)
    }


def remove_sql_comments(sql: str) -> str:
    """Entfernt SQL-Kommentare aus dem Code."""
    # Block-Kommentare entfernen
    sql = re.sub(r'/\*.*?\*/', '', sql, flags=re.DOTALL)
    # Zeilen-Kommentare entfernen
    sql = re.sub(r'--[^\n]*', '', sql)
    return sql


def detect_transaction_patterns(definition):
    """Erkennt Transaktionsmuster in einer SP."""
    if not definition:
        return {"has_transaction": False, "has_try_catch": False, "has_error_handling": False}

    code_upper = definition.upper()

    return {
        "has_transaction": "BEGIN TRAN" in code_upper or "BEGIN TRANSACTION" in code_upper,
        "has_try_catch": "BEGIN TRY" in code_upper and "BEGIN CATCH" in code_upper,
        "has_error_handling": any(kw in code_upper for kw in [
            "RAISERROR", "THROW", "ERROR_MESSAGE", "@@ERROR"
        ]),
        "has_cursor": "DECLARE" in code_upper and "CURSOR" in code_upper,
        "has_dynamic_sql": "SP_EXECUTESQL" in code_upper or "EXEC(" in code_upper,
        "has_temp_tables": "#" in definition and "CREATE TABLE #" in code_upper,
        "has_table_variables": "DECLARE @" in definition and "TABLE" in code_upper,
        "has_while_loop": "WHILE " in code_upper,
        "has_output_params": "@" in definition and "OUTPUT" in code_upper
    }


def generate_dataflow_diagram(sp_operations, tables):
    """Generiert ein Mermaid Datenfluss-Diagramm."""
    print("  Generiere Datenfluss-Diagramm...")

    table_set = set(t["table_name"] for t in tables)

    lines = ["flowchart LR"]
    lines.append("")
    lines.append("    %% Stored Procedures")

    # Sammle die wichtigsten SPs (die mit den meisten Operationen)
    sp_scores = []
    for sp in sp_operations:
        score = len(sp.get("reads", [])) + len(sp.get("writes", [])) * 2 + len(sp.get("exec_calls", [])) * 3
        sp_scores.append((sp["procedure_name"], score, sp))

    sp_scores.sort(key=lambda x: -x[1])

    # Begrenze auf Top 50 SPs für Übersichtlichkeit
    top_sps = sp_scores[:50]

    # Sammle alle referenzierten Tabellen
    referenced_tables = set()
    for _, _, sp in top_sps:
        for t in sp.get("reads", []):
            if t in table_set:
                referenced_tables.add(t)
        for t in sp.get("writes", []):
            if t in table_set:
                referenced_tables.add(t)

    # Tabellen-Nodes
    lines.append("    %% Tabellen")
    for t in sorted(referenced_tables):
        safe = re.sub(r'[^a-zA-Z0-9_]', '_', t)
        lines.append(f"    T_{safe}[(\"{t}\")]")

    lines.append("")
    lines.append("    %% Stored Procedures")
    for sp_name, _, sp in top_sps:
        safe_sp = re.sub(r'[^a-zA-Z0-9_]', '_', sp_name)
        lines.append(f"    SP_{safe_sp}[\"{sp_name}\"]")

    lines.append("")
    lines.append("    %% Read-Beziehungen (gestrichelt)")
    for sp_name, _, sp in top_sps:
        safe_sp = re.sub(r'[^a-zA-Z0-9_]', '_', sp_name)
        for t in sp.get("reads", []):
            if t in referenced_tables:
                safe_t = re.sub(r'[^a-zA-Z0-9_]', '_', t)
                lines.append(f"    T_{safe_t} -.-> SP_{safe_sp}")

    lines.append("")
    lines.append("    %% Write-Beziehungen (durchgezogen)")
    for sp_name, _, sp in top_sps:
        safe_sp = re.sub(r'[^a-zA-Z0-9_]', '_', sp_name)
        for t in sp.get("writes", []):
            if t in referenced_tables:
                safe_t = re.sub(r'[^a-zA-Z0-9_]', '_', t)
                lines.append(f"    SP_{safe_sp} ==> T_{safe_t}")

    lines.append("")
    lines.append("    %% SP-zu-SP Aufrufe")
    sp_name_set = set(name for name, _, _ in top_sps)
    for sp_name, _, sp in top_sps:
        safe_sp = re.sub(r'[^a-zA-Z0-9_]', '_', sp_name)
        for called in sp.get("exec_calls", []):
            if called in sp_name_set and called != sp_name:
                safe_called = re.sub(r'[^a-zA-Z0-9_]', '_', called)
                lines.append(f"    SP_{safe_sp} --> SP_{safe_called}")

    # Styling
    lines.append("")
    lines.append("    %% Styling")
    lines.append("    classDef tableStyle fill:#e1f5fe,stroke:#01579b")
    lines.append("    classDef spStyle fill:#fff3e0,stroke:#e65100")
    for t in sorted(referenced_tables):
        safe = re.sub(r'[^a-zA-Z0-9_]', '_', t)
        lines.append(f"    class T_{safe} tableStyle")
    for sp_name, _, _ in top_sps:
        safe_sp = re.sub(r'[^a-zA-Z0-9_]', '_', sp_name)
        lines.append(f"    class SP_{safe_sp} spStyle")

    return "\n".join(lines)


def run():
    """Hauptfunktion: Analysiert den Datenfluss."""
    print_header("PHASE 6: DATENFLUSS-ANALYSE")

    # Lade SP-Daten
    print("  Lade Stored Procedures...")
    sps = load_json("stored_procedures.json")
    tables = load_json("tables.json")

    # System-Abhängigkeiten extrahieren
    conn = get_connection()
    try:
        sys_deps = extract_system_dependencies(conn)
        save_json(sys_deps, "system_dependencies.json")
    finally:
        conn.close()

    # Jede SP analysieren
    print(f"  Analysiere {len(sps)} Stored Procedures...")
    sp_operations = []
    for i, sp in enumerate(sps):
        if (i + 1) % 50 == 0:
            print(f"    ... {i + 1}/{len(sps)} analysiert")

        definition = sp.get("definition", "")
        operations = parse_sp_for_table_operations(sp["procedure_name"], definition)
        patterns = detect_transaction_patterns(definition)

        sp_operations.append({
            "schema": sp["schema"],
            "procedure_name": sp["procedure_name"],
            **operations,
            **patterns
        })

    save_json(sp_operations, "sp_operations.json")

    # SP-zu-SP Aufrufgraph
    sp_call_graph = {}
    sp_names = set(sp["procedure_name"] for sp in sps)
    for sp_op in sp_operations:
        calls = [c for c in sp_op.get("exec_calls", []) if c in sp_names]
        if calls:
            sp_call_graph[sp_op["procedure_name"]] = calls
    save_json(sp_call_graph, "sp_call_graph.json")

    # Tabellen-Zugriffs-Matrix
    table_access = defaultdict(lambda: {"read_by": [], "written_by": []})
    for sp_op in sp_operations:
        for t in sp_op.get("reads", []):
            table_access[t]["read_by"].append(sp_op["procedure_name"])
        for t in sp_op.get("writes", []):
            table_access[t]["written_by"].append(sp_op["procedure_name"])

    table_access_dict = {k: v for k, v in table_access.items()}
    save_json(table_access_dict, "table_access_matrix.json")

    # Datenfluss-Diagramm generieren
    dataflow = generate_dataflow_diagram(sp_operations, tables)
    save_text(dataflow, "dataflow.mmd")

    # Zusammenfassung
    print()
    print(f"  Zusammenfassung:")
    print(f"    Analysierte SPs:         {len(sp_operations)}")
    print(f"    System-Abhängigkeiten:   {len(sys_deps)}")
    print(f"    SP-zu-SP Aufrufe:        {sum(len(v) for v in sp_call_graph.values())}")

    sps_with_transactions = sum(1 for sp in sp_operations if sp.get("has_transaction"))
    sps_with_try_catch = sum(1 for sp in sp_operations if sp.get("has_try_catch"))
    sps_with_cursors = sum(1 for sp in sp_operations if sp.get("has_cursor"))
    sps_with_dynamic = sum(1 for sp in sp_operations if sp.get("has_dynamic_sql"))

    print(f"    SPs mit Transaktionen:   {sps_with_transactions}")
    print(f"    SPs mit TRY/CATCH:       {sps_with_try_catch}")
    print(f"    SPs mit Cursors:         {sps_with_cursors}")
    print(f"    SPs mit Dynamic SQL:     {sps_with_dynamic}")

    # Top-Tabellen nach Zugriffshäufigkeit
    print()
    print(f"  Top 10 meistgenutzte Tabellen:")
    table_usage = [(t, len(v["read_by"]) + len(v["written_by"])) for t, v in table_access.items()]
    table_usage.sort(key=lambda x: -x[1])
    for t, count in table_usage[:10]:
        reads = len(table_access[t]["read_by"])
        writes = len(table_access[t]["written_by"])
        print(f"    {t}: {count} Zugriffe ({reads} reads, {writes} writes)")


if __name__ == "__main__":
    run()
