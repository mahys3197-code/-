using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Windows.Forms;

namespace ZebroY.Ui
{
    /// <summary>Вспомогательные функции отрисовки (всё в логических пикселях 96 DPI).</summary>
    public static class Ui
    {
        public static float K = 1f;
        /// <summary>Общий множитель силы свечения (настройка «Яркость свечения», 0..2).</summary>
        public static float GlowScale = 1f;
        public const float W = 1180f, H = 740f;

        public const string IconFont = "Segoe MDL2 Assets";
        public const string TextFont = "Segoe UI";
        public const string SemiFont = "Segoe UI Semibold";
        public const string MonoFont = "Consolas";

        private static readonly Dictionary<string, Font> FontCache = new Dictionary<string, Font>();

        public static Font F(float px, FontStyle style = FontStyle.Regular)
        {
            return FontFor(TextFont, px, style);
        }

        public static Font Semi(float px)
        {
            return FontFor(SemiFont, px, FontStyle.Regular);
        }

        public static Font IconFontSize(float px)
        {
            return FontFor(IconFont, px, FontStyle.Regular);
        }

        public static Font Mono(float px, bool bold = false)
        {
            return FontFor(MonoFont, px, bold ? FontStyle.Bold : FontStyle.Regular);
        }

        public static Font FontFor(string family, float px, FontStyle style)
        {
            string key = family + "|" + px.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + "|" + (int)style;
            Font f;
            if (FontCache.TryGetValue(key, out f)) return f;
            try { f = new Font(family, px, style, GraphicsUnit.Pixel); }
            catch { f = new Font(TextFont, px, style, GraphicsUnit.Pixel); }
            FontCache[key] = f;
            return f;
        }

        // ---------- Цвета ----------
        public static Color A(Color c, int alpha)
        {
            if (alpha < 0) alpha = 0;
            if (alpha > 255) alpha = 255;
            return Color.FromArgb(alpha, c.R, c.G, c.B);
        }

        public static Color Mix(Color a, Color b, float t)
        {
            if (t < 0) t = 0;
            if (t > 1) t = 1;
            return Color.FromArgb(
                (int)Math.Round(a.A + (b.A - a.A) * t),
                (int)Math.Round(a.R + (b.R - a.R) * t),
                (int)Math.Round(a.G + (b.G - a.G) * t),
                (int)Math.Round(a.B + (b.B - a.B) * t));
        }

        public static Color Lighten(Color c, float t) { return Mix(c, Color.FromArgb(c.A, 255, 255, 255), t); }
        public static Color Darken(Color c, float t) { return Mix(c, Color.FromArgb(c.A, 0, 0, 0), t); }

        // ---------- Геометрия ----------
        public static RectangleF R(float x, float y, float w, float h) { return new RectangleF(x, y, w, h); }
        public static PointF Pt(float x, float y) { return new PointF(x, y); }
        public static RectangleF Inflate(RectangleF r, float d) { return new RectangleF(r.X - d, r.Y - d, r.Width + d * 2, r.Height + d * 2); }
        public static RectangleF Offset(RectangleF r, float dx, float dy) { return new RectangleF(r.X + dx, r.Y + dy, r.Width, r.Height); }
        public static RectangleF CenterRect(RectangleF r, float w, float h) { return new RectangleF(r.X + (r.Width - w) / 2f, r.Y + (r.Height - h) / 2f, w, h); }

        public static Rectangle ToDev(RectangleF logical)
        {
            return new Rectangle((int)Math.Round(logical.X * K), (int)Math.Round(logical.Y * K), (int)Math.Round(logical.Width * K), (int)Math.Round(logical.Height * K));
        }

