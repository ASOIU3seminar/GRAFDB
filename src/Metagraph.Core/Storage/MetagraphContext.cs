using System.Collections;
using Metagraph.Core.Abstractions;
using Metagraph.Core.Abstractions.Linq;
using Metagraph.Core.Entities;

namespace Metagraph.Core.Storage;

/// <summary>
/// Главный контейнер метаграфа MG = (V, MV, E, ME).
/// Управляет хранением сущностей в памяти, поддерживает индексы смежности высших порядков
/// и реализует базовые алгоритмы обхода и вычисления достижимости.
/// </summary>
public sealed class MetagraphContext : IMetagraphTraversalHook
{
    private readonly Dictionary<long, INode> _nodes = new();
    private readonly Dictionary<long, IEdge> _edges = new();

    /// <summary>
    /// Индекс смежности высших порядков O(1).
    /// </summary>
    public HighOrderAdjacencyIndex Index { get; } = new();

    // Точки входа для будущего подключения LINQ-провайдера
    public IMetagraphQuerySource<INode> Nodes => new QuerySourceAdapter<INode>(this, _nodes.Values);
    public IMetagraphQuerySource<Vertex> Vertices => new QuerySourceAdapter<Vertex>(this, _nodes.Values.OfType<Vertex>());
    public IMetagraphQuerySource<MetaVertex> MetaVertices => new QuerySourceAdapter<MetaVertex>(this, _nodes.Values.OfType<MetaVertex>());
    public IMetagraphQuerySource<IEdge> Edges => new QuerySourceAdapter<IEdge>(this, _edges.Values);
    public IMetagraphQuerySource<BinaryEdge> BinaryEdges => new QuerySourceAdapter<BinaryEdge>(this, _edges.Values.OfType<BinaryEdge>());
    public IMetagraphQuerySource<MetaEdge> MetaEdges => new QuerySourceAdapter<MetaEdge>(this, _edges.Values.OfType<MetaEdge>());

    /// <summary>
    /// Создает и регистрирует атомарную вершину (V).
    /// </summary>
    public Vertex AddVertex(long id, string name, int typeId = 1, DateTime? createdAtUtc = null)
    {
        EnsureIdUnique(id);
        var vertex = new Vertex(id, name, typeId, createdAtUtc);
        _nodes.Add(id, vertex);
        return vertex;
    }

    /// <summary>
    /// Создает и регистрирует составную метавершину (MV).
    /// </summary>
    public MetaVertex AddMetaVertex(long id, string name, int typeId = 2, DateTime? createdAtUtc = null)
    {
        EnsureIdUnique(id);
        var metaVertex = new MetaVertex(id, name, typeId, createdAtUtc);
        _nodes.Add(id, metaVertex);
        return metaVertex;
    }

    /// <summary>
    /// Создает и индексирует бинарное направленное ребро (E).
    /// </summary>
    public BinaryEdge AddBinaryEdge(
        long id,
        string name,
        INode source,
        INode target,
        int typeId = 100,
        DateTime? createdAtUtc = null)
    {
        EnsureIdUnique(id);
        var time = createdAtUtc ?? DateTime.UtcNow;
        var edge = new BinaryEdge(id, name, source, target, typeId, time);
        _edges.Add(id, edge);
        Index.IndexEdge(id, [source.Id], [target.Id], time);
        return edge;
    }

    /// <summary>
    /// Создает и индексирует направленное метаребро (ME).
    /// </summary>
    public MetaEdge AddMetaEdge(
        long id,
        string name,
        IEnumerable<INode> inputs,
        IEnumerable<INode> outputs,
        int typeId = 200,
        DateTime? createdAtUtc = null)
    {
        EnsureIdUnique(id);
        var time = createdAtUtc ?? DateTime.UtcNow;
        var metaEdge = new MetaEdge(id, name, inputs, outputs, typeId, time);
        _edges.Add(id, metaEdge);
        Index.IndexEdge(
            id,
            metaEdge.Inputs.Select(n => n.Id),
            metaEdge.Outputs.Select(n => n.Id),
            time);
        return metaEdge;
    }

    /// <summary>
    /// Вкладывает узел или ребро внутрь метавершины и обновляет иерархический индекс.
    /// </summary>
    public void AttachToMetaVertex(MetaVertex parent, IMetagraphElement child, DateTime? timestampUtc = null)
    {
        ArgumentNullException.ThrowIfNull(parent);
        ArgumentNullException.ThrowIfNull(child);

        var time = timestampUtc ?? DateTime.UtcNow;
        bool added = child switch
        {
            INode node => parent.AddNode(node),
            IEdge edge => parent.AddEdge(edge),
            _ => throw new ArgumentException($"Неподдерживаемый тип элемента: {child.GetType().Name}", nameof(child))
        };

        if (added)
        {
            Index.IndexContainment(parent.Id, child.Id, time);
        }
    }

