namespace MetaGraph.Linq;

/// <summary>
/// Графовые алгоритмы поверх метаграфа: связность, топологическая сортировка,
/// циклы, листья, глубина вложенности, подграфы.
/// </summary>
public static class GraphAlgorithms
{
    /// <summary>Все метарёбра графа (ME из модели MG = (V, MV, E, ME)).</summary>
    public static IEnumerable<MetaEdge> AllMetaEdges(this MetaGraph graph)
        => graph.AllEdges().OfType<MetaEdge>();

    /// <summary>
    /// ConnectedTo — все вершины, связанные с данной (без учёта направления рёбер),
    /// с ограничением глубины обхода (по умолчанию без ограничения).
    /// </summary>
    public static IEnumerable<Vertex> ConnectedTo(this Vertex start, MetaGraph graph, int maxDepth = int.MaxValue)
    {
        var visited = new HashSet<Vertex> { start };
        var queue = new Queue<(Vertex V, int Depth)>([(start, 0)]);
        while (queue.Count > 0)
        {
            var (current, depth) = queue.Dequeue();
            if (depth >= maxDepth) continue;
            var neighbors = current.OutNeighbors(graph).Concat(current.InNeighbors(graph));
            foreach (var next in neighbors)
            {
                if (visited.Add(next))
                {
                    queue.Enqueue((next, depth + 1));
                    yield return next;
                }
            }
        }
    }

    /// <summary>Рёбра между двумя вершинами в любом направлении.</summary>
    public static IEnumerable<Edge> ConnectingEdges(this Vertex a, Vertex b, MetaGraph graph)
        => graph.AllEdges().Where(e =>
            (e.Source == a && e.Target == b) || (e.Source == b && e.Target == a));

    /// <summary>Есть ли направленный цикл в графе (DFS с цветами).</summary>
    public static bool HasCycle(this MetaGraph graph)
    {
        var color = new Dictionary<Vertex, int>(); // 0/absent=white, 1=gray, 2=black
        foreach (var v in graph.AllVertices())
        {
            if (!color.ContainsKey(v) && DfsCycle(v)) return true;
        }
        return false;

        bool DfsCycle(Vertex v)
        {
            color[v] = 1;
            foreach (var next in v.OutNeighbors(graph))
            {
                if (color.TryGetValue(next, out var c) && c == 1) return true;
                if (c != 2 && DfsCycle(next)) return true;
            }
            color[v] = 2;
            return false;
        }
    }

    /// <summary>
    /// Топологическая сортировка вершин (алгоритм Кана).
    /// Возвращает null, если в графе есть цикл.
    /// </summary>
    public static IReadOnlyList<Vertex>? TopologicalSort(this MetaGraph graph)
    {
        var vertices = graph.AllVertices().ToList();
        var inDegree = vertices.ToDictionary(v => v, v => v.InDegree(graph));
        var queue = new Queue<Vertex>(vertices.Where(v => inDegree[v] == 0));
        var result = new List<Vertex>(vertices.Count);
        while (queue.Count > 0)
        {
            var v = queue.Dequeue();
            result.Add(v);
            foreach (var next in v.OutNeighbors(graph))
            {
                if (--inDegree[next] == 0) queue.Enqueue(next);
            }
        }
        return result.Count == vertices.Count ? result : null;
    }

    /// <summary>Листья графа — вершины без исходящих рёбер (стоки).</summary>
    public static IEnumerable<Vertex> Sinks(this MetaGraph graph)
        => graph.AllVertices().Where(v => v.OutDegree(graph) == 0);

    /// <summary>Истоки графа — вершины без входящих рёбер.</summary>
    public static IEnumerable<Vertex> Sources(this MetaGraph graph)
        => graph.AllVertices().Where(v => v.InDegree(graph) == 0);

    /// <summary>Глубина вложенности элемента (0 — верхний уровень).</summary>
    public static int Depth(this MetaGraphElement element) => element.Ancestors().Count();

    /// <summary>Максимальная глубина вложенности метавершин в графе.</summary>
    public static int MaxDepth(this MetaGraph graph)
        => graph.AllElements().Select(e => e.Depth()).DefaultIfEmpty(0).Max();

    /// <summary>
    /// Подграф: все элементы, удовлетворяющие условию, плюс рёбра,
    /// у которых оба конца вошли в выборку.
    /// </summary>
    public static MetaGraph Subgraph(this MetaGraph graph, Func<MetaGraphElement, bool> predicate)
    {
        var sub = new MetaGraph();
        var included = new HashSet<Vertex>();
        foreach (var v in graph.AllVertices().Where(v => predicate(v)))
        {
            sub.IncludeVertex(v);
            included.Add(v);
        }
        foreach (var e in graph.AllEdges().Where(e => included.Contains(e.Source) && included.Contains(e.Target)))
            sub.IncludeEdge(e);
        return sub;
    }
}
