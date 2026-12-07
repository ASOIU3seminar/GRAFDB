namespace MetaGraph.Linq;

/// <summary>
/// LINQ-API над метаграфом: все операторы возвращают IEnumerable и свободно
/// комбинируются со стандартными Where/Select/GroupBy/... (LINQ-to-Objects),
/// включая синтаксис запросов (from ... where ... select ...).
/// </summary>
public static class MetaGraphLinqExtensions
{
    // ---------- Плоские выборки (flatten иерархии метавершин) ----------

    /// <summary>Все вершины графа, включая вложенные в метавершины (рекурсивно).</summary>
    public static IEnumerable<Vertex> AllVertices(this MetaGraph graph)
    {
        foreach (var v in graph.Vertices)
        {
            yield return v;
            if (v is MetaVertex mv)
            {
                foreach (var inner in mv.Inner.AllVertices())
                    yield return inner;
            }
        }
    }

    /// <summary>Все метавершины графа на всех уровнях вложенности.</summary>
    public static IEnumerable<MetaVertex> AllMetaVertices(this MetaGraph graph)
        => graph.AllVertices().OfType<MetaVertex>();

    /// <summary>Все обычные вершины (не метавершины) на всех уровнях.</summary>
    public static IEnumerable<Vertex> AllPlainVertices(this MetaGraph graph)
        => graph.AllVertices().Where(v => v is not MetaVertex);

    /// <summary>Все рёбра графа, включая рёбра внутри метавершин.</summary>
    public static IEnumerable<Edge> AllEdges(this MetaGraph graph)
    {
        foreach (var e in graph.Edges)
            yield return e;
        foreach (var mv in graph.Vertices.OfType<MetaVertex>())
        {
            foreach (var e in mv.Inner.AllEdges())
                yield return e;
        }
    }

    /// <summary>Все элементы графа (вершины и рёбра) на всех уровнях.</summary>
    public static IEnumerable<MetaGraphElement> AllElements(this MetaGraph graph)
        => graph.AllVertices().Cast<MetaGraphElement>().Concat(graph.AllEdges());

    // ---------- Навигация по иерархии ----------

    /// <summary>Непосредственное содержимое метавершины.</summary>
    public static IEnumerable<MetaGraphElement> Children(this MetaVertex metaVertex)
        => metaVertex.Inner;

    /// <summary>Все потомки метавершины (содержимое на всех уровнях вложенности).</summary>
    public static IEnumerable<MetaGraphElement> Descendants(this MetaVertex metaVertex)
        => metaVertex.Inner.AllElements();

    /// <summary>Цепочка предков элемента от непосредственного родителя к корню.</summary>
    public static IEnumerable<MetaVertex> Ancestors(this MetaGraphElement element)
    {
        for (var p = element.Parent; p is not null; p = p.Parent)
            yield return p;
    }

    /// <summary>Элементы верхнего уровня графа (аналог Roots для древовидного чтения).</summary>
    public static IEnumerable<MetaGraphElement> TopLevel(this MetaGraph graph) => graph;

    // ---------- Навигация по рёбрам ----------

    /// <summary>Исходящие рёбра вершины (по всему графу, в т.ч. вложенные).</summary>
    public static IEnumerable<Edge> OutEdges(this Vertex vertex, MetaGraph graph)
        => graph.AllEdges().Where(e => e.Source == vertex);

    /// <summary>Входящие рёбра вершины.</summary>
    public static IEnumerable<Edge> InEdges(this Vertex vertex, MetaGraph graph)
        => graph.AllEdges().Where(e => e.Target == vertex);

    /// <summary>Соседи по исходящим рёбрам.</summary>
    public static IEnumerable<Vertex> OutNeighbors(this Vertex vertex, MetaGraph graph)
        => vertex.OutEdges(graph).Select(e => e.Target);

    /// <summary>Соседи по входящим рёбрам.</summary>
    public static IEnumerable<Vertex> InNeighbors(this Vertex vertex, MetaGraph graph)
        => vertex.InEdges(graph).Select(e => e.Source);

    /// <summary>Степень исхода / захода вершины.</summary>
    public static int OutDegree(this Vertex vertex, MetaGraph graph) => vertex.OutEdges(graph).Count();
    public static int InDegree(this Vertex vertex, MetaGraph graph) => vertex.InEdges(graph).Count();

    // ---------- Транзитивные замыкания и пути ----------

    /// <summary>Все вершины, достижимые из данной (BFS, без повторов).</summary>
    public static IEnumerable<Vertex> ReachableFrom(this Vertex start, MetaGraph graph)
    {
        var visited = new HashSet<Vertex> { start };
        var queue = new Queue<Vertex>([start]);
        while (queue.Count > 0)
        {
            var current = queue.Dequeue();
            foreach (var next in current.OutNeighbors(graph))
            {
                if (visited.Add(next))
                {
                    queue.Enqueue(next);
                    yield return next;
                }
            }
        }
    }

    /// <summary>Кратчайший путь по направленным рёбрам (BFS). Пусто, если пути нет.</summary>
    public static IEnumerable<Vertex> ShortestPath(this Vertex from, Vertex to, MetaGraph graph)
    {
        if (from == to) return [from];
        var prev = new Dictionary<Vertex, Vertex>();
        var visited = new HashSet<Vertex> { from };
        var queue = new Queue<Vertex>([from]);
        while (queue.Count > 0)
        {
            var current = queue.Dequeue();
            foreach (var next in current.OutNeighbors(graph))
            {
                if (!visited.Add(next)) continue;
                prev[next] = current;
                if (next == to)
                {
                    var path = new List<Vertex> { to };
                    for (var p = to; p != from; p = prev[p])
                        path.Add(prev[p]);
                    path.Reverse();
                    return path;
                }
                queue.Enqueue(next);
            }
        }
        return [];
    }

    // ---------- Запросы по атрибутам (аннотациям) ----------

    /// <summary>Фильтр по значению атрибута: WhereAttr("credits", (int c) => c > 2).</summary>
    public static IEnumerable<T> WhereAttr<T, TValue>(this IEnumerable<T> source,
        string key, Func<TValue, bool> predicate) where T : MetaGraphElement
        => source.Where(e => e.GetAttribute<TValue>(key) is TValue v && predicate(v));

    /// <summary>Проекция на значение атрибута (только элементы, где атрибут есть).</summary>
    public static IEnumerable<TValue> SelectAttr<T, TValue>(this IEnumerable<T> source,
        string key) where T : MetaGraphElement
        => source.Select(e => e.GetAttribute<TValue>(key))
                 .Where(v => v is not null)!;

    /// <summary>Элементы, у которых есть заданный атрибут.</summary>
    public static IEnumerable<T> HasAttr<T>(this IEnumerable<T> source, string key)
        where T : MetaGraphElement
        => source.Where(e => e.HasAttribute(key));
}
