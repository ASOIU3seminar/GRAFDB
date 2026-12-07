using FuzzyLib;
using MetaGraph.Fuzzy;
using MetaGraph.Linq;
using MetaGraph.Queryable;
using MetaGraph.Temporal;
using MetaGraph;
using Mg = MetaGraph.MetaGraph;

Console.OutputEncoding = System.Text.Encoding.UTF8;

// ============================================================
// АММ «Учебный план» (по материалам Гапанюка: метавершины семестров,
// внутри — вершины предметов с атрибутами; нечёткие атрибуты — FuzzyLib)
// ============================================================
var plan = new Mg();

// --- нечёткие атрибуты вида предмета (variety_subject) ---
static FS<Term> Variety(params (string term, double grade)[] grades)
{
    var fs = new FS<Term>();
    foreach (var (term, grade) in grades) fs.Add(new Term(term), grade);
    return fs;
}

// --- семестр 1 ---
var sem1 = plan.AddMetaVertex("sem1", "Семестр 1");
var matan = sem1.Inner.AddVertex("matan", "Математический анализ");
matan.SetAttribute("hours", 192).SetAttribute("credits", 6).SetAttribute("control", "экзамен");
matan.SetFuzzy("variety_subject", Variety(("mathematics", 1.0)));
var prog = sem1.Inner.AddVertex("prog", "Программирование");
prog.SetAttribute("hours", 144).SetAttribute("credits", 4).SetAttribute("control", "экзамен");
prog.SetFuzzy("variety_subject", Variety(("programming", 1.0), ("data_science", 0.3)));
var history = sem1.Inner.AddVertex("history", "История");
history.SetAttribute("hours", 72).SetAttribute("credits", 2).SetAttribute("control", "зачёт");
history.SetFuzzy("variety_subject", Variety(("social_humanitarian", 1.0)));

// --- семестр 2 ---
var sem2 = plan.AddMetaVertex("sem2", "Семестр 2");
var linal = sem2.Inner.AddVertex("linal", "Линейная алгебра");
linal.SetAttribute("hours", 144).SetAttribute("credits", 4).SetAttribute("control", "экзамен");
linal.SetFuzzy("variety_subject", Variety(("mathematics", 1.0)));
var oop = sem2.Inner.AddVertex("oop", "ООП");
oop.SetAttribute("hours", 108).SetAttribute("credits", 3).SetAttribute("control", "экзамен");
oop.SetFuzzy("variety_subject", Variety(("programming", 1.0)));

// --- семестр 5 ---
var sem5 = plan.AddMetaVertex("sem5", "Семестр 5");
var metagraphs = sem5.Inner.AddVertex("mg", "Метаграфы и интеллектуальные системы");
metagraphs.SetAttribute("hours", 108).SetAttribute("credits", 3).SetAttribute("control", "курсовая");
metagraphs.SetFuzzy("variety_subject", Variety(("system_analysis", 0.8), ("data_science", 0.9), ("programming", 0.4)));

// --- рёбра пререквизитов (между семестрами) ---
plan.AddEdge("e1", "пререквизит", matan, linal);
plan.AddEdge("e2", "пререквизит", prog, oop);
plan.AddEdge("e3", "пререквизит", linal, metagraphs);
plan.AddEdge("e4", "пререквизит", oop, metagraphs);

// ============================================================
// 1. LINQ-запрос: все предметы с з.е. > 2 по всему метаграфу
// ============================================================
Console.WriteLine("=== 1. Предметы с числом з.е. > 2 (query syntax) ===");
var heavySubjects =
    from v in plan.AllPlainVertices()
    let c = v.GetAttribute<int>("credits")
    where c > 2
    orderby c descending
    select $"{v.Name} ({v.Parent?.Name}): {c} з.е., {v.GetAttribute<int>("hours")} ч.";
foreach (var s in heavySubjects) Console.WriteLine("  " + s);

