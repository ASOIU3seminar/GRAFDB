using Metagraph.Core.Abstractions;

namespace Metagraph.Core.Entities;

/// <summary>
/// Классическое направленное бинарное ребро e = (Source, Target) ∈ E.
/// Представляет частный случай метаребра с одноэлементными множествами входа и выхода.
/// </summary>
public sealed class BinaryEdge : MetagraphElementBase, IEdge
{
    private readonly HashSet<INode> _inputs;
    private readonly HashSet<INode> _outputs;

    /// <summary>
    /// Исходный узел ребра.
    /// </summary>
    public INode Source { get; }

    /// <summary>
    /// Целевой узел ребра.
    /// </summary>
    public INode Target { get; }

    public IReadOnlySet<INode> Inputs => _inputs;
    public IReadOnlySet<INode> Outputs => _outputs;

    public BinaryEdge(
        long id,
        string name,
        INode source,
        INode target,
        int typeId = 100,
        DateTime? createdAtUtc = null)
        : base(id, name, typeId, createdAtUtc)
    {
        Source = source ?? throw new ArgumentNullException(nameof(source));
        Target = target ?? throw new ArgumentNullException(nameof(target));
        _inputs = new HashSet<INode> { source };
        _outputs = new HashSet<INode> { target };
    }

    public bool CanFire(IReadOnlySet<INode> availableNodes, DateTime? asOfUtc = null)
    {
        ArgumentNullException.ThrowIfNull(availableNodes);

        if (asOfUtc.HasValue)
        {
            if (!StateHistory.IsActiveAt(asOfUtc.Value) || !Source.StateHistory.IsActiveAt(asOfUtc.Value))
                return false;
        }
        else
        {
            if (!StateHistory.IsCurrentlyActive || !Source.StateHistory.IsCurrentlyActive)
                return false;
        }

        return availableNodes.Contains(Source);
    }
}