    /// <summary>
    /// Находит любой элемент графа (узел или ребро) по его идентификатору за O(1).
    /// </summary>
    public IMetagraphElement? FindElementById(long id)
    {
        if (_nodes.TryGetValue(id, out var node))
            return node;
        if (_edges.TryGetValue(id, out var edge))
            return edge;
        return null;
    }

    /// <summary>
    /// Возвращает элементы первого уровня вложенности метавершины с учетом темпорального среза.
    /// </summary>
    public IEnumerable<IMetagraphElement> GetDirectChildren(long metaVertexId, DateTime? asOfUtc = null)
    {
        var parent = FindElementById(metaVertexId);
        if (parent is null || !IsElementValid(parent, asOfUtc))
            yield break;

        foreach (var childId in Index.GetChildrenIds(metaVertexId))
        {
            var child = FindElementById(childId);
            if (child is not null && IsElementValid(child, asOfUtc))
                yield return child;
        }
    }

    /// <summary>
    /// Рекурсивно обходит все уровни вложенности метавершины (BFS) с контролем циклов и темпоральности.
    /// </summary>
    public IEnumerable<IMetagraphElement> GetAllDescendants(long metaVertexId, DateTime? asOfUtc = null)
    {
        var root = FindElementById(metaVertexId);
        if (root is null || !IsElementValid(root, asOfUtc))
            yield break;

        var visited = new HashSet<long> { metaVertexId };
        var queue = new Queue<long>();
        queue.Enqueue(metaVertexId);

        while (queue.Count > 0)
        {
            var currentId = queue.Dequeue();
            foreach (var childId in Index.GetChildrenIds(currentId))
            {
                if (!visited.Add(childId))
                    continue;

                var child = FindElementById(childId);
                if (child is null || !IsElementValid(child, asOfUtc))
                    continue;

                yield return child;

                if (child is MetaVertex)
                    queue.Enqueue(childId);
            }
        }
    }

    /// <summary>
    /// Возвращает все инцидентные рёбра и метарёбра для узла через индекс смежности за O(1).
    /// </summary>
    public IEnumerable<IEdge> GetIncidentEdges(long nodeId, bool incoming = true, bool outgoing = true, DateTime? asOfUtc = null)
    {
        var edgeIds = new HashSet<long>();
        if (outgoing)
            edgeIds.UnionWith(Index.GetConsumingEdges(nodeId));
        if (incoming)
            edgeIds.UnionWith(Index.GetProducingEdges(nodeId));

        foreach (var edgeId in edgeIds)
        {
            if (_edges.TryGetValue(edgeId, out var edge) && IsElementValid(edge, asOfUtc))
                yield return edge;
        }
    }

    /// <summary>
    /// Вычисляет прямое транзитивное замыкание достижимости (Forward Reachability Closure)
    /// от начального множества активных узлов по правилу активации метарёбер.
    /// </summary>
    public HashSet<INode> ComputeReachableClosure(IEnumerable<INode> seedNodes, DateTime? asOfUtc = null)
    {
        ArgumentNullException.ThrowIfNull(seedNodes);

        var activeSet = new HashSet<INode>(
            seedNodes.Where(n => IsElementValid(n, asOfUtc)));

        bool expanded;
        do
        {
            expanded = false;
            var candidateEdgeIds = new HashSet<long>();

            // Используем индекс смежности вместо полного перебора всех рёбер графа
            foreach (var node in activeSet)
            {
                candidateEdgeIds.UnionWith(Index.GetConsumingEdges(node.Id));
            }

            foreach (var edgeId in candidateEdgeIds)
            {
                if (!_edges.TryGetValue(edgeId, out var edge))
                    continue;

                if (!edge.CanFire(activeSet, asOfUtc))
                    continue;

                foreach (var outputNode in edge.Outputs)
                {
                    if (IsElementValid(outputNode, asOfUtc) && activeSet.Add(outputNode))
                    {
                        expanded = true;
                    }
                }
            }
        } while (expanded);

        return activeSet;
    }

    private static bool IsElementValid(IMetagraphElement element, DateTime? asOfUtc) =>
        asOfUtc.HasValue ? element.StateHistory.IsActiveAt(asOfUtc.Value) : element.StateHistory.IsCurrentlyActive;

    private void EnsureIdUnique(long id)
    {
        if (_nodes.ContainsKey(id) || _edges.ContainsKey(id))
            throw new InvalidOperationException($"Элемент с идентификатором Id={id} уже зарегистрирован в контексте.");
    }

    private sealed class QuerySourceAdapter<T>(MetagraphContext context, IEnumerable<T> inner) : IMetagraphQuerySource<T>
        where T : IMetagraphElement
    {
        public object StorageContext => context;
        public DateTime? ActiveTimestampUtc => null;
        public IEnumerator<T> GetEnumerator() => inner.GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}