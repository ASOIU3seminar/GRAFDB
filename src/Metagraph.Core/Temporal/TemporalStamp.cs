namespace Metagraph.Core.Temporal;

/// <summary>
/// Запись состояния значения или статуса на полуинтервале времени [ValidFromUtc, ValidToUtc).
/// Отражает базовую единицу таблицы timetable.
/// </summary>
/// <typeparam name="T">Тип версионируемого значения.</typeparam>
public sealed record TemporalRecord<T>(
    T Value,
    DateTime ValidFromUtc,
    DateTime? ValidToUtc = null)
{
    /// <summary>
    /// Проверяет, действовала ли данная запись в указанный момент времени.
    /// </summary>
    public bool IsValidAt(DateTime timestampUtc) =>
        timestampUtc >= ValidFromUtc && (ValidToUtc is null || timestampUtc < ValidToUtc.Value);
}