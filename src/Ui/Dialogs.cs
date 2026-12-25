using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using ZebroY.Core;

namespace ZebroY.Ui
{
    public enum MsgKind { Info, Question, Error, Success }

    /// <summary>Небольшое модальное окно сообщения / подтверждения в стиле лаунчера.</summary>
    public class MsgDialog : ZForm
    {
        private readonly string _title, _message, _okText;
        private readonly MsgKind _kind;
        private readonly bool _confirm;
        private readonly float _messageH;

        private MsgDialog(string title, string message, MsgKind kind, bool confirm, string okText, float h)
            : base(480f, h)
        {
            _title = title ?? ""; _message = message ?? ""; _kind = kind; _confirm = confirm;
            _okText = string.IsNullOrEmpty(okText) ? (confirm ? "Подтвердить" : "Понятно") : okText;
            _messageH = h - 72f - 70f;
            ShowInTaskbar = false;
            EnableMinimize = false; EnableClose = true;
            BackColor = Themes.Current.BgBottom;
            Corner = 18f;
            SetupChrome();
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            float by = h - 56f;
            Btn ok = new Btn();
            ok.Kind = BtnKind.Primary; ok.Pill = true; ok.Text = _okText; ok.FontPx = 13f;
            float okW = Math.Max(118f, Ui.MeasureText(_okText, Ui.Semi(13f)) + 48f);
            ok.Bounds = new RectangleF(LogicalW - 24f - okW, by, okW, 38f);
            ok.OnClick = delegate { DialogResult = DialogResult.OK; Close(); };
            AddWidget(ok);

            if (confirm)
            {
                Btn cancel = new Btn();
                cancel.Kind = BtnKind.Secondary; cancel.Pill = true; cancel.Text = "Отмена"; cancel.FontPx = 13f;
                cancel.Bounds = new RectangleF(ok.Bounds.X - 10f - 104f, by, 104f, 38f);
                cancel.OnClick = delegate { DialogResult = DialogResult.Cancel; Close(); };
                AddWidget(cancel);
            }
            EnableAnimation();
        }

        private static float MeasureHeight(string message, bool confirm)
        {
            float th = MeasureWrappedHeight(message ?? "", Ui.F(12.8f), 372f);
            float h = 72f + th + 26f + 38f + 22f;
            if (h < 178f) h = 178f;
            if (h > 520f) h = 520f;
            return (float)Math.Ceiling(h);
        }

        public static float MeasureWrappedHeight(string text, Font f, float width)
        {
            if (string.IsNullOrEmpty(text)) return 18f;
            using (Bitmap bmp = new Bitmap(4, 4))
            using (Graphics g = Graphics.FromImage(bmp))
            {
                StringFormat sf = new StringFormat();
                sf.FormatFlags = 0;
                SizeF sz = g.MeasureString(text, f, new SizeF(width, 4000f), sf);
                float h = sz.Height + 4f;
                if (h < 20f) h = 20f;
                return h;
            }
        }

        internal static MsgDialog Create(string title, string message, MsgKind kind, bool confirm, string okText)
        {
            return new MsgDialog(title, message, kind, confirm, okText, MeasureHeight(message, confirm));
        }

        public static bool Show(IWin32Window owner, string title, string message, MsgKind kind, bool confirm, string okText)
        {
            using (MsgDialog dlg = Create(title, message, kind, confirm, okText))
            {
                DialogResult dr = owner != null ? dlg.ShowDialog(owner) : dlg.ShowDialog();
                return dr == DialogResult.OK;
            }
        }

        protected override void OnPaintScene(Graphics g)
        {
            Theme t = T;
            using (LinearGradientBrush bg = new LinearGradientBrush(new RectangleF(-1, -1, LogicalW + 2, LogicalH + 2), Ui.Mix(t.BgTop, t.PopupBg, 0.5f), t.BgBottom, 90f))
                g.FillRectangle(bg, 0, 0, LogicalW, LogicalH);
            // мягкое цветное свечение в углу
            Color glow = GlowColor(t);
            Ui.Glow(g, 56f, 50f, 170f, glow, _kind == MsgKind.Info ? 34 : 46);
            Ui.Glow(g, LogicalW - 30f, LogicalH + 10f, 150f, t.Accent2, 20);
        }

        private Color GlowColor(Theme t)
        {
            switch (_kind)
            {
                case MsgKind.Error: return t.Danger;
                case MsgKind.Success: return t.Success;
                case MsgKind.Question: return t.Accent;
                default: return t.Accent;
            }
        }

