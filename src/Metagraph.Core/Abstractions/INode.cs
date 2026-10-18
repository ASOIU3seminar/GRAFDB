namespace Metagraph.Core.Abstractions;

/// <summary>
/// Контракт узла метаграфа.
/// Реализуется как атомарными вершинами (Vertex), так и метавершинами (MetaVertex),
/// обеспечивая полиморфное включение метавершин в рёбра и другие метавершины.
/// </summary>
public interface INode : IMetagraphElement
{
    /// <summary>
    /// Признак того, является ли данный узел составной метавершиной (MV).
    /// </summary>
    bool IsMetaVertex { get; }
}