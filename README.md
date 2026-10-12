# LINQ to Metagraph: Спецификация и план разработки

## 1. Введение и концепция

Проект **LINQ to Metagraph** предназначен для моделирования, хранения, индексации и выполнения декларативных аналитических запросов над метаграфами с использованием синтаксиса .NET LINQ.

### Ключевые отличия от классического графа
* **Классический граф:** ребро связывает одну пару вершин: $e = (u, v)$.
* **Гиперграф:** ребро связывает неупорядоченное подмножество вершин: $e \subseteq V$.
* **Метаграф (модель Басу–Бланнинга):** направленное метаребро связывает *множество входных вершин* с *множеством выходных вершин*:
  $$e = (In(e), Out(e)), \quad In(e) \subseteq V, \; Out(e) \subseteq V$$
* **Иерархичность (Метаузлы):** элементами графа могут выступать не только атомарные вершины, но и сами ребра или целые вложенные подграфы.

---

## 2. Поэтапная декомпозиция архитектуры

Процесс разработки разделен на 5 последовательных этапов, выстроенных от базовых структур данных до уровня трансляции LINQ-выражений.

```
┌─────────────────────────────────────────────────────────────┐
│ 1. Модель идентификации и ссылок (Identity & Graph Elements)│
└──────────────────────────────┬──────────────────────────────┘
                               │
┌──────────────────────────────▼──────────────────────────────┐
│ 2. Хранение и индексы смежности (Graph Engine & Indices)    │
└──────────────────────────────┬──────────────────────────────┘
                               │
┌──────────────────────────────▼──────────────────────────────┐
│ 3. Алгоритмы обхода и достижимости (Traversal Engine)       │
└──────────────────────────────┬──────────────────────────────┘
                               │
┌──────────────────────────────▼──────────────────────────────┐
│ 4. Абстракция и семантика запросов (Query Model)            │
└──────────────────────────────┬──────────────────────────────┘
                               │
┌──────────────────────────────▼──────────────────────────────┐
│ 5. Слой LINQ (Fluent API / IQueryable Provider)             │
└─────────────────────────────────────────────────────────────┘
```

---

## Этап 1. Моделирование ссылок и сущностей (Identity & References)

### Задача
Определить, как элементы ссылаются друг на друга, избегая жесткой связности ссылочными типами C# (во избежание утечек памяти и циклических зависимостей при сериализации).

### Архитектурные решения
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

---

## Этап 2. Построение графа и индексация (Graph Storage & Indices)

### Задача
Обеспечить мгновенный доступ к смежным связям без полного сканирования ($O(1)$ вместо $O(N)$).

### Необходимые структуры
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

---

## Этап 3. Алгоритмы обхода графа (Traversal & Evaluation)

### Задача
Реализовать обход графа с учетом специфики метаребер: переход возможен только тогда, когда доступен **полный набор входов** ($In(e)$).

### Ключевые алгоритмы
1. **Firing (Активация):**
   * Ребро активируется, если $In(e) \subseteq S_{активные\_узлы}$.
2. **Прямое транзитивное замыкание (Forward Closure / Reachability):**
   * Итеративное раскрытие графа от начального множества фактов до стабилизации (пока появляются новые узлы).
3. **Обратная трассировка зависимостей (Backward Lineage):**
   * Нахождение минимального подграфа входов, необходимого для получения заданного целевого узла $Target$.

---

## Этап 4. Семантика и контракт запроса (Query Abstraction)

### Задача
Определить, что именно является сущностью запроса.

В отличие от реляционных таблиц (где результат — всегда плоский набор строк), запрос к метаграфу возвращает:
* Список активируемых метаребер (`IEnumerable<MetaEdge>`).
* Достижимое подмножество вершин (`HashSet<Vertex>`).
* Подграф исполнения (Execution Subgraph: набор пар ребер и вершин, составляющих путь вывода).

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

### Вариант 5.2: Провайдер `IQueryable` (Remote / Graph DB)
Для выполнения запросов над внешними графовыми БД:
1. Создание классов `MetaGraphQuery<T> : IQueryable<T>` и `MetaGraphQueryProvider : IQueryProvider`.
2. Реализация собственного `ExpressionVisitor` для анализа синтаксического дерева выражения.
3. Трансляция операций C# (`Where`, `Select`, вызовы `IsSubsetOf`) в целевой диалект (например, Cypher, Gremlin или внутренний байткод движка графа).

---

## Чеклист реализации (Roadmap)

- [ ] **Спринт 1 (Модель):** Создать типы `ElementId`, `IGraphElement`, `Vertex`, `MetaEdge`. Реализовать валидацию целостности (проверка существования входов/выходов).
- [ ] **Спринт 2 (Индексация):** Реализовать `MetaGraphStore` с поддержкой двунаправленных индексов смежности. Покрыть тестами скорость добавления и выборок.
- [ ] **Спринт 3 (Обход):** Реализовать алгоритмы вычисления замыканий (`ForwardClosure`, `BackwardLineage`).
- [ ] **Спринт 4 (Fluent LINQ):** Создать библиотеку методов расширения LINQ над графом в памяти.
- [ ] **Спринт 5 (Продвинутый уровень / По выбору):** Реализовать `IQueryable` транслятор выражений для персистентного хранилища.
