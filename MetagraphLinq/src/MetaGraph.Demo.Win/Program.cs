using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Linq;
using System.Windows.Forms;
using FuzzyLib;
using MetaGraph;
using MetaGraph.Fuzzy;
using MetaGraph.Linq;
using MetaGraph.Queryable;
using MetaGraph.Temporal;
using Mg = MetaGraph.MetaGraph;

namespace MetaGraph.Demo.Win;

/// <summary>Оконная демонстрация LINQ to Metagraph: отрисовка метаграфа + сценарии запросов.</summary>
internal static class Program
{
    [STAThread]
    static void Main()
    {
        Application.SetHighDpiMode(HighDpiMode.SystemAware);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.Run(new MainForm());
    }
}

internal sealed class MainForm : Form
{
    // ---- данные модели ----
    private Mg _plan;
    private readonly Dictionary<string, MetaGraphElement> _byId = new();
    private readonly List<(string id, string name, Vertex a, Vertex b, bool meta)> _edges = new();
    private MetaEdge _metaEdge;

    // ---- раскладка (мировые координаты) ----
    private readonly Dictionary<string, RectangleF> _rects = new();
    private readonly List<string> _containers = new();   // метавершины в порядке отрисовки
    private readonly List<string> _vertices = new();     // вершины в порядке отрисовки
    private readonly (string a, string b) _metaEdgeEnds = ("sem7", "sem8");
    private readonly Dictionary<string, string> _badges = new();          // подписи у вершин (напр. порядок топосорта)
    private readonly HashSet<string> _hlVertices = new();
    private readonly HashSet<string> _hlEdges = new();
    private readonly HashSet<string> _disabled = new();

    private readonly GraphPanel _panel = null!;
    private readonly TextBox _out = null!;

    private static readonly Font NameFont = new("Segoe UI", 10, FontStyle.Bold);
    private static readonly Font AttrFont = new("Segoe UI", 8.5f);
    private static readonly Font ContFont = new("Segoe UI", 11, FontStyle.Bold);
    private static readonly Font TagFont = new("Segoe UI", 8, FontStyle.Bold);

    public MainForm()
    {
        Text = "LINQ to Metagraph — учебные планы ИУ5 и ИУ6 (8 семестров)";
        Width = 1400; Height = 880; StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.FromArgb(245, 246, 250);

        (_plan, _metaEdge) = BuildGraph();
        LayoutGraph();

        // ---- левая панель сценариев ----
        var side = new Panel { Dock = DockStyle.Left, Width = 290, BackColor = Color.FromArgb(35, 39, 47), Padding = new Padding(10) };
        var cap = new Label
        {
            Text = "Сценарии LINQ-запросов",
            Dock = DockStyle.Top, Height = 56, ForeColor = Color.White,
            Font = new Font("Segoe UI", 12, FontStyle.Bold), TextAlign = ContentAlignment.MiddleLeft
        };
        side.Controls.Add(cap);

        var scenarios = BuildScenarios();
        int y = 60;
        foreach (var (title, run) in scenarios)
        {
            var b = new Button
            {
                Text = title, Width = 260, Height = 40, Top = y, Left = 12,
                FlatStyle = FlatStyle.Flat, ForeColor = Color.White, TextAlign = ContentAlignment.MiddleLeft,
                BackColor = Color.FromArgb(52, 58, 70), Font = new Font("Segoe UI", 9f),
                Padding = new Padding(8, 0, 0, 0), Cursor = Cursors.Hand
            };
            b.FlatAppearance.BorderColor = Color.FromArgb(70, 78, 95);
            b.Click += (_, _) => RunScenario(title, run);
            side.Controls.Add(b);
            y += 46;
        }

        // ---- поле вывода ----
        _out = new TextBox
        {
            Dock = DockStyle.Bottom, Height = 230, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical,
            Font = new Font("Consolas", 10), BackColor = Color.FromArgb(28, 30, 36), ForeColor = Color.FromArgb(220, 225, 235),
            BorderStyle = BorderStyle.None, WordWrap = true
        };
        var outWrap = new Panel { Dock = DockStyle.Bottom, Height = 236, Padding = new Padding(6), BackColor = Color.FromArgb(245, 246, 250) };
        outWrap.Controls.Add(_out);

        // ---- поле рисования ----
        _panel = new GraphPanel(this) { Dock = DockStyle.Fill, BackColor = Color.FromArgb(245, 246, 250) };

        Controls.Add(_panel);
        Controls.Add(outWrap);
        Controls.Add(side);

        // стартовый сценарий — полная картина
        RunScenario("Обзор графа", scenarios[0].run);
    }

