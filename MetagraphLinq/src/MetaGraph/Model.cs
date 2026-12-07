using System.Collections;

namespace MetaGraph;

/// <summary>Статус элемента в темпоральной модели (добавление → отключение → восстановление).</summary>
public enum ElementStatus { Active, Disabled }

/// <summary>Событие жизненного цикла элемента.</summary>
public sealed record LifecycleEvent(DateTimeOffset Time, ElementStatus Status);

/// <summary>
/// Базовый элемент аннотируемой метаграфовой модели (вершина, метавершина, ребро).
/// Аннотации хранятся как атрибуты "ключ-значение" (по модели Гапанюка).
/// </summary>
public abstract class MetaGraphElement
{
    public string Id { get; }
    public string Name { get; set; }

    /// <summary>Атрибуты (аннотации) элемента метаграфа.</summary>
    public Dictionary<string, object?> Attributes { get; } = new();

    /// <summary>Метавершина, внутри которой лежит элемент (null — элемент верхнего уровня).</summary>
    public MetaVertex? Parent { get; internal set; }

    /// <summary>Журнал жизненного цикла для темпоральных запросов (AsOf).</summary>
    public List<LifecycleEvent> Lifecycle { get; } = new()
        { new LifecycleEvent(DateTimeOffset.MinValue, ElementStatus.Active) };

    protected MetaGraphElement(string id, string name)
    {
        Id = id;
        Name = name;
    }

    /// <summary>Отключить элемент с момента time (событийная модель).</summary>
    public MetaGraphElement Disable(DateTimeOffset time)
    {
        Lifecycle.Add(new LifecycleEvent(time, ElementStatus.Disabled));
        return this;
    }

    /// <summary>Восстановить элемент с момента time.</summary>
    public MetaGraphElement Restore(DateTimeOffset time)
    {
        Lifecycle.Add(new LifecycleEvent(time, ElementStatus.Active));
        return this;
    }

    /// <summary>Существовал ли элемент (был активен) на момент time.</summary>
    public bool IsAliveAt(DateTimeOffset time)
        => Lifecycle.Where(e => e.Time <= time).OrderBy(e => e.Time).LastOrDefault()?.Status
           == ElementStatus.Active;

    /// <summary>Типизированное чтение атрибута. default, если атрибута нет или тип не совпал.</summary>
    public T? GetAttribute<T>(string key)
        => Attributes.TryGetValue(key, out var v) && v is T t ? t : default;

    /// <summary>Есть ли атрибут с данным ключом.</summary>
    public bool HasAttribute(string key) => Attributes.ContainsKey(key);

    /// <summary>Установить атрибут (fluent).</summary>
    public MetaGraphElement SetAttribute(string key, object? value)
    {
        Attributes[key] = value;
        return this;
    }

    public override string ToString() => $"{GetType().Name}({Id}: {Name})";
}

/// <summary>Вершина метаграфа.</summary>
public class Vertex : MetaGraphElement
{
    public Vertex(string id, string name) : base(id, name) { }
}

/// <summary>
/// Метавершина — вершина, содержащая внутри себя вложенный метаграф.
/// </summary>
public class MetaVertex : Vertex
{
    public MetaGraph Inner { get; }

    public MetaVertex(string id, string name) : base(id, name)
        => Inner = new MetaGraph { Owner = this };

    /// <summary>Метавершина с готовым содержимым.</summary>
    public MetaVertex(string id, string name, MetaGraph inner) : base(id, name)
    {
        Inner = inner;
        Inner.Owner = this;
        foreach (var v in Inner.Vertices) v.Parent = this;
        foreach (var e in Inner.Edges) e.Parent = this;
    }
}

/// <summary>Направленное ребро метаграфа (может связывать вершины и метавершины).</summary>
public class Edge : MetaGraphElement
{
    public Vertex Source { get; }
    public Vertex Target { get; }

    public Edge(string id, string name, Vertex source, Vertex target) : base(id, name)
    {
        Source = source;
        Target = target;
    }

    public override string ToString() => $"Edge({Id}: {Source.Name} -> {Target.Name})";
}

/// <summary>
/// Метаребро (ME из модели MG = (V, MV, E, ME)) — ребро, которое само
/// содержит вложенный фрагмент графа и/или связывает метавершины.
/// </summary>
public class MetaEdge : Edge
{
    /// <summary>Вложенный фрагмент графа, аннотирующий связь.</summary>
    public MetaGraph Fragment { get; }

    public MetaEdge(string id, string name, Vertex source, Vertex target) : base(id, name, source, target)
        => Fragment = new MetaGraph();

    public MetaEdge(string id, string name, Vertex source, Vertex target, MetaGraph fragment)
        : base(id, name, source, target)
        => Fragment = fragment;

    public override string ToString() => $"MetaEdge({Id}: {Source.Name} -> {Target.Name})";
}

/// <summary>
/// Метаграф — набор направленных отображений множества в множество.
/// Верхний уровень графа или содержимое метавершины (Owner).
/// </summary>
public class MetaGraph : IEnumerable<MetaGraphElement>
{
    private readonly List<Vertex> _vertices = new();
    private readonly List<Edge> _edges = new();

    /// <summary>Метавершина-владелец (null для корневого графа).</summary>
    public MetaVertex? Owner { get; internal set; }

    public IReadOnlyList<Vertex> Vertices => _vertices;
    public IReadOnlyList<Edge> Edges => _edges;

    public TVertex AddVertex<TVertex>(TVertex vertex) where TVertex : Vertex
    {
        vertex.Parent = Owner;
        _vertices.Add(vertex);
        return vertex;
    }

    public Vertex AddVertex(string id, string name) => AddVertex(new Vertex(id, name));

    public MetaVertex AddMetaVertex(string id, string name) => AddVertex(new MetaVertex(id, name));

    public Edge AddEdge(string id, string name, Vertex source, Vertex target)
    {
        var edge = new Edge(id, name, source, target) { Parent = Owner };
        _edges.Add(edge);
        return edge;
    }

    /// <summary>Добавить метаребро (ребро с собственным вложенным графом).</summary>
    public MetaEdge AddMetaEdge(string id, string name, Vertex source, Vertex target)
    {
        var edge = new MetaEdge(id, name, source, target) { Parent = Owner };
        _edges.Add(edge);
        return edge;
    }

    /// <summary>Включить существующую вершину в граф (перенос, подграфы).</summary>
    public TVertex IncludeVertex<TVertex>(TVertex vertex) where TVertex : Vertex
    {
        vertex.Parent = Owner;
        _vertices.Add(vertex);
        return vertex;
    }

    /// <summary>Включить существующее ребро в граф (перенос, подграфы).</summary>
    public Edge IncludeEdge(Edge edge)
    {
        edge.Parent = Owner;
        _edges.Add(edge);
        return edge;
    }

    /// <summary>Все элементы верхнего уровня (вершины + рёбра).</summary>
    public IEnumerator<MetaGraphElement> GetEnumerator()
    {
        foreach (var v in _vertices) yield return v;
        foreach (var e in _edges) yield return e;
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
