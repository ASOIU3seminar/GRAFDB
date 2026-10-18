using Metagraph.Core.Primitives;

namespace Metagraph.Core.Storage;

/// <summary>
/// Двунаправленный индекс смежности высших порядков.
/// Обеспечивает выборку инцидентных связей и иерархии вложенности за O(1),
/// а также формирует реляционное представление точек привязки (linkpoints).
/// </summary>
public sealed class HighOrderAdjacencyIndex
{
    private static readonly IReadOnlySet<long> EmptySet = new HashSet<long>();

    private readonly List<LinkPoint> _linkPoints = new();
    private readonly Dictionary<long, HashSet<long>> _edgesByInputNode = new();
    private readonly Dictionary<long, HashSet<long>> _edgesByOutputNode = new();
    private readonly Dictionary<long, HashSet<long>> _childrenByMetaVertex = new();
    private readonly Dictionary<long, HashSet<long>> _parentsByElement = new();

    /// <summary>
    /// Полный журнал точек инцидентности (отражение таблицы linkpoints).
    /// </summary>
    public IReadOnlyList<LinkPoint> LinkPoints => _linkPoints;

    /// <summary>
    /// Индексирует входные и выходные узлы ребра или метаребра.
    /// </summary>
    public void IndexEdge(long edgeId, IEnumerable<long> inputNodeIds, IEnumerable<long> outputNodeIds, DateTime timestampUtc)
    {
        foreach (var inId in inputNodeIds)
        {
            GetOrCreateBucket(_edgesByInputNode, inId).Add(edgeId);
            _linkPoints.Add(new LinkPoint(edgeId, inId, LinkRole.Input, timestampUtc));
        }

        foreach (var outId in outputNodeIds)
        {
            GetOrCreateBucket(_edgesByOutputNode, outId).Add(edgeId);
            _linkPoints.Add(new LinkPoint(edgeId, outId, LinkRole.Output, timestampUtc));
        }
    }

    /// <summary>
    /// Индексирует отношение иерархической вложенности элемента в метавершину.
    /// </summary>
    public void IndexContainment(long metaVertexId, long childElementId, DateTime timestampUtc)
    {
        GetOrCreateBucket(_childrenByMetaVertex, metaVertexId).Add(childElementId);
        GetOrCreateBucket(_parentsByElement, childElementId).Add(metaVertexId);

        _linkPoints.Add(new LinkPoint(metaVertexId, metaVertexId, LinkRole.Parent, timestampUtc));
        _linkPoints.Add(new LinkPoint(metaVertexId, childElementId, LinkRole.Child, timestampUtc));
    }

    /// <summary>
    /// Возвращает идентификаторы рёбер/метарёбер, для которых узел <paramref name="nodeId"/> является входом.
    /// </summary>
    public IReadOnlySet<long> GetConsumingEdges(long nodeId) =>
        _edgesByInputNode.TryGetValue(nodeId, out var set) ? set : EmptySet;

    /// <summary>
    /// Возвращает идентификаторы рёбер/метарёбер, для которых узел <paramref name="nodeId"/> является выходом.
    /// </summary>
    public IReadOnlySet<long> GetProducingEdges(long nodeId) =>
        _edgesByOutputNode.TryGetValue(nodeId, out var set) ? set : EmptySet;

    /// <summary>
    /// Возвращает идентификаторы непосредственных дочерних элементов метавершины.
    /// </summary>
    public IReadOnlySet<long> GetChildrenIds(long metaVertexId) =>
        _childrenByMetaVertex.TryGetValue(metaVertexId, out var set) ? set : EmptySet;

    /// <summary>
    /// Возвращает идентификаторы родительских метавершин, в которые вложен элемент.
    /// </summary>
    public IReadOnlySet<long> GetParentIds(long elementId) =>
        _parentsByElement.TryGetValue(elementId, out var set) ? set : EmptySet;

    private static HashSet<long> GetOrCreateBucket(Dictionary<long, HashSet<long>> dict, long key)
    {
        if (!dict.TryGetValue(key, out var set))
        {
            set = new HashSet<long>();
            dict[key] = set;
        }
        return set;
    }
}