        protected override void OnPaintBack(Graphics g)
        {
            Theme t = T;
            Color c = GlowColor(t);
            Color c2 = _kind == MsgKind.Error ? Ui.Lighten(t.Danger, 0.15f) : (_kind == MsgKind.Success ? Ui.Lighten(t.Success, 0.15f) : t.Accent);
            Color c3 = _kind == MsgKind.Error ? t.Danger : (_kind == MsgKind.Success ? t.Success : t.Accent2);

            // иконка
            RectangleF ic = Ui.R(24, 26, 46, 46);
            using (LinearGradientBrush b = new LinearGradientBrush(Ui.Inflate(ic, 1f), c2, c3, 45f)) Ui.FillRound(g, b, ic, 14f);
            using (LinearGradientBrush hb = new LinearGradientBrush(new RectangleF(ic.X, ic.Y, ic.Width, ic.Height * 0.5f), Color.FromArgb(64, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90f))
                Ui.FillRound(g, hb, new RectangleF(ic.X + 1, ic.Y + 1, ic.Width - 2, ic.Height * 0.48f), 12f);
            Color fg = _kind == MsgKind.Info ? t.OnAccent : (Color)Color.White;
            if (_kind == MsgKind.Error) fg = Color.White;
            float cy = ic.Y + ic.Height / 2f, cx = ic.X + ic.Width / 2f;
            if (_kind == MsgKind.Question)
            {
                Ui.TextC(g, "?", Ui.Semi(23f), t.OnAccent, cx - 20f, cy - 16f, 40f, 32f);
            }
            else if (_kind == MsgKind.Error)
            {
                Ui.Icon(g, "\uE783", 19f, Color.White, cx, cy);
            }
            else if (_kind == MsgKind.Success)
            {
                Ui.Icon(g, "\uE73E", 18f, Color.White, cx, cy);
            }
            else
            {
                Ui.Icon(g, "\uE946", 19f, t.OnAccent, cx, cy);
            }

            Ui.Text(g, _title, Ui.Semi(17.5f), t.Text, 84f, 28f, LogicalW - 84f - 54f, 28f);
            // подзаголовок-категория
            string cat = _kind == MsgKind.Error ? "Ошибка" : (_kind == MsgKind.Question ? "Подтверждение" : (_kind == MsgKind.Success ? "Готово" : "Сообщение"));
            Ui.Text(g, cat, Ui.F(11f), _kind == MsgKind.Error ? Ui.Lighten(t.Danger, 0.1f) : t.TextMuted, 84.5f, 54f, 300f, 16f);

            Ui.Text(g, _message, Ui.F(12.8f), t.Text2, 84f, 78f, 372f, _messageH, StringAlignment.Near, StringAlignment.Near);

            // тонкая рамка окна
            Ui.DrawRound(g, Color.FromArgb(38, 255, 255, 255), Ui.R(0.5f, 0.5f, LogicalW - 1f, LogicalH - 1f), Corner - 0.5f, 1f);
        }
    }

    /// <summary>Окно входа через Microsoft: код устройства, ожидание подтверждения, обмен токенов.</summary>
    public class LoginDialog : ZForm
    {
        private readonly Settings _s;
        private CancellationTokenSource _cts;
        private DeviceCodeInfo _info;
        private int _state; // 0 загрузка кода, 1 ожидание, 2 завершение входа, 4 ошибка
        private string _status = "";
        private string _error = "";
        private DateTime _deadline;
        private DateTime _copiedAt = DateTime.MinValue;
        private double _phase;
        private double _t;

        private Btn _btnOpen, _btnCopy, _btnCancel, _btnRetry;

        private const float W = 560f, H = 472f;
        private static readonly RectangleF CodeRect = Ui.R(28, 228, 504, 96);

