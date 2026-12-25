using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using ZebroY.Core;

namespace ZebroY.Ui
{
    /// <summary>Список версий Minecraft с прокруткой, поиском и собственным скроллбаром.</summary>
    public class VersionList : Widget
    {
        public List<VersionEntry> Items = new List<VersionEntry>();
        public string SelectedId = "";
        public Func<string, bool> InstalledCheck;
        public Action<VersionEntry> OnSelect;
        public string EmptyText = "Ничего не найдено";
        public float RowH = 48f;
        private float _scroll, _scrollTarget;
        private int _hover = -1;
        private bool _dragBar;
        private float _dragStartY, _dragStartScroll;
        private const float BarW = 6f;

        public override Cursor Cursor { get { return Cursors.Hand; } }

        public float RowsW { get { return Bounds.Width - 16f; } }
        private float ContentH { get { return Items.Count * RowH; } }
        private float MaxScroll { get { return Math.Max(0f, ContentH - Bounds.Height); } }

        public void SetItems(List<VersionEntry> items)
        {
            Items = items ?? new List<VersionEntry>();
            _scroll = 0f; _scrollTarget = 0f; _hover = -1;
        }

        public void SelectFirstMatching(string id)
        {
            SelectedId = id ?? "";
            for (int i = 0; i < Items.Count; i++)
            {
                if (Items[i].Id == SelectedId) { EnsureVisible(i, true); break; }
            }
        }

        public int IndexOfId(string id)
        {
            for (int i = 0; i < Items.Count; i++) if (Items[i].Id == id) return i;
            return -1;
        }

        public void EnsureVisible(int index, bool center)
        {
            if (index < 0 || index >= Items.Count) return;
            float top = index * RowH, bottom = top + RowH;
            if (center)
            {
                _scrollTarget = Math.Max(0f, Math.Min(MaxScroll, top - (Bounds.Height - RowH) / 2f));
            }
            else
            {
                if (top < _scrollTarget) _scrollTarget = top;
                else if (bottom > _scrollTarget + Bounds.Height) _scrollTarget = bottom - Bounds.Height;
                _scrollTarget = Math.Max(0f, Math.Min(MaxScroll, _scrollTarget));
            }
        }

        public override void Tick(double dt)
        {
            if (Math.Abs(_scrollTarget - MaxScroll) < 2f && _scrollTarget > MaxScroll) _scrollTarget = MaxScroll;
            if (_scrollTarget < 0) _scrollTarget = 0;
            float d = _scrollTarget - _scroll;
            if (Math.Abs(d) > 0.3f) _scroll += d * Math.Min(1f, (float)(dt * 15.0));
            else _scroll = _scrollTarget;
        }

        private RectangleF BarTrack
        {
            get { return new RectangleF(Bounds.Right - BarW - 1f, Bounds.Y + 2f, BarW, Bounds.Height - 4f); }
        }

        private RectangleF BarThumb
        {
            get
            {
                RectangleF tr = BarTrack;
                float ch = Math.Max(ContentH, 1f);
                float th = Math.Max(34f, tr.Height * Bounds.Height / ch);
                float y = tr.Y + (tr.Height - th) * (MaxScroll > 0 ? _scroll / MaxScroll : 0);
                return new RectangleF(tr.X, y, tr.Width, th);
            }
        }

        private int RowAt(PointF p)
        {
            if (p.X > Bounds.Right - 16f && MaxScroll > 0) return -1;
            float y = p.Y - Bounds.Y + _scroll;
            if (y < 0) return -1;
            int i = (int)(y / RowH);
            if (i < 0 || i >= Items.Count) return -1;
            return i;
        }

        public override void MouseMove(PointF p)
        {
            if (_dragBar)
            {
                float dy = p.Y - _dragStartY;
                float trackH = BarTrack.Height - BarThumb.Height;
                if (trackH > 1f) _scrollTarget = _scroll = Math.Max(0f, Math.Min(MaxScroll, _dragStartScroll + dy / trackH * MaxScroll));
                return;
            }
            _hover = RowAt(p);
        }

        public override void Leave() { _hover = -1; _dragBar = false; Hover = false; }

        public override void MouseDown(PointF p)
        {
            if (MaxScroll > 0 && p.X >= Bounds.Right - 18f && p.X <= Bounds.Right)
            {
                RectangleF th = BarThumb;
                if (p.Y >= th.Y && p.Y <= th.Bottom)
                {
                    _dragBar = true; _dragStartY = p.Y; _dragStartScroll = _scroll;
                }
                else
                {
                    // клик по треку — перемотка
                    float frac = (p.Y - Bounds.Y) / Math.Max(1f, Bounds.Height);
                    _scrollTarget = Math.Max(0f, Math.Min(MaxScroll, frac * ContentH - Bounds.Height / 2f));
                    _dragBar = true; _dragStartY = p.Y; _dragStartScroll = _scrollTarget;
                }
                return;
            }
            int i = RowAt(p);
            if (i >= 0 && i < Items.Count)
            {
                SelectedId = Items[i].Id;
                if (OnSelect != null) OnSelect(Items[i]);
            }
        }

        public override void MouseUp(PointF p) { _dragBar = false; }

