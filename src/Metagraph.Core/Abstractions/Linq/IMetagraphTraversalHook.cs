namespace Metagraph.Core.Abstractions.Linq;

/// <summary>
/// Низкоуровневый контракт обхода графа, предоставляемый ядром для будущего слоя запросов.
/// </summary>
public interface IMetagraphTraversalHook
{
    /// <summary>
    /// Возвращает элементы первого уровня вложенности метавершины.
    /// </summary>
    IEnumerable<IMetagraphElement> GetDirectChildren(long metaVertexId, DateTime? asOfUtc = null);

    /// <summary>
    /// Рекурсивно возвращает все вложенные элементы метавершины на произвольной глубине с защитой от циклов.
    /// </summary>
    IEnumerable<IMetagraphElement> GetAllDescendants(long metaVertexId, DateTime? asOfUtc = null);

    /// <summary>
    /// Возвращает инцидентные рёбра и метарёбра для указанного узла.
    /// </summary>
    IEnumerable<IEdge> GetIncidentEdges(long nodeId, bool incoming = true, bool outgoing = true, DateTime? asOfUtc = null);
}