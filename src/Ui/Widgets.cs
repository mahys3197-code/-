using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace ZebroY.Ui
{
    /// <summary>Базовый элемент интерфейса. Все координаты — логические (96 DPI).</summary>
    public abstract class Widget
    {
        public ZForm Host;
        public RectangleF Bounds;
        public bool Visible = true;
        public bool Enabled = true;
        public bool Hover;
        public float Hi; // анимированный коэффициент наведения 0..1
        public bool IsOverlay;

        public virtual Cursor Cursor { get { return Enabled ? Cursors.Hand : Cursors.Default; } }
        public virtual bool IsHit(PointF p) { return Bounds.Contains(p); }
        public virtual void Paint(Graphics g, Theme t) { }
        public virtual void MouseMove(PointF p) { }
        public virtual void MouseDown(PointF p) { }
        public virtual void MouseUp(PointF p) { }
        public virtual void MouseWheel(int delta) { }
        public virtual void Leave() { Hover = false; }
        public virtual void Tick(double dt) { }
        public virtual void KeyDown(KeyEventArgs e) { }
        public virtual void RefreshTheme() { }
        public virtual void Detach() { }
        public virtual void Attach() { }
        /// <summary>Вызывается при отрисовке, когда виджет скрыт — чтобы спрятать нативные дочерние контролы.</summary>
        public virtual void SyncHidden() { }
        /// <summary>Вызывается формой, когда оверлей закрывается (в т.ч. по Esc или клику мимо).</summary>
        public virtual void OverlayClosed() { }
    }

    public enum BtnKind { Primary, Secondary, Ghost, Danger, Chip, Icon, Nav }
    public enum BtnIconKind { None, Glyph, Microsoft, Play, Stop, Custom }

    public class Btn : Widget
    {
        public BtnKind Kind = BtnKind.Secondary;
        public string Text = "";
        public string Glyph = "";
        public BtnIconKind IconKind = BtnIconKind.None;
        public bool Selected;
        public bool Active;
        public bool Pill;
        public float FontPx = 13.5f;
        public bool SemiBold;
        public Action OnClick;
        public bool CloseStyle;
        public bool LeftIcon;
        public bool Glow = true;
        public string Tooltip;
        public bool Spinner;
        public double SpinPhase;
        public float GlyphSize = 14f;
        private bool _pressed, _inside;

        public override Cursor Cursor { get { return Enabled ? Cursors.Hand : Cursors.Default; } }

        public float Radius
        {
            get
            {
                if (Pill) return Bounds.Height / 2f;
                if (Kind == BtnKind.Icon) return 8f;
                return 11f;
            }
        }

        public override void Tick(double dt)
        {
            float target = (Hover && Enabled) ? 1f : 0f;
            if (Math.Abs(Hi - target) > 0.005f)
            {
                float sp = (float)(dt * 12.0);
                if (Hi < target) Hi = Math.Min(target, Hi + sp); else Hi = Math.Max(target, Hi - sp);
            }
            else Hi = target;
            if (Spinner) SpinPhase += dt * 300.0;
        }

        public override void MouseDown(PointF p)
        {
            if (!Enabled) return;
            _pressed = true; _inside = true;
        }

        public override void MouseUp(PointF p)
        {
            if (!Enabled) { _pressed = false; return; }
            bool fire = _pressed && _inside && Bounds.Contains(p);
            _pressed = false;
            if (fire && OnClick != null) OnClick();
        }

        public override void Leave()
        {
            Hover = false; _pressed = false; _inside = false;
        }

        public override void Paint(Graphics g, Theme t)
        {
            if (!Visible) return;
            RectangleF r = Bounds;
            if (_pressed) r = new RectangleF(r.X, r.Y + 1f, r.Width, r.Height);
            float rad = Radius;
            bool dis = !Enabled;
            Font font = (SemiBold || Kind == BtnKind.Primary) ? Ui.Semi(FontPx) : Ui.F(FontPx);

            switch (Kind)
            {
                case BtnKind.Primary:
                    {
                        if (!dis && Glow)
                        {
                            float gs = Ui.GlowScale;
                            if (gs > 0.02f)
                            {
                                if (gs > 1.8f) gs = 1.8f;
                                float gi = 2f + Hi * 2.5f;
                                Ui.FillRound(g, t.A(t.Accent, (int)((22 + Hi * 16) * gs)), Ui.Inflate(r, gi), rad + gi * 0.8f);
                            }
                        }
                        if (dis)
                        {
                            Ui.FillRound(g, Color.FromArgb(22, 255, 255, 255), r, rad);
                            Ui.DrawRound(g, Color.FromArgb(34, 255, 255, 255), r, rad, 1f);
                        }
                        else
                        {
                            Color c1 = Ui.Lighten(Ui.Mix(t.Accent, Color.White, Hi * 0.12f), 0.05f);
                            Color c2 = Ui.Lighten(Ui.Mix(t.Accent2, Color.White, Hi * 0.10f), 0.02f);
                            if (_pressed) { c1 = Ui.Darken(c1, 0.08f); c2 = Ui.Darken(c2, 0.08f); }
                            using (LinearGradientBrush b = new LinearGradientBrush(Ui.Inflate(r, 1f), c1, c2, 0f)) Ui.FillRound(g, b, r, rad);
                            // блик сверху
                            GraphicsState st = g.Save();
                            using (GraphicsPath cp = Ui.Round(r, rad)) g.SetClip(cp, CombineMode.Intersect);
                            RectangleF hi = new RectangleF(r.X, r.Y, r.Width, r.Height * 0.5f);
                            using (LinearGradientBrush hb = new LinearGradientBrush(new RectangleF(hi.X, hi.Y, hi.Width, hi.Height + 1), Color.FromArgb(58, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90f))
                                g.FillRectangle(hb, hi);
                            g.Restore(st);
                            Ui.DrawRound(g, Color.FromArgb(70, 255, 255, 255), Ui.Inflate(r, -0.5f), rad, 1f);
                        }
                        Color fg = dis ? t.TextMuted : t.OnAccent;
                        DrawContent(g, r, font, fg, t, true);
                        break;
                    }
                case BtnKind.Secondary:
                    {
                        int bgA = dis ? 12 : (int)(22 + 16 * Hi);
                        Ui.FillRound(g, Color.FromArgb(bgA, 255, 255, 255), r, rad);
                        Ui.DrawRound(g, Color.FromArgb(dis ? 16 : (int)(36 + 14 * Hi), 255, 255, 255), r, rad, 1f);
                        DrawContent(g, r, font, dis ? t.TextMuted : t.Text, t, false);
                        break;
                    }
                case BtnKind.Ghost:
                    {
                        if (!dis && Hi > 0.01f) Ui.FillRound(g, t.A(Color.White, (int)(14 * Hi)), r, rad);
                        DrawContent(g, r, font, dis ? t.TextMuted : Ui.Mix(t.Text2, t.Text, Hi), t, false);
                        break;
                    }
                case BtnKind.Danger:
                    {
                        if (dis) { Ui.DrawRound(g, t.A(t.Danger, 30), r, rad, 1f); DrawContent(g, r, font, t.TextMuted, t, false); break; }
                        Ui.FillRound(g, t.A(t.Danger, (int)(22 + 18 * Hi)), r, rad);
                        Ui.DrawRound(g, t.A(t.Danger, (int)(65 + 35 * Hi)), r, rad, 1f);
                        DrawContent(g, r, font, Ui.Lighten(t.Danger, 0.18f), t, false);
                        break;
                    }
                case BtnKind.Chip:
                    {
                        if (dis) { Ui.FillRound(g, Color.FromArgb(12, 255, 255, 255), r, rad); Ui.DrawRound(g, Color.FromArgb(20, 255, 255, 255), r, rad, 1f); DrawContent(g, r, font, t.TextMuted, t, false); break; }
                        if (Selected)
                        {
                            using (LinearGradientBrush b = new LinearGradientBrush(Ui.Inflate(r, 1f), t.A(t.Accent, 52), t.A(t.Accent2, 44), 0f)) Ui.FillRound(g, b, r, rad);
                            Ui.DrawRound(g, t.A(t.Accent, 165), r, rad, 1f);
                            DrawContent(g, r, Ui.Semi(FontPx), Ui.Mix(t.Accent, Color.White, 0.38f), t, false);
                        }
                        else
                        {
                            Ui.FillRound(g, Color.FromArgb((int)(18 + 14 * Hi), 255, 255, 255), r, rad);
                            Ui.DrawRound(g, Color.FromArgb((int)(30 + 16 * Hi), 255, 255, 255), r, rad, 1f);
                            DrawContent(g, r, font, Ui.Mix(t.Text2, t.Text, 0.45f + 0.55f * Hi), t, false);
                        }
                        break;
                    }
                case BtnKind.Icon:
                    {
                        if (CloseStyle && Hi > 0.01f) Ui.FillRound(g, Color.FromArgb((int)(230 * Hi), 232, 17, 35), r, rad);
                        else if (Selected && Enabled) { Ui.FillRound(g, t.A(t.Accent, 46), r, rad); Ui.DrawRound(g, t.A(t.Accent, 130), r, rad, 1f); }
                        else if (Hi > 0.01f) Ui.FillRound(g, Color.FromArgb((int)(26 * Hi), 255, 255, 255), r, rad);
                        Color fg = t.Text2;
                        if (Selected && Enabled) fg = Ui.Mix(t.Accent, Color.White, 0.28f);
                        else if (Hi > 0.01f) fg = CloseStyle ? Color.White : t.Text;
                        if (dis) fg = t.TextMuted;
                        DrawContent(g, r, font, fg, t, false);
                        break;
                    }
                case BtnKind.Nav:
                    {
                        if (Active)
                        {
                            using (LinearGradientBrush b = new LinearGradientBrush(Ui.Inflate(r, 1f), t.A(t.Accent, 46), t.A(t.Accent2, 10), 0f)) Ui.FillRound(g, b, r, rad);
                            Ui.DrawRound(g, t.A(t.Accent, 60), r, rad, 1f);
                            // индикатор слева
                            Ui.FillRound(g, t.Accent, new RectangleF(r.X - 0.5f, r.Y + r.Height * 0.28f, 3f, r.Height * 0.44f), 1.5f);
                        }
                        else if (Hi > 0.01f) Ui.FillRound(g, Color.FromArgb((int)(16 * Hi), 255, 255, 255), r, rad);
                        Color fg = Active ? Ui.Mix(t.Accent, Color.White, 0.25f) : Ui.Mix(t.Text2, t.Text, Hi);
                        float isz = 16f;
                        if (IconKind == BtnIconKind.Custom) { }
                        else if (!string.IsNullOrEmpty(Glyph))
                        {
                            Ui.Icon(g, Glyph, isz, Active ? t.Accent : Ui.Mix(t.Text2, t.Text, Hi), r.X + 23f, r.Y + r.Height / 2f);
                        }
                        else if (IconKind != BtnIconKind.None) DrawCustomIcon(g, r.X + 23f, r.Y + r.Height / 2f, fg, t);
                        Ui.Text(g, Text, Active ? Ui.Semi(FontPx) : Ui.F(FontPx), fg, r.X + 44f, r.Y, r.Width - 56f, r.Height);
                        break;
                    }
            }
        }

        private void DrawContent(Graphics g, RectangleF r, Font font, Color fg, Theme t, bool bold)
        {
            bool hasIcon = IconKind != BtnIconKind.None && (IconKind != BtnIconKind.Glyph || !string.IsNullOrEmpty(Glyph));
            float iconW = 0f;
            if (Spinner) { hasIcon = true; iconW = 18f; }
            else if (hasIcon) iconW = IconKind == BtnIconKind.Microsoft ? 16f : (IconKind == BtnIconKind.Glyph ? GlyphSize + 1f : 17f);
            float textW = string.IsNullOrEmpty(Text) ? 0f : Ui.Measure(g, Text, font).Width;
            if (!string.IsNullOrEmpty(Text))
            {
                // небольшой запас, чтобы полужирный текст не обрезался
                textW += 1.5f;
            }
            float gap = (hasIcon && textW > 0f) ? 9f : 0f;
            float total = iconW + gap + textW;
            float x = LeftIcon ? r.X + 14f : r.X + (r.Width - total) / 2f;
            float cy = r.Y + r.Height / 2f;
            if (hasIcon)
            {
                float ix = x + iconW / 2f;
                if (Spinner) Ui.Spinner(g, ix, cy, 8f, fg, SpinPhase);
                else if (IconKind == BtnIconKind.Microsoft) Ui.MsLogo(g, x, cy - 8f, 16f, 2f);
                else if (IconKind == BtnIconKind.Play) Ui.Icon(g, "\uE768", 14f, fg, ix, cy);
                else if (IconKind == BtnIconKind.Stop) Ui.Icon(g, "\uE71A", 12f, fg, ix, cy);
                else if (IconKind == BtnIconKind.Glyph) Ui.Icon(g, Glyph, GlyphSize, fg, ix, cy);
                else if (IconKind == BtnIconKind.Custom)
                {
                    if (Glyph == "ms") Ui.MsLogo(g, x, cy - 8f, 16f, 2f);
                    else if (Glyph == "chip") Ui.Chip(g, ix, cy, 17f, fg);
                    else if (Glyph == "monitor") Ui.Monitor(g, ix, cy, 18f, fg);
                    else if (Glyph == "java") Ui.JavaCup(g, ix, cy, 18f, fg);
                    else if (Glyph == "fabric") Ui.FabricIcon(g, ix, cy, 17f, fg, fg);
                    else if (Glyph == "cube") Ui.Cube(g, ix, cy, 17f, fg);
                }
                x += iconW + gap;
            }
            if (!string.IsNullOrEmpty(Text))
            {
                using (SolidBrush sb = new SolidBrush(fg)) g.DrawString(Text, font, sb, new RectangleF(x - 1f, r.Y, textW + 4f, r.Height), bold ? SfBold : SfReg);
            }
        }

        private static readonly StringFormat SfBold = MakeFmt();
        private static readonly StringFormat SfReg = MakeFmt();

        private static StringFormat MakeFmt()
        {
            StringFormat sf = new StringFormat();
            sf.Alignment = StringAlignment.Near;
            sf.LineAlignment = StringAlignment.Center;
            sf.FormatFlags = StringFormatFlags.NoWrap;
            sf.Trimming = StringTrimming.None;
            return sf;
        }

        private void DrawCustomIcon(Graphics g, float cx, float cy, Color fg, Theme t)
        {
            if (IconKind == BtnIconKind.Microsoft) Ui.MsLogo(g, cx - 8f, cy - 8f, 16f, 2f);
            else if (IconKind == BtnIconKind.Play) Ui.Icon(g, "\uE768", 14f, fg, cx, cy);
            else if (IconKind == BtnIconKind.Stop) Ui.Icon(g, "\uE71A", 12f, fg, cx, cy);
        }
    }

    /// <summary>Невидимая кликабельная область (например, карточка аккаунта в сайдбаре).</summary>
    public class HotZone : Widget
    {
        public Action OnClick;
        public HotZone() { IsOverlay = false; }
        public override Cursor Cursor { get { return Cursors.Hand; } }
        public override void MouseDown(PointF p) { if (OnClick != null) OnClick(); }
    }

    public class ToggleSwitch : Widget
    {
        public bool Value;
        public Action<bool> OnChange;
        private float _t;
        private bool _init;

        public override Cursor Cursor { get { return Enabled ? Cursors.Hand : Cursors.Default; } }

        public void SetValueSilent(bool v) { Value = v; _t = v ? 1f : 0f; _init = true; }

        public override void Tick(double dt)
        {
            float target = Value ? 1f : 0f;
            if (!_init) { _t = target; _init = true; }
            if (Math.Abs(_t - target) > 0.004f)
            {
                float sp = (float)(dt * 10.0);
                if (_t < target) _t = Math.Min(target, _t + sp); else _t = Math.Max(target, _t - sp);
            }
            else _t = target;
        }

        public override void MouseDown(PointF p)
        {
            if (!Enabled) return;
            Value = !Value;
            if (OnChange != null) OnChange(Value);
        }

        public override void Paint(Graphics g, Theme t)
        {
            RectangleF r = Bounds;
            float rad = r.Height / 2f;
            float a = Enabled ? 1f : 0.45f;
            if (Hi > 0.01f && Enabled) Ui.FillRound(g, t.A(t.Accent, (int)(30 * Hi)), Ui.Inflate(r, 3.5f), rad + 3.5f);
            Color off = Color.FromArgb((int)((44 + 18 * Hi) * a), 255, 255, 255);
            Color on1 = Ui.A(t.Accent, (int)(255 * a)), on2 = Ui.A(t.Accent2, (int)(255 * a));
            if (_t > 0.5f)
            {
                using (LinearGradientBrush b = new LinearGradientBrush(Ui.Inflate(r, 1f), on1, on2, 0f)) Ui.FillRound(g, b, r, rad);
            }
            else Ui.FillRound(g, off, r, rad);
            Ui.DrawRound(g, Color.FromArgb((int)((_t > 0.5f ? 60 : 30) * a), 255, 255, 255), r, rad, 1f);
            float kr = rad - 3.5f;
            float cx = r.X + 3.5f + kr + _t * (r.Width - 7f - kr * 2f);
            float cy = r.Y + r.Height / 2f;
            using (SolidBrush sb = new SolidBrush(Color.FromArgb((int)(255 * a), 255, 255, 255))) g.FillEllipse(sb, cx - kr, cy - kr, kr * 2, kr * 2);
            // маленькая цветная точка-индикатор на выключенном
            if (_t < 0.5f)
            {
                float dr = 2.4f;
                using (SolidBrush sb = new SolidBrush(Color.FromArgb((int)(120 * a), 255, 255, 255))) g.FillEllipse(sb, cx - dr, cy - dr, dr * 2, dr * 2);
            }
        }
    }

    public class Segmented : Widget
    {
        public string[] Items = new string[0];
        public string[] Glyphs = null;
        public int SelectedIndex;
        public Action<int> OnChange;
        private int _hover = -1;

        public override Cursor Cursor { get { return Cursors.Hand; } }

        private RectangleF ItemRect(int i)
        {
            int n = Math.Max(1, Items.Length);
            float pad = 4f;
            float w = (Bounds.Width - pad * 2f) / n;
            return new RectangleF(Bounds.X + pad + i * w, Bounds.Y + pad, w, Bounds.Height - pad * 2f);
        }

        private int IndexAt(PointF p)
        {
            for (int i = 0; i < Items.Length; i++) if (ItemRect(i).Contains(p)) return i;
            return -1;
        }

        public override void MouseMove(PointF p) { _hover = IndexAt(p); }

        public override void Leave() { _hover = -1; Hover = false; }

        public override void MouseDown(PointF p)
        {
            if (!Enabled) return;
            int i = IndexAt(p);
            if (i < 0) return;
            if (i != SelectedIndex)
            {
                SelectedIndex = i;
                if (OnChange != null) OnChange(i);
            }
        }

        public override void Paint(Graphics g, Theme t)
        {
            Ui.FillRound(g, Color.FromArgb(Enabled ? 20 : 10, 255, 255, 255), Bounds, 12f);
            Ui.DrawRound(g, Color.FromArgb(28, 255, 255, 255), Bounds, 12f, 1f);
            for (int i = 0; i < Items.Length; i++)
            {
                RectangleF r = ItemRect(i);
                bool sel = i == SelectedIndex;
                if (sel)
                {
                    if (Enabled)
                    {
                        using (LinearGradientBrush b = new LinearGradientBrush(Ui.Inflate(r, 1f), t.Accent, t.Accent2, 0f)) Ui.FillRound(g, b, r, 9f);
                    }
                    else Ui.FillRound(g, Color.FromArgb(60, 255, 255, 255), r, 9f);
                }
                else if (i == _hover && Enabled) Ui.FillRound(g, Color.FromArgb(18, 255, 255, 255), r, 9f);
                Color fg = sel ? (Enabled ? t.OnAccent : t.Text) : (i == _hover && Enabled ? t.Text : t.Text2);
                Font f = sel ? Ui.Semi(13f) : Ui.F(13f);
                bool hasG = Glyphs != null && i < Glyphs.Length && !string.IsNullOrEmpty(Glyphs[i]);
                // MeasureString с обычным форматом (как при отрисовке) — иначе полужирный текст обрезается многоточием
                float tw = g.MeasureString(Items[i], f).Width;
                float gw = hasG ? 17f + 7f : 0f;
                float x = r.X + (r.Width - tw - gw) / 2f;
                if (hasG)
                {
                    if (Glyphs[i] == "ms") Ui.MsLogo(g, x, r.Y + r.Height / 2f - 7f, 14f, 2f);
                    else Ui.Icon(g, Glyphs[i], 13f, fg, x + 8f, r.Y + r.Height / 2f);
                    x += gw;
                }
                Ui.Text(g, Items[i], f, fg, x - 1.5f, r.Y, tw + 5f, r.Height);
            }
        }
    }

    public class SliderWidget : Widget
    {
        public double Min = 512, Max = 8192, Step = 512, Value = 2048;
        public Action<double> OnChange;
        private bool _drag;
        private const float Pad = 11f;

        public override Cursor Cursor { get { return Enabled ? Cursors.Hand : Cursors.Default; } }
        public bool IsDragging { get { return _drag; } }

        public void SetValueSilent(double v)
        {
            if (v < Min) v = Min;
            if (v > Max) v = Max;
            Value = v;
        }

        private double ValueFromX(float x)
        {
            float usable = Bounds.Width - Pad * 2f;
            double t = usable > 0 ? (x - (Bounds.X + Pad)) / usable : 0;
            if (t < 0) t = 0;
            if (t > 1) t = 1;
            double raw = Min + t * (Max - Min);
            double snapped = Math.Round((raw - Min) / Step) * Step + Min;
            if (snapped < Min) snapped = Min;
            if (snapped > Max) snapped = Max;
            return snapped;
        }

        private void Apply(PointF p)
        {
            double v = ValueFromX(p.X);
            if (Math.Abs(v - Value) > 0.0001)
            {
                Value = v;
                if (OnChange != null) OnChange(Value);
            }
        }

        public override void MouseDown(PointF p)
        {
            if (!Enabled) return;
            _drag = true;
            Apply(p);
        }

        public override void MouseMove(PointF p)
        {
            if (_drag) Apply(p);
        }

        public override void MouseUp(PointF p) { _drag = false; }
        public override void Leave() { _drag = false; Hover = false; }

        public override void Tick(double dt)
        {
            float target = (Hover || _drag) && Enabled ? 1f : 0f;
            if (Math.Abs(Hi - target) > 0.005f) Hi = Math.Min(target, Math.Max(0f, Hi + (Hi < target ? 1f : -1f) * (float)dt * 12f));
            else Hi = target;
        }

        public override void Paint(Graphics g, Theme t)
        {
            float cy = Bounds.Y + Bounds.Height / 2f;
            float x0 = Bounds.X + Pad, x1 = Bounds.Right - Pad;
            double frac = (Max > Min) ? (Value - Min) / (Max - Min) : 0;
            if (frac < 0) frac = 0;
            if (frac > 1) frac = 1;
            float kx = x0 + (float)frac * (x1 - x0);
            RectangleF track = new RectangleF(x0, cy - 3f, x1 - x0, 6f);
            Ui.FillRound(g, Color.FromArgb(Enabled ? 34 : 16, 255, 255, 255), track, 3f);
            if (kx > x0 + 0.5f)
            {
                RectangleF fill = new RectangleF(x0, cy - 3f, kx - x0, 6f);
                if (Enabled)
                {
                    using (LinearGradientBrush b = new LinearGradientBrush(new RectangleF(x0, cy - 3f, Math.Max(1f, x1 - x0), 6f), t.Accent, t.Accent2, 0f)) Ui.FillRound(g, b, fill, 3f);
                }
                else Ui.FillRound(g, t.TextMuted, fill, 3f);
            }
            // засечки
            int ticks = (int)Math.Round((Max - Min) / Step);
            if (ticks > 1 && ticks <= 16)
            {
                using (SolidBrush tb = new SolidBrush(Color.FromArgb(60, 255, 255, 255)))
                {
                    for (int i = 0; i <= ticks; i++)
                    {
                        float tx = x0 + (x1 - x0) * i / ticks;
                        g.FillEllipse(tb, tx - 1f, cy + 7f, 2f, 2f);
                    }
                }
            }
            float kr = 9f + Hi * 1.3f;
            if (Enabled && Hi > 0.01f) Ui.Glow(g, kx, cy, kr + 13f, t.Accent, (int)(90 * Hi));
            using (SolidBrush sb = new SolidBrush(Enabled ? Color.White : Color.FromArgb(255, 170, 178, 182))) g.FillEllipse(sb, kx - kr, cy - kr, kr * 2, kr * 2);
            using (Pen p = new Pen(Enabled ? t.Accent : t.TextMuted, 2.4f)) g.DrawEllipse(p, kx - kr + 1.2f, cy - kr + 1.2f, (kr - 1.2f) * 2, (kr - 1.2f) * 2);
        }
    }

    /// <summary>Текстовое поле с собственным оформлением (внутри — нативный TextBox).</summary>
    public class TextInput : Widget
    {
        public string Text = "";
        private string _placeholder = "";
        public string Placeholder
        {
            get { return _placeholder; }
            set
            {
                _placeholder = value ?? "";
                if (_ph != null) { _ph.Text = _placeholder; UpdatePlaceholder(); }
            }
        }
        public int MaxLength = 32767;
        public bool NumbersOnly;
        public bool ReadOnly;
        public float FontPx = 13.5f;
        public float PadLeft = 12f;
        public float PadRight = 12f;
        public string Glyph = "";
        public float IconSize = 14f;
        public Action<string> OnChange;
        public Action OnEnter;
        public Action OnFocusLost;
        public bool FocusedByUser;
        public bool OverlayMode; // поле ввода внутри оверлея: остаётся видимым, пока оверлей открыт
        private TextBox _tb;
        private Label _ph;
        private bool _focused, _silent, _fixing;

        public override Cursor Cursor { get { return Cursors.IBeam; } }

        public TextBox Box { get { return _tb; } }

        public override void Attach()
        {
            if (Host == null || _tb != null) return;
            _tb = new TextBox();
            _tb.BorderStyle = BorderStyle.None;
            _tb.Font = Ui.F(FontPx);
            _tb.MaxLength = MaxLength;
            _tb.Text = Text ?? "";
            _tb.TabStop = true;
            StyleBox();
            _tb.TextChanged += TbTextChanged;
            _tb.GotFocus += delegate { _focused = true; UpdatePlaceholder(); if (Host != null) Host.Invalidate(); };
            _tb.LostFocus += delegate { _focused = false; UpdatePlaceholder(); if (Host != null) Host.Invalidate(); if (OnFocusLost != null) OnFocusLost(); };
            _tb.KeyDown += delegate(object sender, KeyEventArgs e) { if (e.KeyCode == Keys.Enter && OnEnter != null) { OnEnter(); e.SuppressKeyPress = true; } };
            _tb.MouseDown += delegate { FocusedByUser = true; };
            Host.Controls.Add(_tb);
            _ph = new Label();
            _ph.AutoSize = false;
            _ph.Font = Ui.F(FontPx);
            _ph.TextAlign = ContentAlignment.MiddleLeft;
            _ph.Text = Placeholder;
            _ph.BackColor = _tb.BackColor;
            _ph.ForeColor = Themes.Current.TextMuted;
            _ph.Cursor = Cursors.IBeam;
            _ph.MouseDown += delegate { FocusedByUser = true; if (_tb != null) _tb.Focus(); };
            Host.Controls.Add(_ph);
            _ph.BringToFront(); // подсказка-плейсхолдер должна быть поверх поля ввода
            UpdatePlaceholder();
            SyncLayout();
        }

        public override void SyncHidden() { SyncLayout(); }

        private void StyleBox()
        {
            if (_tb == null) return;
            Theme t = Themes.Current;
            _tb.BackColor = t.InputBg;
            _tb.ForeColor = ReadOnly ? t.Text2 : t.Text;
            if (_ph != null)
            {
                _ph.BackColor = t.InputBg;
                _ph.ForeColor = t.TextMuted;
                _ph.Font = Ui.F(FontPx);
            }
        }

        public override void RefreshTheme()
        {
            StyleBox();
            SyncLayout();
        }

        private void UpdatePlaceholder()
        {
            if (_ph == null || _tb == null) return;
            _ph.Visible = Visible && (_tb.Text.Length == 0);
            _ph.BackColor = _tb.BackColor;
        }

        private void TbTextChanged(object sender, EventArgs e)
        {
            if (_fixing) return;
            string s = _tb.Text;
            if (NumbersOnly)
            {
                string clean = "";
                for (int i = 0; i < s.Length; i++) if (s[i] >= '0' && s[i] <= '9') clean += s[i];
                if (clean != s)
                {
                    _fixing = true;
                    int pos = _tb.SelectionStart;
                    _tb.Text = clean;
                    _tb.SelectionStart = Math.Min(pos, clean.Length);
                    _fixing = false;
                    s = clean;
                }
            }
            Text = s;
            UpdatePlaceholder();
            if (Host != null) Host.Invalidate();
            if (!_silent && OnChange != null) OnChange(s);
        }

        public void SetTextSilent(string s)
        {
            _silent = true;
            Text = s ?? "";
            if (_tb != null) _tb.Text = Text;
            _silent = false;
            UpdatePlaceholder();
        }

        public void FocusBox()
        {
            if (_tb != null && _tb.CanFocus) _tb.Focus();
        }

        public override void MouseDown(PointF p)
        {
            FocusedByUser = true;
            if (_tb != null) _tb.Focus();
        }

        public void SyncLayoutPublic() { SyncLayout(); }

        public void SyncLayout()
        {
            if (Host == null || _tb == null || _ph == null) return;
            float left = PadLeft;
            if (!string.IsNullOrEmpty(Glyph)) left += IconSize + 9f;
            float x = Bounds.X + left;
            float w = Math.Max(10f, Bounds.Width - left - PadRight);
            int px = (int)Math.Round(x * Ui.K);
            int pw = (int)Math.Round(w * Ui.K);
            int th = _tb.Height;
            int py = (int)Math.Round((Bounds.Y + Bounds.Height / 2f) * Ui.K) - th / 2 - 1;
            _tb.Bounds = new Rectangle(px, py, pw, th);
            _ph.Bounds = new Rectangle(px, py, pw, th);
            bool vis = Visible && (OverlayMode ? Host.Overlay != null : Host.Overlay == null);
            _tb.Visible = vis;
            _ph.Visible = vis && _tb.Text.Length == 0;
            _tb.Enabled = Enabled && !ReadOnly;
        }

        public override void Paint(Graphics g, Theme t)
        {
            if (!Visible) { SyncLayout(); return; }
            SyncLayout();
            RectangleF r = Bounds;
            if (!Enabled)
            {
                Ui.FillRound(g, Color.FromArgb(150, t.InputBg), r, 10f);
                Ui.DrawRound(g, Color.FromArgb(22, 255, 255, 255), r, 10f, 1f);
            }
            else
            {
                Ui.FillRound(g, t.InputBg, r, 10f);
                if (_focused) Ui.DrawRound(g, t.A(t.Accent, 210), r, 10f, 1.4f);
                else Ui.DrawRound(g, Color.FromArgb(Hover ? 48 : 26, 255, 255, 255), r, 10f, 1f);
            }
            if (!string.IsNullOrEmpty(Glyph))
            {
                Color gc = _focused ? t.Accent : t.TextMuted;
                if (Glyph == "search") Ui.Icon(g, "\uE721", IconSize, gc, r.X + PadLeft + IconSize * 0.45f, r.Y + r.Height / 2f);
                else Ui.Icon(g, Glyph, IconSize, gc, r.X + PadLeft + IconSize * 0.45f, r.Y + r.Height / 2f);
            }
        }

        public override void Detach()
        {
            if (Host != null)
            {
                if (_tb != null) Host.Controls.Remove(_tb);
                if (_ph != null) Host.Controls.Remove(_ph);
            }
            if (_tb != null) { _tb.Dispose(); _tb = null; }
            if (_ph != null) { _ph.Dispose(); _ph = null; }
        }
    }

    public class DropdownWidget : Widget
    {
        public List<string> Items = new List<string>();
        public int SelectedIndex = -1;
        public string Placeholder = "—";
        public Action<int> OnChange;
        public bool Open;
        public float FontPx = 13f;
        public float PadLeft = 12f;

        public override Cursor Cursor { get { return Enabled ? Cursors.Hand : Cursors.Default; } }

        public string SelectedText
        {
            get { return (SelectedIndex >= 0 && SelectedIndex < Items.Count) ? Items[SelectedIndex] : null; }
        }

        public void SetItems(List<string> items, int selected)
        {
            Items = items ?? new List<string>();
            SelectedIndex = (selected >= 0 && selected < Items.Count) ? selected : -1;
        }

        public override void MouseDown(PointF p)
        {
            if (!Enabled) return;
            if (Host == null) return;
            if (Host.Overlay != null)
            {
                Host.CloseOverlay();
                return;
            }
            if (Items.Count == 0) return;
            DropdownPopup pop = new DropdownPopup(this);
            Open = true;
            Host.ShowOverlay(pop);
        }

        public override void Paint(Graphics g, Theme t)
        {
            RectangleF r = Bounds;
            bool dis = !Enabled;
            Ui.FillRound(g, dis ? Color.FromArgb(140, t.InputBg) : t.InputBg, r, 10f);
            Color border = Open ? t.A(t.Accent, 210) : Color.FromArgb(!dis && Hover ? 46 : 24, 255, 255, 255);
            Ui.DrawRound(g, border, r, 10f, 1f);
            string txt = SelectedText ?? Placeholder;
            Color fg = SelectedText == null ? t.TextMuted : (dis ? t.TextMuted : t.Text);
            if (dis) fg = t.TextMuted;
            Ui.Text(g, txt, Ui.F(FontPx), fg, r.X + PadLeft, r.Y, r.Width - PadLeft - 30f, r.Height);
            Ui.Icon(g, "\uE70D", 10f, dis ? t.TextMuted : (Hover || Open ? t.Text : t.Text2), r.Right - 17f, r.Y + r.Height / 2f);
        }
    }

    public class DropdownPopup : Widget
    {
        public readonly DropdownWidget Owner;
        private int _hover = -1;
        private float _scroll;
        private float _dragStartY, _dragStartScroll;
        private bool _dragScroll, _dragMoved;
        private const float ItemH = 36f, Pad = 6f, BarW = 5f;

        public DropdownPopup(DropdownWidget owner)
        {
            Owner = owner;
            Host = owner.Host;
            IsOverlay = true;
            int maxVis = 8;
            int vis = Math.Min(owner.Items.Count, maxVis);
            float w = Math.Max(owner.Bounds.Width, 150f);
            float h = vis * ItemH + Pad * 2f;
            float x = owner.Bounds.X;
            float y = owner.Bounds.Bottom + 6f;
            if (y + h > Ui.H - 8f) y = owner.Bounds.Y - h - 6f;
            if (x + w > Ui.W - 8f) x = Ui.W - 8f - w;
            Bounds = new RectangleF(x, y, w, h);
        }

        private bool NeedScroll { get { return Owner.Items.Count * ItemH > Bounds.Height - Pad * 2f; } }
        private float MaxScroll { get { return Math.Max(0f, Owner.Items.Count * ItemH - (Bounds.Height - Pad * 2f)); } }
        private RectangleF TrackRect { get { return new RectangleF(Bounds.Right - Pad - BarW, Bounds.Y + Pad + 2f, BarW, Bounds.Height - Pad * 2f - 4f); } }

        private int IndexAt(PointF p)
        {
            if (!Bounds.Contains(p)) return -1;
            float listTop = Bounds.Y + Pad;
            float y = p.Y - listTop + _scroll;
            if (y < 0) return -1;
            int i = (int)(y / ItemH);
            if (i < 0 || i >= Owner.Items.Count) return -1;
            return i;
        }

        public override void MouseMove(PointF p)
        {
            if (_dragScroll)
            {
                float dy = p.Y - _dragStartY;
                if (Math.Abs(dy) > 2f) _dragMoved = true;
                float trackH = TrackRect.Height - 24f;
                if (trackH > 1f) _scroll = Math.Max(0f, Math.Min(MaxScroll, _dragStartScroll + dy / trackH * MaxScroll));
                return;
            }
            _hover = IndexAt(p);
        }

        public override void MouseDown(PointF p)
        {
            if (NeedScroll && TrackRect.Contains(p))
            {
                _dragScroll = true; _dragMoved = false;
                _dragStartY = p.Y; _dragStartScroll = _scroll;
                return;
            }
            int i = IndexAt(p);
            if (i >= 0)
            {
                Owner.SelectedIndex = i;
                if (Host != null) Host.CloseOverlay();
                if (Owner.OnChange != null) Owner.OnChange(i);
            }
        }

        public override void MouseUp(PointF p) { _dragScroll = false; }

        public override void MouseWheel(int delta)
        {
            if (!NeedScroll) return;
            _scroll = Math.Max(0f, Math.Min(MaxScroll, _scroll - delta / 120f * ItemH * 1.5f));
        }

        public override void Leave() { if (!_dragScroll) _hover = -1; }

        public override void Paint(Graphics g, Theme t)
        {
            RectangleF r = Bounds;
            Ui.Shadow(g, r, 13f, 14f, 110, 6f);
            Ui.FillRound(g, t.PopupBg, r, 13f);
            Ui.DrawRound(g, Color.FromArgb(46, 255, 255, 255), r, 13f, 1f);
            GraphicsState st = g.Save();
            using (GraphicsPath cp = Ui.Round(r, 13f)) g.SetClip(cp, CombineMode.Intersect);
            float listTop = r.Y + Pad;
            for (int i = 0; i < Owner.Items.Count; i++)
            {
                float y = listTop + i * ItemH - _scroll;
                if (y + ItemH < listTop - 1f || y > r.Bottom - Pad + 1f) continue;
                RectangleF ir = new RectangleF(r.X + Pad, y + 2f, r.Width - Pad * 2f - (NeedScroll ? BarW + 2f : 0f), ItemH - 4f);
                bool sel = i == Owner.SelectedIndex;
                if (sel) Ui.FillRound(g, t.A(t.Accent, 38), ir, 8f);
                else if (i == _hover) Ui.FillRound(g, t.Hover, ir, 8f);
                Color fg = sel ? Ui.Mix(t.Accent, Color.White, 0.3f) : (i == _hover ? t.Text : t.Text2);
                Ui.Text(g, Owner.Items[i], sel ? Ui.Semi(13f) : Ui.F(13f), fg, ir.X + 10f, ir.Y, ir.Width - 34f, ir.Height);
                if (sel) Ui.Icon(g, "\uE73E", 10f, t.Accent, ir.Right - 14f, ir.Y + ir.Height / 2f);
            }
            g.Restore(st);
            if (NeedScroll)
            {
                RectangleF tr = TrackRect;
                float total = Owner.Items.Count * ItemH;
                float visH = r.Height - Pad * 2f;
                float thumbH = Math.Max(24f, tr.Height * visH / total);
                float thumbY = tr.Y + (tr.Height - thumbH) * (_scroll / Math.Max(1f, MaxScroll));
                Ui.FillRound(g, Color.FromArgb(40, 255, 255, 255), tr, BarW / 2f);
                Ui.FillRound(g, _dragScroll ? t.Accent : t.A(t.Accent, 170), new RectangleF(tr.X, thumbY, BarW, thumbH), BarW / 2f);
            }
        }

        public override Cursor Cursor { get { return Cursors.Hand; } }
    }

    public class ThemeSwatches : Widget
    {
        public Action<int> OnPick;
        public float D = 30f, Gap = 9f;
        private int _hover = -1;

        public ThemeSwatches()
        {
            Bounds = new RectangleF(0, 0, Themes.All.Count * D + (Themes.All.Count - 1) * Gap, D + 8f);
        }

        private float Cx(int i) { return Bounds.X + i * (D + Gap) + D / 2f; }
        private float Cy { get { return Bounds.Y + Bounds.Height / 2f; } }

        public override void MouseMove(PointF p)
        {
            _hover = -1;
            for (int i = 0; i < Themes.All.Count; i++)
            {
                float dx = p.X - Cx(i), dy = p.Y - Cy;
                if (dx * dx + dy * dy <= (D / 2f + 5f) * (D / 2f + 5f)) { _hover = i; break; }
            }
        }

        public override void Leave() { _hover = -1; Hover = false; }

        public override void MouseDown(PointF p)
        {
            for (int i = 0; i < Themes.All.Count; i++)
            {
                float dx = p.X - Cx(i), dy = p.Y - Cy;
                if (dx * dx + dy * dy <= (D / 2f + 5f) * (D / 2f + 5f))
                {
                    if (OnPick != null) OnPick(i);
                    return;
                }
            }
        }

        public override void Paint(Graphics g, Theme cur)
        {
            int sel = Themes.IndexOf(Themes.BaseCurrent);
            for (int i = 0; i < Themes.All.Count; i++)
            {
                Theme th = Themes.All[i];
                float cx = Cx(i), cy = Cy;
                bool s = i == sel;
                float r = D / 2f + (i == _hover ? 1.6f : 0f);
                if (s)
                {
                    using (Pen p = new Pen(Color.FromArgb(235, 255, 255, 255), 1.8f)) g.DrawEllipse(p, cx - r - 4.5f, cy - r - 4.5f, (r + 4.5f) * 2, (r + 4.5f) * 2);
                }
                else if (i == _hover)
                {
                    using (SolidBrush sb = new SolidBrush(Color.FromArgb(36, 255, 255, 255))) g.FillEllipse(sb, cx - r - 4f, cy - r - 4f, (r + 4f) * 2, (r + 4f) * 2);
                }
                Ui.Glow(g, cx, cy, r + 8f, th.Accent, s ? 80 : 30);
                RectangleF cr = new RectangleF(cx - r, cy - r, r * 2, r * 2);
                using (LinearGradientBrush b = new LinearGradientBrush(new RectangleF(cr.X - 1, cr.Y - 1, cr.Width + 2, cr.Height + 2), th.Accent, th.Accent2, 45f))
                    g.FillEllipse(b, cr);
                using (Pen p = new Pen(Color.FromArgb(80, 0, 0, 0), 1f)) g.DrawEllipse(p, cr);
            }
        }
    }
}
