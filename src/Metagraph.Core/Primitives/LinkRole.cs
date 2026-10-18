namespace Metagraph.Core.Primitives;

/// <summary>
/// Роль узла в таблице инцидентности (linkpoints).
/// </summary>
public enum LinkRole
{
    /// <summary>
    /// Входная вершина ребра или метаребра In(e).
    /// </summary>
    Input = 1,

    /// <summary>
    /// Выходная вершина ребра или метаребра Out(e).
    /// </summary>
    Output = 2,

    /// <summary>
    /// Родительский контейнер (метавершина).
    /// </summary>
    Parent = 3,

    /// <summary>
    /// Вложенный элемент внутри метавершины.
    /// </summary>
    Child = 4
}