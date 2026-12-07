using System.Collections;
using System.Linq.Expressions;

namespace MetaGraph.Queryable;

/// <summary>
/// Исполнитель плана запроса. Сейчас — in-memory (компиляция лямбд в делегаты);
/// интерфейс — точка подключения SQL Translator + Executor (PostgreSQL/Npgsql)
/// из целевой архитектуры.
/// </summary>
public interface IMetaQueryExecutor
{
    IEnumerable Execute(QueryPlan plan);
}

/// <summary>In-memory исполнитель плана (LINQ-to-Objects по скомпилированным узлам).</summary>
public sealed class InMemoryExecutor : IMetaQueryExecutor
{
    public IEnumerable Execute(QueryPlan plan)
    {
        // узлы хранятся от внешнего оператора к скану — исполняем от скана наружу
        IEnumerable result = new object[0];
        foreach (var node in plan.Nodes.Reverse())
        {
            result = node switch
            {
                ScanNode scan => scan.Source,
                FilterNode f => Where(result, f),
                ProjectNode p => Select(result, p),
                OrderByNode o => OrderBy(result, o),
                LimitNode l => Take(result, l.Count),
                SkipNode s => Skip(result, s.Count),
                GraphOpNode g => throw new NotSupportedException(
                    $"Операция '{g.Operation}' требует транслятора (PostgreSQL-адаптер в дорожной карте)"),
                _ => result
            };
        }
        return result;
    }

    private static IEnumerable Where(IEnumerable source, FilterNode f)
    {
        var predicate = f.Predicate.Compile();
        foreach (var item in source)
            if ((bool)predicate.DynamicInvoke(item)!)
                yield return item;
    }

    private static IEnumerable Select(IEnumerable source, ProjectNode p)
    {
        var selector = p.Selector.Compile();
        foreach (var item in source)
            yield return selector.DynamicInvoke(item)!;
    }

    private static IEnumerable OrderBy(IEnumerable source, OrderByNode o)
    {
        var keySelector = o.KeySelector.Compile();
        var items = source.Cast<object>().ToList();
        items.Sort((a, b) => Comparer<object>.Default.Compare(
            keySelector.DynamicInvoke(a), keySelector.DynamicInvoke(b)));
        if (o.Descending) items.Reverse();
        return items;
    }

    private static IEnumerable Take(IEnumerable source, int count)
    {
        foreach (var item in source)
        {
            if (count-- <= 0) yield break;
            yield return item;
        }
    }

    private static IEnumerable Skip(IEnumerable source, int count)
    {
        foreach (var item in source)
        {
            if (count-- > 0) continue;
            yield return item;
        }
    }
}

/// <summary>IQueryProvider: строит план из дерева выражения и отдаёт исполнителю.</summary>
public sealed class MetaQueryProvider : IQueryProvider
{
    private readonly IMetaQueryExecutor _executor;

    public MetaQueryProvider(IMetaQueryExecutor? executor = null)
        => _executor = executor ?? new InMemoryExecutor();

    public IQueryable CreateQuery(Expression expression)
        => (IQueryable)Activator.CreateInstance(
            typeof(MetaQueryable<>).MakeGenericType(
                expression.Type.GetGenericArguments().FirstOrDefault() ?? typeof(object)),
            this, expression)!;

    public IQueryable<TElement> CreateQuery<TElement>(Expression expression)
        => new MetaQueryable<TElement>(this, expression);

    public object? Execute(Expression expression) => Execute<object>(expression);

    public TResult Execute<TResult>(Expression expression)
    {
        var plan = QueryPlan.FromExpression(expression);
        var data = _executor.Execute(plan).Cast<object>().ToList();

        if (typeof(TResult) != typeof(object) && data is TResult direct)
            return direct;

        return plan.Terminal switch
        {
            "Count" => (TResult)(object)data.Count,
            "LongCount" => (TResult)(object)(long)data.Count,
            "Any" => (TResult)(object)(data.Count > 0),
            "First" => (TResult)data.First(),
            "FirstOrDefault" => (TResult)(object)data.FirstOrDefault()!,
            "Single" => (TResult)data.Single(),
            "SingleOrDefault" => (TResult)(object)data.SingleOrDefault()!,
            "Last" => (TResult)data.Last(),
            "LastOrDefault" => (TResult)(object)data.LastOrDefault()!,
            null => (TResult)(object)data,
            var op => throw new NotSupportedException($"Терминальная операция '{op}' не поддержана")
        };
    }

    internal IEnumerable ExecuteEnumerable(Expression expression)
        => _executor.Execute(QueryPlan.FromExpression(expression));

    /// <summary>План запроса без выполнения (для отладки и оптимизатора).</summary>
    public static string Explain(Expression expression) => QueryPlan.FromExpression(expression).ToString();
}

/// <summary>Доступ к корневому источнику MetaQueryable для построения плана.</summary>
public interface IMetaQueryableSource
{
    IEnumerable RootSource { get; }
    string SourceName { get; }
}

/// <summary>Корневая обёртка IQueryable над источником элементов метаграфа.</summary>
public class MetaQueryable<T> : IOrderedQueryable<T>, IMetaQueryableSource
{
    private readonly MetaQueryProvider _provider;
    private readonly IEnumerable<T>? _root;
    private readonly string _sourceName;

    public Expression Expression { get; }
    public Type ElementType => typeof(T);
    public IQueryProvider Provider => _provider;

    IEnumerable IMetaQueryableSource.RootSource => _root ?? this;
    string IMetaQueryableSource.SourceName => _sourceName;

    /// <summary>Корневой запрос над IEnumerable-источником.</summary>
    public MetaQueryable(MetaQueryProvider provider, IEnumerable<T> source, string? sourceName = null)
    {
        _provider = provider;
        _root = source;
        _sourceName = sourceName ?? typeof(T).Name;
        Expression = Expression.Constant(this);
    }

    public MetaQueryable(MetaQueryProvider provider, Expression expression)
    {
        _provider = provider;
        _sourceName = typeof(T).Name;
        Expression = expression;
    }

    public IEnumerator<T> GetEnumerator()
        => _provider.ExecuteEnumerable(Expression).Cast<T>().GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