        public static GraphicsPath Round(RectangleF r, float rad)
        {
            GraphicsPath p = new GraphicsPath();
            float max = Math.Min(r.Width, r.Height) / 2f;
            if (rad > max) rad = max;
            if (rad <= 0.05f) { p.AddRectangle(r); return p; }
            float d = rad * 2f;
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        public static void FillRound(Graphics g, Color c, RectangleF r, float rad)
        {
            using (GraphicsPath p = Round(r, rad))
            using (SolidBrush b = new SolidBrush(c)) g.FillPath(b, p);
        }

        public static void FillRound(Graphics g, Brush b, RectangleF r, float rad)
        {
            using (GraphicsPath p = Round(r, rad)) g.FillPath(b, p);
        }

        public static void DrawRound(Graphics g, Color c, RectangleF r, float rad, float width = 1f)
        {
            using (GraphicsPath p = Round(r, rad))
            using (Pen pen = new Pen(c, width)) g.DrawPath(pen, p);
        }

        public static LinearGradientBrush Linear(RectangleF r, Color c1, Color c2, float angle = 90f)
        {
            LinearGradientBrush b = new LinearGradientBrush(r, c1, c2, angle);
            return b;
        }

        /// <summary>Мягкая тень под скруглённым прямоугольником (несколько слоёв).</summary>
        public static void Shadow(Graphics g, RectangleF r, float rad, float spread = 10f, int strength = 70, float dy = 4f)
        {
            int steps = 7;
            for (int i = steps; i >= 1; i--)
            {
                float d = spread * i / steps;
                RectangleF rr = new RectangleF(r.X - d, r.Y - d * 0.6f + dy, r.Width + d * 2, r.Height + d * 1.2f);
                int a = (int)(strength * (1f - (float)(i - 1) / steps) / steps * 1.8f);
                FillRound(g, Color.FromArgb(Math.Min(255, a), 0, 0, 0), rr, rad + d);
            }
        }

        /// <summary>Мягкое радиальное свечение.</summary>
        public static void Glow(Graphics g, float cx, float cy, float radius, Color c, int alpha)
        {
            if (radius <= 1f || alpha <= 0) return;
            RectangleF r = new RectangleF(cx - radius, cy - radius, radius * 2, radius * 2);
            using (GraphicsPath p = new GraphicsPath())
            {
                p.AddEllipse(r);
                using (PathGradientBrush bg = new PathGradientBrush(p))
                {
                    bg.CenterPoint = new PointF(cx, cy);
                    bg.CenterColor = A(c, alpha);
                    bg.SurroundColors = new Color[] { A(c, 0) };
                    g.FillPath(bg, p);
                }
            }
        }

        // ---------- Текст ----------
        private static readonly StringFormat SfLeft = MakeSf(StringAlignment.Near);
        private static readonly StringFormat SfCenter = MakeSf(StringAlignment.Center);
        private static readonly StringFormat SfRight = MakeSf(StringAlignment.Far);
        private static readonly StringFormat SfMeasure = (StringFormat)StringFormat.GenericTypographic.Clone();

        private static StringFormat MakeSf(StringAlignment al)
        {
            StringFormat sf = new StringFormat();
            sf.Alignment = al;
            sf.LineAlignment = StringAlignment.Center;
            sf.Trimming = StringTrimming.EllipsisCharacter;
            sf.FormatFlags = StringFormatFlags.NoWrap;
            sf.HotkeyPrefix = HotkeyPrefix.None;
            return sf;
        }

        private static StringFormat Align(StringAlignment h, StringAlignment v, bool noEllipsis)
        {
            StringFormat sf = new StringFormat();
            sf.Alignment = h;
            sf.LineAlignment = v;
            if (!noEllipsis) sf.Trimming = StringTrimming.EllipsisCharacter;
            sf.FormatFlags = StringFormatFlags.NoWrap;
            sf.HotkeyPrefix = HotkeyPrefix.None;
            return sf;
        }

        public static void Text(Graphics g, string s, Font f, Color c, float x, float y, float w, float h)
        {
            Text(g, s, f, c, new RectangleF(x, y, w, h), StringAlignment.Near, StringAlignment.Center);
        }

        public static void TextC(Graphics g, string s, Font f, Color c, float x, float y, float w, float h)
        {
            Text(g, s, f, c, new RectangleF(x, y, w, h), StringAlignment.Center, StringAlignment.Center);
        }

        public static void TextR(Graphics g, string s, Font f, Color c, float x, float y, float w, float h)
        {
            Text(g, s, f, c, new RectangleF(x, y, w, h), StringAlignment.Far, StringAlignment.Center);
        }

        public static void Text(Graphics g, string s, Font f, Color c, float x, float y, float w, float h, StringAlignment hAlign, StringAlignment vAlign)
        {
            Text(g, s, f, c, new RectangleF(x, y, w, h), hAlign, vAlign);
        }

        public static void Text(Graphics g, string s, Font f, Color c, RectangleF r, StringAlignment h, StringAlignment v)
        {
            if (string.IsNullOrEmpty(s)) return;
            if (s.IndexOf('\n') >= 0)
            {
                using (StringFormat sf = Align(h, StringAlignment.Near, true))
                {
                    sf.FormatFlags = 0;
                    sf.Trimming = StringTrimming.None;
                    using (SolidBrush b = new SolidBrush(c)) g.DrawString(s, f, b, r, sf);
                    return;
                }
            }
            StringFormat fmt = h == StringAlignment.Near ? SfLeft : (h == StringAlignment.Center ? SfCenter : SfRight);
            if (v != StringAlignment.Center)
            {
                // многострочный текст с переносом по словам внутри прямоугольника
                using (StringFormat sf = new StringFormat())
                {
                    sf.Alignment = h;
                    sf.LineAlignment = v;
                    sf.Trimming = StringTrimming.None;
                    sf.HotkeyPrefix = HotkeyPrefix.None;
                    using (SolidBrush b = new SolidBrush(c)) g.DrawString(s, f, b, r, sf);
                }
                return;
            }
            using (SolidBrush b = new SolidBrush(c)) g.DrawString(s, f, b, r, fmt);
        }

        /// <summary>Текст с увеличенным межбуквенным интервалом. Возвращает ширину.</summary>
        public static float TextSpaced(Graphics g, string s, Font f, Color c, float x, float y, float spacing, StringAlignment valign = StringAlignment.Center, float boxH = 0f)
        {
            if (string.IsNullOrEmpty(s)) return 0f;
            float cx = x;
            float drawY = y;
            using (StringFormat sf = (StringFormat)StringFormat.GenericTypographic.Clone())
            {
                sf.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces | StringFormatFlags.NoWrap;
                using (SolidBrush b = new SolidBrush(c))
                {
                    for (int i = 0; i < s.Length; i++)
                    {
                        string ch = s.Substring(i, 1);
                        float cw = g.MeasureString(ch, f, 1000, sf).Width;
                        if (valign == StringAlignment.Center)
                        {
                            // выравниваем по высоте заглавной буквы
                            float chH = g.MeasureString("Z", f, 1000, sf).Height;
                            drawY = y + (boxH - chH) / 2f;
                        }
                        g.DrawString(ch, f, b, cx, drawY, sf);
                        cx += cw + spacing;
                    }
                }
            }
            return cx - x - spacing;
        }

        public static float MeasureSpaced(Graphics g, string s, Font f, float spacing)
        {
            if (string.IsNullOrEmpty(s)) return 0f;
            float w = 0f;
            using (StringFormat sf = (StringFormat)StringFormat.GenericTypographic.Clone())
            {
                for (int i = 0; i < s.Length; i++) w += g.MeasureString(s.Substring(i, 1), f, 1000, sf).Width + spacing;
            }
            return w - spacing;
        }

        public static SizeF Measure(Graphics g, string s, Font f)
        {
            return g.MeasureString(s, f, 10000, SfMeasure);
        }

        /// <summary>Ширина однострочного текста без создания Graphics у вызывающего кода.</summary>
        public static float MeasureText(string s, Font f)
        {
            if (string.IsNullOrEmpty(s)) return 0f;
            using (Bitmap bmp = new Bitmap(1, 1))
            using (Graphics g = Graphics.FromImage(bmp))
                return g.MeasureString(s, f, 10000, SfMeasure).Width;
        }

        // ---------- Иконки шрифтом Segoe MDL2 ----------
        public static void Icon(Graphics g, string glyph, float size, Color c, float cx, float cy)
        {
            Font f = IconFontSize(size);
            using (StringFormat sf = new StringFormat())
            using (SolidBrush b = new SolidBrush(c))
            {
                sf.Alignment = StringAlignment.Center;
                sf.LineAlignment = StringAlignment.Center;
                RectangleF box = new RectangleF(cx - size, cy - size, size * 2, size * 2);
                g.DrawString(glyph, f, b, box, sf);
            }
        }

        public static void IconL(Graphics g, string glyph, float size, Color c, float x, float cy)
        {
            Icon(g, glyph, size, c, x + size * 0.56f, cy);
        }

        // ---------- Свои векторные иконки ----------
        /// <summary>Изометрический куб (воксель). s — общая высота.</summary>
        public static void Cube(Graphics g, float cx, float cy, float s, Color baseColor)
        {
            float w = s * 0.5f;
            float h = s * 0.58f;
            PointF[] top = new PointF[] { new PointF(cx, cy - h), new PointF(cx + w, cy - h * 0.5f), new PointF(cx, cy), new PointF(cx - w, cy - h * 0.5f) };
            PointF[] right = new PointF[] { new PointF(cx + w, cy - h * 0.5f), new PointF(cx + w, cy + h * 0.5f), new PointF(cx, cy + h), new PointF(cx, cy) };
            PointF[] left = new PointF[] { new PointF(cx - w, cy - h * 0.5f), new PointF(cx, cy), new PointF(cx, cy + h), new PointF(cx - w, cy + h * 0.5f) };
            using (SolidBrush b1 = new SolidBrush(Lighten(baseColor, 0.38f)))
            using (SolidBrush b2 = new SolidBrush(Darken(baseColor, 0.28f)))
            using (SolidBrush b3 = new SolidBrush(baseColor))
            {
                g.FillPolygon(b1, top);
                g.FillPolygon(b2, right);
                g.FillPolygon(b3, left);
            }
        }

        /// <summary>Четырёхлучевая искра (снапшоты).</summary>
        public static void Sparkle(Graphics g, float cx, float cy, float r, Color c)
        {
            using (GraphicsPath p = new GraphicsPath())
            {
                float k = r * 0.26f;
                p.AddPolygon(new PointF[] {
                    new PointF(cx, cy - r), new PointF(cx + k, cy - k), new PointF(cx + r, cy), new PointF(cx + k, cy + k),
                    new PointF(cx, cy + r), new PointF(cx - k, cy + k), new PointF(cx - r, cy), new PointF(cx - k, cy - k) });
                using (SolidBrush b = new SolidBrush(c)) g.FillPath(b, p);
            }
        }

        /// <summary>Часы (старые версии).</summary>
        public static void Clock(Graphics g, float cx, float cy, float r, Color c)
        {
            using (Pen p = new Pen(c, Math.Max(1.4f, r * 0.16f)))
            {
                p.StartCap = LineCap.Round; p.EndCap = LineCap.Round;
                g.DrawEllipse(p, cx - r, cy - r, r * 2, r * 2);
                g.DrawLine(p, cx, cy, cx, cy - r * 0.55f);
                g.DrawLine(p, cx, cy, cx + r * 0.42f, cy + r * 0.18f);
            }
        }

        /// <summary>Значок монитора (разрешение).</summary>
        public static void Monitor(Graphics g, float cx, float cy, float s, Color c)
        {
            float w = s, h = s * 0.68f;
            RectangleF r = new RectangleF(cx - w / 2, cy - h / 2 - s * 0.06f, w, h);
            using (Pen p = new Pen(c, 1.7f))
            {
                p.LineJoin = LineJoin.Round; p.StartCap = LineCap.Round; p.EndCap = LineCap.Round;
                using (GraphicsPath path = Round(r, s * 0.12f)) g.DrawPath(p, path);
                g.DrawLine(p, cx, r.Bottom + 0.5f, cx, r.Bottom + s * 0.2f);
                g.DrawLine(p, cx - s * 0.2f, r.Bottom + s * 0.2f, cx + s * 0.2f, r.Bottom + s * 0.2f);
            }
        }

        /// <summary>Чип памяти.</summary>
        public static void Chip(Graphics g, float cx, float cy, float s, Color c)
        {
            float b = s * 0.56f;
            RectangleF r = new RectangleF(cx - b / 2, cy - b / 2, b, b);
            using (Pen p = new Pen(c, 1.7f))
            {
                p.LineJoin = LineJoin.Round; p.StartCap = LineCap.Round; p.EndCap = LineCap.Round;
                using (GraphicsPath path = Round(r, s * 0.1f)) g.DrawPath(p, path);
                g.DrawRectangle(p, cx - b * 0.22f, cy - b * 0.22f, b * 0.44f, b * 0.44f);
                float o = b * 0.2f;
                for (int i = -1; i <= 1; i++)
                {
                    float pos = i * o;
                    g.DrawLine(p, cx + pos, r.Top, cx + pos, r.Top - s * 0.14f);
                    g.DrawLine(p, cx + pos, r.Bottom, cx + pos, r.Bottom + s * 0.14f);
                    g.DrawLine(p, r.Left, cy + pos, r.Left - s * 0.14f, cy + pos);
                    g.DrawLine(p, r.Right, cy + pos, r.Right + s * 0.14f, cy + pos);
                }
            }
        }

        /// <summary>Логотип Microsoft (четыре квадрата).</summary>
        public static void MsLogo(Graphics g, float x, float y, float size, float gap)
        {
            float q = (size - gap) / 2f;
            using (SolidBrush b1 = new SolidBrush(Color.FromArgb(242, 80, 34)))
            using (SolidBrush b2 = new SolidBrush(Color.FromArgb(127, 186, 0)))
            using (SolidBrush b3 = new SolidBrush(Color.FromArgb(0, 164, 239)))
            using (SolidBrush b4 = new SolidBrush(Color.FromArgb(255, 185, 0)))
            {
                g.FillRectangle(b1, x, y, q, q);
                g.FillRectangle(b2, x + q + gap, y, q, q);
                g.FillRectangle(b3, x, y + q + gap, q, q);
                g.FillRectangle(b4, x + q + gap, y + q + gap, q, q);
            }
        }

        /// <summary>Иконка Fabric: стилизованная тканевая «F».</summary>
        public static void FabricIcon(Graphics g, float cx, float cy, float s, Color c1, Color c2)
        {
            float u = s / 16f;
            RectangleF r1 = new RectangleF(cx - 6 * u, cy - 7 * u, 12 * u, 3.4f * u);
            RectangleF r2 = new RectangleF(cx - 6 * u, cy - 2.4f * u, 8.4f * u, 3.4f * u);
            RectangleF r3 = new RectangleF(cx - 6 * u, cy + 2.2f * u, 10.2f * u, 3.4f * u);
            RectangleF r4 = new RectangleF(cx - 3.2f * u, cy - 7 * u, 3.2f * u, 12.6f * u);
            using (GraphicsPath p = new GraphicsPath())
            {
                p.AddPath(Round(r1, 1.6f * u), false);
                p.AddPath(Round(r2, 1.6f * u), false);
                p.AddPath(Round(r3, 1.6f * u), false);
                p.AddPath(Round(r4, 1.2f * u), false);
                RectangleF b = new RectangleF(cx - 8 * u, cy - 8 * u, 16 * u, 16 * u);
                using (LinearGradientBrush bg = new LinearGradientBrush(b, c1, c2, 45f)) g.FillPath(bg, p);
            }
        }

        /// <summary>Чашка кофе (Java).</summary>
        public static void JavaCup(Graphics g, float cx, float cy, float s, Color c)
        {
            using (Pen p = new Pen(c, Math.Max(1.5f, s * 0.1f)))
            {
                p.StartCap = LineCap.Round; p.EndCap = LineCap.Round; p.LineJoin = LineJoin.Round;
                float w = s * 0.55f, h = s * 0.42f;
                RectangleF cup = new RectangleF(cx - w * 0.62f, cy - h * 0.2f, w, h);
                using (GraphicsPath path = new GraphicsPath())
                {
                    path.AddArc(cup.X, cup.Y, 6f, 6f, 180, 90);
                    path.AddLine(cup.X + 3f, cup.Y, cup.Right, cup.Y);
                    path.AddLine(cup.Right, cup.Y, cup.Right - s * 0.05f, cup.Bottom);
                    path.AddArc(cup.Right - s * 0.12f - 4f, cup.Bottom - 6f, 6f, 6f, 0, 90);
                    path.AddLine(cup.Right - s * 0.08f, cup.Bottom + 0.5f, cup.X + s * 0.06f, cup.Bottom + 0.5f);
                    path.CloseFigure();
                    g.DrawPath(p, path);
                }
                g.DrawArc(p, cup.Right - 2f, cup.Y + h * 0.16f, s * 0.28f, h * 0.5f, -80f, 190f);
                g.DrawLine(p, cx - w * 0.45f, cup.Y + 3f, cx - w * 0.3f, cy - s * 0.42f);
                g.DrawLine(p, cx + w * 0.25f, cup.Y + 3f, cx + w * 0.4f, cy - s * 0.42f);
            }
        }

        /// <summary>Крупный логотип ZL: изображение из ресурса в скруглённой рамке (или запасной векторный вариант).</summary>
        public static void ZLogo(Graphics g, RectangleF r, Theme t, float radius = 14f, float glow = 0f)
        {
            Bitmap bmp = Logo.Image;
            if (bmp != null)
            {
                if (glow > 0f)
                {
                    float k = GlowScale > 0.02f ? GlowScale : 0.02f;
                    if (k > 1.6f) k = 1.6f;
                    FillRound(g, t.A(t.Accent, (int)(34 * k)), Inflate(r, 3.5f + glow * 2.2f), radius + 5f);
                    FillRound(g, t.A(t.Accent2, (int)(24 * k)), Inflate(r, 1.5f + glow), radius + 2.5f);
                }
                GraphicsState st = g.Save();
                using (GraphicsPath clip = Round(r, radius)) g.SetClip(clip, CombineMode.Intersect);
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                using (SolidBrush black = new SolidBrush(Color.FromArgb(255, 4, 5, 9))) g.FillRectangle(black, r);
                g.DrawImage(bmp, r);
                g.Restore(st);
                // тонкий неоновый ободок в цветах темы
                using (LinearGradientBrush ring = new LinearGradientBrush(new RectangleF(r.X - 1f, r.Y - 1f, r.Width + 2f, r.Height + 2f), t.A(t.Accent, 210), t.A(t.Accent2, 180), 45f))
                using (GraphicsPath rp = Round(Inflate(r, -0.6f), radius))
                using (Pen pen = new Pen(ring, 1.3f)) g.DrawPath(pen, rp);
                // мягкий блик сверху
                using (GraphicsPath bp = Round(new RectangleF(r.X + 1.5f, r.Y + 1f, r.Width - 3f, r.Height * 0.42f), Math.Max(2f, radius - 2f)))
                using (LinearGradientBrush hb = new LinearGradientBrush(new RectangleF(r.X, r.Y, r.Width, r.Height * 0.5f), Color.FromArgb(46, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90f))
                    g.FillPath(hb, bp);
                return;
            }
            if (glow > 0f)
            {
                // мягкое свечение вокруг логотипа
                FillRound(g, t.A(t.Accent, 28), Inflate(r, 5f + glow), radius + 6f);
                FillRound(g, t.A(t.Accent2, 20), Inflate(r, 2f + glow * 0.5f), radius + 3f);
            }
            using (LinearGradientBrush bg = new LinearGradientBrush(new RectangleF(r.X - 1, r.Y - 1, r.Width + 2, r.Height + 2), Ui.Lighten(t.Accent, 0.12f), t.Accent2, 55f))
            using (GraphicsPath p = Round(r, radius)) g.FillPath(bg, p);
            // блик сверху
            RectangleF hi = new RectangleF(r.X + 2f, r.Y + 1.5f, r.Width - 4f, r.Height * 0.46f);
            using (LinearGradientBrush hb = new LinearGradientBrush(new RectangleF(hi.X, hi.Y, hi.Width, hi.Height + 1), Color.FromArgb(70, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90f))
            using (GraphicsPath hp = Round(hi, Math.Max(2f, radius - 3f)))
            {
                g.SetClip(hp, CombineMode.Intersect);
                g.FillRectangle(hb, hi);
                g.ResetClip();
            }
            DrawRound(g, t.A(Color.White, 60), Inflate(r, -0.5f), radius, 1f);
            // монограмма ZL
            float fs = r.Height * 0.46f;
            Font f = Semi(fs);
            using (StringFormat sf = new StringFormat())
            using (SolidBrush sb = new SolidBrush(t.OnAccent))
            {
                sf.Alignment = StringAlignment.Center;
                sf.LineAlignment = StringAlignment.Center;
                g.DrawString("ZL", f, sb, new RectangleF(r.X, r.Y + r.Height * 0.02f, r.Width, r.Height), sf);
            }
        }

        /// <summary>Пиксельный аватар 8×8 в стиле Minecraft-головы.</summary>
        public static void PixelAvatar(Graphics g, RectangleF r, string name, Theme t)
        {
            int hash = 17;
            if (!string.IsNullOrEmpty(name)) for (int i = 0; i < name.Length; i++) hash = unchecked(hash * 31 + name[i]);
            Color[] pal = new Color[] {
                Color.FromArgb(64, 196, 160), Color.FromArgb(240, 150, 80), Color.FromArgb(160, 130, 250), Color.FromArgb(96, 170, 250),
                Color.FromArgb(240, 110, 140), Color.FromArgb(236, 200, 90), Color.FromArgb(110, 210, 110), Color.FromArgb(90, 200, 220)
            };
            int pi = Math.Abs(hash) % pal.Length;
            Color baseC = pal[pi];
            Color hair = Darken(baseC, 0.42f);
            Color face = Lighten(baseC, 0.25f);
            Color face2 = Lighten(baseC, 0.12f);
            Color eye = Color.FromArgb(22, 28, 36);
            Color mouth = Darken(baseC, 0.58f);

            GraphicsState st = g.Save();
            using (GraphicsPath clip = Round(r, r.Width * 0.24f)) g.SetClip(clip, CombineMode.Intersect);
            float cell = r.Width / 8f;
            using (SolidBrush bFace = new SolidBrush(face))
            using (SolidBrush bFace2 = new SolidBrush(face2))
            using (SolidBrush bHair = new SolidBrush(hair))
            using (SolidBrush bEye = new SolidBrush(eye))
            using (SolidBrush bMouth = new SolidBrush(mouth))
            {
                g.FillRectangle(bFace, r);
                // лёгкие пиксельные пятна на лице
                int h2 = hash;
                for (int i = 0; i < 6; i++)
                {
                    h2 = unchecked(h2 * 1103515245 + 12345);
                    int px = (int)((uint)(h2 >> 8) % 8);
                    int py = 2 + (int)((uint)(h2 >> 13) % 6);
                    g.FillRectangle(bFace2, r.X + px * cell, r.Y + py * cell, cell, cell);
                }
                // причёска: верхние 2 ряда + вариации
                g.FillRectangle(bHair, r.X, r.Y, r.Width, cell * 2f);
                int fringe = Math.Abs(hash >> 4) % 4;
                g.FillRectangle(bHair, r.X, r.Y + cell * 2f, cell * (1 + (fringe % 2)), cell);
                g.FillRectangle(bHair, r.X + r.Width - cell * (1 + ((fringe / 2) % 2)), r.Y + cell * 2f, cell * (1 + ((fringe / 2) % 2)), cell);
                // глаза
                g.FillRectangle(bEye, r.X + cell * 1f, r.Y + cell * 3.5f, cell * 1.6f, cell);
                g.FillRectangle(bEye, r.X + cell * 5.4f, r.Y + cell * 3.5f, cell * 1.6f, cell);
                using (SolidBrush bWhite = new SolidBrush(Color.FromArgb(235, 250, 250, 250)))
                {
                    g.FillRectangle(bWhite, r.X + cell * 2.0f, r.Y + cell * 3.5f, cell * 0.5f, cell * 0.45f);
                    g.FillRectangle(bWhite, r.X + cell * 6.4f, r.Y + cell * 3.5f, cell * 0.5f, cell * 0.45f);
                }
                // рот
                int mouthKind = Math.Abs(hash >> 9) % 3;
                if (mouthKind == 0) g.FillRectangle(bMouth, r.X + cell * 2.5f, r.Y + cell * 5.6f, cell * 3f, cell * 0.8f);
                else if (mouthKind == 1) g.FillRectangle(bMouth, r.X + cell * 3f, r.Y + cell * 5.6f, cell * 2f, cell * 0.8f);
                else
                {
                    g.FillRectangle(bMouth, r.X + cell * 1.8f, r.Y + cell * 5.5f, cell * 4.4f, cell * 0.7f);
                    g.FillRectangle(bMouth, r.X + cell * 1.8f, r.Y + cell * 5.5f, cell * 0.7f, cell * 1.1f);
                    g.FillRectangle(bMouth, r.X + cell * 5.5f, r.Y + cell * 5.5f, cell * 0.7f, cell * 1.1f);
                }
            }
            g.Restore(st);
            DrawRound(g, t.A(Color.White, 70), r, r.Width * 0.24f, 1.2f);
        }

        /// <summary>Вращающийся индикатор загрузки.</summary>
        public static void Spinner(Graphics g, float cx, float cy, float r, Color c, double phase)
        {
            float start = (float)((phase * 360.0) % 360.0);
            using (Pen p = new Pen(A(c, 50), 2.6f)) g.DrawEllipse(p, cx - r, cy - r, r * 2, r * 2);
            using (Pen p = new Pen(c, 2.6f))
            {
                p.StartCap = LineCap.Round; p.EndCap = LineCap.Round;
                g.DrawArc(p, cx - r, cy - r, r * 2, r * 2, start, 95f);
            }
        }

        /// <summary>Градиентная кнопка-«пилюля» (для отрисовки вручную).</summary>
        public static void GradientPill(Graphics g, RectangleF r, float rad, Color c1, Color c2, float angle = 0f)
        {
            using (LinearGradientBrush b = new LinearGradientBrush(Inflate(r, 1f), c1, c2, angle)) FillRound(g, b, r, rad);
        }

        public static void Ellipsis(Graphics g, string s, Font f, Color c, float x, float y, float w, float h)
        {
            Text(g, s, f, c, new RectangleF(x, y, w, h), StringAlignment.Near, StringAlignment.Center);
        }
    }
}
