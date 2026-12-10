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
    private readonly Dictionary<string, string> _badges = new();          // подписи у вершин (напр. порядок топосорта)
    private readonly HashSet<string> _hlVertices = new();
    private readonly HashSet<string> _hlEdges = new();
    private readonly HashSet<string> _disabled = new();

    private readonly GraphPanel _panel = null!;
    private readonly TextBox _out = null!;

    private static readonly Font NameFont = new("Segoe UI", 10, FontStyle.Bold);
    private static readonly Font AttrFont = new("Segoe UI", 8);
    private static readonly Font ContFont = new("Segoe UI", 11, FontStyle.Bold);

    public MainForm()
    {
        Text = "LINQ to Metagraph — визуализация метаграфа «Учебный план»";
        Width = 1380; Height = 860; StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.FromArgb(245, 246, 250);

        (_plan, _metaEdge) = BuildGraph();
        LayoutGraph();

        // ---- левая панель сценариев ----
        var side = new Panel { Dock = DockStyle.Left, Width = 280, BackColor = Color.FromArgb(35, 39, 47), Padding = new Padding(10) };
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
                Text = title, Width = 250, Height = 42, Top = y, Left = 12,
                FlatStyle = FlatStyle.Flat, ForeColor = Color.White, TextAlign = ContentAlignment.MiddleLeft,
                BackColor = Color.FromArgb(52, 58, 70), Font = new Font("Segoe UI", 9.5f),
                Padding = new Padding(8, 0, 0, 0), Cursor = Cursors.Hand
            };
            b.FlatAppearance.BorderColor = Color.FromArgb(70, 78, 95);
            b.Click += (_, _) => RunScenario(title, run);
            side.Controls.Add(b);
            y += 50;
        }

        // ---- поле вывода ----
        _out = new TextBox
        {
            Dock = DockStyle.Bottom, Height = 230, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical,
            Font = new Font("Consolas", 10), BackColor = Color.FromArgb(28, 30, 36), ForeColor = Color.FromArgb(220, 225, 235),
            BorderStyle = BorderStyle.None, WordWrap = false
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

        var sem2 = plan.AddMetaVertex("sem2", "Семестр 2");
        var linal = sem2.Inner.AddVertex("linal", "Линейная алгебра");
        linal.SetAttribute("hours", 144).SetAttribute("credits", 4).SetAttribute("control", "экзамен");
        linal.SetFuzzy("variety_subject", Variety(("mathematics", 1.0)));
        var oop = sem2.Inner.AddVertex("oop", "ООП");
        oop.SetAttribute("hours", 108).SetAttribute("credits", 3).SetAttribute("control", "экзамен");
        oop.SetFuzzy("variety_subject", Variety(("programming", 1.0)));

        var sem5 = plan.AddMetaVertex("sem5", "Семестр 5");
        var mg = sem5.Inner.AddVertex("mg", "Метаграфы и ИС");
        mg.SetAttribute("hours", 108).SetAttribute("credits", 3).SetAttribute("control", "курсовая");
        mg.SetFuzzy("variety_subject", Variety(("system_analysis", 0.8), ("data_science", 0.9), ("programming", 0.4)));

        // рёбра-пререквизиты — и в модель (для запросов/алгоритмов), и в список отрисовки
        plan.AddEdge("e1", "пререквизит", matan, linal);
        plan.AddEdge("e2", "пререквизит", prog, oop);
        plan.AddEdge("e3", "пререквизит", linal, mg);
        plan.AddEdge("e4", "пререквизит", oop, mg);
        _edges.Add(("e1", "пререквизит", matan, linal, false));
        _edges.Add(("e2", "пререквизит", prog, oop, false));
        _edges.Add(("e3", "пререквизит", linal, mg, false));
        _edges.Add(("e4", "пререквизит", oop, mg, false));

        var me = plan.AddMetaEdge("me1", "переход ИУ5-33Б → ИУ5-34Б", sem2, sem5);
        me.SetAttribute("note", "связь семестров с вложенным фрагментом");
        me.Fragment.AddVertex("f1", "детализация перехода");

        foreach (var e in plan.AllElements()) _byId[e.Id] = e;
        return (plan, me);
    }

    private void LayoutGraph()
    {
        // контейнеры-метавершины
        _rects["sem1"] = new RectangleF(40, 60, 330, 360);
        _rects["sem2"] = new RectangleF(470, 60, 330, 260);
        _rects["sem5"] = new RectangleF(880, 60, 330, 200);
        // вершины внутри контейнеров
        _rects["matan"] = new RectangleF(70, 110, 270, 66);
        _rects["prog"] = new RectangleF(70, 196, 270, 66);
        _rects["history"] = new RectangleF(70, 282, 270, 66);
        _rects["linal"] = new RectangleF(500, 110, 270, 66);
        _rects["oop"] = new RectangleF(500, 196, 270, 66);
        _rects["mg"] = new RectangleF(910, 110, 270, 66);
    }

    // ================= сценарии =================
    private record struct ScenarioResult(string Text, string[] V, string[] E, Dictionary<string, string> Badges, string[] Disabled);

    private List<(string title, Func<ScenarioResult> run)> BuildScenarios()
    {
        Vertex V(string id) => (Vertex)_byId[id];
        static Dictionary<string, string> NoBadges() => new();

        var list = new List<(string, Func<ScenarioResult>)>();

        list.Add(("0. Обзор графа", () => new ScenarioResult(
            $"Метаграф «Учебный план»: вершин {GetPlan().AllPlainVertices().Count()} (метавершин {GetPlan().AllMetaVertices().Count()}), рёбер {GetPlan().AllEdges().Count(e => e is not MetaEdge)}, метарёбер {GetPlan().AllMetaEdges().Count()}.\n" +
            "Выберите сценарий слева — подсветятся вершины и рёбра, затронутые запросом.",
            Array.Empty<string>(), Array.Empty<string>(), NoBadges(), Array.Empty<string>())));

        list.Add(("1. Предметы с з.е. > 2 (query syntax)", () =>
        {
            var q = from v in GetPlan().AllPlainVertices()
                    let c = v.GetAttribute<int>("credits")
                    where c > 2
                    orderby c descending
                    select v;
            var ids = q.Select(v => v.Id).ToArray();
            var text = string.Join("\n", q.Select(v =>
                $"  {v.Name} ({v.Parent?.Name}): {v.GetAttribute<int>("credits")} з.е., {v.GetAttribute<int>("hours")} ч."));
            return new ScenarioResult("from v in plan.AllPlainVertices()\nlet c = v.GetAttribute<int>(\"credits\")\nwhere c > 2\norderby c descending\n\n" + text,
                ids, Array.Empty<string>(), NoBadges(), Array.Empty<string>());
        }));

        list.Add(("2. Нагрузка по семестрам (GroupBy)", () =>
        {
            var q = from mv in GetPlan().AllMetaVertices()
                    let s = mv.Inner.Vertices
                    select $"{mv.Name}: предметов={s.Count}, часов={s.Sum(v => v.GetAttribute<int>("hours"))}, з.е.={s.Sum(v => v.GetAttribute<int>("credits"))}";
            return new ScenarioResult("GroupBy по метавершинам:\n" + string.Join("\n", q.Select(x => "  " + x)),
                new[] { "sem1", "sem2", "sem5" }, Array.Empty<string>(), NoBadges(), Array.Empty<string>());
        }));

        list.Add(("3. Пререквизиты и достижимость", () =>
        {
            var mg = V("mg"); var matan = V("matan"); var history = V("history");
            var pre = mg.InNeighbors(GetPlan()).Select(v => v.Name);
            var reach = matan.ReachableFrom(GetPlan()).ToList();
            var path = matan.ShortestPath(mg, GetPlan()).ToList();
            var text = "Прямые пререквизиты метаграфов: " + string.Join(", ", pre) +
                "\nВсё, что тянет за собой матан (BFS): " + string.Join(" -> ", reach.Select(v => v.Name)) +
                "\nКратчайший путь от матана до метаграфов: " + string.Join(" -> ", path.Select(v => v.Name)) +
                "\nКратчайший путь от истории до метаграфов: " + (history.ShortestPath(mg, GetPlan()).Any() ? "есть" : "пути нет");
            return new ScenarioResult(text,
                new[] { "matan" }.Concat(reach.Select(v => v.Id)).Concat(path.Select(v => v.Id)).Distinct().ToArray(),
                new[] { "e1", "e3" }, NoBadges(), Array.Empty<string>());
        }));

        list.Add(("4. Нечёткий запрос: programming, α≥0.5", () =>
        {
            var fuzzy = GetPlan().AllPlainVertices().WhereFuzzy("variety_subject", "programming", 0.5).ToList();
            var grades = GetPlan().AllPlainVertices().SelectGrade("variety_subject", "data_science");
            var text = "Относятся к programming (alpha >= 0.5): " + string.Join(", ", fuzzy.Select(v => v.Name)) +
                "\n\nСтепени принадлежности data_science:\n" +
                string.Join("\n", grades.Select(g => $"  {g.Item1.Name}: {g.Item2:F1}"));
            var badges = fuzzy.ToDictionary(v => v.Id, v => "programming");
            return new ScenarioResult(text, fuzzy.Select(v => v.Id).ToArray(), Array.Empty<string>(), badges, Array.Empty<string>());
        }));

        list.Add(("5. Иерархия метаграфа", () =>
        {
            var sem1 = (MetaVertex)_byId["sem1"]; var oop = V("oop");
            var text = $"Всего вершин: {GetPlan().AllVertices().Count()}, метавершин: {GetPlan().AllMetaVertices().Count()}, рёбер: {GetPlan().AllEdges().Count(e => e is not MetaEdge)}" +
                "\nПотомки семестра 1: " + string.Join(", ", sem1.Descendants().Select(e => e.Name)) +
                "\nПредки предмета ООП: " + string.Join(" <- ", oop.Ancestors().Select(e => e.Name)) +
                $"\nМакс. глубина вложенности: {GetPlan().MaxDepth()}";
            return new ScenarioResult(text, new[] { "sem1", "matan", "prog", "history" }, Array.Empty<string>(), NoBadges(), Array.Empty<string>());
        }));

        list.Add(("6. Алгоритмы: топосорт, циклы, подграф", () =>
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

        list.Add(("7. Темпоральный снимок AsOf", () =>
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
            return new ScenarioResult(text, alive, new[] { "e1", "e2", "e3" }, NoBadges(), new[] { "oop" });
        }));

        list.Add(("8. IQueryable: план запроса", () =>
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

        list.Add(("9. SQL-транслятор (PostgreSQL)", new Func<ScenarioResult>(() =>
        {
            var context = new MetaGraphContext(GetPlan());
            var tr = new global::MetaGraph.Queryable.Postgres.SqlTranslator();
            var q = context.PlainVertices
                .Where(v => v.GetAttribute<int>("credits") > 2)
                .OrderByDescending(v => v.GetAttribute<int>("credits"))
                .Take(3);
            var p = QueryPlan.FromExpression(q.Expression);
            var text = "SELECT-конвейер:\n" + tr.Translate(p) +
                "\nДостижимость (WITH RECURSIVE):\n" + tr.ReachableSql("matan");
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

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            // масштабируем фиксированную раскладку под размер панели и центрируем
            // контент занимает x∈[40,1210], y∈[45,472] в дизайн-координатах (включая две строки легенды)
            const float ContentX = 40f, ContentY = 45f, ContentW = 1170f, ContentH = 427f;
            float s = Math.Min((ClientSize.Width - 24f) / ContentW, (ClientSize.Height - 24f) / ContentH);
            if (s <= 0.01f) s = 0.01f;
            g.TranslateTransform((ClientSize.Width - ContentW * s) / 2f - ContentX * s,
                                 (ClientSize.Height - ContentH * s) / 2f - ContentY * s);
            g.ScaleTransform(s, s);

            // контейнеры-метавершины
            foreach (var id in new[] { "sem1", "sem2", "sem5" })
            {
                var r = _f._rects[id];
                bool hl = _f._hlVertices.Contains(id);
                using var fill = new SolidBrush(hl ? Color.FromArgb(255, 244, 204) : Color.FromArgb(232, 236, 244));
                using var pen = new Pen(hl ? Color.DarkOrange : Color.FromArgb(140, 150, 170), hl ? 3f : 1.5f);
                using var gp = Rounded(r, 14);
                g.FillPath(fill, gp);
                g.DrawPath(pen, gp);
                var name = ((MetaVertex)_f._byId[id]).Name;
                g.DrawString(name, ContFont, Brushes.DarkSlateGray, r.Left + 10, r.Top + 6);
            }

            // рёбра (под вершинами рисовать не надо — стрелки поверх контейнеров)
            foreach (var (id, name, a, b, meta) in _f._edges)
            {
                var ra = _f._rects[a.Id]; var rb = _f._rects[b.Id];
                var pa = new PointF(ra.Left + ra.Width / 2, ra.Top + ra.Height / 2);
                var pb = new PointF(rb.Left + rb.Width / 2, rb.Top + rb.Height / 2);
                bool hl = _f._hlEdges.Contains(id);
                bool dead = _f._disabled.Contains(a.Id) || _f._disabled.Contains(b.Id);
                var color = dead ? Color.LightGray : hl ? Color.DarkOrange : Color.FromArgb(110, 120, 140);
                using var pen = new Pen(color, hl ? 3.5f : meta ? 3f : 2f)
                {
                    CustomEndCap = new AdjustableArrowCap(6, 7, true),
                    DashStyle = meta || dead ? DashStyle.Dash : DashStyle.Solid
                };
                // лёгкий изгиб, чтобы параллельные рёбра не сливались
                var mid = new PointF((pa.X + pb.X) / 2, (pa.Y + pb.Y) / 2);
                var dx = pb.X - pa.X; var dy = pb.Y - pa.Y;
                var len = (float)Math.Sqrt(dx * dx + dy * dy);
                var norm = len > 0 ? 24f / len : 0;
                var ctrl = new PointF(mid.X - dy * norm, mid.Y + dx * norm);
                g.DrawCurve(pen, new[] { pa, ctrl, pb }, 0.5f);
                var labelPos = new PointF(ctrl.X + 4, ctrl.Y - 18);
                using var lf = new Font("Segoe UI", 8, FontStyle.Italic);
                using var lb = new SolidBrush(dead ? Color.LightGray : Color.FromArgb(100, 110, 130));
                var ltext = meta ? "метаребро: " + name : name;
                var lsize = g.MeasureString(ltext, lf);
                using var lbg = new SolidBrush(Color.FromArgb(200, 255, 255, 255));
                g.FillRectangle(lbg, labelPos.X - 2, labelPos.Y - 1, lsize.Width + 4, lsize.Height + 2);
                g.DrawString(ltext, lf, lb, labelPos);
            }

            // метаребро sem2→sem5 (отдельно, т.к. концы — контейнеры)
            {
                var ra = _f._rects["sem2"]; var rb = _f._rects["sem5"];
                var pa = new PointF(ra.Right, ra.Top + 30); var pb = new PointF(rb.Left, rb.Top + 30);
                bool hl = _f._hlEdges.Contains("me1");
                using var pen = new Pen(hl ? Color.DarkOrange : Color.MediumPurple, 3f)
                {
                    CustomEndCap = new AdjustableArrowCap(7, 8, true),
                    DashStyle = DashStyle.Dash
                };
                g.DrawLine(pen, pa, pb);
                using var lf = new Font("Segoe UI", 8, FontStyle.Italic);
                using var lb = new SolidBrush(Color.MediumPurple);
                var mtext = "метаребро (ME) + фрагмент";
                var msz = g.MeasureString(mtext, lf);
                float mx = ra.Right - msz.Width - 14, my = pa.Y - msz.Height - 8;
                using var mbg = new SolidBrush(Color.FromArgb(210, 255, 255, 255));
                g.FillRectangle(mbg, mx - 3, my - 1, msz.Width + 6, msz.Height + 2);
                g.DrawString(mtext, lf, lb, mx, my);
            }

            // вершины-предметы
            foreach (var id in new[] { "matan", "prog", "history", "linal", "oop", "mg" })
            {
                var r = _f._rects[id];
                var v = (Vertex)_f._byId[id];
                bool hl = _f._hlVertices.Contains(id);
                bool dead = _f._disabled.Contains(id);
                var fillColor = dead ? Color.FromArgb(215, 215, 215) : hl ? Color.Gold : Color.White;
                var borderColor = dead ? Color.Gray : hl ? Color.DarkOrange : Color.FromArgb(90, 100, 120);
                using var fill = new SolidBrush(fillColor);
                using var pen = new Pen(borderColor, hl ? 3f : 1.5f);
                using var gp = Rounded(r, 10);
                g.FillPath(fill, gp);
                g.DrawPath(pen, gp);

                var textColor = dead ? Brushes.Gray : Brushes.Black;
                g.DrawString(v.Name, NameFont, textColor, r.Left + 8, r.Top + 6);
                var attr = $"{v.GetAttribute<int>("credits")} з.е., {v.GetAttribute<int>("hours")} ч., {v.GetAttribute<string>("control")}";
                using var ab = new SolidBrush(dead ? Color.Gray : Color.FromArgb(90, 95, 110));
                g.DrawString(attr, AttrFont, ab, r.Left + 8, r.Top + 34);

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

            // легенда (две строки, чтобы помещалась при любом масштабе)
            using var legendFont = new Font("Segoe UI", 8.5f);
            var ly = _f._rects["sem1"].Bottom + 12;
            g.DrawString("■ метавершина (MV)    ■ вершина (V)    → ребро пререквизита (E)",
                legendFont, Brushes.DimGray, 46, ly);
            g.DrawString("- -> метаребро (ME)    золото — результат запроса    серое — отключено (AsOf)",
                legendFont, Brushes.DimGray, 46, ly + 17);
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