    // ================= построение модели =================
    private (Mg, MetaEdge) BuildGraph()
    {
        static FS<Term> Variety(params (string term, double grade)[] grades)
        {
            var fs = new FS<Term>();
            foreach (var (t, g) in grades) fs.Add(new Term(t), g);
            return fs;
        }

        var plan = new Mg();

        // предмет семестра с атрибутами и нечётким множеством тематики
        Vertex S(MetaVertex sem, string id, string name, int credits, int hours, string control, string program, FS<Term> variety)
        {
            var v = sem.Inner.AddVertex(id, name);
            v.SetAttribute("hours", hours).SetAttribute("credits", credits)
             .SetAttribute("control", control).SetAttribute("program", program);
            v.SetFuzzy("variety_subject", variety);
            return v;
        }

        // ---- Семестр 1 (общее ядро) ----
        var sem1 = plan.AddMetaVertex("sem1", "Семестр 1");
        var matan1  = S(sem1, "matan1",  "Мат. анализ 1",    5, 180, "экзамен", "общий", Variety(("mathematics", 1.0)));
        var inf     = S(sem1, "inf",     "Информатика",      4, 144, "экзамен", "общий", Variety(("programming", 1.0), ("data_science", 0.3)));
        var ingraf  = S(sem1, "ingraf",  "Инж. графика",     3, 108, "зачёт",   "общий", Variety(("engineering", 1.0)));
        var history = S(sem1, "history", "История",          2, 72,  "зачёт",   "общий", Variety(("social_humanitarian", 1.0)));

        // ---- Семестр 2 (общее ядро) ----
        var sem2 = plan.AddMetaVertex("sem2", "Семестр 2");
        var matan2 = S(sem2, "matan2", "Мат. анализ 2",     5, 180, "экзамен", "общий", Variety(("mathematics", 1.0)));
        var linal  = S(sem2, "linal",  "Линейная алгебра",  4, 144, "экзамен", "общий", Variety(("mathematics", 1.0)));
        var prog   = S(sem2, "prog",   "Программирование",  4, 144, "экзамен", "общий", Variety(("programming", 1.0), ("data_science", 0.3)));
        var phys   = S(sem2, "phys",   "Физика",            3, 108, "экзамен", "общий", Variety(("natural_science", 1.0)));

        // ---- Семестр 3 ----
        var sem3 = plan.AddMetaVertex("sem3", "Семестр 3");
        var matan3 = S(sem3, "matan3", "Мат. анализ 3",        4, 144, "экзамен", "общий", Variety(("mathematics", 1.0)));
        var discr  = S(sem3, "discr",  "Дискретная математика", 4, 144, "экзамен", "общий", Variety(("mathematics", 1.0)));
        var oop    = S(sem3, "oop",    "ООП",                  3, 108, "экзамен", "общий", Variety(("programming", 1.0)));
        var eltech = S(sem3, "eltech", "Электротехника",       3, 108, "зачёт",   "общий", Variety(("hardware", 0.8), ("natural_science", 0.4)));

        // ---- Семестр 4 ----
        var sem4 = plan.AddMetaVertex("sem4", "Семестр 4");
        var algo = S(sem4, "algo", "Алгоритмы и СД",   4, 144, "экзамен", "общий", Variety(("programming", 1.0)));
        var db   = S(sem4, "db",   "Базы данных",      3, 108, "зачёт",   "общий", Variety(("data_science", 0.9), ("programming", 0.5)));
        var arch = S(sem4, "arch", "Архитектура ЭВМ",  3, 108, "экзамен", "общий", Variety(("hardware", 1.0)));
        var prob = S(sem4, "prob", "Теор. вероятностей", 3, 108, "зачёт", "общий", Variety(("mathematics", 0.9), ("data_science", 0.6)));

        // ---- Семестр 5 ----
        var sem5 = plan.AddMetaVertex("sem5", "Семестр 5");
        var mg  = S(sem5, "mg",  "Метаграфы и ИС",       3, 108, "курсовая", "общий", Variety(("system_analysis", 0.8), ("data_science", 0.9), ("programming", 0.4)));
        var os  = S(sem5, "os",  "Операционные системы", 3, 108, "экзамен",  "общий", Variety(("programming", 0.9)));
        var num = S(sem5, "num", "Численные методы",     3, 108, "зачёт",    "общий", Variety(("mathematics", 0.9), ("programming", 0.5)));
        var cg  = S(sem5, "cg",  "Комп. графика",        3, 108, "зачёт",    "общий", Variety(("programming", 0.8), ("engineering", 0.4)));

        // ---- Семестр 6 (профили ИУ5 / ИУ6) ----
        var sem6 = plan.AddMetaVertex("sem6", "Семестр 6");
        var sapr  = S(sem6, "sapr",  "САПР",                4, 144, "экзамен", "ИУ5", Variety(("engineering", 1.0), ("programming", 0.4)));
        var model = S(sem6, "model", "Комп. моделирование", 3, 108, "зачёт",   "ИУ5", Variety(("engineering", 0.7), ("mathematics", 0.5)));
        var nets  = S(sem6, "nets",  "Сети ЭВМ",            4, 144, "экзамен", "ИУ6", Variety(("hardware", 0.9)));
        var micro = S(sem6, "micro", "Микропроцессоры",     3, 108, "зачёт",   "ИУ6", Variety(("hardware", 1.0)));

        // ---- Семестр 7 ----
        var sem7 = plan.AddMetaVertex("sem7", "Семестр 7");
        var geom    = S(sem7, "geom",    "Геом. моделирование",    3, 108, "экзамен",  "ИУ5", Variety(("engineering", 0.8), ("mathematics", 0.6)));
        var plm     = S(sem7, "plm",     "PLM-системы",            3, 108, "зачёт",    "ИУ5", Variety(("engineering", 0.6), ("data_science", 0.4)));
        var plis    = S(sem7, "plis",    "Программируемая логика", 3, 108, "экзамен",  "ИУ6", Variety(("hardware", 0.9), ("programming", 0.4)));
        var sysproj = S(sem7, "sysproj", "Проектирование КС",      3, 108, "курсовая", "ИУ6", Variety(("hardware", 0.7), ("system_analysis", 0.5)));

        // ---- Семестр 8 ----
        var sem8 = plan.AddMetaVertex("sem8", "Семестр 8");
        var prak5 = S(sem8, "prak5", "Преддипл. практика", 3, 108, "зачёт",  "ИУ5", Variety(("engineering", 0.5)));
        var vkr5  = S(sem8, "vkr5",  "ВКР (ИУ5)",          6, 216, "защита", "ИУ5", Variety(("system_analysis", 0.6)));
        var prak6 = S(sem8, "prak6", "Преддипл. практика", 3, 108, "зачёт",  "ИУ6", Variety(("hardware", 0.5)));
        var vkr6  = S(sem8, "vkr6",  "ВКР (ИУ6)",          6, 216, "защита", "ИУ6", Variety(("system_analysis", 0.6)));

        // ---- рёбра-пререквизиты: и в модель (для запросов), и в список отрисовки ----
        void E(string id, Vertex a, Vertex b)
        {
            plan.AddEdge(id, "пререквизит", a, b);
            _edges.Add((id, "пререквизит", a, b, false));
        }

        E("e01", matan1, matan2);  E("e02", matan1, linal);   E("e03", matan2, matan3);
        E("e04", linal, discr);    E("e05", inf, prog);       E("e06", prog, oop);
        E("e07", oop, algo);       E("e08", oop, db);         E("e09", discr, mg);
        E("e10", oop, mg);         E("e11", db, mg);          E("e12", matan3, num);
        E("e13", matan3, prob);    E("e14", phys, eltech);    E("e15", eltech, arch);
        E("e16", arch, micro);     E("e17", arch, nets);      E("e18", algo, os);
        E("e19", oop, cg);         E("e20", cg, sapr);        E("e21", num, model);
        E("e22", sapr, geom);      E("e23", sapr, plm);       E("e24", micro, plis);
        E("e25", nets, sysproj);   E("e26", geom, vkr5);      E("e27", sysproj, vkr6);
        E("e28", os, nets);

        // метаребро: связь семестров с вложенным фрагментом графа
        var me = plan.AddMetaEdge("me1", "итоговая аттестация", sem7, sem8);
        me.SetAttribute("note", "связь семестров с вложенным фрагментом");
        me.Fragment.AddVertex("f1", "комиссия ВКР");

        foreach (var e in plan.AllElements()) _byId[e.Id] = e;
        return (plan, me);
    }

