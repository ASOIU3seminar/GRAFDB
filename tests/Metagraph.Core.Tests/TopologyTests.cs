using Metagraph.Core.Abstractions;
using Metagraph.Core.Entities;
using Metagraph.Core.Primitives;
using Metagraph.Core.Storage;
using Metagraph.Core.Visualization;
using Xunit;

namespace Metagraph.Core.Tests;

/// <summary>
/// Набор модульных тестов для проверки топологии метаграфа MG = (V, MV, E, ME),
/// индексов смежности высших порядков, правил активации метарёбер и алгоритмов обхода.
/// </summary>
public sealed class TopologyTests
{
    [Fact]
    public void MetaVertex_Duality_CanContainSubgraphAndActAsEdgeInput()
    {
        // Arrange
        var context = new MetagraphContext();
        var v1 = context.AddVertex(1, "Source_Table_CRM");
        var v2 = context.AddVertex(2, "Source_Table_ERP");
        var v3 = context.AddVertex(3, "DWH_Sales_Mart");

        // Метавершина представляет ETL-конвейер, содержащий v1 и v2
        var etlMetaVertex = context.AddMetaVertex(10, "ETL_Staging_Container");
        context.AttachToMetaVertex(etlMetaVertex, v1);
        context.AttachToMetaVertex(etlMetaVertex, v2);

        // Act: Метавершина сама выступает входным узлом для метаребра верхнего уровня
        var publishEdge = context.AddMetaEdge(
            100,
            "Publish_To_Mart",
            inputs: new INode[] { etlMetaVertex },
            outputs: new INode[] { v3 });

        // Assert
        Assert.True(etlMetaVertex.IsMetaVertex);
        Assert.Equal(2, etlMetaVertex.InnerNodes.Count);
        Assert.Contains(etlMetaVertex, publishEdge.Inputs);
        Assert.Contains(100L, context.Index.GetConsumingEdges(etlMetaVertex.Id));
    }

    [Fact]
    public void MetaVertex_DirectSelfContainment_ThrowsInvalidOperationException()
    {
        var context = new MetagraphContext();
        var mv = context.AddMetaVertex(1, "Self_Container");

        Assert.Throws<InvalidOperationException>(() =>
            context.AttachToMetaVertex(mv, mv));
    }

    [Fact]
    public void MetaEdge_FiringRule_FiresOnlyWhenAllInputsAreAvailable()
    {
        // Arrange: правило A ∧ B ∧ C => D ∧ E
        var context = new MetagraphContext();
        var vA = context.AddVertex(1, "Fact_A");
        var vB = context.AddVertex(2, "Fact_B");
        var vC = context.AddVertex(3, "Fact_C");
        var vD = context.AddVertex(4, "Result_D");
        var vE = context.AddVertex(5, "Result_E");

        var ruleEdge = context.AddMetaEdge(
            50,
            "Composite_Inference_Rule",
            inputs: [vA, vB, vC],
            outputs: [vD, vE]);

        var partialKnowledge = new HashSet<INode> { vA, vB };
        var fullKnowledge = new HashSet<INode> { vA, vB, vC };

        // Act & Assert
        Assert.False(ruleEdge.CanFire(partialKnowledge));
        Assert.True(ruleEdge.CanFire(fullKnowledge));
    }

    [Fact]
    public void HighOrderAdjacencyIndex_RegistersLinkPointsAndProvidesFastLookups()
    {
        // Arrange
        var context = new MetagraphContext();
        var v1 = context.AddVertex(1, "In_1");
        var v2 = context.AddVertex(2, "In_2");
        var v3 = context.AddVertex(3, "Out_1");
        var mv = context.AddMetaVertex(10, "Group_MV");

        context.AttachToMetaVertex(mv, v1);
        var me = context.AddMetaEdge(200, "Transform", [v1, v2], [v3]);

        // Act & Assert
        Assert.Contains(me.Id, context.Index.GetConsumingEdges(v1.Id));
        Assert.Contains(me.Id, context.Index.GetConsumingEdges(v2.Id));
        Assert.Contains(me.Id, context.Index.GetProducingEdges(v3.Id));
        Assert.Contains(v1.Id, context.Index.GetChildrenIds(mv.Id));
        Assert.Contains(mv.Id, context.Index.GetParentIds(v1.Id));

        // Проверка формирования записей LinkPoints (2 на вложенность Parent/Child + 3 на входы/выходы метаребра)
        Assert.Equal(5, context.Index.LinkPoints.Count);
        Assert.Contains(context.Index.LinkPoints, lp => lp.LinkId == 200 && lp.NodeId == 1 && lp.Role == LinkRole.Input);
        Assert.Contains(context.Index.LinkPoints, lp => lp.LinkId == 200 && lp.NodeId == 3 && lp.Role == LinkRole.Output);
    }

