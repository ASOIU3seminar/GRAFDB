namespace Metagraph.Core.Temporal;

/// <summary>
/// Атрибут элемента с поддержкой истории изменений значений во времени (аналог таблицы temporal_mutables).
/// </summary>
public sealed class TemporalAttribute
{
    private readonly List<TemporalRecord<object?>> _versions = new();

    /// <summary>
    /// Уникальное имя атрибута в рамках элемента.
    /// </summary>
    public string Name { get; }

    /// <summary>
    /// Ожидаемый тип данных CLR для контроля типобезопасности.
    /// </summary>
    public Type DataType { get; }

    /// <summary>
    /// История всех версий значения атрибута.
    /// </summary>
    public IReadOnlyList<TemporalRecord<object?>> Versions => _versions;

    public TemporalAttribute(string name, Type dataType, object? initialValue, DateTime timestampUtc)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Имя атрибута не может быть пустым.", nameof(name));

        Name = name;
        DataType = dataType ?? throw new ArgumentNullException(nameof(dataType));
        SetValue(initialValue, timestampUtc);
    }

    /// <summary>
    /// Записывает новую версию значения атрибута на временную шкалу.
    /// </summary>
    public void SetValue(object? value, DateTime timestampUtc)
    {
        if (value is not null && !DataType.IsAssignableFrom(value.GetType()))
        {
            throw new ArgumentException(
                $"Значение типа '{value.GetType().Name}' несовместимо с типом атрибута '{Name}' ({DataType.Name}).",
                nameof(value));
        }

        if (_versions.Count > 0)
        {
            var last = _versions[^1];
            if (timestampUtc < last.ValidFromUtc)
            {
                throw new InvalidOperationException(
                    $"Нарушение монотонности времени атрибута '{Name}': {timestampUtc:O} < {last.ValidFromUtc:O}.");
            }

            _versions[^1] = last with { ValidToUtc = timestampUtc };
        }

        _versions.Add(new TemporalRecord<object?>(value, timestampUtc));
    }

    /// <summary>
    /// Возвращает значение атрибута, действовавшее на указанный момент времени.
    /// </summary>
    public object? GetValueAt(DateTime timestampUtc)
    {
        for (int i = _versions.Count - 1; i >= 0; i--)
        {
            if (_versions[i].IsValidAt(timestampUtc))
                return _versions[i].Value;
        }
        return null;
    }

    /// <summary>
    /// Текущее (последнее записанное) значение атрибута.
    /// </summary>
    public object? CurrentValue => _versions.Count > 0 ? _versions[^1].Value : null;
}