    private void LayoutGraph()
    {
        // змеевидная раскладка: ряд 1 — семестры 1..4 слева направо,
        // ряд 2 — семестры 5..8 справа налево (sem5 строго под sem4).
        // Широкие зазоры (gapX/gapY) — там проходят рёбра и их подписи.
        const float contW = 290f, gapX = 92f, gapY = 96f;
        const float padTop = 36f, padBottom = 12f, vGap = 8f, vH = 62f, vPad = 16f;
        string[] row1 = { "sem1", "sem2", "sem3", "sem4" };
        string[] row2 = { "sem5", "sem6", "sem7", "sem8" };

        _rects.Clear(); _containers.Clear(); _vertices.Clear();
        float y0 = 55f;
        for (int row = 0; row < 2; row++)
        {
            var ids = row == 0 ? row1 : row2;
            int maxN = ids.Max(id => ((MetaVertex)_byId[id]).Inner.Vertices.Count);
            float contH = padTop + maxN * (vH + vGap) - vGap + padBottom;
            for (int col = 0; col < 4; col++)
            {
                string id = row == 0 ? ids[col] : ids[3 - col]; // змейка
                float x = 40f + col * (contW + gapX);
                _rects[id] = new RectangleF(x, y0, contW, contH);
                var mv = (MetaVertex)_byId[id];
                int i = 0;
                foreach (var v in mv.Inner.Vertices)
                {
                    _rects[v.Id] = new RectangleF(x + vPad, y0 + padTop + i * (vH + vGap), contW - 2 * vPad, vH);
                    _vertices.Add(v.Id);
                    i++;
                }
                _containers.Add(id);
            }
            y0 += contH + gapY;
        }
    }

    // ================= сценарии =================
    private record struct ScenarioResult(string Text, string[] V, string[] E, Dictionary<string, string> Badges, string[] Disabled);

