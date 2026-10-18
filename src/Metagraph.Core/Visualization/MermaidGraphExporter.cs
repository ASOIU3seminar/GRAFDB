using System.Text;
using Metagraph.Core.Entities;
using Metagraph.Core.Storage;

namespace Metagraph.Core.Visualization;

/// <summary>
/// Экспортирует топологию метаграфа (вершины, вложенные метавершины и метарёбра)
/// в текстовый формат диаграмм Mermaid (flowchart LR).
/// </summary>
public static class MermaidGraphExporter
{
    public static string Export(MetagraphContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var sb = new StringBuilder();
        sb.AppendLine("flowchart LR");

        var renderedInsideSubgraph = new HashSet<long>();

        // 1. Рендеринг метавершин как вложенных subgraph-блоков
        foreach (var mv in context.MetaVertices.OrderBy(m => m.Id))
        {
            sb.AppendLine($"    subgraph MV_{mv.Id} [\"Метавершина [{mv.Id}]: {mv.Name}\"]");
            foreach (var inner in mv.InnerNodes.OrderBy(n => n.Id))
            {
                var nodeToken = inner.IsMetaVertex ? $"MV_{inner.Id}" : $"N_{inner.Id}";
                sb.AppendLine($"        {nodeToken}([\"{inner.Name} (Id:{inner.Id})\"])");
                renderedInsideSubgraph.Add(inner.Id);
            }
            sb.AppendLine("    end");
        }

        // 2. Рендеринг свободных атомарных вершин
        foreach (var v in context.Vertices.OrderBy(v => v.Id))
        {
            if (!renderedInsideSubgraph.Contains(v.Id))
            {
                sb.AppendLine($"    N_{v.Id}([\"{v.Name} (Id:{v.Id})\"])");
            }
        }

        // 3. Рендеринг бинарных рёбер и многоместных метарёбер
        foreach (var edge in context.Edges.OrderBy(e => e.Id))
        {
            if (edge is BinaryEdge be)
            {
                var srcPrefix = be.Source.IsMetaVertex ? "MV" : "N";
                var dstPrefix = be.Target.IsMetaVertex ? "MV" : "N";
                sb.AppendLine($"    {srcPrefix}_{be.Source.Id} -->|\"{be.Name}\"| {dstPrefix}_{be.Target.Id}");
            }
            else if (edge is MetaEdge me)
            {
                sb.AppendLine($"    ME_{me.Id}{{{{\"Метаребро [{me.Id}]: {me.Name}\"}}}}");
                foreach (var inp in me.Inputs.OrderBy(i => i.Id))
                {
                    var p = inp.IsMetaVertex ? "MV" : "N";
                    sb.AppendLine($"    {p}_{inp.Id} -.->|In| ME_{me.Id}");
                }
                foreach (var outp in me.Outputs.OrderBy(o => o.Id))
                {
                    var p = outp.IsMetaVertex ? "MV" : "N";
                    sb.AppendLine($"    ME_{me.Id} ==>|Out| {p}_{outp.Id}");
                }
            }
        }

        return sb.ToString();
    }
}