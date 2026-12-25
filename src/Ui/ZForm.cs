using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using ZebroY.Core;

namespace ZebroY.Ui
{
    /// <summary>Базовое безрамочное окно с собственными виджетами и маршрутизацией мыши.</summary>
    public class ZForm : Form
    {
        [DllImport("user32.dll")]
        protected static extern bool ReleaseCapture();
        [DllImport("user32.dll")]
        protected static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        protected const int WM_NCLBUTTONDOWN = 0xA1;
        protected const int HTCAPTION = 2;

        public readonly List<Widget> Widgets = new List<Widget>();
        public Widget Overlay;
        protected readonly List<Widget> Chrome = new List<Widget>();
        protected Widget _hot;
        protected Widget _pressedWidget;
        public bool Draggable = true;
        public bool EnableClose = true;
        public bool EnableMinimize = true;
        public float LogicalW, LogicalH;
        public float Corner = 18f;
        protected bool CloseHovered;
        private readonly Btn _btnClose, _btnMin;
        private System.Windows.Forms.Timer _animTimer;
        private DateTime _animLast;

        public Theme T { get { return Themes.Current; } }
        public float DW { get { return LogicalW; } }
        public float DH { get { return LogicalH; } }

        public ZForm(float w, float h)
        {
            LogicalW = w; LogicalH = h;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.None;
            DoubleBuffered = true;
            KeyPreview = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Color.FromArgb(8, 10, 12);
            ClientSize = new Size((int)Math.Round(w * Ui.K), (int)Math.Round(h * Ui.K));
            ShowInTaskbar = true;

            _btnClose = new Btn();
            _btnClose.Kind = BtnKind.Icon; _btnClose.IconKind = BtnIconKind.Glyph; _btnClose.Glyph = "\uE8BB"; _btnClose.GlyphSize = 10.5f; _btnClose.CloseStyle = true;
            _btnClose.OnClick = delegate { OnCloseClicked(); };
            _btnMin = new Btn();
            _btnMin.Kind = BtnKind.Icon; _btnMin.IconKind = BtnIconKind.Glyph; _btnMin.Glyph = "\uE921"; _btnMin.GlyphSize = 11f;
            _btnMin.OnClick = delegate { WindowState = FormWindowState.Minimized; };
        }

        protected virtual void OnCloseClicked() { Close(); }

        /// <summary>Включает собственный таймер анимации (для диалогов). MainForm использует свой таймер.</summary>
        protected void EnableAnimation()
        {
            if (_animTimer != null) return;
            _animLast = DateTime.UtcNow;
            _animTimer = new System.Windows.Forms.Timer();
            _animTimer.Interval = 33;
            _animTimer.Tick += delegate
            {
                DateTime now = DateTime.UtcNow;
                double dt = (now - _animLast).TotalSeconds;
                _animLast = now;
                if (dt < 0) dt = 0;
                if (dt > 0.1) dt = 0.1;
                for (int i = 0; i < Widgets.Count; i++) Widgets[i].Tick(dt);
                for (int i = 0; i < Chrome.Count; i++) Chrome[i].Tick(dt);
                if (Overlay != null) Overlay.Tick(dt);
                OnAnimTick(dt);
                if (Visible && WindowState != FormWindowState.Minimized) Invalidate();
            };
            _animTimer.Start();
        }

        protected virtual void OnAnimTick(double dt) { }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            if (_animTimer != null) { try { _animTimer.Stop(); _animTimer.Dispose(); } catch { } _animTimer = null; }
            base.OnFormClosed(e);
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ClassStyle |= 0x20000; // CS_DROPSHADOW
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            UpdateShape();
        }

        protected void UpdateShape()
        {
            try
            {
                float rad = Corner * Ui.K;
                RectangleF r = new RectangleF(0, 0, Width, Height);
                using (GraphicsPath p = Ui.Round(r, rad)) Region = new Region(p);
            }
            catch { }
        }

        public float K { get { return Ui.K; } }

        protected RectangleF ChromeRect(bool close)
        {
            float top = 10f;
            float w = 34f, h = 30f;
            float x = close ? LogicalW - 12f - w : LogicalW - 12f - w * 2f - 2f;
            return new RectangleF(x, top, w, h);
        }

        public void SetupChrome()
        {
            Chrome.Clear();
            if (EnableMinimize) { _btnMin.Bounds = ChromeRect(false); Chrome.Add(_btnMin); }
            if (EnableClose) { _btnClose.Bounds = ChromeRect(true); Chrome.Add(_btnClose); }
            foreach (Widget w in Chrome) w.Host = this;
        }

        public TextInput AddInput(TextInput w)
        {
            Widgets.Add(w);
            w.Host = this;
            w.Attach();
            return w;
        }

        public T AddWidget<T>(T w) where T : Widget
        {
            Widgets.Add(w);
            w.Host = this;
            return w;
        }

        public void RemoveAllWidgets()
        {
            for (int i = 0; i < Widgets.Count; i++) Widgets[i].Detach();
            Widgets.Clear();
            if (_hot != null) { _hot.Leave(); _hot = null; }
            _pressedWidget = null;
            CloseOverlay();
        }