    private List<(string title, Func<ScenarioResult> run)> BuildScenarios()
    {
        Vertex V(string id) => (Vertex)_byId[id];
        static Dictionary<string, string> NoBadges() => new();

        var list = new List<(string, Func<ScenarioResult>)>();

        list.Add(("0. Обзор графа", () => new ScenarioResult(
            $"Метаграф «Учебные планы ИУ5/ИУ6»: вершин {GetPlan().AllPlainVertices().Count()} (метавершин {GetPlan().AllMetaVertices().Count()}), " +
            $"рёбер {GetPlan().AllEdges().Count(e => e is not MetaEdge)}, метарёбер {GetPlan().AllMetaEdges().Count()}.\n" +
            "Метавершины — 8 семестров (змейкой: 1–4 сверху, 5–8 снизу). Цвет вершины — направление:\n" +
            "белый — общее ядро, синий — профиль ИУ5, оранжевый — профиль ИУ6.\n" +
            "Выберите сценарий слева — подсветятся вершины и рёбра, затронутые запросом.",
            Array.Empty<string>(), Array.Empty<string>(), NoBadges(), Array.Empty<string>())));

        list.Add(("1. Предметы с з.е. > 2", () =>
        {
            var q = from v in GetPlan().AllPlainVertices()
                    let c = v.GetAttribute<int>("credits")
                    where c > 2
                    orderby c descending
                    select v;
            var ids = q.Select(v => v.Id).ToArray();
            var text = string.Join("\n", q.Select(v =>
                $"  {v.Name} ({v.Parent?.Name}, {v.GetAttribute<string>("program")}): {v.GetAttribute<int>("credits")} з.е., {v.GetAttribute<int>("hours")} ч."));
            return new ScenarioResult("from v in plan.AllPlainVertices()\nlet c = v.GetAttribute<int>(\"credits\")\nwhere c > 2\norderby c descending\n\n" + text,
                ids, Array.Empty<string>(), NoBadges(), Array.Empty<string>());
        }));

        list.Add(("2. Направления ИУ5/ИУ6", () =>
        {
            var q = GetPlan().AllPlainVertices()
                .GroupBy(v => v.GetAttribute<string>("program"))
                .OrderBy(g => g.Key)
                .Select(g => $"{g.Key}: предметов={g.Count()}, з.е.={g.Sum(v => v.GetAttribute<int>("credits"))}, часов={g.Sum(v => v.GetAttribute<int>("hours"))}");
            var spec = GetPlan().AllPlainVertices()
                .Where(v => v.GetAttribute<string>("program") != "общий")
                .Select(v => v.Id).ToArray();
            return new ScenarioResult("GroupBy по атрибуту program:\n" + string.Join("\n", q.Select(x => "  " + x)) +
                "\n\nПодсвечены профильные дисциплины ИУ5 (синие) и ИУ6 (оранжевые).",
                spec, Array.Empty<string>(), NoBadges(), Array.Empty<string>());
        }));

        list.Add(("3. Нагрузка по семестрам", () =>
        {
            var q = from mv in GetPlan().AllMetaVertices()
                    let s = mv.Inner.Vertices
                    orderby mv.Id
                    select $"{mv.Name}: предметов={s.Count}, часов={s.Sum(v => v.GetAttribute<int>("hours"))}, з.е.={s.Sum(v => v.GetAttribute<int>("credits"))}";
            return new ScenarioResult("GroupBy по метавершинам:\n" + string.Join("\n", q.Select(x => "  " + x)),
                _containers.ToArray(), Array.Empty<string>(), NoBadges(), Array.Empty<string>());
        }));

        list.Add(("4. Пререквизиты и пути", () =>
        {
            var mg = V("mg"); var matan1 = V("matan1"); var history = V("history");
            var pre = mg.InNeighbors(GetPlan()).Select(v => v.Name);
            var reach = matan1.ReachableFrom(GetPlan()).ToList();
            var path = matan1.ShortestPath(mg, GetPlan()).ToList();
            var text = "Прямые пререквизиты «Метаграфы и ИС»: " + string.Join(", ", pre) +
                "\nВсё, что тянет за собой Мат. анализ 1 (BFS): " + string.Join(" -> ", reach.Select(v => v.Name)) +
                "\nКратчайший путь до «Метаграфы и ИС»: " + string.Join(" -> ", path.Select(v => v.Name)) +
                "\nКратчайший путь от истории до метаграфов: " + (history.ShortestPath(mg, GetPlan()).Any() ? "есть" : "пути нет");
            var pathEdges = new List<string>();
            for (int i = 0; i + 1 < path.Count; i++)
            {
                var eid = _edges.FirstOrDefault(x => x.a == path[i] && x.b == path[i + 1]).id;
                if (eid != null) pathEdges.Add(eid);
            }
            return new ScenarioResult(text,
                new[] { "matan1" }.Concat(reach.Select(v => v.Id)).Concat(path.Select(v => v.Id)).Distinct().ToArray(),
                pathEdges.ToArray(), NoBadges(), Array.Empty<string>());
        }));

        list.Add(("5. Нечёткий запрос", () =>
        {
            var fuzzy = GetPlan().AllPlainVertices().WhereFuzzy("variety_subject", "programming", 0.5).ToList();
            var grades = GetPlan().AllPlainVertices().SelectGrade("variety_subject", "data_science");
            var text = "Относятся к programming (alpha >= 0.5): " + string.Join(", ", fuzzy.Select(v => v.Name)) +
                "\n\nСтепени принадлежности data_science:\n" +
                string.Join("\n", grades.Select(g => $"  {g.Item1.Name}: {g.Item2:F1}"));
            var badges = fuzzy.ToDictionary(v => v.Id, v => "programming");
            return new ScenarioResult(text, fuzzy.Select(v => v.Id).ToArray(), Array.Empty<string>(), badges, Array.Empty<string>());
        }));

        list.Add(("6. Иерархия метаграфа", () =>
        {
            var sem1 = (MetaVertex)_byId["sem1"]; var oop = V("oop");
            var text = $"Всего вершин: {GetPlan().AllVertices().Count()}, метавершин: {GetPlan().AllMetaVertices().Count()}, рёбер: {GetPlan().AllEdges().Count(e => e is not MetaEdge)}" +
                "\nПотомки семестра 1: " + string.Join(", ", sem1.Descendants().Select(e => e.Name)) +
                "\nПредки предмета ООП: " + string.Join(" <- ", oop.Ancestors().Select(e => e.Name)) +
                $"\nМакс. глубина вложенности: {GetPlan().MaxDepth()}";
            return new ScenarioResult(text, new[] { "sem1", "matan1", "inf", "ingraf", "history" }, Array.Empty<string>(), NoBadges(), Array.Empty<string>());
        }));

        list.Add(("7. Алгоритмы на графе", () =>
        {
            var topo = GetPlan().TopologicalSort();
            var sub = GetPlan().Subgraph(e => e is Vertex v && v.GetAttribute<int>("credits") >= 3);
            var order = topo!.Where(v => v is not MetaVertex).ToList();
            var badges = new Dictionary<string, string>();
            for (int i = 0; i < order.Count; i++) badges[order[i].Id] = (i + 1).ToString();
            var text = "Есть цикл: " + GetPlan().HasCycle() +
                "\nТопологическая сортировка: " + string.Join(" → ", order.Select(v => v.Name)) +
                "\nИстоки: " + string.Join(", ", GetPlan().Sources().Select(v => v.Name)) +
                "\nСтоки: " + string.Join(", ", GetPlan().Sinks().Select(v => v.Name)) +
                $"\nПодграф «з.е. >= 3»: вершин {sub.AllPlainVertices().Count()}, рёбер {sub.Edges.Count}" +
                "\n\nПодписи у вершин — порядок изучения.";
            return new ScenarioResult(text, order.Select(v => v.Id).ToArray(), Array.Empty<string>(), badges, Array.Empty<string>());
        }));

        list.Add(("8. Темпоральный AsOf", () =>
        {
            var t0 = new DateTimeOffset(2026, 9, 1, 0, 0, 0, TimeSpan.Zero);
            var t1 = new DateTimeOffset(2027, 1, 15, 0, 0, 0, TimeSpan.Zero);
            var t2 = new DateTimeOffset(2027, 2, 1, 0, 0, 0, TimeSpan.Zero);
            var history = V("history"); var oop = V("oop");
            history.SetTemporalAttribute("credits", 2, t0);
            history.VersionAttribute("credits", 3, t1);
            oop.Disable(t1);
            var snap0 = GetPlan().AsOf(t0);
            var snap2 = GetPlan().AsOf(t2);
            var text = $"История з.е. на {t0:yyyy-MM-dd}: {snap0.AttributeValue<int>(history, "credits")}, на {t2:yyyy-MM-dd}: {snap2.AttributeValue<int>(history, "credits")}" +
                $"\nПредметов на {t0:yyyy-MM-dd}: {snap0.Vertices.Count(v => v is not MetaVertex)}, на {t2:yyyy-MM-dd}: {snap2.Vertices.Count(v => v is not MetaVertex)} (ООП отключён — выделен серым)" +
                $"\nРёбер на {t2:yyyy-MM-dd}: {snap2.Edges.Count()} из {GetPlan().AllEdges().Count()}";
            var alive = snap2.Vertices.Select(v => v.Id).ToArray();
            return new ScenarioResult(text, alive, new[] { "e06", "e07", "e08", "e10" }, NoBadges(), new[] { "oop" });
        }));

        list.Add(("9. IQueryable: план запроса", () =>
        {
            var context = new MetaGraphContext(GetPlan());
            var query = context.PlainVertices
                .Where(v => v.GetAttribute<int>("credits") > 2)
                .OrderByDescending(v => v.GetAttribute<int>("credits"))
                .Take(3);
            var planText = query.ExplainPlan();
            var top3 = query.ToList();
            var text = "План: " + planText +
                "\n\nТоп-3 по з.е.: " + string.Join(", ", top3.Select(v => $"{v.Name} ({v.GetAttribute<int>("credits")})")) +
                $"\nCount с фильтром: {context.PlainVertices.Count(v => v.HasAttribute("credits"))}";
            return new ScenarioResult(text, top3.Select(v => v.Id).ToArray(), Array.Empty<string>(), NoBadges(), Array.Empty<string>());
        }));

        list.Add(("10. SQL-транслятор", new Func<ScenarioResult>(() =>
        {
            var context = new MetaGraphContext(GetPlan());
            var tr = new global::MetaGraph.Queryable.Postgres.SqlTranslator();
            var q = context.PlainVertices
                .Where(v => v.GetAttribute<int>("credits") > 2)
                .OrderByDescending(v => v.GetAttribute<int>("credits"))
                .Take(3);
            var p = QueryPlan.FromExpression(q.Expression);
            var text = "SELECT-конвейер:\n" + tr.Translate(p) +
                "\nДостижимость (WITH RECURSIVE):\n" + tr.ReachableSql("matan1");
            return new ScenarioResult(text, Array.Empty<string>(), Array.Empty<string>(), NoBadges(), Array.Empty<string>());
        })));

        return list;

        Mg GetPlan() => _plan;
    }

