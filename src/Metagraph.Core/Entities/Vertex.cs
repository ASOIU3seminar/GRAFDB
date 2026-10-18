using Metagraph.Core.Abstractions;

namespace Metagraph.Core.Entities;

/// <summary>
/// Атомарная вершина метаграфа (v ∈ V).
/// Не содержит вложенных элементов.
/// </summary>
public sealed class Vertex : MetagraphElementBase, INode
{
    public bool IsMetaVertex => false;

    public Vertex(long id, string name, int typeId = 1, DateTime? createdAtUtc = null)
        : base(id, name, typeId, createdAtUtc)
    {
    }
}