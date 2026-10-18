namespace Metagraph.Core.Primitives;

/// <summary>
/// Представление записи таблицы инцидентности (linkpoints).
/// Связывает идентификатор связи или метавершины с целевым элементом и его ролью.
/// </summary>
/// <param name="LinkId">Идентификатор ребра, метаребра или родительской метавершины.</param>
/// <param name="NodeId">Идентификатор привязанного элемента графа.</param>
/// <param name="Role">Функциональная роль элемента в связи.</param>
/// <param name="CreatedAtUtc">Временная метка регистрации связи (UTC).</param>
public readonly record struct LinkPoint(
    long LinkId,
    long NodeId,
    LinkRole Role,
    DateTime CreatedAtUtc
);