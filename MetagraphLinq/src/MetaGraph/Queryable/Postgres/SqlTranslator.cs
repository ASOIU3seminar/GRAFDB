using System.Linq.Expressions;
using System.Text;

namespace MetaGraph.Queryable.Postgres;

/// <summary>Параметр сгенерированного SQL-запроса.</summary>
public sealed record SqlParameter(string Name, object? Value);

/// <summary>Результат трансляции: текст SQL + параметры.</summary>
public sealed record TranslatedSql(string Sql, IReadOnlyList<SqlParameter> Parameters)
{
    public override string ToString()
    {
        var ps = Parameters.Count == 0 ? ""
            : "\n-- параметры: " + string.Join(", ", Parameters.Select(p => $"{p.Name} = {Format(p.Value)}"));
        return Sql + ps;
    }

    private static string Format(object? v) => v switch
    {
        null => "NULL",
        string s => $"'{s}'",
        bool b => b ? "true" : "false",
        _ => Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture) ?? "?"
    };
}

/// <summary>
/// SQL Translator из целевой архитектуры: переводит промежуточный QueryPlan
/// в PostgreSQL. Поддерживаемые узлы: Scan (таблица узлов/рёбер),
/// Filter (типовые предикаты над атрибутами JSONB), OrderBy, Limit, Skip.
/// Непереводимый предикат/узел — NotSupportedException с объяснением
/// (такой запрос остаётся на in-memory исполнителе).
/// </summary>
public sealed class SqlTranslator
{
    private readonly MetagraphSchema _schema;
    private readonly List<SqlParameter> _parameters = new();
    private int _paramCounter;

    public SqlTranslator(MetagraphSchema? schema = null)
        => _schema = schema ?? new MetagraphSchema();

    /// <summary>Перевести план запроса в SQL (SELECT по узлам или рёбрам).</summary>
    public TranslatedSql Translate(QueryPlan plan)
    {
        _parameters.Clear();
        _paramCounter = 0;

        var from = "";
        var where = new List<string>();
        string? orderBy = null;
        int? limit = null;
        int? offset = null;

        // узлы плана хранятся от внешнего оператора к скану — читаем от скана наружу
        foreach (var node in plan.Nodes.Reverse())
        {
            switch (node)
            {
                case ScanNode scan:
                    from = FromClause(scan.SourceName, where);
                    break;
                case FilterNode filter:
                    where.Add(TranslatePredicate(filter.Predicate));
                    break;
                case OrderByNode order:
                    var key = TranslateValue(order.KeySelector);
                    var dir = order.Descending ? " DESC" : " ASC";
                    orderBy = orderBy is null
                        ? $"ORDER BY {key}{dir}"
                        : $"{orderBy}, {key}{dir}";
                    break;
                case LimitNode l:
                    limit = l.Count;
                    break;
                case SkipNode s:
                    offset = s.Count;
                    break;
                case ProjectNode:
                    // проекция не влияет на выборку строк — материализуем узлы целиком
                    break;
                case GraphOpNode g:
                    throw new NotSupportedException(
                        $"Метаграфовая операция '{g.Operation}' не входит в SELECT-конвейер; " +
                        "используйте специализированные методы PostgresMetaQueryExecutor " +
                        "(Reachable/ShortestPath — WITH RECURSIVE)");
                default:
                    throw new NotSupportedException($"Узел плана '{node.GetType().Name}' не поддержан транслятором");
            }
        }

        if (from.Length == 0)
            throw new NotSupportedException("В плане нет Scan-узла (источник данных не распознан)");

        var sb = new StringBuilder($"SELECT n.*\n{from}");
        if (where.Count > 0)
            sb.Append("\nWHERE ").Append(string.Join("\n  AND ", where.Select(w => $"({w})")));
        if (orderBy is not null)
            sb.Append('\n').Append(orderBy);
        if (limit is not null)
            sb.Append($"\nLIMIT {limit.Value}");
        if (offset is not null)
            sb.Append($"\nOFFSET {offset.Value}");
        if (plan.Terminal is "Count" or "LongCount")
            sb.Replace("SELECT n.*", "SELECT COUNT(*)");

        return new TranslatedSql(sb.ToString(), _parameters.ToList());
    }

