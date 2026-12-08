# LINQ to Metagraph: Спецификация и план разработки

> **Статус:** этапы 1–5 реализованы в решении [`MetagraphLinq/`](MetagraphLinq/)
> (см. подробности, примеры запросов и вывод в [`MetagraphLinq/README.md`](MetagraphLinq/README.md)).
> Ниже — исходная спецификация с отметками о фактической реализации
> и расхождениях между планом и кодом.

## 1. Введение и концепция

Проект **LINQ to Metagraph** предназначен для моделирования, хранения, индексации и выполнения декларативных аналитических запросов над метаграфами с использованием синтаксиса .NET LINQ.

### Ключевые отличия от классического графа
* **Классический граф:** ребро связывает одну пару вершин: $e = (u, v)$.
* **Гиперграф:** ребро связывает неупорядоченное подмножество вершин: $e \subseteq V$.
* **Метаграф (модель Басу–Бланнинга):** направленное метаребро связывает *множество входных вершин* с *множеством выходных вершин*:
  $$e = (In(e), Out(e)), \quad In(e) \subseteq V, \; Out(e) \subseteq V$$
* **Иерархичность (Метаузлы):** элементами графа могут выступать не только атомарные вершины, но и сами ребра или целые вложенные подграфы.

> **Примечание по реализации.** В коде (`MetagraphLinq/`) использована
> **аннотируемая метаграфовая модель Гапанюка** $MG = (V, MV, E, ME)$
> (метавершины со вложенным графом, метарёбра с фрагментом,
> атрибуты-аннотации, темпоральность) — по диплому и статье
> «Метаграфы. Нечёткий вывод». Модель Басу–Бланнинга (множества
> входов/выходов у метаребра) в текущей версии не реализована —
> метаребро связывает пару элементов и аннотируется вложенным графом.

---

## 2. Поэтапная декомпозиция архитектуры

Процесс разработки разделен на 5 последовательных этапов, выстроенных от базовых структур данных до уровня трансляции LINQ-выражений.

```
┌─────────────────────────────────────────────────────────────┐
│ 1. Модель идентификации и ссылок (Identity & Graph Elements)│ ✅
└──────────────────────────────┬──────────────────────────────┘
                               │
┌──────────────────────────────▼──────────────────────────────┐
│ 2. Хранение и индексы смежности (Graph Engine & Indices)    │ ✅
└──────────────────────────────┬──────────────────────────────┘
                               │
┌──────────────────────────────▼──────────────────────────────┐
│ 3. Алгоритмы обхода и достижимости (Traversal Engine)       │ ✅
└──────────────────────────────┬──────────────────────────────┘
                               │
┌──────────────────────────────▼──────────────────────────────┐
│ 4. Абстракция и семантика запросов (Query Model)            │ ✅
└──────────────────────────────┬──────────────────────────────┘
                               │
┌──────────────────────────────▼──────────────────────────────┐
│ 5. Слой LINQ (Fluent API / IQueryable Provider)             │ ✅
└─────────────────────────────────────────────────────────────┘
```

---

## Этап 1. Моделирование ссылок и сущностей (Identity & References)

### Задача
Определить, как элементы ссылаются друг на друга, избегая жесткой связности ссылочными типами C# (во избежание утечек памяти и циклических зависимостей при сериализации).

### Архитектурные решения (план)
1. **Идентификация по ID:** Все ссылки оформляются через неизменяемые структуры `ElementId` (`Guid` или `string`), а не через прямые ссылки на объекты памяти.
2. **Унификация типов (`IGraphElement`):** Чтобы метаребро могло ссылаться как на вершины, так и на другие метаребра (мета-уровень), вводится базовый интерфейс.

```csharp
public readonly record struct ElementId(string Value);

public interface IGraphElement
{
    ElementId Id { get; }
    IReadOnlyDictionary<string, object> Attributes { get; }
}

public sealed class Vertex : IGraphElement
{
    public ElementId Id { get; init; }
    public IReadOnlyDictionary<string, object> Attributes { get; init; } = new Dictionary<string, object>();
}

public sealed class MetaEdge : IGraphElement
{
    public ElementId Id { get; init; }
    // Входное и выходное множество ссылаются на любые элементы графа
    public IReadOnlySet<ElementId> Inputs { get; init; } = new HashSet<ElementId>();
    public IReadOnlySet<ElementId> Outputs { get; init; } = new HashSet<ElementId>();
    public IReadOnlyDictionary<string, object> Attributes { get; init; } = new Dictionary<string, object>();
}
```

> **Как реализовано (`MetagraphLinq/src/MetaGraph/Model.cs`).**
> Вместо интерфейса `IGraphElement` — общий абстрактный базовый класс
> `MetaGraphElement` (`Id`, `Name`, `Attributes`, `Parent`, журнал
> жизненного цикла `Lifecycle`). Наследники: `Vertex`, `MetaVertex`
> (со вложенным графом `Inner`), `Edge`, `MetaEdge` (с фрагментом
> `Fragment`). Ссылки — прямые объектные (`Edge.Source/Target`),
> идентификация по строковому `Id`. Циклических ссылок вершина↔ребро
> нет (ребро ссылается на вершины, не наоборот), связь «вверх»
> идёт через `Parent`. Валидация целостности не добавлялась — рёбра
> создаются из существующих объектов вершин.

