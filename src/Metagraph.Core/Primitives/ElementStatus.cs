namespace Metagraph.Core.Primitives;

/// <summary>
/// Статус жизненного цикла элемента метаграфа (отражение справочника immstatuses).
/// </summary>
public enum ElementStatus
{
    /// <summary>
    /// Элемент создан и активен.
    /// </summary>
    Created = 1,

    /// <summary>
    /// Элемент логически отключен (удален в рамках подхода Append-Only).
    /// </summary>
    Disabled = 2,

    /// <summary>
    /// Элемент повторно активирован после отключения.
    /// </summary>
    Restored = 3
}