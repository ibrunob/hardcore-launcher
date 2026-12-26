using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

/// El historial: una fila por intento, el más nuevo arriba. Es una lista de Windows pintada a mano,
/// así el teclado, la rueda y los lectores de pantalla funcionan solos.
class RunList : ListBox
{
    /// Hasta dónde se llegó, dicho en corto; va a la par que Runs.Steps.
    static readonly string[] Reached = { "Sin hierro", "Hierro", "Nether", "Fortaleza", "Varas de blaze", "Portal del End", "End", "Superado" };
    public static string Goal(Run r) { return Reached[r.won ? Reached.Length - 1 : Math.Min(r.step, Reached.Length - 2)]; }
    public static long Time(Run r) { return r.won && r.WonMs() > 0 ? r.wonAt : r.played; }

    /// Lo que se ve de un intento. El original va cambiando mientras se juega.
    class Row
    {
        public int N, Step, More; public bool Won, Over, Best, Now;
        public string Goal = "", Time = "", Who = "", Cause = "", Full = "";
        public override string ToString() { return Full.Replace("\n", ". "); }
        public string Key { get { return Best + "|" + Now + "|" + Over + "|" + Full; } }
    }

    readonly ToolTip tip = new ToolTip { AutoPopDelay = 20000 };
    int hover = -1;
    public string Details { get { var row = SelectedItem as Row; return row == null || row.N == 0 ? "" : row.Full.Replace("\n", Environment.NewLine); } }
    protected override void Dispose(bool disposing) { if (disposing) tip.Dispose(); base.Dispose(disposing); }

    public RunList()
    {
        BorderStyle = BorderStyle.None; BackColor = Theme.Back; ForeColor = Theme.Text; Font = Theme.Small; DrawMode = DrawMode.OwnerDrawFixed; IntegralHeight = false;
        AccessibleName = "Historial de intentos";
    }

    /// earlier: los intentos que hubo, por si no hay ninguno apuntado.
    public void Fill(Runs runs, int earlier, string query)
    {
        Run best = runs.Best(), now = runs.Now();
        var rows = Enumerable.Reverse(runs.all).Select(r => Describe(r, r == best && runs.all.Count > 1, r == now)).ToList();
        int lost = runs.all.Count == 0 ? earlier : runs.all[0].n - 1;
        if (lost > 0) rows.Add(new Row { Full = lost == 1 ? "1 intento anterior sin datos" : lost + " intentos anteriores sin datos" });

        if (query != "") rows.RemoveAll(row => !Matches(row.Full, query));
        if (rows.Count == Items.Count && rows.Select((row, i) => row.N == ((Row)Items[i]).N).All(same => same))
        {
            for (int i = 0; i < rows.Count; i++) if (((Row)Items[i]).Key != rows[i].Key) { bool on = SelectedIndex == i; Items[i] = rows[i]; if (on) SelectedIndex = i; }
            return;
        }
        var selected = SelectedItem as Row;
        int top = TopIndex;
        hover = -1; tip.SetToolTip(this, "");
        BeginUpdate(); Items.Clear(); Items.AddRange(rows.ToArray());
        if (selected != null) SelectedIndex = rows.FindIndex(row => row.N == selected.N);
        if (rows.Count > 0) TopIndex = Math.Max(0, Math.Min(top, rows.Count - 1)); EndUpdate();
    }

    static readonly CompareInfo Spanish = CultureInfo.GetCultureInfo("es-ES").CompareInfo;
    public static bool Matches(string text, string query)
    {
        return Spanish.IndexOf(text, query, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0;
    }

    static Row Describe(Run r, bool best, bool now)
    {
        var deaths = r.deaths; var last = deaths.LastOrDefault();
        var w = new Row { N = r.n, Step = r.step, Won = r.won, Over = r.over, Best = best, Now = now, Goal = Goal(r), Time = Runs.Clock(Time(r)) + (r.won ? "." + r.wonMs.ToString("000") : "") };
        if (last != null) { w.Who = last.name; w.Cause = last.cause == "" ? "ha muerto" : last.cause; w.More = deaths.Count - 1; }
        var l = new List<string> { "Intento " + r.n + (now ? ", el actual" : "") + (best ? ", récord" : ""), w.Goal + "  ·  " + w.Time };
        if (r.start > 0) l[0] += "  ·  " + Copy.Epoch.AddSeconds(r.start).ToLocalTime().ToString("d 'de' MMMM 'de' yyyy", CultureInfo.GetCultureInfo("es-ES"));
        if (r.players.Count > 0) l.Add("Equipo: " + string.Join(", ", r.players));
        if (r.over && !r.won && last == null) l.Add("Abandonado");
        l.AddRange(deaths.Select(d => Runs.Clock(d.at) + "  " + d.name + " " + (d.cause == "" ? "ha muerto" : d.cause)));
        var how = new List<string>();
        if (r.version != "") how.Add("Minecraft " + r.version);
        if (r.rules.lives > 1) how.Add(r.rules.lives + " vidas");
        if (r.rules.shared) how.Add("vida compartida");
        if (r.rules.seed != "") how.Add("semilla " + r.rules.seed);
        if (how.Count > 0) l.Add(string.Join("  ·  ", how));
        w.Full = string.Join("\n", l);
        return w;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        int i = IndexFromPoint(e.Location); if (i >= Items.Count || (i >= 0 && !GetItemRectangle(i).Contains(e.Location))) i = -1;
        if (i == hover) return;
        hover = i;
        var r = i < 0 ? null : (Row)Items[i];
        tip.SetToolTip(this, r == null || r.N == 0 ? "" : r.Full);
    }
    protected override void OnMouseLeave(EventArgs e) { hover = -1; base.OnMouseLeave(e); }

    protected override void OnDrawItem(DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= Items.Count) return;
        // Se pinta aparte y se copia de una vez, para que no parpadee.
        using (var b = BufferedGraphicsManager.Current.Allocate(e.Graphics, e.Bounds))
        {
            Draw(b.Graphics, (Row)Items[e.Index], e.Bounds, (e.State & DrawItemState.Selected) != 0, Focused && ShowFocusCues && (e.State & DrawItemState.Selected) != 0);
            b.Render();
        }
    }