    /// <summary>Таблица и неявные фильтры для каждого корневого источника контекста.</summary>
    private string FromClause(string sourceName, List<string> where) => sourceName switch
    {
        "PlainVertices" => AddKindFilter(where, "vertex"),
        "MetaVertices" => AddKindFilter(where, "metavertex"),
        "Vertices" => $"FROM {_schema.NodesTable} n",
        "Edges" or "MetaEdges" => $"FROM {_schema.EdgesTable} n",
        _ => throw new NotSupportedException($"Источник '{sourceName}' не сопоставлен с таблицей PostgreSQL")
    };

    private string AddKindFilter(List<string> where, string kind)
    {
        where.Add($"n.{_schema.NodeKind} = {Quote(kind)}");
        return $"FROM {_schema.NodesTable} n";
    }

    // ---------- перевод выражений предикатов ----------

    private string TranslatePredicate(LambdaExpression lambda)
        => TranslateBool(lambda.Body);

    /// <summary>Значение (колонка, атрибут JSONB, параметр).</summary>
    private string TranslateValue(LambdaExpression lambda)
        => TranslateValue(lambda.Body);

    private string TranslateBool(Expression expr) => expr switch
    {
        BinaryExpression b when b.NodeType is ExpressionType.AndAlso or ExpressionType.OrElse
            => $"({TranslateBool(b.Left)}) {(b.NodeType == ExpressionType.AndAlso ? "AND" : "OR")} ({TranslateBool(b.Right)})",
        BinaryExpression b => TranslateComparison(b),
        MethodCallExpression call when IsHasAttribute(call, out var key)
            => $"n.{_schema.NodeAttributes} ? {Param(key)}",
        UnaryExpression { NodeType: ExpressionType.Not } u => $"NOT ({TranslateBool(u.Operand)})",
        _ => throw new NotSupportedException($"Предикат '{expr}' не переводится в SQL")
    };

    private string TranslateComparison(BinaryExpression b)
    {
        var op = b.NodeType switch
        {
            ExpressionType.Equal => "=",
            ExpressionType.NotEqual => "<>",
            ExpressionType.GreaterThan => ">",
            ExpressionType.GreaterThanOrEqual => ">=",
            ExpressionType.LessThan => "<",
            ExpressionType.LessThanOrEqual => "<=",
            _ => throw new NotSupportedException($"Оператор '{b.NodeType}' не поддержан")
        };
        return $"{TranslateValue(b.Left)} {op} {TranslateValue(b.Right)}";
    }

    private string TranslateValue(Expression expr) => expr switch
    {
        ConstantExpression c => Param(c.Value),
        MemberExpression m when IsClosureConstant(m, out var value) => Param(value),
        MemberExpression m when m.Expression is ParameterExpression && m.Member.Name == "Name"
            => $"n.{_schema.NodeName}",
        MemberExpression m when m.Expression is ParameterExpression && m.Member.Name == "Id"
            => $"n.{_schema.NodeId}",
        MethodCallExpression call when IsGetAttribute(call, out var key, out var type)
            => CastAttribute(key, type),
        UnaryExpression { NodeType: ExpressionType.Convert } u => TranslateValue(u.Operand),
        _ => throw new NotSupportedException($"Выражение '{expr}' не переводится в SQL")
    };

    /// <summary>v.GetAttribute&lt;T&gt;("key") → CAST(n.attributes->>'key' AS тип).</summary>
    private string CastAttribute(string key, Type type)
    {
        var sqlType = type switch
        {
            { } t when t == typeof(int) => "integer",
            { } t when t == typeof(long) => "bigint",
            { } t when t == typeof(double) => "double precision",
            { } t when t == typeof(decimal) => "numeric",
            { } t when t == typeof(bool) => "boolean",
            { } t when t == typeof(string) => "text",
            _ => throw new NotSupportedException($"Тип атрибута '{type.Name}' не сопоставлен с типом PostgreSQL")
        };
        var raw = $"n.{_schema.NodeAttributes}->>{Param(key)}";
        return sqlType == "text" ? $"({raw})::text" : $"CAST({raw} AS {sqlType})";
    }

