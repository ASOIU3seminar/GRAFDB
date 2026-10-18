using Metagraph.Core.Abstractions;
using Metagraph.Core.Temporal;

namespace Metagraph.Core.Entities;

/// <summary>
/// Базовая реализация элемента метаграфа с поддержкой темпоральной истории и версионируемых атрибутов.
/// </summary>
public abstract class MetagraphElementBase : IMetagraphElement, IEquatable<MetagraphElementBase>
{
    private readonly Dictionary<string, TemporalAttribute> _attributes = new(StringComparer.Ordinal);

    public long Id { get; }
    public string Name { get; }
    public int TypeId { get; }
    public TemporalStateHistory StateHistory { get; }
    public IReadOnlyDictionary<string, TemporalAttribute> Attributes => _attributes;

    protected MetagraphElementBase(long id, string name, int typeId, DateTime? createdAtUtc = null)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Имя элемента метаграфа не может быть пустым.", nameof(name));

        Id = id;
        Name = name;
        TypeId = typeId;
        StateHistory = new TemporalStateHistory(createdAtUtc ?? DateTime.UtcNow);
    }

    public void SetAttribute<T>(string name, T value, DateTime? timestampUtc = null)
    {
        var time = timestampUtc ?? DateTime.UtcNow;
        if (_attributes.TryGetValue(name, out var existing))
        {
            existing.SetValue(value, time);
        }
        else
        {
            _attributes[name] = new TemporalAttribute(name, typeof(T), value, time);
        }
    }

    public T? GetAttributeValue<T>(string name, DateTime? asOfUtc = null)
    {
        if (asOfUtc.HasValue && !StateHistory.IsActiveAt(asOfUtc.Value))
            return default;

        if (!_attributes.TryGetValue(name, out var attr))
            return default;

        var rawValue = asOfUtc.HasValue ? attr.GetValueAt(asOfUtc.Value) : attr.CurrentValue;
        return rawValue is T typedValue ? typedValue : default;
    }

    public bool Equals(MetagraphElementBase? other) => other is not null && Id == other.Id;
    public override bool Equals(object? obj) => Equals(obj as MetagraphElementBase);
    public override int GetHashCode() => Id.GetHashCode();
    public override string ToString() => $"{GetType().Name}[Id={Id}, Name='{Name}', TypeId={TypeId}]";
}