---

## Этап 2. Построение графа и индексация (Graph Storage & Indices)

### Задача
Обеспечить мгновенный доступ к смежным связям без полного сканирования ($O(1)$ вместо $O(N)$).

### Необходимые структуры (план)
* `Dictionary<ElementId, Vertex>` — реестр вершин.
* `Dictionary<ElementId, MetaEdge>` — реестр метаребер.
* **Индекс прямого входа (`Inverted Input Index`):** отображение `ElementId -> HashSet<MetaEdgeId>`. Отвечает на вопрос: *«В какие ребра входит данный узел?»*
* **Индекс прямого выхода (`Inverted Output Index`):** отображение `ElementId -> HashSet<MetaEdgeId>`. Отвечает на вопрос: *«Из каких ребер порождается данный узел?»*

```csharp
public class MetaGraphStore
{
    private readonly Dictionary<ElementId, IGraphElement> _elements = new();
    private readonly Dictionary<ElementId, HashSet<ElementId>> _inIndex = new();
    private readonly Dictionary<ElementId, HashSet<ElementId>> _outIndex = new();

    public void AddEdge(MetaEdge edge)
    {
        _elements[edge.Id] = edge;

        foreach (var inId in edge.Inputs)
        {
            if (!_inIndex.TryGetValue(inId, out var set))
                _inIndex[inId] = set = new HashSet<ElementId>();
            set.Add(edge.Id);
        }

        foreach (var outId in edge.Outputs)
        {
            if (!_outIndex.TryGetValue(outId, out var set))
                _outIndex[outId] = set = new HashSet<ElementId>();
            set.Add(edge.Id);
        }
    }
}
```

> **Как реализовано.** Хранилище — `MetaGraph` (списки вершин и рёбер,
> рекурсивно во вложенных метавершинах). Индексы смежности в in-memory
> версии не строились: запросы идут LINQ-сканированием по `AllEdges()`.
> Для персистентного слоя индексацию берёт на себя PostgreSQL
> (см. этап 5: `idx_mg_edges_src/dst`, GIN-индекс по атрибутам).
> Отдельные индексы in-memory — кандидат на оптимизацию при больших
> графах.

---

## Этап 3. Алгоритмы обхода графа (Traversal & Evaluation)

### Задача
Реализовать обход графа с учетом специфики метаребер: переход возможен только тогда, когда доступен **полный набор входов** ($In(e)$).

### Ключевые алгоритмы (план)
1. **Firing (Активация):**
   * Ребро активируется, если $In(e) \subseteq S_{активные\_узлы}$.
2. **Прямое транзитивное замыкание (Forward Closure / Reachability):**
   * Итеративное раскрытие графа от начального множества фактов до стабилизации (пока появляются новые узлы).
3. **Обратная трассировка зависимостей (Backward Lineage):**
   * Нахождение минимального подграфа входов, необходимого для получения заданного целевого узла $Target$.

> **Как реализовано (`GraphAlgorithms.cs`, `MetaGraphLinqExtensions.cs`).**
> Транзитивное замыкание — `ReachableFrom` (BFS по направленным рёбрам),
> плюс `ShortestPath`, `ConnectedTo` (без учёта направления, с глубиной),
> `HasCycle`, `TopologicalSort`, `Sources`/`Sinks`, `Subgraph`,
> навигация по иерархии (`Descendants`/`Ancestors`/`Depth`).
> Семантика firing (ребро активируется только при полном наборе входов)
> не применима к модели Гапанюка и не реализована — она относится
> к модели Басу–Бланнинга. Те же обходы есть и на стороне БД —
> `WITH RECURSIVE` в PostgreSQL-адаптере (`ReachableSql`, `DescendantsSql`).

---

## Этап 4. Семантика и контракт запроса (Query Abstraction)

### Задача
Определить, что именно является сущностью запроса.

В отличие от реляционных таблиц (где результат — всегда плоский набор строк), запрос к метаграфу возвращает:
* Список активируемых метаребер (`IEnumerable<MetaEdge>`).
* Достижимое подмножество вершин (`HashSet<Vertex>`).
* Подграф исполнения (Execution Subgraph: набор пар ребер и вершин, составляющих путь вывода).

> **Как реализовано.** Результат запроса — ленивые `IEnumerable<T>`
> над элементами графа (`Vertex`, `MetaVertex`, `Edge`, `MetaEdge`),
> а для провайдера — отложенные `IQueryable<T>` с промежуточным
> планом запроса (`QueryPlan`: `Scan/Filter/Project/OrderBy/Limit/Skip`
> + `GraphOpNode` для метаграфовых операций). Подграф исполнения —
> оператор `Subgraph(predicate)` (вершины по условию + рёбра с обоими
> концами в выборке). Темпоральный срез — `MetaGraphSnapshot` (`AsOf`).

