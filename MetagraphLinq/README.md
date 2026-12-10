# MetagraphLinq — LINQ для метаграфа

Реализация LINQ-провайдера над аннотируемой метаграфовой моделью
по материалам Ю. Гапанюка (диплом «Метаграфы. Нечёткий вывод», статья
«Особенности реализации метаграфовых агентов на основе нечеткого логического
вывода», исходник библиотеки нечёткой логики FuzzyLib).

Платформа: .NET 10, C# (latest), nullable enable.

---

## Что конкретно сделано

### 1. Модель метаграфа MG = (V, MV, E, ME) — `src/MetaGraph/Model.cs`

Полная аннотируемая метаграфовая модель:

- **`MetaGraph`** — граф (вершины + направленные рёбра), `IEnumerable<MetaGraphElement>`;
  корневой граф или содержимое метавершины (свойство `Owner`).
- **`Vertex`** — обычная вершина.
- **`MetaVertex : Vertex`** — метавершина, хранит вложенный граф `Inner`
  (иерархия произвольной глубины).
- **`Edge`** — направленное ребро `Source → Target`.
- **`MetaEdge : Edge`** — метаребро: дополнительно хранит вложенный
  фрагмент графа `Fragment`, аннотирующий связь.
- **`MetaGraphElement`** — общий базовый класс: `Id`, `Name`,
  **атрибуты-аннотации** (`Dictionary<string, object?>` с типизированным
  доступом `GetAttribute<T>` / `SetAttribute` / `HasAttribute`),
  ссылка `Parent` на метавершину-владельца,
  **журнал жизненного цикла** `Lifecycle` для темпоральных запросов
  (`Disable(time)` / `Restore(time)` / `IsAliveAt(time)`).

### 2. LINQ-API — `src/MetaGraph/MetaGraphLinqExtensions.cs`, `GraphAlgorithms.cs`

Все операторы — `IEnumerable` (LINQ-to-Objects), свободно комбинируются
с обычным LINQ и синтаксисом запросов `from ... where ... select ...`.

| Группа | Операторы |
|---|---|
| Плоские выборки по иерархии | `AllVertices()`, `AllPlainVertices()`, `AllMetaVertices()`, `AllEdges()`, `AllMetaEdges()`, `AllElements()` |
| Иерархия | `Children()`, `Descendants()`, `Ancestors()`, `TopLevel()`, `Depth()`, `MaxDepth()` |
| Рёбра | `OutEdges/InEdges(g)`, `OutNeighbors/InNeighbors(g)`, `OutDegree/InDegree(g)`, `ConnectingEdges(a, b, g)` |
| Обходы и пути | `ReachableFrom(g)` (BFS), `ShortestPath(to, g)` (BFS), `ConnectedTo(g, maxDepth)` (без учёта направления) |
| Алгоритмы | `HasCycle()` (DFS с цветами), `TopologicalSort()` (Кан), `Sources()`, `Sinks()`, `Subgraph(predicate)` |
| Атрибуты | `WhereAttr(key, pred)`, `SelectAttr(key)`, `HasAttr(key)` |

### 3. Нечёткие атрибуты — `src/FuzzyLib` + `src/MetaGraph/FuzzyTerm.cs`

- **`FuzzyLib`** (исходник Гапанюка, без изменений): `FSItem<T>`,
  `FSSingleton<T>`, `FS<T>` — нормализация, альфа-отсечения (строгие и
  нестрогие), support, kernel, crossover points.
- **`Term`** — терм лингвистической переменной как элемент нечёткого
  множества (реализация `FSItem<Term>`).
- **`FuzzyMetaGraphExtensions`**: `SetFuzzy` / `GetFuzzy` (нечёткое
  множество как значение атрибута метаграфа), `WhereFuzzy(key, term, alpha)`
  (фильтр по альфа-отсечению), `SelectGrade(key, term)` (проекция на пару
  «элемент — степень принадлежности»).

```csharp
var programmers = plan.AllPlainVertices()
    .WhereFuzzy("variety_subject", "programming", alpha: 0.5);
```

### 4. Темпоральность — `src/MetaGraph/Temporal.cs`

Событийная модель из статьи: добавление → отключение → восстановление.

- **`TemporalValue`** — версионированное значение атрибута
  (`SetTemporalAttribute`, `VersionAttribute`, `ValueAt(time)`).
