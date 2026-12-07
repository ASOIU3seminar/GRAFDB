# MetagraphLinq — LINQ для метаграфа

LINQ-провайдер (LINQ-to-Objects стиль) над аннотируемой метаграфовой моделью
по материалам Ю. Гапанюка (диплом «Метаграфы. Нечёткий вывод», статья
«Особенности реализации метаграфовых агентов на основе нечеткого логического
вывода») и началу библиотеки нечёткой логики FuzzyLib.

## Состав решения

| Проект | Назначение |
|---|---|
| `src/FuzzyLib` | Нечёткие множества Гапанюка: `FSItem<T>`, `FSSingleton<T>`, `FS<T>` (нормализация, альфа-отсечения, support, kernel) |
| `src/MetaGraph` | Модель метаграфа (`MetaGraph`, `Vertex`, `MetaVertex`, `Edge`, атрибуты-аннотации) + LINQ-API (`MetaGraphLinqExtensions`) + нечёткие атрибуты (`Term`, `FuzzyMetaGraphExtensions`) |
| `src/MetaGraph.Demo` | Консольная демонстрация на АММ «Учебный план» |

## Модель

- **Метаграф** — вершины + направленные рёбра.
- **Метавершина** — вершина, хранящая вложенный метаграф (`MetaVertex.Inner`).
- **Аннотации** — атрибуты «ключ-значение» на любом элементе
  (`SetAttribute` / `GetAttribute<T>`), значением может быть и нечёткое
  множество `FS<Term>` из FuzzyLib.

## LINQ-API (namespace `MetaGraph.Linq`)

Все операторы — `IEnumerable`, свободно комбинируются с обычным LINQ
и синтаксисом запросов (`from ... where ... select ...`).

- Плоские выборки по иерархии: `AllVertices()`, `AllPlainVertices()`,
  `AllMetaVertices()`, `AllEdges()`, `AllMetaEdges()`, `AllElements()`
- Иерархия: `Children()`, `Descendants()`, `Ancestors()`, `TopLevel()`,
  `Depth()`, `MaxDepth()`
- Рёбра: `OutEdges/InEdges(g)`, `OutNeighbors/InNeighbors(g)`,
  `OutDegree/InDegree(g)`, `ConnectingEdges(a, b, g)`
- Обходы: `ReachableFrom(g)` (BFS), `ShortestPath(to, g)`,
  `ConnectedTo(g, maxDepth)` (без учёта направления)
- Алгоритмы: `HasCycle()`, `TopologicalSort()`, `Sources()`, `Sinks()`,
  `Subgraph(predicate)`
- Атрибуты: `WhereAttr(key, pred)`, `SelectAttr(key)`, `HasAttr(key)`
- Нечёткое (`MetaGraph.Fuzzy`): `SetFuzzy/GetFuzzy`,
  `WhereFuzzy(key, term, alpha)`, `SelectGrade(key, term)`

## Темпоральность (namespace `MetaGraph.Temporal`)

Событийная модель: добавление → отключение → восстановление
(`Disable/Restore`), версии атрибутов (`SetTemporalAttribute`,
`VersionAttribute`). Согласованный снимок на момент времени:

```csharp
var snap = graph.AsOf(moment);
snap.Vertices / snap.Edges / snap.AttributeValue<int>(v, "credits");
```

## IQueryable-провайдер (namespace `MetaGraph.Queryable`)

Конвейер из архитектуры проекта:
LINQ → IQueryProvider → Expression Analyzer (QueryPlan) → Executor.

```csharp
var context = new MetaGraphContext(graph);
var q = context.PlainVertices
    .Where(v => v.GetAttribute<int>("credits") > 2)
    .OrderByDescending(v => v.GetAttribute<int>("credits"))
    .Take(3);
Console.WriteLine(q.ExplainPlan());
// Limit(3) → OrderBy(... desc) → Filter(... > 2) → Scan(PlainVertices)
var top = q.ToList(); // отложенное выполнение до материализации
```

Сейчас исполнитель in-memory (`InMemoryExecutor`); интерфейс
`IMetaQueryExecutor` + `QueryPlan` — точка подключения SQL Translator
(PostgreSQL/Npgsql, схема nodes/linkpoints/temporal_* из статьи).
`GraphOpNode` помечает метаграфовые операции, которым нужен транслятор.

## Пример

```csharp
var plan = new MetaGraph.MetaGraph();
var sem1 = plan.AddMetaVertex("sem1", "Семестр 1");
var matan = sem1.Inner.AddVertex("matan", "Матан");
matan.SetAttribute("credits", 6);
matan.SetFuzzy("variety_subject", /* FS<Term> */ ...);

var heavy = from v in plan.AllPlainVertices()
            where v.GetAttribute<int>("credits") > 2
            select v;

var programmers = plan.AllPlainVertices()
    .WhereFuzzy("variety_subject", "programming", alpha: 0.5);
```

## Сборка и запуск

Обычный путь (на нормальной машине):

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

## Исходные материалы

Скачаны из Telegram (переслано Юрием Гапанюком):
`FuzzyLib.zip`, `ДИПЛОМ__метаграфы_нечеткий_вывод.pdf`,
`СТАТЬЯ__метаграфы_нечеткий_вывод.pdf`.