        public LoginDialog(Settings s) : base(W, H)
        {
            _s = s;
            ShowInTaskbar = false;
            EnableMinimize = false; EnableClose = true;
            BackColor = Themes.Current.BgBottom;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            SetupChrome();
            EnableAnimation();

            _btnOpen = new Btn();
            _btnOpen.Kind = BtnKind.Primary; _btnOpen.Pill = true; _btnOpen.Text = "microsoft.com/link";
            _btnOpen.IconKind = BtnIconKind.Glyph; _btnOpen.Glyph = "\uE774"; _btnOpen.GlyphSize = 13.5f; _btnOpen.FontPx = 13.5f;
            _btnOpen.Bounds = Ui.R(62, 134, 250, 42);
            _btnOpen.OnClick = delegate { OpenLink(); };
            AddWidget(_btnOpen);

            _btnCopy = new Btn();
            _btnCopy.Kind = BtnKind.Secondary; _btnCopy.Pill = true; _btnCopy.Text = "Копировать код";
            _btnCopy.IconKind = BtnIconKind.Glyph; _btnCopy.Glyph = "\uE8C8"; _btnCopy.GlyphSize = 12.5f; _btnCopy.FontPx = 12.5f;
            _btnCopy.Bounds = Ui.R(28, 404, 188, 40);
            _btnCopy.OnClick = delegate { CopyCode(); };
            AddWidget(_btnCopy);

            _btnRetry = new Btn();
            _btnRetry.Kind = BtnKind.Primary; _btnRetry.Pill = true; _btnRetry.Text = "Попробовать снова";
            _btnRetry.IconKind = BtnIconKind.Glyph; _btnRetry.Glyph = "\uE72C"; _btnRetry.GlyphSize = 12.5f; _btnRetry.FontPx = 13f;
            _btnRetry.Bounds = Ui.R(28, 404, 222, 40);
            _btnRetry.OnClick = delegate { StartFlow(); };
            AddWidget(_btnRetry);

            _btnCancel = new Btn();
            _btnCancel.Kind = BtnKind.Secondary; _btnCancel.Pill = true; _btnCancel.Text = "Отмена"; _btnCancel.FontPx = 12.5f;
            _btnCancel.Bounds = Ui.R(W - 28 - 126, 404, 126, 40);
            _btnCancel.OnClick = delegate { Close(); };
            AddWidget(_btnCancel);

            Shown += delegate { StartFlow(); };
            FormClosing += delegate
            {
                if (_cts != null) { try { _cts.Cancel(); } catch { } }
            };
            UpdateWidgets();
        }

        private static string FormatCode(string code)
        {
            if (string.IsNullOrEmpty(code)) return "";
            string c = code.Trim();
            if (c.Length == 8) return c.Substring(0, 4) + "-" + c.Substring(4);
            if (c.Length == 9 && c[4] != '-') return c.Substring(0, 5) + "-" + c.Substring(5);
            return c;
        }

        private string DisplayCode
        {
            get { return _info != null ? FormatCode(_info.UserCode) : ""; }
        }

        private void CancelFlow()
        {
            if (_cts != null)
            {
                try { _cts.Cancel(); } catch { }
                try { _cts.Dispose(); } catch { }
                _cts = null;
            }
        }

        private void StartFlow()
        {
            CancelFlow();
            _cts = new CancellationTokenSource();
            CancellationToken ct = _cts.Token;
            _info = null; _error = ""; _status = ""; _state = 0;
            UpdateWidgets();
            Invalidate();
            RunFlowAsync(ct);
        }

        private async void RunFlowAsync(CancellationToken ct)
        {
            try
            {
                DeviceCodeInfo info = await MsAuth.RequestDeviceCodeAsync(_s, ct);
                if (ct.IsCancellationRequested) return;
                _info = info;
                _deadline = DateTime.UtcNow.AddSeconds(info.ExpiresIn > 0 ? info.ExpiresIn : 900);
                _state = 1;
                LogStore.Add("Запрошен код устройства Microsoft. Ожидаем подтверждение входа…");
                UpdateWidgets();
                Invalidate();

                MsaTokens msa = await MsAuth.WaitForDeviceTokenAsync(_s, info, ct);
                if (ct.IsCancellationRequested) return;
                _state = 2; _status = "Выполняем вход в Xbox Live…";
                Invalidate();

                McAccount acc = await MsAuth.CompleteLoginAsync(_s, msa, delegate(string st) { _status = st; }, ct);
                if (ct.IsCancellationRequested) return;
                _state = 3;
                LogStore.Add("Вход через Microsoft выполнен: " + acc.Name + " (" + Util.DashUuid(acc.Uuid) + ").", LogKind.Ok);
                DialogResult = DialogResult.OK;
                Close();
            }
            catch (OperationCanceledException)
            {
                // окно закрыто пользователем
            }
            catch (Exception ex)
            {
                if (ct.IsCancellationRequested) return;
                _state = 4;
                _error = ex.Message;
                _status = "";
                LogStore.Add("Ошибка входа через Microsoft: " + ex.Message, LogKind.Error);
                UpdateWidgets();
                Invalidate();
            }
        }

        private void UpdateWidgets()
        {
            bool waiting = _state == 1 || _state == 2;
            _btnOpen.Visible = waiting;
            _btnCopy.Visible = waiting;
            _btnRetry.Visible = _state == 4;
            _btnCancel.Text = _state == 4 ? "Закрыть" : "Отмена";
            _btnOpen.Enabled = _state == 1;
        }