    private void RunScenario(string title, Func<ScenarioResult> run)
    {
        // каждый сценарий выполняем на свежей копии графа:
        // темпоральный сценарий мутирует модель (Disable, атрибуты с интервалами)
        _edges.Clear();
        _byId.Clear();
        (_plan, _metaEdge) = BuildGraph();

        var r = run();
        _hlVertices.Clear(); _hlEdges.Clear(); _badges.Clear(); _disabled.Clear();
        foreach (var v in r.V) _hlVertices.Add(v);
        foreach (var e in r.E) _hlEdges.Add(e);
        foreach (var d in r.Disabled) _disabled.Add(d);
        foreach (var kv in r.Badges) _badges[kv.Key] = kv.Value;
        _out.Text = $"=== {title} ===\r\n" + r.Text.Replace("\n", "\r\n");
        _panel.Invalidate();
    }

    // ================= отрисовка =================
    private sealed class GraphPanel : Panel
    {
        private readonly MainForm _f;
        public GraphPanel(MainForm f) { _f = f; DoubleBuffered = true; }

        // геометрические помощники
        private static PointF Center(RectangleF r) => new(r.Left + r.Width / 2, r.Top + r.Height / 2);

        /// <summary>Сдвигает точку (внутри прямоугольника) к цели до выхода за границу + запас pad.</summary>
        private static PointF ClipToRect(PointF from, PointF to, RectangleF r, float pad)
        {
            float dx = to.X - from.X, dy = to.Y - from.Y;
            float t = 1f;
            if (dx > 0) t = Math.Min(t, (r.Right - from.X) / dx);
            else if (dx < 0) t = Math.Min(t, (r.Left - from.X) / dx);
            if (dy > 0) t = Math.Min(t, (r.Bottom - from.Y) / dy);
            else if (dy < 0) t = Math.Min(t, (r.Top - from.Y) / dy);
            var len = (float)Math.Sqrt(dx * dx + dy * dy);
            float extra = len > 0 ? pad / len : 0;
            return new PointF(from.X + dx * (t + extra), from.Y + dy * (t + extra));
        }

