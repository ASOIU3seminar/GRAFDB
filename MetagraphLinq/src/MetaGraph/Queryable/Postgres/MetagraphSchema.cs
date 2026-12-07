namespace MetaGraph.Queryable.Postgres;

/// <summary>
/// Схема хранения метаграфа в PostgreSQL (по статье Гапанюка о хранилище
/// метаграфов): узлы, точки связи (рёбра) и темпоральные таблицы.
/// Атрибуты-аннотации — JSONB (гибкая схема, индекс GIN).
/// Имена таблиц/колонок можно переопределить под конкретное развёртывание.
/// </summary>
public sealed class MetagraphSchema
{
    /// <summary>Таблица узлов (вершины и метавершины).</summary>
    public string NodesTable { get; init; } = "mg_nodes";

    /// <summary>Таблица рёбер (точки связи / linkpoints).</summary>
    public string EdgesTable { get; init; } = "mg_edges";

    /// <summary>Таблица истории атрибутов (темпоральность).</summary>
    public string AttributeHistoryTable { get; init; } = "mg_attribute_history";

    /// <summary>Таблица событий жизненного цикла элементов.</summary>
    public string LifecycleTable { get; init; } = "mg_lifecycle";

    // --- колонки mg_nodes ---
    public string NodeId { get; init; } = "id";
    public string NodeName { get; init; } = "name";
    /// <summary>Дискриминатор: 'vertex' | 'metavertex'.</summary>
    public string NodeKind { get; init; } = "kind";
    /// <summary>id метавершины-родителя (NULL — верхний уровень).</summary>
    public string NodeParentId { get; init; } = "parent_id";
    /// <summary>Атрибуты-аннотации (JSONB).</summary>
    public string NodeAttributes { get; init; } = "attributes";

    // --- колонки mg_edges ---
    public string EdgeId { get; init; } = "id";
    public string EdgeName { get; init; } = "name";
    public string EdgeSourceId { get; init; } = "source_id";
    public string EdgeTargetId { get; init; } = "target_id";
    public string EdgeAttributes { get; init; } = "attributes";

    // --- колонки mg_attribute_history ---
    public string HistElementId { get; init; } = "element_id";
    public string HistKey { get; init; } = "key";
    public string HistValue { get; init; } = "value";
    public string HistTime { get; init; } = "valid_from";

    // --- колонки mg_lifecycle ---
    public string LifecycleElementId { get; init; } = "element_id";
    public string LifecycleTime { get; init; } = "event_time";
    public string LifecycleStatus { get; init; } = "status";

    /// <summary>DDL для развёртывания схемы по умолчанию.</summary>
    public string CreateDdl
    {
        get
        {
            const string emptyJson = "{}";
            return $"""
        CREATE TABLE IF NOT EXISTS {NodesTable} (
            {NodeId}         TEXT PRIMARY KEY,
            {NodeKind}       TEXT NOT NULL CHECK ({NodeKind} IN ('vertex', 'metavertex')),
            {NodeName}       TEXT NOT NULL,
            {NodeParentId}   TEXT NULL REFERENCES {NodesTable}({NodeId}),
            {NodeAttributes} JSONB NOT NULL DEFAULT '{emptyJson}'::jsonb
        );
        CREATE INDEX IF NOT EXISTS idx_{NodesTable}_parent ON {NodesTable}({NodeParentId});
        CREATE INDEX IF NOT EXISTS idx_{NodesTable}_attrs  ON {NodesTable} USING GIN({NodeAttributes});

        CREATE TABLE IF NOT EXISTS {EdgesTable} (
            {EdgeId}         TEXT PRIMARY KEY,
            {EdgeName}       TEXT NOT NULL,
            {EdgeSourceId}   TEXT NOT NULL REFERENCES {NodesTable}({NodeId}),
            {EdgeTargetId}   TEXT NOT NULL REFERENCES {NodesTable}({NodeId}),
            {EdgeAttributes} JSONB NOT NULL DEFAULT '{emptyJson}'::jsonb
        );
        CREATE INDEX IF NOT EXISTS idx_{EdgesTable}_src ON {EdgesTable}({EdgeSourceId});
        CREATE INDEX IF NOT EXISTS idx_{EdgesTable}_dst ON {EdgesTable}({EdgeTargetId});

        CREATE TABLE IF NOT EXISTS {AttributeHistoryTable} (
            {HistElementId} TEXT NOT NULL,
            {HistKey}       TEXT NOT NULL,
            {HistValue}     JSONB NOT NULL,
            {HistTime}      TIMESTAMPTZ NOT NULL,
            PRIMARY KEY ({HistElementId}, {HistKey}, {HistTime})
        );

        CREATE TABLE IF NOT EXISTS {LifecycleTable} (
            {LifecycleElementId} TEXT NOT NULL,
            {LifecycleTime}      TIMESTAMPTZ NOT NULL,
            {LifecycleStatus}    TEXT NOT NULL CHECK ({LifecycleStatus} IN ('Active', 'Disabled')),
            PRIMARY KEY ({LifecycleElementId}, {LifecycleTime})
        );
        """;
        }
    }
}
