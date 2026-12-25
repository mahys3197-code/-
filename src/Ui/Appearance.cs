using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace ZebroY.Ui
{
    /// <summary>Палитра пользовательских акцентов для страницы настроек (первый образец — «Авто», цвет темы).</summary>
    public class AccentSwatches : Widget
    {
        public string Selected = "";
        public Action<string> OnPick;
        public float D = 24f, Gap = 10f;
        public int Columns = 8;
        public float RowGap = 12f;
        private int _hover = -1;

        public static readonly string[] Presets = new string[]
        {
            "", "#3EE6B0", "#5CD0FF", "#B69CFF", "#F472B6", "#FFA25C", "#FBBF24", "#A3E635",
            "#FB7185", "#22D3EE", "#FAFAFA", "#22C55E", "#EF4444", "#C084FC", "#14B8A6", "#6366F1"
        };
        public static readonly string[] PresetNames = new string[]
        {
            "Авто (тема)", "Мята", "Небо", "Лаванда", "Роза", "Закат", "Золото", "Лайм",
            "Коралл", "Неон", "Моно", "Лес", "Пламя", "Сирень", "Бирюза", "Индиго"
        };

        public static string NormalizeKey(string hex)
        {
            if (string.IsNullOrEmpty(hex)) return "";
            string s = hex.Trim().ToUpperInvariant();
            for (int i = 0; i < Presets.Length; i++)
                if (string.Equals(Presets[i], s, StringComparison.OrdinalIgnoreCase)) return Presets[i];
            return s;
        }

        public static string NameFor(string hex)
        {
            string key = NormalizeKey(hex);
            for (int i = 0; i < Presets.Length; i++)
                if (string.Equals(Presets[i], key, StringComparison.OrdinalIgnoreCase)) return PresetNames[i];
            return "Свой цвет";
        }

        public override Cursor Cursor { get { return Cursors.Hand; } }

        private float StepX
        {
            get
            {
                int cols = Math.Max(1, Columns);
                if (cols <= 1) return D + Gap;
                return (Bounds.Width - D) / (cols - 1);
            }
        }

        private void Center(int i, out float cx, out float cy)
        {
            int cols = Math.Max(1, Columns);
            int col = i % cols, row = i / cols;
            cx = Bounds.X + D / 2f + col * StepX;
            cy = Bounds.Y + D / 2f + row * (D + RowGap);
        }

        private int IndexAt(PointF p)
        {
            if (!Bounds.Contains(p)) return -1;
            for (int i = 0; i < Presets.Length; i++)
            {
                float cx, cy;
                Center(i, out cx, out cy);
                float dx = p.X - cx, dy = p.Y - cy;
                float rr = D / 2f + 4f;
                if (dx * dx + dy * dy <= rr * rr) return i;
            }
            return -1;
        }

        public override void MouseMove(PointF p) { _hover = IndexAt(p); }
        public override void Leave() { _hover = -1; Hover = false; }

        public override void MouseDown(PointF p)
        {
            int i = IndexAt(p);
            if (i >= 0 && OnPick != null) OnPick(Presets[i]);
        }

        public override void Paint(Graphics g, Theme cur)
        {
            string sel = NormalizeKey(Selected);
            for (int i = 0; i < Presets.Length; i++)
            {
                float cx, cy;
                Center(i, out cx, out cy);
                float r = D / 2f;
                bool isSel = string.Equals(Presets[i], sel, StringComparison.OrdinalIgnoreCase);
                bool hov = i == _hover;
                if (isSel)
                {
                    float rr = r + 3.6f;
                    using (Pen p = new Pen(Color.FromArgb(240, 255, 255, 255), 1.7f)) g.DrawEllipse(p, cx - rr, cy - rr, rr * 2f, rr * 2f);
                }
                else if (hov)
                {
                    float rr = r + 3.2f;
                    using (SolidBrush b = new SolidBrush(Color.FromArgb(36, 255, 255, 255))) g.FillEllipse(b, cx - rr, cy - rr, rr * 2f, rr * 2f);
                }
                RectangleF cr = new RectangleF(cx - r, cy - r, r * 2f, r * 2f);
                if (i == 0)
                {
                    // «Авто»: градиент текущей темы
                    using (LinearGradientBrush b = new LinearGradientBrush(new RectangleF(cr.X - 1f, cr.Y - 1f, cr.Width + 2f, cr.Height + 2f), cur.Accent, cur.Accent2, 45f))
                        g.FillEllipse(b, cr);
                    Ui.Icon(g, "\uE790", 8.5f, cur.OnAccent, cx, cy);
                }
                else
                {
                    Color c = ColorTranslator.FromHtml(Presets[i]);
                    Color c2 = Theme.ShiftHue(c, 46f, 1.02f, 0.02f);
                    Ui.Glow(g, cx, cy, r + 11f, c, isSel || hov ? 70 : 26);
                    using (LinearGradientBrush b = new LinearGradientBrush(new RectangleF(cr.X - 1f, cr.Y - 1f, cr.Width + 2f, cr.Height + 2f), Ui.Lighten(c, 0.10f), c2, 45f))
                        g.FillEllipse(b, cr);
                    if (isSel)
                    {
                        double lum = 0.299 * c.R + 0.587 * c.G + 0.114 * c.B;
                        Color fg = lum > 142 ? Color.FromArgb(230, 10, 17, 24) : Color.FromArgb(240, 255, 255, 255);
                        Ui.Icon(g, "\uE73E", 9f, fg, cx, cy);
                    }
                }
                using (Pen p = new Pen(Color.FromArgb(70, 0, 0, 0), 1f)) g.DrawEllipse(p, cr);
                using (Pen p = new Pen(Color.FromArgb(46, 255, 255, 255), 1f)) g.DrawEllipse(p, cr.X + 1.1f, cr.Y + 1.1f, cr.Width - 2.2f, cr.Height - 2.2f);
            }
        }
    }

    /// <summary>Плиточный выбор стиля сцены (3×2): мини-превью и подпись.</summary>
    public class SceneStylePicker : Widget
    {
        public string SelectedKey = "mountains";
        public Action<int> OnPick;
        public int Columns = 3;
        public float ColGap = 8f, RowGap = 6f;
        private int _hover = -1;

        public static readonly string[] Keys = new string[] { "mountains", "aurora", "grid", "waves", "cosmos", "minimal" };
        public static readonly string[] Titles = new string[] { "Горы", "Сияние", "Сетка", "Волны", "Космос", "Минимал" };

        public static int IndexOfKey(string key)
        {
            string k = SceneRenderer.NormalizeStyle(key);
            for (int i = 0; i < Keys.Length; i++) if (Keys[i] == k) return i;
            return 0;
        }

        public override Cursor Cursor { get { return Cursors.Hand; } }

        private RectangleF TileRect(int i)
        {
            int cols = Math.Max(1, Columns);
            int col = i % cols, row = i / cols;
            int rows = (Keys.Length + cols - 1) / cols;
            float w = (Bounds.Width - ColGap * (cols - 1)) / cols;
            float h = (Bounds.Height - RowGap * (rows - 1)) / rows;
            return new RectangleF(Bounds.X + col * (w + ColGap), Bounds.Y + row * (h + RowGap), w, h);
        }

        private int IndexAt(PointF p)
        {
            if (!Bounds.Contains(p)) return -1;
            for (int i = 0; i < Keys.Length; i++) if (TileRect(i).Contains(p)) return i;
            return -1;
        }

        public override void MouseMove(PointF p) { _hover = IndexAt(p); }
        public override void Leave() { _hover = -1; Hover = false; }

        public override void MouseDown(PointF p)
        {
            int i = IndexAt(p);
            if (i >= 0 && OnPick != null) OnPick(i);
        }

        private void PaintThumb(Graphics g, RectangleF r, int i, Theme t, bool sel)
        {
            GraphicsState st = g.Save();
            using (GraphicsPath cp = Ui.Round(r, 7f)) g.SetClip(cp, CombineMode.Intersect);
            Color top = i == 0 ? t.SkyTop : (i == 1 ? Ui.Darken(t.SkyTop, 0.2f) : (i == 2 ? Ui.Darken(t.SkyTop, 0.22f) : (i == 3 ? t.BgTop : (i == 4 ? Ui.Darken(t.BgTop, 0.28f) : t.BgTop))));
            Color bot = i == 0 ? t.SkyBottom : (i == 1 ? t.SkyBottom : (i == 2 ? Ui.Mix(t.SkyBottom, t.Glow2, 0.35f) : (i == 3 ? Ui.Mix(t.BgBottom, t.Glow1, 0.3f) : (i == 4 ? t.SkyBottom : t.BgBottom))));
            using (LinearGradientBrush b = new LinearGradientBrush(new RectangleF(r.X, r.Y - 1f, r.Width, r.Height + 2f), top, bot, 90f))
                g.FillRectangle(b, r);
            if (i == 0)
            {
                using (SolidBrush mb = new SolidBrush(Ui.A(t.Star, 210))) g.FillEllipse(mb, r.Right - 12f, r.Y + 4f, 5f, 5f);
                PointF[] m1 = new PointF[] { new PointF(r.X + 2f, r.Bottom), new PointF(r.X + 14f, r.Y + r.Height * 0.42f), new PointF(r.X + 25f, r.Bottom) };
                PointF[] m2 = new PointF[] { new PointF(r.X + 15f, r.Bottom), new PointF(r.X + 28f, r.Y + r.Height * 0.52f), new PointF(r.Right + 1f, r.Bottom) };
                using (SolidBrush sb = new SolidBrush(t.RidgeFar)) g.FillPolygon(sb, m1);
                using (SolidBrush sb = new SolidBrush(t.RidgeNear)) g.FillPolygon(sb, m2);
                using (Pen p = new Pen(Ui.A(t.RidgeRim, 120), 1f)) g.DrawLines(p, new PointF[] { m2[0], m2[1], m2[2] });
            }
            else if (i == 1)
            {
                using (Pen p = new Pen(Ui.A(t.Glow2, 150), 2.2f))
                {
                    p.StartCap = LineCap.Round; p.EndCap = LineCap.Round;
                    g.DrawBezier(p, r.X + 1f, r.Y + 12f, r.X + 9f, r.Y + 2f, r.X + 16f, r.Y + 20f, r.X + 25f, r.Y + 8f);
                }
                using (Pen p = new Pen(Ui.A(t.Glow1, 125), 1.8f))
                {
                    p.StartCap = LineCap.Round; p.EndCap = LineCap.Round;
                    g.DrawBezier(p, r.X + 6f, r.Y + 20f, r.X + 14f, r.Y + 10f, r.X + 21f, r.Y + 24f, r.Right + 1f, r.Y + 13f);
                }
                using (SolidBrush sb = new SolidBrush(Ui.A(t.Star, 200))) { g.FillEllipse(sb, r.X + 5f, r.Y + 5f, 1.5f, 1.5f); g.FillEllipse(sb, r.X + 21f, r.Y + 4f, 1.5f, 1.5f); }
            }
            else if (i == 2)
            {
                float hy = r.Y + r.Height * 0.58f;
                using (SolidBrush sb = new SolidBrush(Ui.A(t.Glow2, 220))) g.FillEllipse(sb, r.X + r.Width / 2f - 7f, hy - 8f, 14f, 14f);
                using (Pen p = new Pen(Ui.A(t.Accent, 120), 0.9f))
                {
                    for (int k = -2; k <= 2; k++) g.DrawLine(p, r.X + r.Width / 2f, hy, r.X + r.Width / 2f + k * 9f, r.Bottom);
                    for (int k = 0; k < 3; k++) g.DrawLine(p, r.X, hy + 3f + k * k * 2.2f, r.Right, hy + 3f + k * k * 2.2f);
                }
                using (Pen p = new Pen(Ui.A(t.Glow2, 200), 1.2f)) g.DrawLine(p, r.X, hy, r.Right, hy);
            }
            else if (i == 3)
            {
                using (Pen p = new Pen(Ui.A(t.Glow1, 200), 1.6f))
                {
                    p.StartCap = LineCap.Round; p.EndCap = LineCap.Round;
                    for (int k = 0; k < 3; k++)
                    {
                        float y0 = r.Y + r.Height * (0.42f + k * 0.17f);
                        g.DrawBezier(p, r.X, y0, r.X + r.Width * 0.32f, y0 - 9f + k * 2f, r.X + r.Width * 0.62f, y0 + 8f - k * 2f, r.Right, y0 - 2f);
                    }
                }
                using (SolidBrush sb = new SolidBrush(Ui.A(t.Star, 200))) g.FillEllipse(sb, r.Right - 11f, r.Y + 4f, 3f, 3f);
            }
            else if (i == 4)
            {
                Ui.Glow(g, r.X + r.Width * 0.34f, r.Y + r.Height * 0.42f, r.Width * 0.8f, t.Glow2, 90);
                Ui.Glow(g, r.X + r.Width * 0.7f, r.Y + r.Height * 0.66f, r.Width * 0.65f, t.Glow1, 80);
                using (SolidBrush sb = new SolidBrush(Ui.A(t.Star, 220)))
                {
                    float[] sx = new float[] { 0.15f, 0.32f, 0.5f, 0.62f, 0.82f, 0.9f, 0.25f, 0.74f };
                    float[] sy = new float[] { 0.22f, 0.66f, 0.3f, 0.78f, 0.24f, 0.6f, 0.82f, 0.44f };
                    for (int k = 0; k < sx.Length; k++) g.FillEllipse(sb, r.X + r.Width * sx[k], r.Y + r.Height * sy[k], k % 3 == 0 ? 2.2f : 1.5f, k % 3 == 0 ? 2.2f : 1.5f);
                }
            }
            else
            {
                Ui.Glow(g, r.X + r.Width * 0.66f, r.Y + r.Height * 0.3f, r.Width * 0.9f, t.Glow1, 95);
                Ui.Glow(g, r.X + r.Width * 0.2f, r.Y + r.Height * 0.9f, r.Width * 0.8f, t.Glow2, 80);
                using (SolidBrush sb = new SolidBrush(Ui.A(t.Accent, 170))) g.FillEllipse(sb, r.X + r.Width * 0.62f, r.Y + r.Height * 0.32f, 4f, 4f);
            }
            g.Restore(st);
            Ui.DrawRound(g, Color.FromArgb(sel ? 90 : 26, 255, 255, 255), r, 7f, 1f);
        }

        public override void Paint(Graphics g, Theme cur)
        {
            string sel = SceneRenderer.NormalizeStyle(SelectedKey);
            for (int i = 0; i < Keys.Length; i++)
            {
                RectangleF rr = TileRect(i);
                bool isSel = Keys[i] == sel;
                bool hov = i == _hover;
                if (isSel)
                {
                    Ui.FillRound(g, cur.Selection(26), rr, 11f);
                    Ui.DrawRound(g, cur.A(cur.Accent, 120), rr, 11f, 1.2f);
                }
                else if (hov)
                {
                    Ui.FillRound(g, cur.Hover, rr, 11f);
                    Ui.DrawRound(g, Color.FromArgb(34, 255, 255, 255), rr, 11f, 1f);
                }
                RectangleF th = new RectangleF(rr.X + 6f, rr.Y + (rr.Height - 24f) / 2f, 36f, 24f);
                PaintThumb(g, th, i, cur, isSel);
                Color tc = isSel ? Ui.Mix(cur.Accent, Color.White, 0.35f) : (hov ? cur.Text : cur.Text2);
                Ui.Text(g, Titles[i], Ui.Semi(10.6f), tc, rr.X + 47f, rr.Y, rr.Width - 49f, rr.Height);
                if (isSel)
                {
                    using (LinearGradientBrush b = new LinearGradientBrush(new RectangleF(rr.Right - 16f, rr.Y + 3f, 13f, 13f), cur.Accent, cur.Accent2, 45f))
                        g.FillEllipse(b, rr.Right - 16f, rr.Y + 3f, 13f, 13f);
                    Ui.Icon(g, "\uE73E", 6f, cur.OnAccent, rr.Right - 9.5f, rr.Y + 9.5f);
                }
            }
        }
    }
}