- **`MetaGraphSnapshot`** — согласованный снимок графа на момент времени:
  живые вершины/рёбра (ребро живо, если живы оно само и оба его конца),
  значения атрибутов на момент, состав метавершин.
- **`graph.AsOf(moment)`** — точка входа.

```csharp
var snap = plan.AsOf(new DateTimeOffset(2026, 9, 1, 0, 0, 0, TimeSpan.Zero));
int credits = snap.AttributeValue<int>(history, "credits");
```

### 5. IQueryable-провайдер — `src/MetaGraph/Queryable/`

Конвейер из целевой архитектуры:
**LINQ → IQueryProvider → Expression Analyzer (QueryPlan) → Executor**.

- **`QueryPlan`** — разбор дерева выражения в промежуточный план:
  узлы `Scan / Filter / Project / OrderBy / Limit / Skip`,
  терминальные операции (`Count`, `First`, ...);
  `GraphOpNode` — пометка метаграфовых операций, которым нужен транслятор.
  Текстовый вид: `Limit(3) → OrderBy(... desc) → Filter(...) → Scan(PlainVertices)`.
- **`MetaQueryProvider`** — реализация `IQueryProvider`: строит план,
  отдаёт исполнителю, обрабатывает терминальные операции.
- **`MetaGraphContext`** — точка входа (аналог DbContext):
  `Vertices`, `PlainVertices`, `MetaVertices`, `Edges`, `MetaEdges`,
  `Elements` как отложенные `IQueryable`; материализация —
  `ToList()/First()/Count()`.
- **`InMemoryExecutor`** — исполнитель по умолчанию (компиляция лямбд).
- **`query.ExplainPlan()`** — план без выполнения.

### 6. PostgreSQL-адаптер — `src/MetaGraph/Queryable/Postgres/`

Реализация SQL Translator + Executor из целевой архитектуры
(схема nodes/linkpoints/temporal_* из статьи). Библиотека **не зависит от
конкретного драйвера**: исполнитель работает через стандартный ADO.NET
`DbConnection` (в приложении передаётся `NpgsqlConnection`).

- **`MetagraphSchema`** — схема БД: `mg_nodes`, `mg_edges`,
  `mg_attribute_history`, `mg_lifecycle`; атрибуты — JSONB с GIN-индексом.
  Имена таблиц/колонок переопределяемы. Свойство `CreateDdl` — готовый DDL.
- **`SqlTranslator`** — переводит `QueryPlan` в параметризованный SQL:
  - `Where` с `GetAttribute<T>("key")` → `CAST(attributes->>@p AS integer) > @p1`;
  - `HasAttribute("key")` → JSONB-оператор `?`;
  - `OrderBy` / `Take` / `Skip` → `ORDER BY` / `LIMIT` / `OFFSET`;
  - `Count` → `SELECT COUNT(*)`;
  - AND/OR, сравнения, константы и захваченные переменные → параметры.
- **Метаграфовые операции на стороне БД (WITH RECURSIVE):**
  `ReachableSql` (транзитивная достижимость), `DescendantsSql`
  (иерархия метавершин), `SnapshotSql` (темпоральный снимок AsOf
  по журналу жизненного цикла).
- **`PostgresMetaQueryExecutor`** — `IMetaQueryExecutor`: выполняет SQL,
  материализует строки в `Vertex` / `MetaVertex` / `Edge`
  (JSONB → словарь атрибутов), `LastSql` для отладки.

Пример трансляции (вывод демо):

```sql
SELECT n.*
FROM mg_nodes n
WHERE (n.kind = 'vertex')
  AND (CAST(n.attributes->>@p0 AS integer) > @p1)
ORDER BY CAST(n.attributes->>@p2 AS integer) DESC
LIMIT 3
-- параметры: @p0 = 'credits', @p1 = 2, @p2 = 'credits'
```

Использование:

```csharp
await using var conn = new NpgsqlConnection(connString);
var executor = new PostgresMetaQueryExecutor(conn);
var context = new MetaGraphContext(graph, executor);
var top = context.PlainVertices
    .Where(v => v.GetAttribute<int>("credits") > 2)
    .OrderByDescending(v => v.GetAttribute<int>("credits"))
    .Take(3)
    .ToList();
var reachable = executor.Reachable("matan"); // WITH RECURSIVE на стороне БД
```

