using Metagraph.Core.Temporal;

namespace Metagraph.Core.Abstractions;

/// <summary>
/// Базовый контракт любого элемента метаграфа MG = (V, MV, E, ME).
/// Обеспечивает сквозную идентификацию, типизацию и темпоральность.
/// </summary>
public interface IMetagraphElement
{
    /// <summary>
    /// Уникальный идентификатор элемента (nodeid / linkid).
    /// </summary>
    long Id { get; }

    /// <summary>
    /// Символьное наименование элемента.
    /// </summary>
    string Name { get; }

    /// <summary>
    /// Идентификатор типа элемента из справочника (nodetypes / linktypes).
    /// </summary>
    int TypeId { get; }

    /// <summary>
    /// История существования элемента во времени.
    /// </summary>
    TemporalStateHistory StateHistory { get; }

    /// <summary>
    /// Словарь темпоральных атрибутов элемента.
    /// </summary>
    IReadOnlyDictionary<string, TemporalAttribute> Attributes { get; }

    /// <summary>
    /// Устанавливает или обновляет значение атрибута с привязкой ко времени.
    /// </summary>
    void SetAttribute<T>(string name, T value, DateTime? timestampUtc = null);

    /// <summary>
    /// Получает типизированное значение атрибута (текущее или на момент времени <paramref name="asOfUtc"/>).
    /// </summary>
    T? GetAttributeValue<T>(string name, DateTime? asOfUtc = null);
}