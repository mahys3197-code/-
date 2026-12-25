using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Text;
using System.Windows.Forms;
using ZebroY.Core;

namespace ZebroY.Ui
{
    /// <summary>Прокручиваемый журнал лаунчера и игры с переносами строк и фильтром.</summary>
    public class LogView : Widget
    {
        private class VisLine
        {
            public LogEntry E;
            public string Text;
            public bool First;
        }

        private readonly List<LogEntry> _entries = new List<LogEntry>();
        private readonly List<VisLine> _lines = new List<VisLine>();
        public int Filter; // 0 — все, 1 — лаунчер, 2 — игра, 3 — ошибки
        private float _scroll, _target;
        private const float LineH = 18.5f, PadL = 14f, PadR = 14f, PadT = 10f, BarW = 6f, TextOff = 62f;
        private float _charW;
        private int _wrapChars = 80;
        private bool _layoutValid;
        private bool _dragBar;
        private float _dragY, _dragStart;
        private bool _follow = true;
        private int _visibleCount;

        public override Cursor Cursor { get { return Cursors.Default; } }

        public int VisibleCount { get { return _visibleCount; } }
        public int TotalCount { get { return _entries.Count; } }

        public void Reload()
        {
            _entries.Clear();
            _entries.AddRange(LogStore.Snapshot());
            _layoutValid = false;
            _follow = true;
            Hover = true;
        }

        public void Append(LogEntry e)
        {
            if (e == null) return;
            _entries.Add(e);
            if (_entries.Count > 4500) _entries.RemoveRange(0, 500);
            if (!Matches(e)) return;
            _visibleCount++;
            if (_layoutValid && _charW > 0)
            {
                WrapInto(e, _lines);
            }
            else _layoutValid = false;
            if (_follow) _target = MaxScroll;
        }

        public void SetFilter(int f)
        {
            if (Filter == f) return;
            Filter = f;
            _layoutValid = false;
            _follow = true;
        }

        public void OnThemeChanged() { if (Host != null) Host.Invalidate(); }

        private bool Matches(LogEntry e)
        {
            if (Filter == 0) return true;
            if (Filter == 1) return e.Kind == LogKind.Launcher || e.Kind == LogKind.Ok || e.Kind == LogKind.Warn || e.Kind == LogKind.Error;
            if (Filter == 2) return e.Kind == LogKind.GameOut || e.Kind == LogKind.Game || e.Kind == LogKind.GameError || e.Kind == LogKind.GameWarn;
            if (Filter == 3) return e.Kind == LogKind.Error || e.Kind == LogKind.GameError;
            return true;
        }

        public string VisibleText()
        {
            EnsureLayout(null);
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < _lines.Count; i++)
            {
                VisLine l = _lines[i];
                if (l.E == null) continue;
                if (!l.First) continue;
                sb.Append('[').Append(l.E.Time.ToString("HH:mm:ss")).Append("] ").Append(l.E.Text).Append(Environment.NewLine);
            }
            return sb.ToString();
        }

        private void EnsureLayout(Graphics g)
        {
            float cw = 6.6f;
            if (g != null)
            {
                Font f = Ui.Mono(11.5f);
                cw = g.MeasureString("0000000000", f, 10000, StringFormat.GenericTypographic).Width / 10f;
            }
            float avail = Math.Max(80f, Bounds.Width - PadL - PadR - TextOff - 12f);
            int wc = Math.Max(20, (int)(avail / Math.Max(3f, cw)));
            if (_layoutValid && Math.Abs(cw - _charW) < 0.05f && wc == _wrapChars) return;
            _charW = cw;
            _wrapChars = wc;
            _lines.Clear();
            _visibleCount = 0;
            for (int i = 0; i < _entries.Count; i++)
            {
                LogEntry e = _entries[i];
                if (!Matches(e)) continue;
                _visibleCount++;
                WrapInto(e, _lines);
            }
            _layoutValid = true;
            _target = Math.Max(0f, Math.Min(MaxScroll, _target));
            if (_follow) _target = MaxScroll;
            _scroll = _target;
        }