    private static bool IsGetAttribute(MethodCallExpression call, out string key, out Type type)
    {
        key = "";
        type = typeof(object);
        if (call.Method.Name != "GetAttribute" || call.Arguments.Count != 1
            || call.Object is not ParameterExpression) return false;
        if (call.Arguments[0] is not ConstantExpression { Value: string k }) return false;
        key = k;
        type = call.Method.GetGenericArguments().FirstOrDefault() ?? typeof(object);
        return true;
    }

    private static bool IsHasAttribute(MethodCallExpression call, out string key)
    {
        key = "";
        if (call.Method.Name != "HasAttribute" || call.Arguments.Count != 1
            || call.Object is not ParameterExpression) return false;
        if (call.Arguments[0] is not ConstantExpression { Value: string k }) return false;
        key = k;
        return true;
    }

    /// <summary>Захваченная переменная (константа замыкания) → параметр.</summary>
    private static bool IsClosureConstant(MemberExpression m, out object? value)
    {
        value = null;
        if (m.Expression is not ConstantExpression holder || m.Member is not System.Reflection.FieldInfo field)
            return false;
        value = field.GetValue(holder.Value);
        return true;
    }

    private string Param(object? value)
    {
        var name = $"@p{_paramCounter++}";
        _parameters.Add(new SqlParameter(name, value));
        return name;
    }

    private static string Quote(string s) => $"'{s.Replace("'", "''")}'";

    // ---------- метаграфовые операции: WITH RECURSIVE ----------

    /// <summary>
    /// Транзитивная достижимость из вершины (аналог ReachableFrom) —
    /// рекурсивный обход рёбер на стороне PostgreSQL.
    /// </summary>
    public TranslatedSql ReachableSql(string startVertexId)
    {
        var e = _schema;
        var sql = $"""
            WITH RECURSIVE reach AS (
                SELECT n.{e.NodeId}, n.{e.NodeName}, 0 AS depth
                FROM {e.NodesTable} n
                WHERE n.{e.NodeId} = @start
                UNION
                SELECT n.{e.NodeId}, n.{e.NodeName}, r.depth + 1
                FROM reach r
                JOIN {e.EdgesTable} ed ON ed.{e.EdgeSourceId} = r.{e.NodeId}
                JOIN {e.NodesTable} n  ON n.{e.NodeId} = ed.{e.EdgeTargetId}
            )
            SELECT DISTINCT n2.*
            FROM reach r
            JOIN {e.NodesTable} n2 ON n2.{e.NodeId} = r.{e.NodeId}
            WHERE r.depth > 0
            ORDER BY n2.{e.NodeName}
            """;
        return new TranslatedSql(sql, [new SqlParameter("@start", startVertexId)]);
    }

    /// <summary>Потомки метавершины на всех уровнях вложенности (иерархия).</summary>
    public TranslatedSql DescendantsSql(string metaVertexId)
    {
        var s = _schema;
        var sql = $"""
            WITH RECURSIVE sub AS (
                SELECT n.{s.NodeId}, n.{s.NodeParentId}
                FROM {s.NodesTable} n
                WHERE n.{s.NodeId} = @root
                UNION ALL
                SELECT c.{s.NodeId}, c.{s.NodeParentId}
                FROM {s.NodesTable} c
                JOIN sub ON c.{s.NodeParentId} = sub.{s.NodeId}
            )
            SELECT n.*
            FROM {s.NodesTable} n
            JOIN sub ON n.{s.NodeId} = sub.{s.NodeId}
            WHERE n.{s.NodeId} <> @root
            """;
        return new TranslatedSql(sql, [new SqlParameter("@root", metaVertexId)]);
    }

    /// <summary>
    /// Согласованный снимок AsOf: узлы, активные на момент времени
    /// (последнее событие жизненного цикла не позже момента = Active).
    /// </summary>
    public TranslatedSql SnapshotSql(DateTimeOffset moment)
    {
        var s = _schema;
        var sql = $"""
            SELECT n.*
            FROM {s.NodesTable} n
            WHERE COALESCE((
                SELECT l.{s.LifecycleStatus}
                FROM {s.LifecycleTable} l
                WHERE l.{s.LifecycleElementId} = n.{s.NodeId}
                  AND l.{s.LifecycleTime} <= @moment
                ORDER BY l.{s.LifecycleTime} DESC
                LIMIT 1
            ), 'Active') = 'Active'
            """;
        return new TranslatedSql(sql, [new SqlParameter("@moment", moment)]);
    }
}