// ============================================================
// 2. Группировка: нагрузка по семестрам
// ============================================================
Console.WriteLine("\n=== 2. Нагрузка по семестрам (GroupBy по метавершинам) ===");
var bySemester =
    from mv in plan.AllMetaVertices()
    let subjects = mv.Inner.Vertices
    select new
    {
        Semester = mv.Name,
        Count = subjects.Count,
        Hours = subjects.Sum(v => v.GetAttribute<int>("hours")),
        Credits = subjects.Sum(v => v.GetAttribute<int>("credits"))
    };
foreach (var s in bySemester)
    Console.WriteLine($"  {s.Semester}: предметов={s.Count}, часов={s.Hours}, з.е.={s.Credits}");

// ============================================================
// 3. Графовые запросы: пререквизиты и достижимость
// ============================================================
Console.WriteLine("\n=== 3. Графовые запросы ===");
Console.WriteLine("  Прямые пререквизиты метаграфов: " +
    string.Join(", ", metagraphs.InNeighbors(plan).Select(v => v.Name)));
Console.WriteLine("  Всё, что тянет за собой матан (транзитивно): " +
    string.Join(" -> ", matan.ReachableFrom(plan).Select(v => v.Name)));
Console.WriteLine("  Кратчайший путь от истории до метаграфов: " +
    (history.ShortestPath(metagraphs, plan) is var p && p.Any()
        ? string.Join(" -> ", p.Select(v => v.Name))
        : "пути нет"));
Console.WriteLine("  Кратчайший путь от матана до метаграфов: " +
    string.Join(" -> ", matan.ShortestPath(metagraphs, plan).Select(v => v.Name)));

// ============================================================
// 4. Нечёткие запросы (FuzzyLib + LINQ)
// ============================================================
Console.WriteLine("\n=== 4. Нечёткие запросы по атрибуту variety_subject ===");
var programmers = plan.AllPlainVertices()
    .WhereFuzzy("variety_subject", "programming", alpha: 0.5)
    .Select(v => v.Name);
Console.WriteLine("  Относятся к programming (alpha >= 0.5): " + string.Join(", ", programmers));

Console.WriteLine("  Степени принадлежности data_science:");
foreach (var (v, grade) in plan.AllPlainVertices().SelectGrade("variety_subject", "data_science"))
    Console.WriteLine($"    {v.Name}: {grade:F1}");

// ============================================================
// 5. Структура метаграфа: иерархия
// ============================================================
Console.WriteLine("\n=== 5. Иерархия метаграфа ===");
Console.WriteLine($"  Всего вершин (все уровни): {plan.AllVertices().Count()}, из них метавершин: {plan.AllMetaVertices().Count()}");
Console.WriteLine($"  Всего рёбер (все уровни): {plan.AllEdges().Count()}");
Console.WriteLine("  Потомки семестра 1: " + string.Join(", ", sem1.Descendants().Select(e => e.Name)));
Console.WriteLine("  Предки предмета ООП: " + string.Join(" <- ", oop.Ancestors().Select(e => e.Name)));

// ============================================================
// 6. Метарёбра (ME) и графовые алгоритмы
// ============================================================
Console.WriteLine("\n=== 6. Метарёбра и алгоритмы ===");
var me = plan.AddMetaEdge("me1", "переход ИУ5-33Б -> ИУ5-34Б", sem2, sem5);
me.SetAttribute("note", "связь семестров с собственным вложенным графом");
me.Fragment.AddVertex("f1", "детализация перехода");
Console.WriteLine($"  Метарёбер в графе: {plan.AllMetaEdges().Count()}, фрагмент содержит вершин: {me.Fragment.Vertices.Count}");
Console.WriteLine("  ConnectedTo(матан, глубина 2): " +
    string.Join(", ", matan.ConnectedTo(plan, maxDepth: 2).Select(v => v.Name)));
Console.WriteLine("  Истоки (без входящих): " + string.Join(", ", plan.Sources().Select(v => v.Name)));
Console.WriteLine("  Стоки (без исходящих): " + string.Join(", ", plan.Sinks().Select(v => v.Name)));
Console.WriteLine($"  Есть цикл: {plan.HasCycle()}");
var topo = plan.TopologicalSort();
Console.WriteLine("  Топологическая сортировка предметов: " +
    (topo is null ? "невозможна (цикл)" :
     string.Join(" → ", topo.Where(v => v is not MetaVertex).Select(v => v.Name))));