        private void OpenLink()
        {
            if (_info == null) return;
            string url = string.IsNullOrEmpty(_info.VerificationUri) ? "https://www.microsoft.com/link" : _info.VerificationUri;
            try { Util.OpenUrl(url); } catch { }
        }

        private void CopyCode()
        {
            string code = DisplayCode;
            if (string.IsNullOrEmpty(code)) return;
            try
            {
                Clipboard.SetDataObject(code, true, 4, 120);
                _copiedAt = DateTime.UtcNow;
            }
            catch { }
            Invalidate();
        }

        protected override void OnAnimTick(double dt)
        {
            _phase += dt * 300.0;
            _t += dt;
        }

        protected override bool OnEnterKey()
        {
            if (_state == 4) { StartFlow(); return true; }
            return false;
        }

        // ================== Отрисовка ==================
        protected override void OnPaintScene(Graphics g)
        {
            Theme t = T;
            using (LinearGradientBrush bg = new LinearGradientBrush(new RectangleF(-1, -1, W + 2, H + 2), Ui.Mix(t.BgTop, t.PopupBg, 0.55f), t.BgBottom, 90f))
                g.FillRectangle(bg, 0, 0, W, H);
            Ui.Glow(g, 50f, 40f, 200f, t.Accent, 38);
            Ui.Glow(g, W - 20f, H + 20f, 220f, t.Accent2, 26);
            Ui.Glow(g, W * 0.55f, 276f, 240f, t.Accent2, 18);
        }

        private static void StepBadge(Graphics g, Theme t, float x, float y, string num)
        {
            RectangleF r = Ui.R(x, y, 24f, 24f);
            Ui.FillRound(g, t.A(t.Accent, 34), r, 12f);
            Ui.DrawRound(g, t.A(t.Accent, 95), r, 12f, 1f);
            Ui.TextC(g, num, Ui.Semi(11.5f), Ui.Mix(t.Accent, Color.White, 0.3f), x, y - 0.5f, 24f, 24f);
        }