        private void WrapInto(LogEntry e, List<VisLine> lines)
        {
            string t = (e.Text ?? "").Replace("\r", "").Replace("\t", "    ");
            if (t.IndexOf('\n') >= 0)
            {
                string[] parts = t.Split('\n');
                for (int p = 0; p < parts.Length; p++) WrapSingle(e, parts[p], p == 0, lines);
            }
            else WrapSingle(e, t, true, lines);
        }

        private void WrapSingle(LogEntry e, string t, bool first, List<VisLine> lines)
        {
            int max = Math.Max(20, _wrapChars);
            if (t.Length <= max)
            {
                lines.Add(new VisLine { E = e, Text = t, First = first });
                return;
            }
            int pos = 0;
            bool f = first;
            while (pos < t.Length)
            {
                int len = Math.Min(max, t.Length - pos);
                if (pos + len < t.Length)
                {
                    int sp = t.LastIndexOf(' ', pos + len - 1, len);
                    if (sp > pos + max * 3 / 5) len = sp - pos + 1;
                }
                lines.Add(new VisLine { E = e, Text = t.Substring(pos, len), First = f });
                f = false;
                pos += len;
            }
        }

        private float ContentH { get { return _lines.Count * LineH + PadT * 2f; } }
        private float MaxScroll { get { return Math.Max(0f, ContentH - Bounds.Height); } }
        private RectangleF Track { get { return new RectangleF(Bounds.Right - BarW - 5f, Bounds.Y + 6f, BarW, Bounds.Height - 12f); } }

        private RectangleF Thumb
        {
            get
            {
                RectangleF tr = Track;
                float ch = Math.Max(ContentH, 1f);
                float th = Math.Max(30f, tr.Height * Bounds.Height / ch);
                float y = tr.Y + (tr.Height - th) * (MaxScroll > 0 ? _scroll / MaxScroll : 0f);
                return new RectangleF(tr.X, y, tr.Width, th);
            }
        }

        public override void Tick(double dt)
        {
            float d = _target - _scroll;
            if (Math.Abs(d) > 0.4f) _scroll += d * Math.Min(1f, (float)(dt * 16.0));
            else _scroll = _target;
            if (_scroll < 0) _scroll = 0;
            if (_scroll > MaxScroll) _scroll = MaxScroll;
        }

        public override void MouseWheel(int delta)
        {
            if (_layoutValid) EnsureLayout(null);
            float step = -delta / 120f * LineH * 3.5f;
            _target = Math.Max(0f, Math.Min(MaxScroll, _target + step));
            _scroll = _target;
            _follow = _target >= MaxScroll - 1f;
        }

        public override void MouseDown(PointF p)
        {
            EnsureLayout(null);
            if (MaxScroll <= 0) return;
            RectangleF th = Thumb;
            if (p.X >= Bounds.Right - 16f)
            {
                if (p.Y >= th.Y && p.Y <= th.Bottom) { _dragBar = true; _dragY = p.Y; _dragStart = _scroll; }
                else
                {
                    float frac = (p.Y - Bounds.Y) / Math.Max(1f, Bounds.Height);
                    _target = Math.Max(0f, Math.Min(MaxScroll, frac * ContentH - Bounds.Height / 2f));
                    _scroll = _target;
                    _follow = _target >= MaxScroll - 1f;
                }
            }
        }

        public override void MouseMove(PointF p)
        {
            if (!_dragBar) return;
            float dy = p.Y - _dragY;
            float trackH = Track.Height - Thumb.Height;
            if (trackH > 1f)
            {
                _target = Math.Max(0f, Math.Min(MaxScroll, _dragStart + dy / trackH * MaxScroll));
                _scroll = _target;
                _follow = _target >= MaxScroll - 1f;
            }
        }

        public override void MouseUp(PointF p) { _dragBar = false; }
        public override void Leave() { _dragBar = false; Hover = false; }

        public override void KeyDown(KeyEventArgs e)
        {
            EnsureLayout(null);
            float page = Math.Max(LineH, Bounds.Height - LineH * 2f);
            if (e.KeyCode == Keys.PageUp) { _target = Math.Max(0, _target - page); _scroll = _target; _follow = false; e.Handled = true; }
            else if (e.KeyCode == Keys.PageDown) { _target = Math.Min(MaxScroll, _target + page); _scroll = _target; _follow = _target >= MaxScroll - 1f; e.Handled = true; }
            else if (e.KeyCode == Keys.Home) { _target = 0; _scroll = 0; _follow = false; e.Handled = true; }
            else if (e.KeyCode == Keys.End) { _target = MaxScroll; _scroll = _target; _follow = true; e.Handled = true; }
        }