        public void ShowOverlay(Widget w)
        {
            CloseOverlay();
            if (_hot != null) { _hot.Leave(); _hot = null; }
            w.Host = this;
            Overlay = w;
            Invalidate();
        }

        public void CloseOverlay()
        {
            if (Overlay == null) return;
            Widget o = Overlay;
            Overlay = null;
            DropdownPopup dp = o as DropdownPopup;
            if (dp != null) dp.Owner.Open = false;
            o.Leave();
            o.OverlayClosed();
            Invalidate();
        }

        protected void ConfigureGraphics(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.Default;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        }

        // ----- Переопределяемые слои отрисовки -----
        protected virtual void OnPaintScene(Graphics g) { }
        protected virtual void OnPaintBack(Graphics g) { }
        protected virtual void OnPaintFront(Graphics g) { }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.ScaleTransform(Ui.K, Ui.K);
            ConfigureGraphics(g);
            OnPaintScene(g);
            OnPaintBack(g);
            for (int i = 0; i < Widgets.Count; i++)
            {
                Widget w = Widgets[i];
                if (w.Visible) w.Paint(g, T);
                else w.SyncHidden();
            }
            OnPaintFront(g);
            for (int i = 0; i < Chrome.Count; i++)
            {
                Chrome[i].Visible = Overlay == null;
                Chrome[i].Paint(g, T);
            }
            if (Overlay != null) Overlay.Paint(g, T);
        }

        // ----- Маршрутизация мыши -----
        protected PointF Logical(MouseEventArgs e) { return new PointF(e.X / Ui.K, e.Y / Ui.K); }

        protected Widget HitWidget(PointF p)
        {
            for (int i = Widgets.Count - 1; i >= 0; i--)
            {
                Widget w = Widgets[i];
                if (w.Visible && w.IsHit(p)) return w;
            }
            for (int i = Chrome.Count - 1; i >= 0; i--)
            {
                if (Chrome[i].Visible && Chrome[i].IsHit(p)) return Chrome[i];
            }
            return null;
        }

        protected void UpdateCursor(Widget w)
        {
            Cursor target = w != null ? w.Cursor : Cursors.Default;
            if (Cursor != target) Cursor = target;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            PointF p = Logical(e);
            if (Overlay != null)
            {
                if (Overlay.IsHit(p)) { Overlay.MouseDown(p); Invalidate(); return; }
                DropdownPopup dp = Overlay as DropdownPopup;
                CloseOverlay();
                if (dp != null && dp.Owner.Bounds.Contains(p)) return;
                if (dp != null) return;
                // клик вне произвольного оверлея просто закрывает его
                if (e.Button == MouseButtons.Left) { /* не передаём клик дальше */ }
                Invalidate();
                return;
            }
            Widget w = HitWidget(p);
            if (w != null)
            {
                _pressedWidget = w;
                if (e.Button == MouseButtons.Left) w.MouseDown(p);
                Invalidate();
                return;
            }
            if (e.Button == MouseButtons.Left && Draggable)
            {
                if (p.Y <= 70f || !OnCustomDragArea(p)) DragWindow();
            }
            base.OnMouseDown(e);
        }

        protected virtual bool OnCustomDragArea(PointF p) { return false; }

        protected void DragWindow()
        {
            ReleaseCapture();
            SendMessage(Handle, WM_NCLBUTTONDOWN, (IntPtr)HTCAPTION, IntPtr.Zero);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            PointF p = Logical(e);
            if (Overlay != null)
            {
                Overlay.Hover = true;
                Overlay.MouseMove(p);
                UpdateCursor(Overlay);
                Invalidate();
                return;
            }
            Widget w = HitWidget(p);
            if (w != _hot)
            {
                if (_hot != null) _hot.Leave();
                _hot = w;
                if (w != null) { w.Hover = true; w.MouseMove(p); }
                UpdateCursor(w);
                Invalidate();
            }
            else if (w != null)
            {
                w.MouseMove(p);
                Invalidate();
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            PointF p = Logical(e);
            if (Overlay != null) { Overlay.MouseUp(p); Invalidate(); return; }
            Widget w = _pressedWidget;
            _pressedWidget = null;
            if (w != null) { w.MouseUp(p); Invalidate(); }
            base.OnMouseUp(e);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            PointF p = Logical(e);
            if (Overlay != null) { Overlay.MouseWheel(e.Delta); Invalidate(); return; }
            Widget w = HitWidget(p);
            if (w != null) { w.MouseWheel(e.Delta); Invalidate(); }
            base.OnMouseWheel(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            if (Overlay == null && _hot != null && _pressedWidget == null)
            {
                _hot.Leave();
                _hot = null;
                Cursor = Cursors.Default;
                Invalidate();
            }
            base.OnMouseLeave(e);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape)
            {
                if (Overlay != null) { CloseOverlay(); e.Handled = true; return; }
                OnEscape();
                e.Handled = true;
                return;
            }
            if (e.KeyCode == Keys.Enter)
            {
                if (OnEnterKey()) { e.Handled = true; e.SuppressKeyPress = true; return; }
            }
            base.OnKeyDown(e);
        }

        protected virtual void OnEscape() { Close(); }
        protected virtual bool OnEnterKey() { return false; }

        public void InvalidateAll() { Invalidate(); }
    }
}
