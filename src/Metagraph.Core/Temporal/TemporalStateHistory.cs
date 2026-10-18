using Metagraph.Core.Primitives;

namespace Metagraph.Core.Temporal;

/// <summary>
/// Управляет историей существования структурного элемента (аналог таблицы temporal_immutables).
/// Реализует журнал переходов Created -> Disabled -> Restored.
/// </summary>
public sealed class TemporalStateHistory
{
    private readonly List<TemporalRecord<ElementStatus>> _timeline = new();

    /// <summary>
    /// Полная хронологическая цепочка смен статусов элемента.
    /// </summary>
    public IReadOnlyList<TemporalRecord<ElementStatus>> Timeline => _timeline;

    public TemporalStateHistory(DateTime initialCreationUtc)
    {
        _timeline.Add(new TemporalRecord<ElementStatus>(ElementStatus.Created, initialCreationUtc));
    }

    /// <summary>
    /// Фиксирует смену статуса элемента в момент времени <paramref name="timestampUtc"/>.
    /// </summary>
    public void ChangeStatus(ElementStatus newStatus, DateTime timestampUtc)
    {
        if (_timeline.Count > 0)
        {
            var last = _timeline[^1];
            if (timestampUtc < last.ValidFromUtc)
            {
                throw new InvalidOperationException(
                    $"Нарушение монотонности шкалы времени: новая метка ({timestampUtc:O}) меньше предыдущей ({last.ValidFromUtc:O}).");
            }

            _timeline[^1] = last with { ValidToUtc = timestampUtc };
        }

        _timeline.Add(new TemporalRecord<ElementStatus>(newStatus, timestampUtc));
    }

    /// <summary>
    /// Определяет статус элемента на заданный момент времени.
    /// </summary>
    public ElementStatus? GetStatusAt(DateTime timestampUtc)
    {
        for (int i = _timeline.Count - 1; i >= 0; i--)
        {
            if (_timeline[i].IsValidAt(timestampUtc))
                return _timeline[i].Value;
        }
        return null;
    }

    /// <summary>
    /// Проверяет, активен ли элемент на заданный момент времени.
    /// </summary>
    public bool IsActiveAt(DateTime timestampUtc)
    {
        var status = GetStatusAt(timestampUtc);
        return status is ElementStatus.Created or ElementStatus.Restored;
    }

    /// <summary>
    /// Проверяет, активен ли элемент в настоящий момент (по последней записи).
    /// </summary>
    public bool IsCurrentlyActive =>
        _timeline.Count > 0 && _timeline[^1].Value is ElementStatus.Created or ElementStatus.Restored;
}