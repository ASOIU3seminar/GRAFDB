using System.Collections;
using System.Data.Common;
using System.Text.Json;

namespace MetaGraph.Queryable.Postgres;

/// <summary>
/// Исполнитель плана запроса поверх PostgreSQL. Работает через стандартный
/// ADO.NET <see cref="DbConnection"/> — в приложении передаётся готовое
/// подключение (например, NpgsqlConnection), сама библиотека зависимости
/// на конкретный драйвер не имеет.
///
/// Конвейер: QueryPlan → SqlTranslator → SQL → DbCommand → материализация
/// строк в Vertex/MetaVertex/Edge. Метаграфовые операции (достижимость,
/// потомки, снимок AsOf) — отдельные методы с WITH RECURSIVE.
/// </summary>
public sealed class PostgresMetaQueryExecutor : IMetaQueryExecutor
{
    private readonly DbConnection _connection;
    private readonly MetagraphSchema _schema;
    private readonly SqlTranslator _translator;

    /// <summary>Последний сгенерированный SQL (для отладки и ExplainPlan).</summary>
    public TranslatedSql? LastSql { get; private set; }

    public PostgresMetaQueryExecutor(DbConnection connection, MetagraphSchema? schema = null)
    {
        _connection = connection;
        _schema = schema ?? new MetagraphSchema();
        _translator = new SqlTranslator(_schema);
    }

    // ---------- IMetaQueryExecutor ----------

    public IEnumerable Execute(QueryPlan plan)
    {
        var translated = _translator.Translate(plan);
        LastSql = translated;

        var scan = plan.Nodes.OfType<ScanNode>().Last();
        bool isEdge = scan.SourceName is "Edges" or "MetaEdges";

        var rows = new List<Dictionary<string, object?>>();
        RunQuery(translated, rows);

        var result = new List<object>();
        var vertexCache = new Dictionary<string, Vertex>();
        foreach (var row in rows)
            result.Add(isEdge ? MaterializeEdge(row, vertexCache) : MaterializeVertex(row, vertexCache));
        return result;
    }

    /// <summary>SQL запроса без выполнения (EXPLAIN-аналог для плана).</summary>
    public TranslatedSql ExplainSql(QueryPlan plan) => _translator.Translate(plan);

    // ---------- метаграфовые операции (WITH RECURSIVE) ----------

    /// <summary>Все вершины, достижимые из данной (рекурсивный обход на стороне БД).</summary>
    public IReadOnlyList<Vertex> Reachable(string startVertexId)
        => QueryVertices(_translator.ReachableSql(startVertexId));

    /// <summary>Потомки метавершины на всех уровнях вложенности.</summary>
    public IReadOnlyList<Vertex> Descendants(string metaVertexId)
        => QueryVertices(_translator.DescendantsSql(metaVertexId));

    /// <summary>Узлы, активные на момент времени (темпоральный снимок AsOf).</summary>
    public IReadOnlyList<Vertex> Snapshot(DateTimeOffset moment)
        => QueryVertices(_translator.SnapshotSql(moment));

    private IReadOnlyList<Vertex> QueryVertices(TranslatedSql sql)
    {
        LastSql = sql;
        var rows = new List<Dictionary<string, object?>>();
        RunQuery(sql, rows);
        var cache = new Dictionary<string, Vertex>();
        return rows.Select(r => MaterializeVertex(r, cache)).ToList();
    }

    // ---------- выполнение ----------

    private void RunQuery(TranslatedSql sql, List<Dictionary<string, object?>> rows)
    {
        var closeAfter = _connection.State != System.Data.ConnectionState.Open;
        if (closeAfter) _connection.Open();
        try
        {
            using var cmd = _connection.CreateCommand();
            cmd.CommandText = sql.Sql;
            foreach (var p in sql.Parameters)
            {
                var param = cmd.CreateParameter();
                param.ParameterName = p.Name;
                param.Value = p.Value ?? DBNull.Value;
                cmd.Parameters.Add(param);
            }
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                var row = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
                for (var i = 0; i < reader.FieldCount; i++)
                    row[reader.GetName(i)] = reader.IsDBNull(i) ? null : reader.GetValue(i);
                rows.Add(row);
            }
        }
        finally
        {
            if (closeAfter) _connection.Close();
        }
    }

    // ---------- материализация ----------

    private Vertex MaterializeVertex(Dictionary<string, object?> row, Dictionary<string, Vertex> cache)
    {
        var id = Convert.ToString(row[_schema.NodeId])!;
        if (cache.TryGetValue(id, out var existing)) return existing;

        var name = Convert.ToString(row[_schema.NodeName]) ?? id;
        var kind = Convert.ToString(row[_schema.NodeKind]);

        Vertex vertex = kind == "metavertex" ? new MetaVertex(id, name) : new Vertex(id, name);
        cache[id] = vertex;

        if (row.TryGetValue(_schema.NodeParentId, out var parentId) && parentId is not null)
        {
            var pid = Convert.ToString(parentId)!;
            if (!cache.TryGetValue(pid, out var parent))
            {
                parent = new MetaVertex(pid, pid); // заглушка-родитель, заполняется при чтении его строки
                cache[pid] = parent;
            }
            vertex.Parent = (MetaVertex)parent;
        }

        if (row.TryGetValue(_schema.NodeAttributes, out var attrs))
            FillAttributes(vertex, attrs);
        return vertex;
    }

    private Edge MaterializeEdge(Dictionary<string, object?> row, Dictionary<string, Vertex> cache)
    {
        var id = Convert.ToString(row[_schema.EdgeId])!;
        var name = Convert.ToString(row[_schema.EdgeName]) ?? id;
        var sourceId = Convert.ToString(row[_schema.EdgeSourceId])!;
        var targetId = Convert.ToString(row[_schema.EdgeTargetId])!;

        Vertex Stub(string vid) => cache.TryGetValue(vid, out var v)
            ? v
            : cache[vid] = new Vertex(vid, vid);

        var edge = new Edge(id, name, Stub(sourceId), Stub(targetId));
        if (row.TryGetValue(_schema.EdgeAttributes, out var attrs))
            FillAttributes(edge, attrs);
        return edge;
    }

    /// <summary>Разбор JSONB-атрибутов в словарь атрибутов элемента.</summary>
    private static void FillAttributes(MetaGraphElement element, object? jsonb)
    {
        if (jsonb is null) return;
        var json = jsonb as string ?? Convert.ToString(jsonb);
        if (string.IsNullOrWhiteSpace(json)) return;

        using var doc = JsonDocument.Parse(json);
        foreach (var prop in doc.RootElement.EnumerateObject())
        {
            element.Attributes[prop.Name] = prop.Value.ValueKind switch
            {
                JsonValueKind.Number when prop.Value.TryGetInt32(out var i) => i,
                JsonValueKind.Number when prop.Value.TryGetInt64(out var l) => l,
                JsonValueKind.Number => prop.Value.GetDouble(),
                JsonValueKind.String => prop.Value.GetString(),
                JsonValueKind.True => true,
                JsonValueKind.False => false,
                JsonValueKind.Null => null,
                _ => prop.Value.GetRawText() // массивы/объекты — сырым JSON
            };
        }
    }
}
