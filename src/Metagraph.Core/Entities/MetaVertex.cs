using Metagraph.Core.Abstractions;

namespace Metagraph.Core.Entities;

/// <summary>
/// Метавершина метаграфа (mv ∈ MV).
/// Реализует принцип дуализма: одновременно является контейнером подграфа (узлов и рёбер)
/// и самостоятельным узлом INode, участвующим в связях верхнего уровня.
/// </summary>
public sealed class MetaVertex : MetagraphElementBase, INode
{
    private readonly HashSet<INode> _innerNodes = new();
    private readonly HashSet<IEdge> _innerEdges = new();

    public bool IsMetaVertex => true;

    /// <summary>
    /// Узлы (атомарные вершины и другие метавершины), непосредственно вложенные в данную метавершину.
    /// </summary>
    public IReadOnlySet<INode> InnerNodes => _innerNodes;

    /// <summary>
    /// Рёбра и метарёбра, инкапсулированные внутри данной метавершины.
    /// </summary>
    public IReadOnlySet<IEdge> InnerEdges => _innerEdges;

    public MetaVertex(long id, string name, int typeId = 2, DateTime? createdAtUtc = null)
        : base(id, name, typeId, createdAtUtc)
    {
    }

    internal bool AddNode(INode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        if (node.Id == Id)
            throw new InvalidOperationException($"Метавершина (Id={Id}) не может быть вложена сама в себя.");

        return _innerNodes.Add(node);
    }

    internal bool AddEdge(IEdge edge)
    {
        ArgumentNullException.ThrowIfNull(edge);
        return _innerEdges.Add(edge);
    }
}