        public override void MouseWheel(int delta)
        {
            if (MaxScroll <= 0) return;
            _scrollTarget = Math.Max(0f, Math.Min(MaxScroll, _scrollTarget - delta / 120f * RowH * 1.5f));
        }

        public override void Paint(Graphics g, Theme t)
        {
            if (!Visible) return;
            GraphicsState st = g.Save();
            using (GraphicsPath cp = Ui.Round(Ui.Inflate(Bounds, 4f), 14f)) g.SetClip(cp, CombineMode.Intersect);
            if (Items.Count == 0)
            {
                Ui.TextC(g, EmptyText, Ui.F(13f), t.TextMuted, Bounds.X, Bounds.Y + Bounds.Height / 2f - 16f, RowsW, 22f);
                Ui.TextC(g, "Попробуйте изменить запрос или включить фильтры", Ui.F(11.5f), t.TextMuted, Bounds.X, Bounds.Y + Bounds.Height / 2f + 6f, RowsW, 18f);
            }
            int first = Math.Max(0, (int)(_scroll / RowH) - 1);
            int last = Math.Min(Items.Count - 1, (int)((_scroll + Bounds.Height) / RowH) + 1);
            for (int i = first; i <= last; i++)
            {
                VersionEntry v = Items[i];
                float ry = Bounds.Y + i * RowH - _scroll;
                RectangleF rr = new RectangleF(Bounds.X, ry + 2f, RowsW, RowH - 4f);
                bool sel = v.Id == SelectedId;
                bool hov = i == _hover;
                if (sel)
                {
                    Ui.FillRound(g, t.Selection(34), rr, 12f);
                    Ui.DrawRound(g, t.A(t.Accent, 125), rr, 12f, 1.1f);
                    Ui.FillRound(g, t.Accent, new RectangleF(rr.X + 0.5f, rr.Y + 11f, 3f, rr.Height - 22f), 1.5f);
                }
                else if (hov)
                {
                    Ui.FillRound(g, t.Hover, rr, 12f);
                }
                // иконка типа версии
                RectangleF ib = new RectangleF(rr.X + 14f, rr.Y + (rr.Height - 32f) / 2f, 32f, 32f);
                float icx = ib.X + 16f, icy = ib.Y + 16f;
                if (sel)
                {
                    using (LinearGradientBrush gb = new LinearGradientBrush(Ui.Inflate(ib, 1f), t.Accent, t.Accent2, 45f)) Ui.FillRound(g, gb, ib, 9f);
                    DrawTypeIcon(g, v, icx, icy, t.OnAccent);
                }
                else
                {
                    Ui.FillRound(g, Color.FromArgb(20, 255, 255, 255), ib, 9f);
                    Ui.DrawRound(g, Color.FromArgb(26, 255, 255, 255), ib, 9f, 1f);
                    Color ic = v.Type == "snapshot" ? t.Accent : (v.IsOld ? t.TextMuted : t.Text2);
                    DrawTypeIcon(g, v, icx, icy, ic);
                }
                Color nameC = sel ? Ui.Mix(t.Accent, Color.White, 0.45f) : t.Text;
                Ui.Text(g, v.Id, Ui.Semi(14.5f), nameC, rr.X + 56f, rr.Y + 4f, 280f, 21f);
                string sub = (v.ReleaseTime > DateTime.MinValue ? Util.FormatDate(v.ReleaseTime) + "  •  " : "") + v.TypeLabel;
                Ui.Text(g, sub, Ui.F(11.2f), sel ? t.Text2 : t.TextMuted, rr.X + 56f, rr.Y + 24f, 300f, 16f);

                // отметка «установлена»
                bool inst = InstalledCheck != null && InstalledCheck(v.Id);
                if (inst)
                {
                    string label = "установлена";
                    Font pf = Ui.F(10.5f);
                    float tw = Ui.Measure(g, label, pf).Width;
                    float pw = tw + 30f;
                    RectangleF pill = new RectangleF(rr.Right - pw - 10f, rr.Y + (rr.Height - 22f) / 2f, pw, 22f);
                    Ui.FillRound(g, t.A(t.Success, 26), pill, 11f);
                    Ui.DrawRound(g, t.A(t.Success, 70), pill, 11f, 1f);
                    Ui.Icon(g, "\uE73E", 8f, t.Success, pill.X + 12f, pill.Y + pill.Height / 2f);
                    Ui.Text(g, label, pf, Ui.Lighten(t.Success, 0.12f), pill.X + 21f, pill.Y, tw + 4f, pill.Height);
                }
            }
            g.Restore(st);

            // скроллбар
            if (MaxScroll > 0)
            {
                RectangleF tr = BarTrack;
                Ui.FillRound(g, Color.FromArgb(22, 255, 255, 255), tr, BarW / 2f);
                RectangleF th = BarThumb;
                Ui.FillRound(g, t.A(t.Accent, _dragBar || Hover ? 230 : 150), th, BarW / 2f);
            }
        }

        private static void DrawTypeIcon(Graphics g, VersionEntry v, float cx, float cy, Color c)
        {
            if (v.Type == "snapshot") Ui.Sparkle(g, cx, cy, 8.5f, c);
            else if (v.IsOld) Ui.Clock(g, cx, cy, 7f, c);
            else Ui.Cube(g, cx, cy - 0.5f, 17f, c);
        }
    }
}
