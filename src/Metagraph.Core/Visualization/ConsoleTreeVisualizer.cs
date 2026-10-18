using System.Text;
using Metagraph.Core.Abstractions;
using Metagraph.Core.Entities;
using Metagraph.Core.Storage;

namespace Metagraph.Core.Visualization;

/// <summary>
/// Формирует наглядное табличное и древовидное представление структуры хранения метаграфа в памяти.
/// </summary>
public static class ConsoleTreeVisualizer
{
    /// <summary>
    /// Генерирует дамп таблиц хранения (Nodes, Edges, LinkPoints).
    /// </summary>
    public static string RenderStorageTables(MetagraphContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var sb = new StringBuilder();

        sb.AppendLine("=== [1] ТАБЛИЦА УЗЛОВ (NODES: V ∪ MV) ===");
        sb.AppendLine($"{"ID",-6} | {"Kind",-12} | {"TypeId",-6} | {"Name",-24} | {"Active",-6} | {"Children"}");
        sb.AppendLine(new string('-', 78));

        foreach (var node in context.Nodes.OrderBy(n => n.Id))
        {
            var kind = node.IsMetaVertex ? "MetaVertex" : "Vertex";
            var active = node.StateHistory.IsCurrentlyActive ? "YES" : "NO";
            var children = node is MetaVertex mv && mv.InnerNodes.Count > 0
                ? string.Join(",", mv.InnerNodes.Select(n => n.Id))
                : "-";
            sb.AppendLine($"{node.Id,-6} | {kind,-12} | {node.TypeId,-6} | {node.Name,-24} | {active,-6} | {children}");
        }

        sb.AppendLine();
        sb.AppendLine("=== [2] ТАБЛИЦА СВЯЗЕЙ (EDGES: E ∪ ME) ===");
        sb.AppendLine($"{"ID",-6} | {"Kind",-12} | {"Inputs In(e)",-18} | {"Outputs Out(e)",-18} | {"Name"}");
        sb.AppendLine(new string('-', 78));

        foreach (var edge in context.Edges.OrderBy(e => e.Id))
        {
            var kind = edge is MetaEdge ? "MetaEdge" : "BinaryEdge";
            var inputs = "{" + string.Join(",", edge.Inputs.Select(i => i.Id)) + "}";
            var outputs = "{" + string.Join(",", edge.Outputs.Select(o => o.Id)) + "}";
            sb.AppendLine($"{edge.Id,-6} | {kind,-12} | {inputs,-18} | {outputs,-18} | {edge.Name}");
        }

        sb.AppendLine();
        sb.AppendLine("=== [3] ИНДЕКС ТОЧЕК ИНЦИДЕНТНОСТИ (LINKPOINTS) ===");
        sb.AppendLine($"{"LinkId",-8} | {"NodeId",-8} | {"Role",-10} | {"CreatedAtUtc"}");
        sb.AppendLine(new string('-', 56));

        foreach (var lp in context.Index.LinkPoints)
        {
            sb.AppendLine($"{lp.LinkId,-8} | {lp.NodeId,-8} | {lp.Role,-10} | {lp.CreatedAtUtc:yyyy-MM-dd HH:mm:ss}");
        }

        return sb.ToString();
    }

    /// <summary>
    /// Строит ASCII-дерево иерархической вложенности для заданной корневой метавершины.
    /// </summary>
    public static string RenderHierarchyTree(MetagraphContext context, long rootMetaVertexId)
    {
        ArgumentNullException.ThrowIfNull(context);
        var root = context.FindElementById(rootMetaVertexId);
        if (root is null)
            return $"[Элемент Id={rootMetaVertexId} не найден]";

        var sb = new StringBuilder();
        var visited = new HashSet<long>();
        RenderNodeRecursive(context, root, sb, "", true, visited);
        return sb.ToString();
    }

    private static void RenderNodeRecursive(
        MetagraphContext context,
        IMetagraphElement current,
        StringBuilder sb,
        string indent,
        bool isLast,
        HashSet<long> visited)
    {
        var marker = isLast ? "└── " : "├── ";
        var kindTag = current switch
        {
            MetaVertex => "[MV]",
            Vertex => "[V]",
            MetaEdge => "[ME]",
            BinaryEdge => "[E]",
            _ => "[?]"
        };

        if (!visited.Add(current.Id))
        {
            sb.AppendLine($"{indent}{marker}{kindTag} {current.Name} (Id:{current.Id}) [ЦИКЛИЧЕСКАЯ ССЫЛКА]");
            return;
        }

        sb.AppendLine($"{indent}{marker}{kindTag} {current.Name} (Id:{current.Id})");

        if (current is MetaVertex)
        {
            var children = context.GetDirectChildren(current.Id).ToList();
            var nextIndent = indent + (isLast ? "    " : "│   ");
            for (int i = 0; i < children.Count; i++)
            {
                RenderNodeRecursive(context, children[i], sb, nextIndent, i == children.Count - 1, visited);
            }
        }
    }
}