using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace ZebroY.Ui
{
    /// <summary>Список тем оформления для страницы настроек (сетка в два столбца).</summary>
    public class ThemeList : Widget
    {
        public Action<int> OnPick;
        public int Columns = 2;
        public float ColGap = 8f;
        public float RowH = 38f;
        private int _hover = -1;

        public override Cursor Cursor { get { return Cursors.Hand; } }

        private int Rows
        {
            get
            {
                int cols = Math.Max(1, Columns);
                return (Themes.All.Count + cols - 1) / cols;
            }
        }

        private float CellW
        {
            get
            {
                int cols = Math.Max(1, Columns);
                return (Bounds.Width - ColGap * (cols - 1)) / cols;
            }
        }

        private RectangleF RowRect(int i)
        {
            int cols = Math.Max(1, Columns);
            int col = i % cols, row = i / cols;
            float w = CellW;
            return new RectangleF(Bounds.X + col * (w + ColGap), Bounds.Y + row * RowH + 2f, w, RowH - 5f);
        }

        private int IndexAt(PointF p)
        {
            if (!Bounds.Contains(p)) return -1;
            int cols = Math.Max(1, Columns);
            float cw = CellW + ColGap;
            int col = (int)((p.X - Bounds.X) / cw);
            if (col < 0 || col >= cols) return -1;
            float localX = p.X - Bounds.X - col * cw;
            if (localX > CellW) return -1;
            int row = (int)((p.Y - Bounds.Y) / RowH);
            if (row < 0 || row >= Rows) return -1;
            int i = row * cols + col;
            if (i < 0 || i >= Themes.All.Count) return -1;
            return i;
        }

        public override void MouseMove(PointF p) { _hover = IndexAt(p); }
        public override void Leave() { _hover = -1; Hover = false; }

        public override void MouseDown(PointF p)
        {
            int i = IndexAt(p);
            if (i >= 0 && OnPick != null) OnPick(i);
        }

        public override void Paint(Graphics g, Theme cur)
        {
            for (int i = 0; i < Themes.All.Count; i++)
            {
                Theme th = Themes.All[i];
                RectangleF rr = RowRect(i);
                bool sel = th == Themes.BaseCurrent;
                bool hov = i == _hover;
                if (sel)
                {
                    Ui.FillRound(g, cur.Selection(28), rr, 10f);
                    Ui.DrawRound(g, cur.A(cur.Accent, 100), rr, 10f, 1f);
                }
                else if (hov) Ui.FillRound(g, cur.Hover, rr, 10f);

                float cy = rr.Y + rr.Height / 2f;
                float cx = rr.X + 21f;
                float r = 11f;
                if (sel || hov) Ui.Glow(g, cx, cy, 24f, th.Accent, sel ? 80 : 42);
                RectangleF cr = new RectangleF(cx - r, cy - r, r * 2, r * 2);
                using (LinearGradientBrush b = new LinearGradientBrush(new RectangleF(cr.X - 1, cr.Y - 1, cr.Width + 2, cr.Height + 2), th.Accent, th.Accent2, 45f))
                    g.FillEllipse(b, cr);
                using (Pen p = new Pen(Color.FromArgb(85, 0, 0, 0), 1f)) g.DrawEllipse(p, cr);
                using (Pen p = new Pen(Color.FromArgb(55, 255, 255, 255), 1f)) g.DrawEllipse(p, cr.X + 1.2f, cr.Y + 1.2f, cr.Width - 2.4f, cr.Height - 2.4f);

                Ui.Text(g, th.Name, Ui.Semi(12.5f), cur.Text, rr.X + 40f, rr.Y + 2f, rr.Width - 76f, 18f);
                Ui.Text(g, th.Tag, Ui.F(9.8f), cur.TextMuted, rr.X + 40f, rr.Y + 18f, rr.Width - 76f, 14f);

                float rcx = rr.Right - 19f;
                if (sel)
                {
                    using (LinearGradientBrush b = new LinearGradientBrush(new RectangleF(rcx - 9.5f, cy - 9.5f, 19f, 19f), cur.Accent, cur.Accent2, 45f))
                        g.FillEllipse(b, rcx - 8.5f, cy - 8.5f, 17f, 17f);
                    Ui.Icon(g, "\uE73E", 7.5f, cur.OnAccent, rcx, cy);
                }
                else
                {
                    using (Pen p = new Pen(Color.FromArgb(hov ? 120 : 70, 255, 255, 255), 1.3f)) g.DrawEllipse(p, rcx - 8f, cy - 8f, 16f, 16f);
                }
            }
        }
    }
}
