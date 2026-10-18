using Metagraph.Core.Abstractions;
using Metagraph.Core.Primitives;
using Metagraph.Core.Storage;
using Xunit;

namespace Metagraph.Core.Tests;

/// <summary>
/// Набор модульных тестов для проверки подхода Mutability / Temporality:
/// версионирования статусов существования (temporal_immutables),
/// версионирования значений атрибутов (temporal_mutables)
/// и согласованности исторических срезов графа на момент времени AsOf(t).
/// </summary>
public sealed class TemporalSliceTests
{
    private static readonly DateTime T0 = new(2026, 01, 01, 10, 00, 00, DateTimeKind.Utc);
    private static readonly DateTime T1 = new(2026, 01, 01, 11, 00, 00, DateTimeKind.Utc);
    private static readonly DateTime T2 = new(2026, 01, 01, 12, 00, 00, DateTimeKind.Utc);
    private static readonly DateTime T3 = new(2026, 01, 01, 13, 00, 00, DateTimeKind.Utc);

    [Fact]
    public void TemporalStateHistory_TracksLifecycle_Created_Disabled_Restored()
    {
        // Arrange
        var context = new MetagraphContext();
        var node = context.AddVertex(1, "Service_Node", createdAtUtc: T0);

        // Act: в T1 узел отключается, в T2 восстанавливается
        node.StateHistory.ChangeStatus(ElementStatus.Disabled, T1);
        node.StateHistory.ChangeStatus(ElementStatus.Restored, T2);

        // Assert
        Assert.False(node.StateHistory.IsActiveAt(T0.AddMinutes(-10))); // До создания
        Assert.True(node.StateHistory.IsActiveAt(T0.AddMinutes(30)));   // После создания (Created)
        Assert.False(node.StateHistory.IsActiveAt(T1.AddMinutes(30)));  // В период отключения (Disabled)
        Assert.True(node.StateHistory.IsActiveAt(T2.AddMinutes(30)));   // После восстановления (Restored)
    }

    [Fact]
    public void TemporalStateHistory_NonMonotonicTimestamp_ThrowsInvalidOperationException()
    {
        var context = new MetagraphContext();
        var node = context.AddVertex(1, "Node", createdAtUtc: T2);

        // Попытка записать событие задним числом (T1 < T2)
        Assert.Throws<InvalidOperationException>(() =>
            node.StateHistory.ChangeStatus(ElementStatus.Disabled, T1));
    }

    [Fact]
    public void TemporalAttributes_ReturnHistoricalValueForAsOfTimestamp()
    {
        // Arrange
        var context = new MetagraphContext();
        var sensor = context.AddVertex(1, "Temperature_Sensor", createdAtUtc: T0);

        // Act: изменяем атрибут порога в моменты T0, T1, T2
        sensor.SetAttribute("Threshold", 75.0, T0);
        sensor.SetAttribute("Threshold", 85.5, T1);
        sensor.SetAttribute("Threshold", 92.0, T2);

        // Assert
        Assert.Equal(75.0, sensor.GetAttributeValue<double>("Threshold", T0.AddMinutes(15)));
        Assert.Equal(85.5, sensor.GetAttributeValue<double>("Threshold", T1.AddMinutes(15)));
        Assert.Equal(92.0, sensor.GetAttributeValue<double>("Threshold", T2.AddMinutes(15)));
        Assert.Equal(92.0, sensor.GetAttributeValue<double>("Threshold")); // Актуальное значение
    }

    [Fact]
    public void MetaEdge_CanFire_RespectsTemporalSliceOfInputsAndEdgeItself()
    {
        // Arrange
        var context = new MetagraphContext();
        var v1 = context.AddVertex(1, "Input_1", createdAtUtc: T0);
        var v2 = context.AddVertex(2, "Input_2", createdAtUtc: T0);
        var vOut = context.AddVertex(3, "Output", createdAtUtc: T0);

        var edge = context.AddMetaEdge(100, "Temporal_Rule", [v1, v2], [vOut], createdAtUtc: T0);

        // В момент T1 отключаем входную вершину v2, а в момент T2 восстанавливаем её, но отключаем само метаребро
        v2.StateHistory.ChangeStatus(ElementStatus.Disabled, T1);
        v2.StateHistory.ChangeStatus(ElementStatus.Restored, T2);
        edge.StateHistory.ChangeStatus(ElementStatus.Disabled, T2);
        edge.StateHistory.ChangeStatus(ElementStatus.Restored, T3);

        var available = new HashSet<INode> { v1, v2 };

        // Act & Assert
        Assert.True(edge.CanFire(available, asOfUtc: T0.AddMinutes(30)));  // Все активны
        Assert.False(edge.CanFire(available, asOfUtc: T1.AddMinutes(30))); // Вход v2 отключен
        Assert.False(edge.CanFire(available, asOfUtc: T2.AddMinutes(30))); // Метаребро отключено
        Assert.True(edge.CanFire(available, asOfUtc: T3.AddMinutes(30)));  // Все снова активны
    }

    [Fact]
    public void HierarchyTraversal_GetAllDescendants_FiltersOutInactiveElementsAtAsOfTimestamp()
    {
        // Arrange
        var context = new MetagraphContext();
        var rootMv = context.AddMetaVertex(1, "Cluster", createdAtUtc: T0);
        var workerA = context.AddVertex(2, "Worker_A", createdAtUtc: T0);
        var workerB = context.AddVertex(3, "Worker_B_Added_At_T1", createdAtUtc: T1);

        context.AttachToMetaVertex(rootMv, workerA, T0);
        context.AttachToMetaVertex(rootMv, workerB, T1);

        // В момент T2 отключаем Worker_A
        workerA.StateHistory.ChangeStatus(ElementStatus.Disabled, T2);

        // Act
        var sliceAtT0 = context.GetAllDescendants(rootMv.Id, asOfUtc: T0.AddMinutes(10)).Select(e => e.Id).ToList();
        var sliceAtT1 = context.GetAllDescendants(rootMv.Id, asOfUtc: T1.AddMinutes(10)).Select(e => e.Id).ToList();
        var sliceAtT2 = context.GetAllDescendants(rootMv.Id, asOfUtc: T2.AddMinutes(10)).Select(e => e.Id).ToList();

        // Assert
        // На момент T0 существовал только Worker_A (Id=2)
        Assert.Equal([2L], sliceAtT0);

        // На момент T1 активны оба узла: Worker_A и Worker_B (Id=2, 3)
        Assert.Equal(2, sliceAtT1.Count);
        Assert.Contains(2L, sliceAtT1);
        Assert.Contains(3L, sliceAtT1);

        // На момент T2 Worker_A отключен, остался только Worker_B (Id=3)
        Assert.Equal([3L], sliceAtT2);
    }
}