Console.WriteLine($"  Глубина вложенности предмета метаграфы: {metagraphs.Depth()}, макс. глубина графа: {plan.MaxDepth()}");
var sub = plan.Subgraph(e => e is Vertex v && v.GetAttribute<int>("credits") >= 3);
Console.WriteLine($"  Подграф «з.е. >= 3»: вершин {sub.AllPlainVertices().Count()}, рёбер {sub.Edges.Count}");

// ============================================================
// 7. Темпоральные запросы AsOf
// ============================================================
Console.WriteLine("\n=== 7. Темпоральность (AsOf) ===");
var t0 = new DateTimeOffset(2026, 9, 1, 0, 0, 0, TimeSpan.Zero);   // начало года
var t1 = new DateTimeOffset(2027, 1, 15, 0, 0, 0, TimeSpan.Zero);  // пересмотр плана
var t2 = new DateTimeOffset(2027, 2, 1, 0, 0, 0, TimeSpan.Zero);   // сейчас

history.SetTemporalAttribute("credits", 2, t0);        // было 2 з.е.
history.VersionAttribute("credits", 3, t1);            // стало 3 з.е.
oop.Disable(t1);                                       // ООП отключён с t1...

var snap0 = plan.AsOf(t0);
var snap2 = plan.AsOf(t2);
Console.WriteLine($"  История з.е. на {t0:yyyy-MM-dd}: {snap0.AttributeValue<int>(history, "credits")}, " +
                  $"на {t2:yyyy-MM-dd}: {snap2.AttributeValue<int>(history, "credits")}");
Console.WriteLine($"  Предметов на {t0:yyyy-MM-dd}: {snap0.Vertices.Count(v => v is not MetaVertex)}, " +
                  $"на {t2:yyyy-MM-dd}: {snap2.Vertices.Count(v => v is not MetaVertex)} (ООП отключён)");
Console.WriteLine($"  Рёбер на {t2:yyyy-MM-dd} (с учётом отключённых вершин): {snap2.Edges.Count()} из {plan.AllEdges().Count()}");

// ============================================================
// 8. IQueryable-провайдер: отложенный запрос и план
// ============================================================
Console.WriteLine("\n=== 8. IQueryable / план запроса ===");
var context = new MetaGraphContext(plan);
var query = context.PlainVertices
    .Where(v => v.GetAttribute<int>("credits") > 2)
    .OrderByDescending(v => v.GetAttribute<int>("credits"))
    .Take(3);
Console.WriteLine("  План: " + query.ExplainPlan());
var top3 = query.ToList();   // выполнение отложено до материализации
Console.WriteLine("  Топ-3 по з.е.: " + string.Join(", ", top3.Select(v => $"{v.Name} ({v.GetAttribute<int>("credits")})")));
Console.WriteLine($"  Count с фильтром: {context.PlainVertices.Count(v => v.HasAttribute("credits"))}");

// ============================================================
// 9. PostgreSQL-адаптер: генерация SQL (без живой БД)
// ============================================================
Console.WriteLine("\n=== 9. SQL Translator (PostgreSQL) ===");
var translator = new MetaGraph.Queryable.Postgres.SqlTranslator();

var pgQuery = context.PlainVertices
    .Where(v => v.GetAttribute<int>("credits") > 2)
    .OrderByDescending(v => v.GetAttribute<int>("credits"))
    .Take(3);
var pgPlan = MetaGraph.Queryable.QueryPlan.FromExpression(pgQuery.Expression);
Console.WriteLine("  SELECT-конвейер:");
Console.WriteLine("  " + translator.Translate(pgPlan).ToString().Replace("\n", "\n  "));

Console.WriteLine("\n  Достижимость (WITH RECURSIVE):");
Console.WriteLine("  " + translator.ReachableSql("matan").ToString().Replace("\n", "\n  "));

Console.WriteLine("\n  Снимок AsOf:");
Console.WriteLine("  " + translator.SnapshotSql(t0).ToString().Replace("\n", "\n  "));
