using MetaGraph.Linq;

namespace MetaGraph.Temporal;

/// <summary>Запись истории значения атрибута.</summary>
public sealed record AttributeVersion(DateTimeOffset Time, object? Value);

/// <summary>
/// Темпоральное значение атрибута: каждое изменение хранится отдельной записью
/// (модель mutability/temporality из статьи Гапанюка о хранилище метаграфов).
/// </summary>
public sealed class TemporalValue
{
    private readonly List<AttributeVersion> _history = new();

    public IReadOnlyList<AttributeVersion> History => _history;

    public TemporalValue(object? initial, DateTimeOffset? since = null)
        => _history.Add(new AttributeVersion(since ?? DateTimeOffset.MinValue, initial));

    /// <summary>Зафиксировать новое значение с момента time.</summary>
    public void Set(object? value, DateTimeOffset time) => _history.Add(new AttributeVersion(time, value));

    /// <summary>Значение на момент time (последняя версия не позже time).</summary>
    public object? ValueAt(DateTimeOffset time)
        => _history.Where(v => v.Time <= time).OrderBy(v => v.Time).LastOrDefault()?.Value;
}

public static class TemporalElementExtensions
{
    /// <summary>Установить темпоральный атрибут (fluent).</summary>
    public static MetaGraphElement SetTemporalAttribute(this MetaGraphElement element,
        string key, object? value, DateTimeOffset? since = null)
    {
        if (element.Attributes.TryGetValue(key, out var existing) && existing is TemporalValue tv)
            tv.Set(value, since ?? DateTimeOffset.Now);
        else
            element.Attributes[key] = new TemporalValue(value, since);
        return element;
    }

    /// <summary>Изменить темпоральный атрибут (добавить версию).</summary>
    public static MetaGraphElement VersionAttribute(this MetaGraphElement element,
        string key, object? value, DateTimeOffset time)
    {
        if (element.Attributes.TryGetValue(key, out var existing) && existing is TemporalValue tv)
            tv.Set(value, time);
        else
            element.Attributes[key] = new TemporalValue(value, time);
        return element;
    }
}

/// <summary>
/// Согласованный снимок метаграфа на момент времени: состав метавершин,
/// существование связей и значения атрибутов — всё на один момент.
/// </summary>
public sealed class MetaGraphSnapshot
{
    public DateTimeOffset Moment { get; }
    private readonly MetaGraph _graph;

    internal MetaGraphSnapshot(MetaGraph graph, DateTimeOffset moment)
    {
        _graph = graph;
        Moment = moment;
    }

    private bool Alive(MetaGraphElement e) => e.IsAliveAt(Moment);

    /// <summary>Вершины, существовавшие на момент снимка (все уровни).</summary>
    public IEnumerable<Vertex> Vertices =>
        Linq.MetaGraphLinqExtensions.AllVertices(_graph).Where(Alive);

    /// <summary>Метавершины на момент снимка.</summary>
    public IEnumerable<MetaVertex> MetaVertices => Vertices.OfType<MetaVertex>();

    /// <summary>Рёбра, существовавшие на момент снимка (все уровни).</summary>
    public IEnumerable<Edge> Edges =>
        Linq.MetaGraphLinqExtensions.AllEdges(_graph)
            .Where(e => Alive(e) && Alive(e.Source) && Alive(e.Target));

    /// <summary>Все живые элементы на момент снимка.</summary>
    public IEnumerable<MetaGraphElement> Elements =>
        Linq.MetaGraphLinqExtensions.AllElements(_graph).Where(Alive);

    /// <summary>Значение атрибута элемента на момент снимка.</summary>
    public object? AttributeValue(MetaGraphElement element, string key)
    {
        if (!Alive(element)) return null;
        if (!element.Attributes.TryGetValue(key, out var v)) return null;
        return v is TemporalValue tv ? tv.ValueAt(Moment) : v;
    }

    /// <summary>Типизированное значение атрибута на момент снимка.</summary>
    public T? AttributeValue<T>(MetaGraphElement element, string key)
        => AttributeValue(element, key) is T t ? t : default;

    /// <summary>Метавершины, в которые входил элемент на момент снимка.</summary>
    public IEnumerable<MetaVertex> Membership(MetaGraphElement element)
        => Alive(element) ? element.Ancestors().Where(Alive) : Enumerable.Empty<MetaVertex>();
}

public static class SnapshotExtensions
{
    /// <summary>
    /// AsOf — восстановить согласованное состояние метаграфа на заданный момент:
    /// атрибуты, состав метавершин и существование связей.
    /// </summary>
    public static MetaGraphSnapshot AsOf(this MetaGraph graph, DateTimeOffset moment)
        => new(graph, moment);
}
