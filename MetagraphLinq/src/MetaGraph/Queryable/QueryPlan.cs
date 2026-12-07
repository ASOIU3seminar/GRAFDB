using System.Collections;
using System.Linq.Expressions;

namespace MetaGraph.Queryable;

/// <summary>Узлы промежуточного плана запроса (Query Planner из архитектуры).</summary>
public abstract record QueryPlanNode;
public sealed record ScanNode(IEnumerable Source, string SourceName) : QueryPlanNode;
public sealed record FilterNode(LambdaExpression Predicate) : QueryPlanNode;
public sealed record ProjectNode(LambdaExpression Selector) : QueryPlanNode;
public sealed record OrderByNode(LambdaExpression KeySelector, bool Descending) : QueryPlanNode;
public sealed record LimitNode(int Count) : QueryPlanNode;
public sealed record SkipNode(int Count) : QueryPlanNode;
/// <summary>Операция, специфичная для метаграфа (точка расширения под транслятор в SQL).</summary>
public sealed record GraphOpNode(string Operation, IReadOnlyList<Expression> Arguments) : QueryPlanNode;

/// <summary>
/// Промежуточный план запроса: цепочка от Scan к ограничению.
/// Пример вывода: Limit(10) → Filter(Id > 100) → Scan(Vertices).
/// </summary>
public sealed class QueryPlan
{
    /// <summary>Узлы от внешнего оператора к скану (порядок вывода).</summary>
    public IReadOnlyList<QueryPlanNode> Nodes { get; }

    /// <summary>Имя терминальной операции (Count, First, ...), если запрос её завершает.</summary>
    public string? Terminal { get; }

    private QueryPlan(List<QueryPlanNode> nodes, string? terminal)
    {
        Nodes = nodes;
        Terminal = terminal;
    }

    private static readonly HashSet<string> TerminalOps = new()
        { "Count", "LongCount", "Any", "All", "First", "FirstOrDefault",
          "Single", "SingleOrDefault", "Last", "LastOrDefault", "Sum", "Min", "Max", "Average" };

    /// <summary>Разбор дерева выражения LINQ в план (Expression Analyzer).</summary>
    public static QueryPlan FromExpression(Expression expression)
    {
        var nodes = new List<QueryPlanNode>();
        string? terminal = null;
        var current = expression;

        while (current is MethodCallExpression call)
        {
            var name = call.Method.Name;
            if (TerminalOps.Contains(name))
            {
                terminal = name;
                current = call.Arguments[0];
                continue;
            }
            switch (name)
            {
                case "Where":
                    nodes.Add(new FilterNode(Unquote(call.Arguments[1])));
                    break;
                case "Select":
                    nodes.Add(new ProjectNode(Unquote(call.Arguments[1])));
                    break;
                case "OrderBy":
                    nodes.Add(new OrderByNode(Unquote(call.Arguments[1]), false));
                    break;
                case "OrderByDescending":
                    nodes.Add(new OrderByNode(Unquote(call.Arguments[1]), true));
                    break;
                case "ThenBy":
                    nodes.Add(new OrderByNode(Unquote(call.Arguments[1]), false));
                    break;
                case "ThenByDescending":
                    nodes.Add(new OrderByNode(Unquote(call.Arguments[1]), true));
                    break;
                case "Take":
                    nodes.Add(new LimitNode((int)((ConstantExpression)call.Arguments[1]).Value!));
                    break;
                case "Skip":
                    nodes.Add(new SkipNode((int)((ConstantExpression)call.Arguments[1]).Value!));
                    break;
                default:
                    nodes.Add(new GraphOpNode(name, call.Arguments.Skip(1).ToList()));
                    break;
            }
            current = call.Arguments[0];
        }

        if (current is ConstantExpression constant && constant.Value is IMetaQueryableSource mqs)
            nodes.Add(new ScanNode(mqs.RootSource, mqs.SourceName));
        else if (current is ConstantExpression constant2 && constant2.Value is IEnumerable source)
            nodes.Add(new ScanNode(source, source.GetType().Name));
        else if (current is MemberExpression member && member.Expression is ConstantExpression holder
                 && member.Member is System.Reflection.FieldInfo field
                 && field.GetValue(holder.Value) is IEnumerable captured)
            nodes.Add(new ScanNode(captured, member.Member.Name));
        else
            nodes.Add(new ScanNode(new object[0], "<unknown>"));

        return new QueryPlan(nodes, terminal);
    }

    private static LambdaExpression Unquote(Expression e)
        => (LambdaExpression)((UnaryExpression)e).Operand;

    /// <summary>План в читаемом виде: Limit(10) → Filter(...) → Scan(Nodes).</summary>
    public override string ToString()
    {
        var parts = Nodes.Select(n => n switch
        {
            LimitNode l => $"Limit({l.Count})",
            SkipNode s => $"Skip({s.Count})",
            FilterNode f => $"Filter({f.Predicate.Body})",
            ProjectNode p => $"Project({p.Selector.Body})",
            OrderByNode o => $"OrderBy({o.KeySelector.Body}{(o.Descending ? " desc" : "")})",
            GraphOpNode g => $"GraphOp({g.Operation})",
            ScanNode s => $"Scan({s.SourceName})",
            _ => n.ToString() ?? "?"
        });
        var plan = string.Join(" → ", parts);
        return Terminal is null ? plan : $"{Terminal} ← {plan}";
    }
}