    const TextFormatFlags Line = TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.PreserveGraphicsTranslateTransform;
    static void Write(Graphics g, string t, Font f, Color c, int x, Rectangle r, int w) { if (w > 0) TextRenderer.DrawText(g, t, f, new Rectangle(x, r.Y, w, r.Height), c, Line | TextFormatFlags.EndEllipsis); }
    static int Wide(Graphics g, string t, Font f) { return TextRenderer.MeasureText(g, t, f, Size.Empty, Line).Width; }

    static void Draw(Graphics g, Row w, Rectangle r, bool selected, bool focus)
    {
        Func<double, int> s = v => Theme.S(g, v);
        Theme.Fill(g, selected ? Theme.Line : w.Best ? Theme.Panel : Theme.Back, r.X, r.Y, r.Width, r.Height);
        Theme.Fill(g, Theme.Panel, r.X, r.Bottom - 1, r.Width, 1);
        int right = r.Right - s(10);
        if (w.N == 0) Write(g, w.Full, Theme.Small, Theme.Dim, r.X + s(8), r, r.Width);
        else
        {
            Write(g, w.N.ToString(), Theme.Strong, Theme.Text, r.X + s(8), r, s(36));
            if (w.Best) DrawCup(g, r.X + s(44), r.Y + (r.Height - 7 * s(2)) / 2, s(2));
            int cell = s(8), gap = s(3), x = r.X + s(68), y = r.Y + (r.Height - cell) / 2;
            for (int i = 0; i < Runs.Steps.Length; i++, x += cell + gap) Theme.Fill(g, i >= w.Step && !w.Won ? Theme.Line : w.Won ? Theme.Green : Theme.Mix(Theme.Dim, Theme.Text, 0.5), x, y, cell, cell);
            Write(g, w.Goal, Theme.Small, w.Won ? Theme.Green : Theme.Text, r.X + s(156), r, s(96));
            Write(g, w.Time, Theme.Small, Theme.Dim, r.X + s(256), r, s(94));
            if (w.Now)
            {
                int tw = Wide(g, "actual", Theme.Small); Write(g, "actual", Theme.Small, Theme.Green, right - tw, r, tw + 4);
                right -= tw + s(14); Theme.Fill(g, Theme.Green, right, y + 1, cell, cell); right -= s(12);
            }
            x = r.X + s(352);
            if (w.Who != "")
            {
                int head = s(20); Heads.Draw(g, w.Who, x, r.Y + (r.Height - head) / 2, head); x += head + s(9);
                string more = w.More > 0 ? "+" + w.More : ""; int mw = more == "" ? 0 : Wide(g, more, Theme.Small) + s(8);
                int nw = Wide(g, w.Who, Theme.Small); Write(g, w.Who, Theme.Small, Theme.Text, x, r, nw + 4); x += nw + s(4);
                int cw = Math.Min(Wide(g, w.Cause, Theme.Small) + 2, right - mw - x); Write(g, w.Cause, Theme.Small, Theme.Dim, x, r, cw);
                if (mw > 0) Write(g, more, Theme.Small, Theme.RedText, x + cw + s(8), r, mw);
            }
            else if (w.Over && !w.Won) Write(g, "Abandonado", Theme.Small, Theme.Dim, x, r, right - x);
        }
        if (focus) { int u = s(2); using (var p = new Pen(Theme.Text, u)) g.DrawRectangle(p, r.X + u / 2f, r.Y + u / 2f, r.Width - u, r.Height - u - 1); }
    }

    static readonly string[] Cup = { ".#####.", "#######", "#.###.#", ".#####.", "...#...", "...#...", "..###.." };
    /// Copa de 7x7, la marca del récord.
    public static void DrawCup(Graphics g, int x, int y, int px)
    {
        for (int r = 0; r < 7; r++) for (int c = 0; c < 7; c++)
            if (Cup[r][c] == '#') Theme.Fill(g, c > 3 ? Theme.Mix(Theme.Amber, Color.Black, 0.25) : Theme.Amber, x + c * px, y + r * px, px, px);
    }
}

/// La línea del récord, pegada a la derecha y con su copa.
class RecordLine : Control
{
    public RecordLine() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true); BackColor = Theme.Back; Font = Theme.Small; TabStop = false; }
    public void Show(Run best)
    {
        string t = best == null ? "" : "Récord: intento " + best.n + "  ·  " + RunList.Goal(best) + "  ·  " + Runs.Clock(RunList.Time(best)) + (best.won ? "." + best.wonMs.ToString("000") : "");
        if (t != Text) { Text = t; Invalidate(); }
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        if (Text == "") return;
        Graphics g = e.Graphics; const TextFormatFlags f = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.VerticalCenter;
        int w = TextRenderer.MeasureText(g, Text, Font, Size.Empty, f).Width, px = Theme.S(g, 2);
        TextRenderer.DrawText(g, Text, Font, new Rectangle(Width - w, 0, w + 4, Height), Theme.Text, f);
        RunList.DrawCup(g, Width - w - px * 12, (Height - 7 * px) / 2 + 1, px);
    }
}
