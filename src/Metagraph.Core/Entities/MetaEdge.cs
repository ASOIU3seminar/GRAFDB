using Metagraph.Core.Abstractions;

namespace Metagraph.Core.Entities;

/// <summary>
/// Направленное метаребро me = (In(me), Out(me)) ∈ ME.
/// Связывает произвольное непустое подмножество входных узлов с подмножеством выходных узлов.
/// </summary>
public sealed class MetaEdge : MetagraphElementBase, IEdge
{
    private readonly HashSet<INode> _inputs;
    private readonly HashSet<INode> _outputs;

    public IReadOnlySet<INode> Inputs => _inputs;
    public IReadOnlySet<INode> Outputs => _outputs;

    public MetaEdge(
        long id,
        string name,
        IEnumerable<INode> inputs,
        IEnumerable<INode> outputs,
        int typeId = 200,
        DateTime? createdAtUtc = null)
        : base(id, name, typeId, createdAtUtc)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        ArgumentNullException.ThrowIfNull(outputs);

        _inputs = new HashSet<INode>(inputs);
        _outputs = new HashSet<INode>(outputs);

        if (_inputs.Count == 0)
            throw new ArgumentException("Входное множество метаребра In(me) не может быть пустым.", nameof(inputs));

        if (_outputs.Count == 0)
            throw new ArgumentException("Выходное множество метаребра Out(me) не может быть пустым.", nameof(outputs));
    }

    public bool CanFire(IReadOnlySet<INode> availableNodes, DateTime? asOfUtc = null)
    {
        ArgumentNullException.ThrowIfNull(availableNodes);

        if (asOfUtc.HasValue)
        {
            if (!StateHistory.IsActiveAt(asOfUtc.Value))
                return false;

            foreach (var input in _inputs)
            {
                if (!input.StateHistory.IsActiveAt(asOfUtc.Value) || !availableNodes.Contains(input))
                    return false;
            }
            return true;
        }

        if (!StateHistory.IsCurrentlyActive)
            return false;

        foreach (var input in _inputs)
        {
            if (!input.StateHistory.IsCurrentlyActive || !availableNodes.Contains(input))
                return false;
        }

        return true;
    }
}