        private static PointF Bezier(PointF pa, PointF ctrl, PointF pb, float t)
        {
            float u = 1 - t;
            return new PointF(u * u * pa.X + 2 * u * t * ctrl.X + t * t * pb.X,
                              u * u * pa.Y + 2 * u * t * ctrl.Y + t * t * pb.Y);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            // AntiAlias, а не ClearTypeGridFit: корректно масштабируется трансформом
            g.TextRenderingHint = TextRenderingHint.AntiAlias;

            // масштабируем фиксированную раскладку под размер панели и центрируем
            // контент занимает x∈[30,1430], y∈[45,830] в дизайн-координатах (включая легенду)
            const float ContentX = 30f, ContentY = 45f, ContentW = 1400f, ContentH = 785f;
            float s = Math.Min((ClientSize.Width - 24f) / ContentW, (ClientSize.Height - 24f) / ContentH);
            if (s <= 0.01f) s = 0.01f;
            g.TranslateTransform((ClientSize.Width - ContentW * s) / 2f - ContentX * s,
                                 (ClientSize.Height - ContentH * s) / 2f - ContentY * s);
            g.ScaleTransform(s, s);

            var placedLabels = new List<RectangleF>();

            // прямоугольники-препятствия для подписей: контейнеры и вершины
            var obstacles = new List<RectangleF>();
            foreach (var id in _f._containers) obstacles.Add(Inflate(_f._rects[id], 4));
            foreach (var id in _f._vertices) obstacles.Add(Inflate(_f._rects[id], 2));

            // подпись ребра: ищем точку на кривой, где подпись не залезает
            // ни на метавершины, ни на вершины, ни на другие подписи
            bool TryPlaceLabel(string text, Font font, PointF pa, PointF ctrl, PointF pb, float bendSign, out RectangleF rect)
            {
                var sz = g.MeasureString(text, font);
                float dx = pb.X - pa.X, dy = pb.Y - pa.Y;
                var len = (float)Math.Sqrt(dx * dx + dy * dy);
                foreach (var t in new[] { 0.5f, 0.36f, 0.64f, 0.25f, 0.75f })
                {
                    var pt = Bezier(pa, ctrl, pb, t);
                    var nx = len > 0 ? -dy / len : 0; var ny = len > 0 ? dx / len : 0;
                    var cx = pt.X + nx * bendSign * 15f;
                    var cy = pt.Y + ny * bendSign * 15f;
                    var cand = new RectangleF(cx - sz.Width / 2 - 3, cy - sz.Height / 2 - 2, sz.Width + 6, sz.Height + 4);
                    if (obstacles.Any(o => o.IntersectsWith(cand))) continue;
                    if (placedLabels.Any(o => o.IntersectsWith(Inflate(cand, 2)))) continue;
                    rect = cand;
                    return true;
                }
                rect = RectangleF.Empty;
                return false;
            }

            // контейнеры-метавершины (заголовки рисуем позже — поверх рёбер)
            foreach (var id in _f._containers)
            {
                var r = _f._rects[id];
                bool hl = _f._hlVertices.Contains(id);
                using var fill = new SolidBrush(hl ? Color.FromArgb(255, 244, 204) : Color.FromArgb(232, 236, 244));
                using var pen = new Pen(hl ? Color.DarkOrange : Color.FromArgb(140, 150, 170), hl ? 3f : 1.5f);
                using var gp = Rounded(r, 14);
                g.FillPath(fill, gp);
                g.DrawPath(pen, gp);
            }

            // рёбра (под вершинами рисовать не надо — стрелки поверх контейнеров)
            int edgeIndex = 0;
            foreach (var (id, name, a, b, meta) in _f._edges)
            {
                edgeIndex++;
                var ra = _f._rects[a.Id]; var rb = _f._rects[b.Id];
                // концы стрелки — на границах блоков, а не в центрах: ничего не наезжает
                var pa = ClipToRect(Center(ra), Center(rb), ra, 3);
                var pb = ClipToRect(Center(rb), Center(ra), rb, 3);
                bool hl = _f._hlEdges.Contains(id);
                bool dead = _f._disabled.Contains(a.Id) || _f._disabled.Contains(b.Id);
                var color = dead ? Color.LightGray : hl ? Color.DarkOrange : Color.FromArgb(110, 120, 140);
                using var pen = new Pen(color, hl ? 3.5f : meta ? 3f : 2f)
                {
                    CustomEndCap = new AdjustableArrowCap(6, 7, true),
                    DashStyle = meta || dead ? DashStyle.Dash : DashStyle.Solid
                };
                // лёгкий изгиб с чередованием стороны, чтобы параллельные рёбра не сливались
                float bend = (edgeIndex % 2 == 0 ? 12f : -12f);
                var mid = new PointF((pa.X + pb.X) / 2, (pa.Y + pb.Y) / 2);
                var dx = pb.X - pa.X; var dy = pb.Y - pa.Y;
                var len = (float)Math.Sqrt(dx * dx + dy * dy);
                var norm = len > 0 ? bend / len : 0;
                var ctrl = new PointF(mid.X - dy * norm, mid.Y + dx * norm);
                g.DrawCurve(pen, new[] { pa, ctrl, pb }, 0.5f);

                using var lf = new Font("Segoe UI", 8, FontStyle.Italic);
                using var lb = new SolidBrush(dead ? Color.LightGray : Color.FromArgb(100, 110, 130));
                var ltext = meta ? "метаребро: " + name : name;
                if (TryPlaceLabel(ltext, lf, pa, ctrl, pb, Math.Sign(bend), out var lrect))
                {
                    using var lbg = new SolidBrush(Color.FromArgb(225, 255, 255, 255));
                    g.FillRectangle(lbg, lrect);
                    g.DrawString(ltext, lf, lb, lrect.Left + 3, lrect.Top + 2);
                    placedLabels.Add(lrect);
                }
            }

            // заголовки метавершин — поверх рёбер, с подложкой: ничего не наезжает
            foreach (var id in _f._containers)
            {
                var r = _f._rects[id];
                var name = ((MetaVertex)_f._byId[id]).Name;
                var nsz = g.MeasureString(name, ContFont);
                using var nbg = new SolidBrush(_f._hlVertices.Contains(id) ? Color.FromArgb(255, 244, 204) : Color.FromArgb(232, 236, 244));
                g.FillRectangle(nbg, r.Left + 6, r.Top + 4, nsz.Width + 8, nsz.Height + 2);
                g.DrawString(name, ContFont, Brushes.DarkSlateGray, r.Left + 10, r.Top + 7);
            }

            // вершины-предметы
            foreach (var id in _f._vertices)
            {
                var r = _f._rects[id];
                var v = (Vertex)_f._byId[id];
                var program = v.GetAttribute<string>("program");
                bool hl = _f._hlVertices.Contains(id);
                bool dead = _f._disabled.Contains(id);
                // цвет по направлению: ИУ5 — синий, ИУ6 — оранжевый, общее ядро — белый
                var fillColor = dead ? Color.FromArgb(215, 215, 215)
                    : hl ? Color.Gold
                    : program == "ИУ5" ? Color.FromArgb(220, 233, 247)
                    : program == "ИУ6" ? Color.FromArgb(253, 235, 211)
                    : Color.White;
                var borderColor = dead ? Color.Gray
                    : hl ? Color.DarkOrange
                    : program == "ИУ5" ? Color.FromArgb(62, 107, 143)
                    : program == "ИУ6" ? Color.FromArgb(217, 123, 41)
                    : Color.FromArgb(90, 100, 120);
                using var fill = new SolidBrush(fillColor);
                using var pen = new Pen(borderColor, hl ? 3f : 1.5f);
                using var gp = Rounded(r, 10);
                g.FillPath(fill, gp);
                g.DrawPath(pen, gp);

                var textColor = dead ? Brushes.Gray : Brushes.Black;
                // подгоняем шрифт под ширину блока — длинные названия не вылезают
                var nameFont = FitFont(g, v.Name, NameFont, r.Width - 16);
                try { g.DrawString(v.Name, nameFont, textColor, r.Left + 8, r.Top + 5); }
                finally { if (!ReferenceEquals(nameFont, NameFont)) nameFont.Dispose(); }
                var attr = $"{v.GetAttribute<int>("credits")} з.е., {v.GetAttribute<int>("hours")} ч., {v.GetAttribute<string>("control")}";
                using var ab = new SolidBrush(dead ? Color.Gray : Color.FromArgb(90, 95, 110));
                g.DrawString(attr, AttrFont, ab, r.Left + 8, r.Top + 31);

                // тег направления в правом нижнем углу
                if (program != "общий")
                {
                    using var tb = new SolidBrush(borderColor);
                    var tw = g.MeasureString(program, TagFont).Width;
                    g.DrawString(program, TagFont, tb, r.Right - tw - 8, r.Bottom - 18);
                }

                if (_f._badges.TryGetValue(id, out var badge))
                {
                    // «пилюля» по размеру текста — читается и для чисел, и для слов
                    using var bf = new Font("Segoe UI", 8, FontStyle.Bold);
                    var bs = g.MeasureString(badge, bf);
                    float bw = Math.Max(bs.Width + 14, 24), bh = Math.Max(bs.Height + 6, 20);
                    var br = new RectangleF(r.Right - bw / 2 - 10, r.Top - bh / 2, bw, bh);
                    using var bb = new SolidBrush(Color.Tomato);
                    using var bp = Rounded(br, (int)(bh / 2));
                    g.FillPath(bb, bp);
                    g.DrawString(badge, bf, Brushes.White, br.Left + 7, br.Top + 3);
                }
                if (dead)
                {
                    using var df = new Font("Segoe UI", 8, FontStyle.Italic);
                    g.DrawString("отключён (AsOf)", df, Brushes.Gray, r.Left + 8, r.Bottom - 18);
                }
            }

            // метаребро sem7→sem8 (концы — контейнеры) — рисуем поверх всего
            {
                var ra = _f._rects[_f._metaEdgeEnds.a]; var rb = _f._rects[_f._metaEdgeEnds.b];
                var pa = ClipToRect(Center(ra), Center(rb), ra, 4);
                var pb = ClipToRect(Center(rb), Center(ra), rb, 4);
                bool hl = _f._hlEdges.Contains("me1");
                using var pen = new Pen(hl ? Color.DarkOrange : Color.MediumPurple, 3f)
                {
                    CustomEndCap = new AdjustableArrowCap(7, 8, true),
                    DashStyle = DashStyle.Dash
                };
                g.DrawLine(pen, pa, pb);
                using var lf = new Font("Segoe UI", 8, FontStyle.Italic);
                using var lb = new SolidBrush(Color.MediumPurple);
                // две строки — подпись уже, почти не задевает соседние блоки
                var mtext = "метаребро (ME):\nитоговая аттестация";
                var msz = g.MeasureString(mtext, lf);
                float mx = (pa.X + pb.X) / 2 - msz.Width / 2, my = (pa.Y + pb.Y) / 2 - msz.Height / 2;
                using var mbg = new SolidBrush(Color.FromArgb(235, 255, 255, 255));
                using var mbp = new Pen(Color.FromArgb(120, 106, 174), 1f);
                g.FillRectangle(mbg, mx - 4, my - 2, msz.Width + 8, msz.Height + 4);
                g.DrawRectangle(mbp, mx - 4, my - 2, msz.Width + 8, msz.Height + 4);
                g.DrawString(mtext, lf, lb, mx, my);
            }

            // легенда (две строки)
            using var legendFont = new Font("Segoe UI", 8.5f);
            var ly = _f._containers.Max(id => _f._rects[id].Bottom) + 12;
            g.DrawString("■ метавершина (семестр)    ■ вершина (дисциплина)    → ребро пререквизита (E)    - -> метаребро (ME)",
                legendFont, Brushes.DimGray, 46, ly);
            g.DrawString("синий — ИУ5    оранжевый — ИУ6    белый — общее ядро    золото — результат запроса    серое — отключено (AsOf)",
                legendFont, Brushes.DimGray, 46, ly + 18);
        }

        private static RectangleF Inflate(RectangleF r, float d)
            => new(r.Left - d, r.Top - d, r.Width + 2 * d, r.Height + 2 * d);

        /// <summary>Возвращает базовый шрифт или его уменьшенную копию, чтобы текст влезал в maxWidth.</summary>
        private static Font FitFont(Graphics g, string text, Font baseFont, float maxWidth)
        {
            if (g.MeasureString(text, baseFont).Width <= maxWidth) return baseFont;
            float size = baseFont.Size * maxWidth / g.MeasureString(text, baseFont).Width;
            return new Font(baseFont.FontFamily, Math.Max(size, 6.5f), baseFont.Style);
        }

        private static GraphicsPath Rounded(RectangleF r, int rad)
        {
            var p = new GraphicsPath();
            int d = rad * 2;
            p.AddArc(r.Left, r.Top, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Top, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }
    }
}
