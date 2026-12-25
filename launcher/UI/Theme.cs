using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

/// Colores, letra de bloques y controles propios. Todo se dibuja con esquinas rectas, como el juego.
static class Theme
{
    // Pizarra profunda de fondo; el rojo se reserva para el corazón, JUGAR y las muertes, y el verde para «está dentro».
    public static readonly Color Back = Color.FromArgb(27, 28, 33), Panel = Color.FromArgb(39, 41, 48), Line = Color.FromArgb(62, 65, 75), Deep = Color.FromArgb(18, 19, 23),
        Text = Color.FromArgb(238, 235, 230), Dim = Color.FromArgb(168, 171, 181), Red = Color.FromArgb(200, 36, 42), RedText = Color.FromArgb(255, 122, 118),
        Green = Color.FromArgb(112, 200, 84), Amber = Color.FromArgb(240, 178, 70);

#if TEST
    // Para ver en una pantalla normal cómo queda al 125 % o al 150 %.
    static readonly float zoom = float.Parse(Environment.GetEnvironmentVariable("HCL_ZOOM") ?? "1", System.Globalization.CultureInfo.InvariantCulture);
#else
    const float zoom = 1;
#endif
    public static Font Letter(string face, float pt) { return new Font(face, pt * zoom); }
    public static readonly SizeF Design = new SizeF(96 / zoom, 96 / zoom);
    public static readonly Font Body = Letter("Segoe UI", 9.75f), Small = Letter("Segoe UI", 9f), Strong = Letter("Segoe UI Semibold", 9.75f), Heading = Letter("Segoe UI Semibold", 12f);

    public static Color Mix(Color a, Color b, double t)
    {
        return Color.FromArgb((int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
    }
    public static void Fill(Graphics g, Color c, float x, float y, float w, float h) { using (var b = new SolidBrush(c)) g.FillRectangle(b, x, y, w, h); }
    /// Ajusta la ventana a la escala de la pantalla; va con todos los controles ya puestos.
    /// A mano, porque el autoescalado de WinForms no llega a hacer nada en ventanas montadas sin diseñador.
    public static void Fit(Form w)
    {
        float k; using (var g = Graphics.FromHwnd(IntPtr.Zero)) k = g.DpiX / Design.Width;
        w.AutoScaleMode = AutoScaleMode.None;
        if (k != 1) w.Scale(new SizeF(k, k));
    }
    /// Medidas a 96 ppp llevadas a la pantalla real.
    public static int S(Graphics g, double px) { return (int)Math.Round(px * g.DpiX / Design.Width); }

    static readonly string[] Heart = { ".XX.XX.", "XooXooX", "XwoooeX", "XooooeX", ".XoooX.", "..XoX..", "...X..." };
    public static void DrawHeart(Graphics g, int x, int y, int px, bool full = true)
    {
        for (int r = 0; r < 7; r++) for (int c = 0; c < 7; c++)
        {
            char k = Heart[r][c];
            if (k != '.') Fill(g, !full ? k == 'X' ? Color.FromArgb(38, 26, 32) : Line : k == 'X' ? Color.FromArgb(56, 6, 10) : k == 'w' ? Color.FromArgb(255, 200, 200) : k == 'e' ? Color.FromArgb(150, 16, 22) : Color.FromArgb(222, 48, 52), x + c * px, y + r * px, px, px);
        }
    }

    // Letras de 7 de alto, una fila por grupo.
    static readonly Dictionary<char, string> Glyphs = new Dictionary<char, string>
    {
        {'A', "01110 10001 10001 11111 10001 10001 10001"}, {'D', "11110 10001 10001 10001 10001 10001 11110"}, {'E', "11111 10000 10000 11110 10000 10000 11111"},
        {'C', "01110 10001 10000 10000 10000 10001 01110"}, {'L', "10000 10000 10000 10000 10000 10000 11111"}, {'S', "01111 10000 10000 01110 00001 00001 11110"},
        {'G', "01111 10000 10000 10011 10001 10001 01111"}, {'I', "111 010 010 010 010 010 111"}, {'J', "00111 00001 00001 00001 00001 10001 01110"},
        {'M', "10001 11011 10101 10101 10001 10001 10001"}, {'N', "10001 11001 11001 10101 10011 10011 10001"}, {'O', "01110 10001 10001 10001 10001 10001 01110"},
        {'P', "11110 10001 10001 11110 10000 10000 10000"}, {'R', "11110 10001 10001 11110 10100 10010 10001"}, {'T', "11111 00100 00100 00100 00100 00100 00100"},
        {'U', "10001 10001 10001 10001 10001 10001 01110"},
        {'0', "01110 10001 10011 10101 11001 10001 01110"}, {'1', "010 110 010 010 010 010 111"}, {' ', "000 000 000 000 000 000 000"}, {'2', "01110 10001 00001 00110 01000 10000 11111"},
        {'3', "01110 10001 00001 00110 00001 10001 01110"}, {'4', "00010 00110 01010 10010 11111 00010 00010"}, {'5', "11111 10000 11110 00001 00001 10001 01110"},
        {'6', "00110 01000 10000 11110 10001 10001 01110"}, {'7', "11111 00001 00001 00010 00100 00100 00100"}, {'8', "01110 10001 10001 01110 10001 10001 01110"},
        {'9', "01110 10001 10001 01111 00001 00010 01100"},
    };
    static int Wide(char c) { return Glyphs[c].IndexOf(' '); }
    public static int BlockWidth(string s, int px) { int w = -1; foreach (char c in s) w += Wide(c) + 1; return w * px; }
    /// Rótulo de bloques con grosor hacia abajo.
    public static void DrawBlocks(Graphics g, string s, int x, int y, int px, Color color, Color shadow)
    {
        for (int pass = 0; pass < 2; pass++)
            for (int i = 0, at = x; i < s.Length; i++)
            {
                string glyph = Glyphs[s[i]]; int w = Wide(s[i]);
                for (int r = 0; r < 7; r++) for (int c = 0; c < w; c++)
                    if (glyph[r * (w + 1) + c] == '1') Fill(g, pass == 0 ? shadow : color, at + c * px, y + (r + 1 - pass) * px, px, px);
                at += (w + 1) * px;
            }
    }

    // ---------- ventanas de Windows en oscuro ----------

    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int a, ref int v, int size);
    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] static extern int SetWindowTheme(IntPtr h, string app, string id);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SendMessage(IntPtr h, int m, IntPtr w, string l);

    public static void DarkTitle(Form f)
    {
        f.HandleCreated += (s, e) => { int on = 1; try { DwmSetWindowAttribute(f.Handle, 20, ref on, 4); } catch (Exception) { } };
    }
    public static void DarkScroll(Control c) { c.HandleCreated += (s, e) => { try { SetWindowTheme(c.Handle, "DarkMode_Explorer", null); } catch (Exception) { } }; }
    public static void Hint(TextBox t, string text) { t.HandleCreated += (s, e) => SendMessage(t.Handle, 0x1501, (IntPtr)1, text); }
}
