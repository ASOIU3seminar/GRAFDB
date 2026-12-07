using MetaGraph.Linq;

namespace MetaGraph.Queryable;

/// <summary>
/// Точка входа провайдера (аналог DbContext): отложенные IQueryable-запросы
/// к элементам метаграфа. Материализация — ToList()/First()/Count()/перечисление.
/// </summary>
public sealed class MetaGraphContext
{
    private readonly MetaGraph _graph;
    private readonly MetaQueryProvider _provider;

    public MetaGraphContext(MetaGraph graph, IMetaQueryExecutor? executor = null)
    {
        _graph = graph;
        _provider = new MetaQueryProvider(executor);
    }

    /// <summary>Все вершины (включая вложенные) как IQueryable.</summary>
    public IQueryable<Vertex> Vertices =>
        new MetaQueryable<Vertex>(_provider, _graph.AllVertices().ToList(), "Vertices");

    /// <summary>Только обычные вершины (без метавершин).</summary>
    public IQueryable<Vertex> PlainVertices =>
        new MetaQueryable<Vertex>(_provider, _graph.AllPlainVertices().ToList(), "PlainVertices");

    /// <summary>Все метавершины.</summary>
    public IQueryable<MetaVertex> MetaVertices =>
        new MetaQueryable<MetaVertex>(_provider, _graph.AllMetaVertices().ToList(), "MetaVertices");

    /// <summary>Все рёбра.</summary>
    public IQueryable<Edge> Edges =>
        new MetaQueryable<Edge>(_provider, _graph.AllEdges().ToList(), "Edges");

    /// <summary>Все метарёбра (ME).</summary>
    public IQueryable<MetaEdge> MetaEdges =>
        new MetaQueryable<MetaEdge>(_provider, _graph.AllMetaEdges().ToList(), "MetaEdges");

    /// <summary>Все элементы.</summary>
    public IQueryable<MetaGraphElement> Elements =>
        new MetaQueryable<MetaGraphElement>(_provider, _graph.AllElements().ToList(), "Elements");
}

public static class MetaQueryableExplainExtensions
{
    /// <summary>Текст плана запроса без выполнения: Limit(10) → Filter(...) → Scan(Vertices).</summary>
    public static string ExplainPlan(this IQueryable query)
        => QueryPlan.FromExpression(query.Expression).ToString();
}
