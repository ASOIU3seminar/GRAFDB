namespace Metagraph.Core.Abstractions.Linq;

/// <summary>
/// Точка расширения для будущего подключения LINQ-провайдера.
/// Сам LINQ в ядре не реализуется, но данный интерфейс позволяет внешнему модулю
/// перехватывать коллекции контекста и доступ к индексам смежности.
/// </summary>
/// <typeparam name="TElement">Тип элемента метаграфа.</typeparam>
public interface IMetagraphQuerySource<out TElement> : IEnumerable<TElement>
    where TElement : IMetagraphElement
{
    /// <summary>
    /// Ссылка на экземпляр хранилища (MetagraphContext) для построения планов обхода.
    /// </summary>
    object StorageContext { get; }

    /// <summary>
    /// Активная временная метка среза (если задана).
    /// </summary>
    DateTime? ActiveTimestampUtc { get; }
}