---

## Этап 5. Реализация LINQ-слоя (LINQ Integration)

Интеграция разбивается на два возможных уровня реализации:

### Вариант 5.1: LINQ to Objects (In-Memory Fluent API)
Разработка методов расширения над `IEnumerable<MetaEdge>` и `MetaGraphStore`:

```csharp
// Использование декларативного синтаксиса
var resultNodes = graph.Edges
    .WhereReady(knownFacts)                           // In(e) subset of knownFacts
    .Where(e => (string)e.Attributes["Type"] == "ETL") // Фильтрация по свойствам
    .ProduceOutputs()                                 // Проекция в выходные вершины
    .Distinct();
```

> **Как реализовано (`MetaGraphLinqExtensions.cs`, `FuzzyTerm.cs`).**
> Fluent API над `MetaGraph` и `IEnumerable<MetaGraphElement>`:
> плоские выборки, навигация, обходы, фильтры по атрибутам
> (`WhereAttr/SelectAttr/HasAttr`) и нечёткие фильтры
> (`WhereFuzzy/SelectGrade` на базе FuzzyLib). Пример из плана в
> реальной модели выглядит так:
>
> ```csharp
> var heavy = from v in plan.AllPlainVertices()
>             where v.GetAttribute<int>("credits") > 2
>             orderby v.GetAttribute<int>("credits") descending
>             select v;
> ```

### Вариант 5.2: Провайдер `IQueryable` (Remote / Graph DB)
Для выполнения запросов над внешними графовыми БД:
1. Создание классов `MetaGraphQuery<T> : IQueryable<T>` и `MetaGraphQueryProvider : IQueryProvider`.
2. Реализация собственного `ExpressionVisitor` для анализа синтаксического дерева выражения.
3. Трансляция операций C# (`Where`, `Select`, вызовы `IsSubsetOf`) в целевой диалект (например, Cypher, Gremlin или внутренний байткод движка графа).

> **Как реализовано (`src/MetaGraph/Queryable/`).**
> `MetaQueryable<T> : IQueryable<T>`, `MetaQueryProvider : IQueryProvider`,
> точка входа `MetaGraphContext` (аналог DbContext). Анализ дерева
> выражений — не `ExpressionVisitor`, а ручной разбор цепочки
> `MethodCallExpression` в `QueryPlan` (`ExplainPlan()` показывает план).
> Целевой диалект — **PostgreSQL** (не Cypher/Gremlin): `SqlTranslator`
> переводит план в параметризованный SQL (атрибуты — JSONB,
> `GetAttribute<T>("key")` → `CAST(attributes->>@p AS ...)`),
> метаграфовые операции — `WITH RECURSIVE`; исполнитель
> `PostgresMetaQueryExecutor` работает через ADO.NET `DbConnection`
> (без жёсткой зависимости от драйвера). Схема БД и DDL — `MetagraphSchema`.

---

## Чеклист реализации (Roadmap)

- [x] **Спринт 1 (Модель):** типы элементов созданы — `MetaGraphElement`/`Vertex`/`MetaVertex`/`Edge`/`MetaEdge` с атрибутами и жизненным циклом (`Model.cs`). *Отличие от плана: базовый класс вместо интерфейса, строковый `Id`, прямые объектные ссылки; отдельной валидации целостности нет.*
- [x] **Спринт 2 (Индексация):** хранилище `MetaGraph` реализовано. *Отличие от плана: in-memory без индексов смежности (LINQ-сканирование); индексы — на стороне PostgreSQL. Тесты производительности не писались.*
- [x] **Спринт 3 (Обход):** замыкания и обходы реализованы — `ReachableFrom`, `ShortestPath`, `ConnectedTo`, топосорт, циклы, подграфы; аналоги на SQL через `WITH RECURSIVE`. *Отличие: firing-семантика (полный набор входов) не реализована — модель Гапанюка вместо Басу–Бланнинга; `BackwardLineage` отсутствует.*
- [x] **Спринт 4 (Fluent LINQ):** библиотека методов расширения LINQ над графом в памяти готова (+ нечёткие операторы на FuzzyLib, темпоральные снимки `AsOf`).
- [x] **Спринт 5 (Продвинутый уровень):** `IQueryable`-провайдер с планом запроса и транслятором в **PostgreSQL** реализован (`Queryable/`, `Queryable/Postgres/`). *Не проверено на живой БД — следующий шаг.*

### Следующие шаги
- [ ] Прогон PostgreSQL-адаптера на реальной базе (Docker + Npgsql)
- [ ] In-memory индексы смежности для больших графов
- [ ] Обратная трассировка зависимостей (`BackwardLineage`)
- [ ] Сериализация метаграфа (JSON)
- [ ] Нечёткий логический вывод (продолжение FuzzyLib: импликации, правила)
- [ ] Юнит-тесты (xUnit) на модель, обходы и транслятор
