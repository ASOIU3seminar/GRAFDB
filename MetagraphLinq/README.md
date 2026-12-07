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

## Структура решения

```
MetagraphLinq/
├── MetagraphLinq.slnx
├── build-manual.ps1              # сборка без NuGet (обход для песочницы)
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
    └── MetaGraph.Demo/
        └── Program.cs            # демо, 9 разделов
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

## Дорожная карта

- Прогон PostgreSQL-адаптера на реальной базе (docker + Npgsql)
- Сериализация/десериализация метаграфа (JSON)
- Нечёткий логический вывод (продолжение FuzzyLib: импликации, правила)
- Трансляция GraphOpNode в SQL (сейчас — отдельные методы исполнителя)

## Исходные материалы

Предоставлены Юрием Гапанюком:
`FuzzyLib.zip`, `ДИПЛОМ__метаграфы_нечеткий_вывод.pdf`,
`СТАТЬЯ__метаграфы_нечеткий_вывод.pdf`.