### 7. Демонстрация — `src/MetaGraph.Demo/Program.cs`

Консольное демо на АММ «Учебный план» (метавершины семестров, вершины
предметов с атрибутами, рёбра пререквизитов) — 9 разделов:

1. LINQ-запрос с query syntax (предметы с з.е. > 2)
2. Группировка GroupBy по метавершинам (нагрузка по семестрам)
3. Графовые запросы: пререквизиты, достижимость, кратчайший путь
4. Нечёткие запросы (FuzzyLib + LINQ)
5. Навигация по иерархии метаграфа
6. Метарёбра и графовые алгоритмы (топосорт, циклы, подграфы)
7. Темпоральные запросы AsOf
8. IQueryable: отложенный запрос и текст плана
9. SQL Translator: генерация PostgreSQL без живой базы

### 8. Оконная визуализация — `src/MetaGraph.Demo.Win/Program.cs`

Графическое приложение (WinForms, .NET 10): расширенный метаграф
«Учебные планы ИУ5/ИУ6» — 8 метавершин-семестров, 32 предмета (общее ядро
+ профильные дисциплины ИУ5 и ИУ6), 28 рёбер-пререквизитов, метаребро
«итоговая аттестация» — рисуется в окне, а результаты запросов
подсвечиваются прямо на схеме.

- слева — 11 сценариев (те же разделы, что в консольном демо, плюс обзор
  и группировка по направлениям ИУ5/ИУ6);
- справа — интерактивная отрисовка метаграфа: контейнеры-метавершины
  (змейкой: семестры 1–4 сверху, 5–8 снизу), вершины-предметы с атрибутами,
  рёбра-пререквизиты со стрелками, метаребро пунктиром; раскладка
  масштабируется под размер окна, стрелки обрезаются по границам блоков,
  а подписи рёбер автоматически ищут свободное место и не залезают
  на метавершины;
- цвет вершины — направление: белый — общее ядро, синий — ИУ5,
  оранжевый — ИУ6;
- золотая подсветка — вершины и рёбра, попавшие в результат запроса;
  бейджи — степени принадлежности (нечёткий запрос) и порядок топосорта;
  серое — элементы, отключённые на момент AsOf (темпоральный снимок);
- снизу — текстовый вывод сценария (результаты LINQ, план запроса, SQL);
- каждый сценарий выполняется на свежей копии графа, поэтому мутирующий
  темпоральный сценарий не портит остальные.

Запуск: `run-demo-win.bat` (или `dotnet run --project src/MetaGraph.Demo.Win`).

## Примеры запросов и их вывод

Все примеры — реальный вывод демо (`MetaGraph.Demo`) на АММ «Учебный план»:
метавершины «Семестр 1/2/5», внутри — предметы с атрибутами
(`hours`, `credits`, `control`, нечёткий `variety_subject`),
между семестрами — рёбра пререквизитов.

### Query syntax по всему графу — `AllPlainVertices()`

```csharp
var heavy = from v in plan.AllPlainVertices()
            let c = v.GetAttribute<int>("credits")
            where c > 2
            orderby c descending
            select $"{v.Name} ({v.Parent?.Name}): {c} з.е., {v.GetAttribute<int>("hours")} ч.";
```
```
Математический анализ (Семестр 1): 6 з.е., 192 ч.
Программирование (Семестр 1): 4 з.е., 144 ч.
Линейная алгебра (Семестр 2): 4 з.е., 144 ч.
ООП (Семестр 2): 3 з.е., 108 ч.
Метаграфы и интеллектуальные системы (Семестр 5): 3 з.е., 108 ч.
```

### Группировка по метавершинам — `AllMetaVertices()` + `GroupBy`-семантика

```csharp
from mv in plan.AllMetaVertices()
let subjects = mv.Inner.Vertices
select new { Semester = mv.Name,
             Hours = subjects.Sum(v => v.GetAttribute<int>("hours")),
             Credits = subjects.Sum(v => v.GetAttribute<int>("credits")) };
```
```
Семестр 1: предметов=3, часов=408, з.е.=12
Семестр 2: предметов=2, часов=252, з.е.=7
Семестр 5: предметов=1, часов=108, з.е.=3
```

### Графовые запросы — `InNeighbors`, `ReachableFrom`, `ShortestPath`

