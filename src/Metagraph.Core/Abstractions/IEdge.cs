namespace Metagraph.Core.Abstractions;

/// <summary>
/// Обобщенный контракт направленной связи метаграфа (бинарное ребро E или метаребро ME).
/// </summary>
public interface IEdge : IMetagraphElement
{
    /// <summary>
    /// Входное множество узлов In(e).
    /// </summary>
    IReadOnlySet<INode> Inputs { get; }

    /// <summary>
    /// Выходное множество узлов Out(e).
    /// </summary>
    IReadOnlySet<INode> Outputs { get; }

    /// <summary>
    /// Правило активации (Firing Condition): проверяет, покрыто ли всё входное множество In(e)
    /// множеством доступных узлов с учетом их активности на момент времени <paramref name="asOfUtc"/>.
    /// </summary>
    bool CanFire(IReadOnlySet<INode> availableNodes, DateTime? asOfUtc = null);
}