    [Fact]
    public void GetAllDescendants_TraversesMultiLevelHierarchy_AndPreventsInfiniteCycles()
    {
        // Arrange: строим иерархию MV1 -> MV2 -> MV3 -> V1 и добавляем искусственный цикл MV3 -> MV1
        var context = new MetagraphContext();
        var mv1 = context.AddMetaVertex(1, "Level_1_Root");
        var mv2 = context.AddMetaVertex(2, "Level_2_Subsystem");
        var mv3 = context.AddMetaVertex(3, "Level_3_Module");
        var leafVertex = context.AddVertex(4, "Leaf_Sensor");

        context.AttachToMetaVertex(mv1, mv2);
        context.AttachToMetaVertex(mv2, mv3);
        context.AttachToMetaVertex(mv3, leafVertex);

        // Замыкаем цикл вложенности: MV3 ссылается обратно на корневую MV1
        context.AttachToMetaVertex(mv3, mv1);

        // Act
        var directChildren = context.GetDirectChildren(mv1.Id).Select(e => e.Id).ToList();
        var allDescendants = context.GetAllDescendants(mv1.Id).Select(e => e.Id).ToList();

        // Assert
        Assert.Single(directChildren);
        Assert.Equal(2L, directChildren[0]);

        // В полном обходе должны быть ровно {2, 3, 4} без бесконечного зацикливания и без дублирования корня 1
        Assert.Equal(3, allDescendants.Count);
        Assert.Contains(2L, allDescendants);
        Assert.Contains(3L, allDescendants);
        Assert.Contains(4L, allDescendants);
    }

    [Fact]
    public void ComputeReachableClosure_PropagatesMultiStepChainCorrectly()
    {
        // Arrange:
        // Шаг 1: {v1, v2} --(me1)--> {v3}
        // Шаг 2: {v2, v3} --(me2)--> {v4, v5}
        // Шаг 3: {v5, v6_missing} --(me3)--> {v7} (не должно сработать, так как v6 отсутствует)
        var context = new MetagraphContext();
        var v1 = context.AddVertex(1, "V1");
        var v2 = context.AddVertex(2, "V2");
        var v3 = context.AddVertex(3, "V3");
        var v4 = context.AddVertex(4, "V4");
        var v5 = context.AddVertex(5, "V5");
        var v6Missing = context.AddVertex(6, "V6_Missing");
        var v7Unreachable = context.AddVertex(7, "V7_Unreachable");

        context.AddMetaEdge(101, "Step_1", [v1, v2], [v3]);
        context.AddMetaEdge(102, "Step_2", [v2, v3], [v4, v5]);
        context.AddMetaEdge(103, "Step_3_Blocked", [v5, v6Missing], [v7Unreachable]);

        // Act
        var closure = context.ComputeReachableClosure([v1, v2]);

        // Assert
        Assert.Equal(5, closure.Count);
        Assert.Contains(v1, closure);
        Assert.Contains(v2, closure);
        Assert.Contains(v3, closure);
        Assert.Contains(v4, closure);
        Assert.Contains(v5, closure);
        Assert.DoesNotContain(v7Unreachable, closure);
    }

    [Fact]
    public void Visualizers_GenerateFormattedTablesTreeAndMermaidOutput()
    {
        // Arrange
        var context = new MetagraphContext();
        var v1 = context.AddVertex(1, "Auth_Request");
        var v2 = context.AddVertex(2, "User_Session");
        var mv = context.AddMetaVertex(10, "Security_Gateway");
        context.AttachToMetaVertex(mv, v1);
        context.AddMetaEdge(500, "Issue_Token", [v1], [v2]);

        // Act
        var tablesDump = ConsoleTreeVisualizer.RenderStorageTables(context);
        var treeDump = ConsoleTreeVisualizer.RenderHierarchyTree(context, mv.Id);
        var mermaid = MermaidGraphExporter.Export(context);

        // Assert
        Assert.Contains("ТАБЛИЦА УЗЛОВ", tablesDump);
        Assert.Contains("Security_Gateway", treeDump);
        Assert.Contains("flowchart LR", mermaid);
        Assert.Contains("subgraph MV_10", mermaid);
        Assert.Contains("ME_500", mermaid);
    }
}