```csharp
metagraphs.InNeighbors(plan);                    // прямые пререквизиты
matan.ReachableFrom(plan);                       // транзитивное замыкание (BFS)
matan.ShortestPath(metagraphs, plan);            // кратчайший путь
history.ShortestPath(metagraphs, plan);          // пусто, если пути нет
```
```
Прямые пререквизиты метаграфов: Линейная алгебра, ООП
Всё, что тянет за собой матан (транзитивно): Линейная алгебра -> Метаграфы и интеллектуальные системы
Кратчайший путь от матана до метаграфов: Математический анализ -> Линейная алгебра -> Метаграфы и интеллектуальные системы
Кратчайший путь от истории до метаграфов: пути нет
```

### Нечёткие запросы — `WhereFuzzy`, `SelectGrade`

```csharp
plan.AllPlainVertices().WhereFuzzy("variety_subject", "programming", alpha: 0.5);
plan.AllPlainVertices().SelectGrade("variety_subject", "data_science");
```
```
Относятся к programming (alpha >= 0.5): Программирование, ООП
Степени принадлежности data_science:
  Математический анализ: 0,0
  Программирование: 0,3
  История: 0,0
  Линейная алгебра: 0,0
  ООП: 0,0
  Метаграфы и интеллектуальные системы: 0,9
```

### Иерархия — `Descendants`, `Ancestors`, `Depth`

```csharp
sem1.Descendants();     // всё содержимое метавершины, все уровни
oop.Ancestors();        // цепочка метавершин-родителей до корня
metagraphs.Depth();     // глубина вложенности элемента
```
```
Потомки семестра 1: Математический анализ, Программирование, История
Предки предмета ООП: Семестр 2
Глубина вложенности предмета метаграфы: 1, макс. глубина графа: 1
```

### Алгоритмы — `ConnectedTo`, `Sources`/`Sinks`, `HasCycle`, `TopologicalSort`, `Subgraph`

```csharp
matan.ConnectedTo(plan, maxDepth: 2);   // связность без учёта направления
plan.Sources(); plan.Sinks();           // истоки и стоки
plan.HasCycle();                        // есть ли направленный цикл
plan.TopologicalSort();                 // null, если есть цикл
plan.Subgraph(e => e is Vertex v && v.GetAttribute<int>("credits") >= 3);
```
```
ConnectedTo(матан, глубина 2): Линейная алгебра, Метаграфы и интеллектуальные системы
Истоки (без входящих): Семестр 1, Математический анализ, Программирование, История, Семестр 2
Стоки (без исходящих): Семестр 1, История, Семестр 5, Метаграфы и интеллектуальные системы
Есть цикл: False
Топологическая сортировка предметов: Математический анализ → Программирование → История → Линейная алгебра → ООП → Метаграфы и интеллектуальные системы
Подграф «з.е. >= 3»: вершин 5, рёбер 4
```

### Темпоральность — `AsOf`

```csharp
history.SetTemporalAttribute("credits", 2, t0);   // было 2 з.е.
history.VersionAttribute("credits", 3, t1);       // стало 3 з.е.
oop.Disable(t1);                                  // ООП отключён с t1

var snap0 = plan.AsOf(t0);   // снимок на начало года
var snap2 = plan.AsOf(t2);   // снимок «сейчас»
```
```
История з.е. на 2026-09-01: 2, на 2027-02-01: 3
Предметов на 2026-09-01: 6, на 2027-02-01: 5 (ООП отключён)
Рёбер на 2027-02-01 (с учётом отключённых вершин): 3 из 5
```

### IQueryable — `MetaGraphContext`, `ExplainPlan`

```csharp
var context = new MetaGraphContext(plan);
var query = context.PlainVertices
    .Where(v => v.GetAttribute<int>("credits") > 2)
    .OrderByDescending(v => v.GetAttribute<int>("credits"))
    .Take(3);
Console.WriteLine(query.ExplainPlan());   // план без выполнения
var top3 = query.ToList();                // выполнение — при материализации
```
```
План: Limit(3) → OrderBy(v.GetAttribute("credits") desc) → Filter((v.GetAttribute("credits") > 2)) → Scan(PlainVertices)
Топ-3 по з.е.: Математический анализ (6), Линейная алгебра (4), Программирование (4)
```

