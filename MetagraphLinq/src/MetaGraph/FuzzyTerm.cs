using FuzzyLib;

namespace MetaGraph.Fuzzy;

/// <summary>
/// Терм лингвистической переменной как элемент нечёткого множества FuzzyLib.
/// Позволяет хранить в атрибутах метаграфа нечёткие значения FS&lt;Term&gt;.
/// </summary>
public class Term : FSItem<Term>
{
    public string Name { get; }

    public Term(string name) => Name = name;

    public string ToStr() => Name;
    public Term Clone() => new(Name);

    public override string ToString() => Name;
    public override bool Equals(object? obj) => obj is Term t && t.Name == Name;
    public override int GetHashCode() => Name.GetHashCode();
}

/// <summary>
/// LINQ-операторы для нечётких атрибутов метаграфа (интеграция с FuzzyLib).
/// </summary>
public static class FuzzyMetaGraphExtensions
{
    /// <summary>Установить нечёткий атрибут (fluent).</summary>
    public static T SetFuzzy<T>(this T element, string key, FS<Term> fuzzyValue)
        where T : MetaGraphElement
    {
        element.Attributes[key] = fuzzyValue;
        return element;
    }

    /// <summary>Прочитать нечёткий атрибут.</summary>
    public static FS<Term>? GetFuzzy(this MetaGraphElement element, string key)
        => element.GetAttribute<FS<Term>>(key);

    /// <summary>
    /// Элементы, у которых нечёткий атрибут key содержит терм term
    /// со степенью принадлежности не ниже alpha (альфа-отсечение по атрибуту).
    /// </summary>
    public static IEnumerable<T> WhereFuzzy<T>(this IEnumerable<T> source,
        string key, string term, double alpha = 0.0) where T : MetaGraphElement
        => source.Where(e => e.GetFuzzy(key)?
                .getAlphaCut(alpha).Crisp.Any(t => t.Name == term) == true);

    /// <summary>
    /// Проекция на пару (элемент, степень принадлежности терма в нечётком атрибуте).
    /// Степень 0, если атрибута или терма нет.
    /// </summary>
    public static IEnumerable<(T Element, double Grade)> SelectGrade<T>(this IEnumerable<T> source,
        string key, string term) where T : MetaGraphElement
        => source.Select(e => (e, GradeOf(e.GetFuzzy(key), term)));

    private static double GradeOf(FS<Term>? set, string term)
    {
        if (set is null) return 0.0;
        var cut = set.getSupport().Crisp.FirstOrDefault(t => t.Name == term);
        if (cut is null) return 0.0;
        // находим степень через альфа-отсечения: максимальный alpha, где терм ещё входит
        double grade = 0.0;
        for (double a = 0.0; a <= 1.0 + 1e-9; a += 0.001)
        {
            if (set.getAlphaCut(a).Crisp.Any(t => t.Name == term)) grade = a;
            else break;
        }
        return grade;
    }
}