        private static Color KindColor(LogEntry e, Theme t)
        {
            switch (e.Kind)
            {
                case LogKind.Error:
                case LogKind.GameError: return Ui.Lighten(t.Danger, 0.06f);
                case LogKind.Warn:
                case LogKind.GameWarn: return Ui.Lighten(t.Warning, 0.02f);
                case LogKind.Ok: return Ui.Lighten(t.Success, 0.05f);
                case LogKind.Game:
                case LogKind.GameOut: return Ui.Mix(t.Text, t.Text2, 0.28f);
                default: return Ui.Mix(t.Text2, t.Text, 0.35f);
            }
        }

        private static Color KindBullet(LogEntry e, Theme t)
        {
            switch (e.Kind)
            {
                case LogKind.Error:
                case LogKind.GameError: return t.Danger;
                case LogKind.Warn:
                case LogKind.GameWarn: return t.Warning;
                case LogKind.Ok: return t.Success;
                case LogKind.Game:
                case LogKind.GameOut: return t.Accent2;
                default: return t.TextMuted;
            }
        }

        public override void Paint(Graphics g, Theme t)
        {
            EnsureLayout(g);

            GraphicsState st = g.Save();
            using (GraphicsPath cp = Ui.Round(Bounds, 12f)) g.SetClip(cp, CombineMode.Intersect);
            // фон области журнала
            using (SolidBrush bg = new SolidBrush(Color.FromArgb(90, 0, 0, 0))) g.FillRectangle(bg, Bounds);

            Font mono = Ui.Mono(11.5f);
            if (_lines.Count == 0)
            {
                Ui.TextC(g, "Записей нет", Ui.Semi(13.5f), t.Text2, Bounds.X, Bounds.Y + Bounds.Height / 2f - 22f, Bounds.Width, 22f);
                string hint = Filter == 0 ? "Здесь появятся события лаунчера и вывод игры" : "В этой категории пока пусто — переключите фильтр";
                Ui.TextC(g, hint, Ui.F(11.5f), t.TextMuted, Bounds.X, Bounds.Y + Bounds.Height / 2f + 2f, Bounds.Width, 18f);
                g.Restore(st);
                return;
            }

            int first = Math.Max(0, (int)((_scroll - PadT) / LineH));
            int last = Math.Min(_lines.Count - 1, (int)((_scroll - PadT + Bounds.Height) / LineH) + 1);
            float textX = Bounds.X + PadL + TextOff;
            using (SolidBrush tb = new SolidBrush(t.TextMuted))
            using (StringFormat sf = (StringFormat)StringFormat.GenericTypographic.Clone())
            {
                sf.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces | StringFormatFlags.NoWrap;
                for (int i = first; i <= last; i++)
                {
                    VisLine l = _lines[i];
                    float y = Bounds.Y + PadT + i * LineH - _scroll;
                    if (l.First)
                    {
                        // цветная точка-маркер
                        using (SolidBrush db = new SolidBrush(Ui.A(KindBullet(l.E, t), 210)))
                            g.FillEllipse(db, Bounds.X + PadL + 1.5f, y + LineH / 2f - 3.5f, 5f, 5f);
                        // время
                        g.DrawString(l.E.Time.ToString("HH:mm:ss"), mono, tb, Bounds.X + PadL + 14f, y + 3.4f, sf);
                    }
                    using (SolidBrush b = new SolidBrush(KindColor(l.E, t)))
                        g.DrawString(l.Text, mono, b, textX, y + 3.4f, sf);
                }
            }
            g.Restore(st);

            // скроллбар
            if (MaxScroll > 0)
            {
                RectangleF tr = Track;
                Ui.FillRound(g, Color.FromArgb(22, 255, 255, 255), tr, BarW / 2f);
                Ui.FillRound(g, t.A(t.Accent, _dragBar || Hover ? 225 : 150), Thumb, BarW / 2f);
            }
        }
    }
}