### Трансляция в PostgreSQL — `SqlTranslator`

Тот же запрос через `QueryPlan` переводится в параметризованный SQL:

```sql
SELECT n.*
FROM mg_nodes n
WHERE (n.kind = 'vertex')
  AND (CAST(n.attributes->>@p0 AS integer) > @p1)
ORDER BY CAST(n.attributes->>@p2 AS integer) DESC
LIMIT 3
-- параметры: @p0 = 'credits', @p1 = 2, @p2 = 'credits'
```

А `ReachableSql("matan")` (аналог `ReachableFrom`) — в рекурсивный обход
на стороне БД:

```sql
WITH RECURSIVE reach AS (
    SELECT n.id, n.name, 0 AS depth
    FROM mg_nodes n
    WHERE n.id = @start
    UNION
    SELECT n.id, n.name, r.depth + 1
    FROM reach r
    JOIN mg_edges ed ON ed.source_id = r.id
    JOIN mg_nodes n  ON n.id = ed.target_id
)
SELECT DISTINCT n2.* FROM reach r
JOIN mg_nodes n2 ON n2.id = r.id
WHERE r.depth > 0
ORDER BY n2.name
```

## Структура решения

```
MetagraphLinq/
├── MetagraphLinq.slnx
├── build-manual.ps1              # сборка без NuGet (обход для песочницы)
├── build-win.ps1                 # сборка оконного демо без NuGet
├── run-demo.bat                  # запуск консольного демо
├── run-demo-win.bat              # запуск оконного демо
└── src/
    ├── FuzzyLib/                 # нечёткие множества (исходник Гапанюка)
    │   ├── FuzzySet.cs           #   FSItem, FSSingleton, FS
    │   └── ExampleIntFuzzy.cs
    ├── MetaGraph/
    │   ├── Model.cs              # MetaGraph, Vertex, MetaVertex, Edge, MetaEdge
    │   ├── MetaGraphLinqExtensions.cs  # LINQ-операторы
    │   ├── GraphAlgorithms.cs    # ConnectedTo, топосорт, циклы, подграфы
    │   ├── FuzzyTerm.cs          # Term + нечёткие LINQ-операторы
    │   ├── Temporal.cs           # TemporalValue, снимок AsOf
    │   └── Queryable/
    │       ├── QueryPlan.cs      # план запроса (Expression Analyzer)
    │       ├── MetaQueryProvider.cs    # IQueryProvider + InMemoryExecutor
    │       ├── MetaGraphContext.cs     # точка входа IQueryable
    │       └── Postgres/
    │           ├── MetagraphSchema.cs  # схема БД + DDL
    │           ├── SqlTranslator.cs    # QueryPlan → SQL (+ WITH RECURSIVE)
    │           └── PostgresExecutor.cs # исполнитель поверх ADO.NET
    ├── MetaGraph.Demo/
    │   └── Program.cs            # консольное демо, 9 разделов
    └── MetaGraph.Demo.Win/
        └── Program.cs            # оконное демо (WinForms): граф ИУ5/ИУ6 + 11 сценариев
```

## Сборка и запуск

Обычный путь:

```
dotnet build
dotnet run --project src/MetaGraph.Demo
```

В песочнице агента NuGet restore падает (не резолвятся системные папки),
поэтому есть ручная сборка без NuGet:

```
powershell -ExecutionPolicy Bypass -File build-manual.ps1
& "C:\Program Files\dotnet\dotnet.exe" exec build\MetaGraph.Demo.dll
```

Оконное демо (WinForms):

```
powershell -ExecutionPolicy Bypass -File build-win.ps1
& "C:\Program Files\dotnet\dotnet.exe" exec build\MetaGraph.Demo.Win.dll
```

## Дорожная карта

- Прогон PostgreSQL-адаптера на реальной базе (docker + Npgsql)
- Сериализация/десериализация метаграфа (JSON)
- Нечёткий логический вывод (продолжение FuzzyLib: импликации, правила)
- Трансляция GraphOpNode в SQL (сейчас — отдельные методы исполнителя)

## Исходные материалы

Предоставлены Юрием Гапанюком:
`FuzzyLib.zip`, `ДИПЛОМ__метаграфы_нечеткий_вывод.pdf`,
`СТАТЬЯ__метаграфы_нечеткий_вывод.pdf`.