        protected override void OnPaintBack(Graphics g)
        {
            Theme t = T;
            // ---------- Шапка ----------
            Ui.ZLogo(g, Ui.R(24, 22, 42, 42), t, 12f, 0.6f);
            Ui.Text(g, "Вход через Microsoft", Ui.Semi(19f), t.Text, 78f, 21f, 400f, 26f);
            Ui.Text(g, "ZebroYLauncher  •  безопасный вход по коду устройства", Ui.F(11.3f), t.Text2, 78.5f, 46f, 420f, 16f);
            using (Pen p = new Pen(t.Divider, 1f)) g.DrawLine(p, 24f, 82f, W - 24f, 82f);

            if (_state == 0)
            {
                // ---------- Получение кода ----------
                Ui.Spinner(g, W / 2f, 246f, 17f, t.Accent, _phase);
                Ui.TextC(g, "Получаем код для входа…", Ui.Semi(15f), t.Text, 0, 282, W, 24);
                Ui.TextC(g, "Связываемся с сервером Microsoft", Ui.F(12f), t.Text2, 0, 308, W, 20);
            }
            else if (_state == 4)
            {
                // ---------- Ошибка ----------
                RectangleF card = Ui.R(28, 102, 504, 244);
                Ui.FillRound(g, t.A(t.Danger, 22), card, 16f);
                Ui.DrawRound(g, t.A(t.Danger, 95), card, 16f, 1.1f);
                RectangleF ic = Ui.R(50, 124, 38, 38);
                using (LinearGradientBrush b = new LinearGradientBrush(Ui.Inflate(ic, 1f), Ui.Lighten(t.Danger, 0.12f), Ui.Darken(t.Danger, 0.1f), 45f)) Ui.FillRound(g, b, ic, 12f);
                Ui.Icon(g, "\uE783", 16f, Color.White, ic.X + 19f, ic.Y + 19f);
                Ui.Text(g, "Не удалось выполнить вход", Ui.Semi(15.5f), Ui.Lighten(t.Danger, 0.14f), 100f, 126f, 410f, 24f);
                Ui.Text(g, "Код устройства", Ui.F(11f), t.TextMuted, 100.5f, 148f, 300f, 16f);
                Ui.Text(g, _error, Ui.F(12.5f), t.Text, 50f, 178f, 460f, 152f, StringAlignment.Near, StringAlignment.Near);

                Ui.Text(g, "Проверьте подключение к интернету и попробуйте снова. Код действует 15 минут.", Ui.F(11f), t.TextMuted, 28f, 362f, 504f, 18f);
            }
            else
            {
                // ---------- Ожидание / завершение ----------
                StepBadge(g, t, 28f, 100f, "1");
                Ui.Text(g, "Откройте страницу Microsoft и введите код", Ui.F(12.8f), t.Text, 62f, 99f, 460f, 26f);

                StepBadge(g, t, 28f, 196f, "2");
                Ui.Text(g, "Код для входа", Ui.F(12.8f), t.Text, 62f, 195f, 300f, 26f);

                // карточка с кодом
                Ui.FillRound(g, Color.FromArgb(214, t.InputBg), CodeRect, 16f);
                GraphicsState st = g.Save();
                using (GraphicsPath cp = Ui.Round(CodeRect, 16f)) g.SetClip(cp, CombineMode.Intersect);
                Ui.Glow(g, CodeRect.X + CodeRect.Width / 2f, CodeRect.Y + CodeRect.Height / 2f, 190f, t.Accent, 34);
                using (LinearGradientBrush hb = new LinearGradientBrush(new RectangleF(CodeRect.X, CodeRect.Y, CodeRect.Width, 40f), Color.FromArgb(26, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90f))
                    g.FillRectangle(hb, CodeRect.X, CodeRect.Y, CodeRect.Width, 40f);
                g.Restore(st);
                Ui.DrawRound(g, t.A(t.Accent, 130), CodeRect, 16f, 1.2f);
                // уголки-«скобки» для ощущения сканера
                Color bracket = t.A(t.Accent, 200);
                using (Pen bp = new Pen(bracket, 2f))
                {
                    bp.StartCap = LineCap.Round; bp.EndCap = LineCap.Round;
                    float m = 12f, len = 12f;
                    float l = CodeRect.X + m, r = CodeRect.Right - m, tp = CodeRect.Y + m, bt = CodeRect.Bottom - m;
                    g.DrawLines(bp, new PointF[] { new PointF(l, tp + len), new PointF(l, tp), new PointF(l + len, tp) });
                    g.DrawLines(bp, new PointF[] { new PointF(r - len, tp), new PointF(r, tp), new PointF(r, tp + len) });
                    g.DrawLines(bp, new PointF[] { new PointF(l, bt - len), new PointF(l, bt), new PointF(l + len, bt) });
                    g.DrawLines(bp, new PointF[] { new PointF(r - len, bt), new PointF(r, bt), new PointF(r, bt - len) });
                }

                string code = DisplayCode;
                if (!string.IsNullOrEmpty(code))
                {
                    Font cf = Ui.Semi(37f);
                    float sp = 4.5f;
                    float cw = Ui.MeasureSpaced(g, code, cf, sp);
                    float cx = CodeRect.X + (CodeRect.Width - cw) / 2f;
                    Ui.TextSpaced(g, code, cf, Ui.Mix(t.Accent, Color.White, 0.62f), cx, CodeRect.Y, sp, StringAlignment.Center, CodeRect.Height);
                }

                // строка состояния
                Ui.Spinner(g, 40f, 352f, 7.5f, t.Accent, _phase);
                string line;
                Color lineC = t.Text2;
                if (_state == 2) { line = string.IsNullOrEmpty(_status) ? "Завершаем вход…" : _status; lineC = t.Text; }
                else if ((DateTime.UtcNow - _copiedAt).TotalSeconds < 2.5) { line = "Код скопирован в буфер обмена"; lineC = Ui.Lighten(t.Success, 0.1f); }
                else { line = "Ожидаем подтверждение входа…"; }
                Ui.Text(g, line, Ui.F(12.2f), lineC, 58f, 339f, 330f, 26f);

                if (_state == 1)
                {
                    double rem = Math.Max(0.0, (_deadline - DateTime.UtcNow).TotalSeconds);
                    int mm = (int)(rem / 60.0), ss = (int)(rem % 60.0);
                    Ui.TextR(g, "код действует ещё " + mm + ":" + ss.ToString("00"), Ui.F(11.3f), t.TextMuted, 386f, 339f, 146f, 26f);
                }

                Ui.Text(g, "Пароль от аккаунта вводится только на официальном сайте Microsoft.", Ui.F(11f), t.TextMuted, 28f, 368f, 504f, 18f);
            }

            // тонкая рамка окна
            Ui.DrawRound(g, Color.FromArgb(38, 255, 255, 255), Ui.R(0.5f, 0.5f, W - 1f, H - 1f), Corner - 0.5f, 1f);
        }
    }
}
