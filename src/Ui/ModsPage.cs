using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Windows.Forms;
using ZebroY.Core;

namespace ZebroY.Ui
{
    /// <summary>Прокручиваемый список модов Modrinth (результаты поиска).</summary>
    public class ModListView : Widget
    {
        public List<ModHit> Items = new List<ModHit>();
        public Func<string, bool> InstalledCheck;
        public Action<ModHit> OnOpen;
        public bool Loading;
        public string ErrorText = "";
        public string EmptyTitle = "Ничего не найдено";
        public string EmptyHint = "Попробуйте изменить запрос или выбрать другую версию игры";
        public string LoadingText = "Загрузка модов…";
        public float RowH = 78f;
        private float _scroll, _scrollTarget;
        private int _hover = -1;
        private bool _dragBar;
        private float _dragStartY, _dragStartScroll;
        private const float BarW = 6f;

        public override Cursor Cursor { get { return Cursors.Hand; } }

        private float RowsW { get { return Bounds.Width - 16f; } }
        private float ContentH { get { return Items.Count * RowH; } }
        private float MaxScroll { get { return Math.Max(0f, ContentH - Bounds.Height); } }

        public void ScrollToTop() { _scroll = 0f; _scrollTarget = 0f; _hover = -1; _dragBar = false; }
        public void ClampScroll()
        {
            if (_scrollTarget > MaxScroll) _scrollTarget = MaxScroll;
            if (_scroll > MaxScroll) _scroll = MaxScroll;
            if (_scrollTarget < 0) _scrollTarget = 0;
        }

        private RectangleF RowRect(int i)
        {
            float ry = Bounds.Y + i * RowH - _scroll;
            return new RectangleF(Bounds.X, ry + 2f, RowsW, RowH - 4f);
        }

        private RectangleF BarTrack { get { return new RectangleF(Bounds.Right - BarW - 1f, Bounds.Y + 2f, BarW, Bounds.Height - 4f); } }

        private RectangleF BarThumb
        {
            get
            {
                RectangleF tr = BarTrack;
                float ch = Math.Max(ContentH, 1f);
                float th = Math.Max(34f, tr.Height * Bounds.Height / ch);
                float y = tr.Y + (tr.Height - th) * (MaxScroll > 0 ? _scroll / MaxScroll : 0f);
                return new RectangleF(tr.X, y, tr.Width, th);
            }
        }

        private int RowAt(PointF p)
        {
            if (!Bounds.Contains(p)) return -1;
            if (p.X > Bounds.Right - 16f && MaxScroll > 0) return -1;
            float y = p.Y - Bounds.Y + _scroll;
            if (y < 0) return -1;
            int i = (int)(y / RowH);
            if (i < 0 || i >= Items.Count) return -1;
            return i;
        }

        public override void Tick(double dt)
        {
            ClampScroll();
            float d = _scrollTarget - _scroll;
            if (Math.Abs(d) > 0.3f) _scroll += d * Math.Min(1f, (float)(dt * 15.0));
            else _scroll = _scrollTarget;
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
            if (MaxScroll > 0 && p.X >= Bounds.Right - 18f && p.X <= Bounds.Right && p.Y >= Bounds.Y && p.Y <= Bounds.Bottom)
            {
                RectangleF th = BarThumb;
                if (p.Y >= th.Y && p.Y <= th.Bottom) { _dragBar = true; _dragStartY = p.Y; _dragStartScroll = _scroll; }
                else
                {
                    float frac = (p.Y - Bounds.Y) / Math.Max(1f, Bounds.Height);
                    _scrollTarget = Math.Max(0f, Math.Min(MaxScroll, frac * ContentH - Bounds.Height / 2f));
                    _dragBar = true; _dragStartY = p.Y; _dragStartScroll = _scrollTarget;
                }
                return;
            }
            int i = RowAt(p);
            if (i >= 0 && i < Items.Count && OnOpen != null) OnOpen(Items[i]);
        }

        public override void MouseUp(PointF p) { _dragBar = false; }

        public override void MouseWheel(int delta)
        {
            if (MaxScroll <= 0) return;
            _scrollTarget = Math.Max(0f, Math.Min(MaxScroll, _scrollTarget - delta / 120f * RowH * 1.5f));
        }

        private static string FormatDownloads(long n)
        {
            CultureInfo ru = CultureInfo.GetCultureInfo("ru-RU");
            if (n >= 1000000000L) return (n / 1000000000.0).ToString("0.0", ru) + " млрд";
            if (n >= 1000000L) return (n / 1000000.0).ToString("0.0", ru) + " млн";
            if (n >= 1000L) return (n / 1000.0).ToString("0", ru) + " тыс.";
            return n.ToString(ru);
        }

        private void PaintIcon(Graphics g, RectangleF ir, ModHit hit, Theme t)
        {
            Bitmap bmp = RemoteIcons.Get(hit.IconUrl);
            if (bmp != null)
            {
                Images.DrawCover(g, bmp, ir, 13f);
                Ui.DrawRound(g, Color.FromArgb(34, 255, 255, 255), ir, 13f, 1f);
                return;
            }
            using (LinearGradientBrush b = new LinearGradientBrush(Ui.Inflate(ir, 1f), Ui.Mix(t.Accent, Color.White, 0.05f), Ui.Mix(t.Accent2, t.Accent, 0.35f), 45f))
                Ui.FillRound(g, b, ir, 13f);
            string letter = "?";
            if (!string.IsNullOrEmpty(hit.Title)) letter = hit.Title.Substring(0, 1).ToUpperInvariant();
            else if (!string.IsNullOrEmpty(hit.Slug)) letter = hit.Slug.Substring(0, 1).ToUpperInvariant();
            Ui.TextC(g, letter, Ui.Semi(21f), t.OnAccent, ir.X, ir.Y, ir.Width, ir.Height);
        }

        public override void Paint(Graphics g, Theme t)
        {
            if (!Visible) return;
            GraphicsState st = g.Save();
            using (GraphicsPath cp = Ui.Round(Ui.Inflate(Bounds, 4f), 14f)) g.SetClip(cp, CombineMode.Intersect);
            if (Items.Count == 0)
            {
                float cx = Bounds.X + RowsW / 2f;
                float cy = Bounds.Y + Bounds.Height / 2f;
                if (Loading)
                {
                    double ph = DateTime.UtcNow.Ticks / 10000000.0 * 260.0;
                    Ui.Spinner(g, cx, cy - 14f, 13f, t.Accent, ph);
                    Ui.TextC(g, LoadingText, Ui.F(12.5f), t.Text2, Bounds.X, cy + 12f, RowsW, 20f);
                }
                else if (!string.IsNullOrEmpty(ErrorText))
                {
                    Ui.FillRound(g, t.A(t.Danger, 22), new RectangleF(cx - 30f, cy - 84f, 60f, 60f), 18f);
                    Ui.Icon(g, "\uE7BA", 24f, t.Danger, cx, cy - 54f);
                    Ui.TextC(g, "Не удалось загрузить список", Ui.Semi(14.5f), t.Text, Bounds.X, cy - 12f, RowsW, 22f);
                    Ui.TextC(g, ErrorText, Ui.F(11.5f), Ui.Mix(t.Danger, t.Text2, 0.45f), Bounds.X + 80f, cy + 12f, RowsW - 160f, 20f);
                    Ui.TextC(g, "Проверьте подключение к интернету — поиск повторится при вводе запроса", Ui.F(11f), t.TextMuted, Bounds.X, cy + 36f, RowsW, 18f);
                }
                else
                {
                    Ui.FillRound(g, Color.FromArgb(20, 255, 255, 255), new RectangleF(cx - 30f, cy - 84f, 60f, 60f), 18f);
                    Ui.Icon(g, "\uE721", 24f, t.TextMuted, cx, cy - 54f);
                    Ui.TextC(g, EmptyTitle, Ui.Semi(14.5f), t.Text2, Bounds.X, cy - 10f, RowsW, 22f);
                    Ui.TextC(g, EmptyHint, Ui.F(11.5f), t.TextMuted, Bounds.X, cy + 14f, RowsW, 18f);
                }
            }
            else
            {
                int first = Math.Max(0, (int)(_scroll / RowH) - 1);
                int last = Math.Min(Items.Count - 1, (int)((_scroll + Bounds.Height) / RowH) + 1);
                for (int i = first; i <= last; i++)
                {
                    ModHit h = Items[i];
                    RectangleF rr = RowRect(i);
                    bool hov = i == _hover;
                    if (hov) Ui.FillRound(g, t.Hover, rr, 12f);
                    Ui.DrawRound(g, Color.FromArgb(hov ? 28 : 14, 255, 255, 255), rr, 12f, 1f);

                    RectangleF ir = new RectangleF(rr.X + 12f, rr.Y + (rr.Height - 52f) / 2f, 52f, 52f);
                    PaintIcon(g, ir, h, t);

                    bool inst = InstalledCheck != null && InstalledCheck(h.ProjectId);
                    float rightW = inst ? 116f : 30f;
                    float textW = rr.Width - 76f - rightW - 8f;
                    Ui.Text(g, h.Title, Ui.Semi(14.5f), hov ? Color.White : t.Text, rr.X + 76f, rr.Y + 8f, textW, 21f);
                    Ui.Text(g, string.IsNullOrEmpty(h.Description) ? "Без описания" : h.Description, Ui.F(11.3f), t.Text2, rr.X + 76f, rr.Y + 30f, textW, 17f);
                    string meta = "";
                    if (!string.IsNullOrEmpty(h.Author)) meta = h.Author + "  •  ";
                    meta += FormatDownloads(h.Downloads) + " загрузок";
                    if (h.UpdatedUtc > DateTime.MinValue) meta += "  •  обновлён " + Util.FormatDate(h.UpdatedUtc);
                    Ui.Text(g, meta, Ui.F(10.3f), t.TextMuted, rr.X + 76f, rr.Y + 49f, textW, 16f);

                    if (inst)
                    {
                        string label = "установлен";
                        Font pf = Ui.F(10.5f);
                        float pw = 100f, ph = 24f;
                        RectangleF pill = new RectangleF(rr.Right - pw - 46f, rr.Y + (rr.Height - ph) / 2f, pw, ph);
                        Ui.FillRound(g, t.A(t.Success, 26), pill, ph / 2f);
                        Ui.DrawRound(g, t.A(t.Success, 70), pill, ph / 2f, 1f);
                        Ui.Icon(g, "\uE73E", 8f, t.Success, pill.X + 15f, pill.Y + ph / 2f);
                        Ui.Text(g, label, pf, Ui.Lighten(t.Success, 0.12f), pill.X + 25f, pill.Y, pw - 30f, ph);
                    }
                    Ui.Icon(g, "\uE76C", 9f, hov ? t.Text : t.TextMuted, rr.Right - 22f, rr.Y + rr.Height / 2f);
                }
            }
            g.Restore(st);

            if (MaxScroll > 0)
            {
                RectangleF tr = BarTrack;
                Ui.FillRound(g, Color.FromArgb(22, 255, 255, 255), tr, BarW / 2f);
                Ui.FillRound(g, t.A(t.Accent, _dragBar || Hover ? 230 : 150), BarThumb, BarW / 2f);
            }
        }
    }

    /// <summary>Список модов, установленных через лаунчер (по реестру mods.json).</summary>
    public class InstalledModsView : Widget
    {
        public List<ModInstallRecord> Items = new List<ModInstallRecord>();
        public Action<ModInstallRecord> OnRemove;
        public Action<ModInstallRecord> OnOpenPage;
        public string EmptyTitle = "Установленных модов пока нет";
        public string EmptyHint = "Найдите мод в каталоге и нажмите «Установить» — обязательные зависимости скачаются автоматически";
        public float RowH = 64f;
        private float _scroll, _scrollTarget;
        private int _hoverRow = -1;
        private bool _hoverRemove;
        private bool _dragBar;
        private float _dragStartY, _dragStartScroll;
        private const float BarW = 6f;

        public override Cursor Cursor { get { return Cursors.Hand; } }

        private float RowsW { get { return Bounds.Width - 16f; } }
        private float ContentH { get { return Items.Count * RowH; } }
        private float MaxScroll { get { return Math.Max(0f, ContentH - Bounds.Height); } }

        public void RefreshList()
        {
            if (_scrollTarget > MaxScroll) _scrollTarget = MaxScroll;
            if (_scroll > MaxScroll) _scroll = MaxScroll;
            _hoverRow = -1; _hoverRemove = false;
        }

        private RectangleF RowRect(int i)
        {
            float ry = Bounds.Y + i * RowH - _scroll;
            return new RectangleF(Bounds.X, ry + 2f, RowsW, RowH - 4f);
        }

        private static RectangleF RemoveRect(RectangleF rr)
        {
            return new RectangleF(rr.Right - 42f, rr.Y + (rr.Height - 30f) / 2f, 30f, 30f);
        }

        private RectangleF BarTrack { get { return new RectangleF(Bounds.Right - BarW - 1f, Bounds.Y + 2f, BarW, Bounds.Height - 4f); } }

        private RectangleF BarThumb
        {
            get
            {
                RectangleF tr = BarTrack;
                float ch = Math.Max(ContentH, 1f);
                float th = Math.Max(34f, tr.Height * Bounds.Height / ch);
                float y = tr.Y + (tr.Height - th) * (MaxScroll > 0 ? _scroll / MaxScroll : 0f);
                return new RectangleF(tr.X, y, tr.Width, th);
            }
        }

        private int RowAt(PointF p)
        {
            if (!Bounds.Contains(p)) return -1;
            if (p.X > Bounds.Right - 16f && MaxScroll > 0) return -1;
            float y = p.Y - Bounds.Y + _scroll;
            if (y < 0) return -1;
            int i = (int)(y / RowH);
            if (i < 0 || i >= Items.Count) return -1;
            return i;
        }

        public override void Tick(double dt)
        {
            if (_scrollTarget > MaxScroll) _scrollTarget = MaxScroll;
            if (_scrollTarget < 0) _scrollTarget = 0;
            float d = _scrollTarget - _scroll;
            if (Math.Abs(d) > 0.3f) _scroll += d * Math.Min(1f, (float)(dt * 15.0));
            else _scroll = _scrollTarget;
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
            _hoverRow = RowAt(p);
            _hoverRemove = _hoverRow >= 0 && RemoveRect(RowRect(_hoverRow)).Contains(p);
        }

        public override void Leave() { _hoverRow = -1; _hoverRemove = false; _dragBar = false; Hover = false; }

        public override void MouseDown(PointF p)
        {
            if (MaxScroll > 0 && p.X >= Bounds.Right - 18f && p.X <= Bounds.Right && p.Y >= Bounds.Y && p.Y <= Bounds.Bottom)
            {
                RectangleF th = BarThumb;
                if (p.Y >= th.Y && p.Y <= th.Bottom) { _dragBar = true; _dragStartY = p.Y; _dragStartScroll = _scroll; }
                else
                {
                    float frac = (p.Y - Bounds.Y) / Math.Max(1f, Bounds.Height);
                    _scrollTarget = Math.Max(0f, Math.Min(MaxScroll, frac * ContentH - Bounds.Height / 2f));
                    _dragBar = true; _dragStartY = p.Y; _dragStartScroll = _scrollTarget;
                }
                return;
            }
            int i = RowAt(p);
            if (i < 0 || i >= Items.Count) return;
            ModInstallRecord rec = Items[i];
            if (RemoveRect(RowRect(i)).Contains(p)) { if (OnRemove != null) OnRemove(rec); return; }
            if (OnOpenPage != null) OnOpenPage(rec);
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
                float cx = Bounds.X + RowsW / 2f;
                float cy = Bounds.Y + Bounds.Height / 2f;
                Ui.FillRound(g, Color.FromArgb(20, 255, 255, 255), new RectangleF(cx - 34f, cy - 84f, 68f, 68f), 20f);
                Ui.DrawRound(g, Color.FromArgb(30, 255, 255, 255), new RectangleF(cx - 34f, cy - 84f, 68f, 68f), 20f, 1f);
                Ui.Icon(g, "\uE74C", 28f, t.TextMuted, cx, cy - 50f);
                Ui.TextC(g, EmptyTitle, Ui.Semi(15f), t.Text2, Bounds.X, cy - 4f, RowsW, 24f);
                Ui.TextC(g, EmptyHint, Ui.F(11.5f), t.TextMuted, Bounds.X, cy + 22f, RowsW, 20f);
            }
            else
            {
                int first = Math.Max(0, (int)(_scroll / RowH) - 1);
                int last = Math.Min(Items.Count - 1, (int)((_scroll + Bounds.Height) / RowH) + 1);
                for (int i = first; i <= last; i++)
                {
                    ModInstallRecord rec = Items[i];
                    RectangleF rr = RowRect(i);
                    bool hov = i == _hoverRow;
                    if (hov) Ui.FillRound(g, t.Hover, rr, 12f);
                    Ui.DrawRound(g, Color.FromArgb(hov ? 26 : 14, 255, 255, 255), rr, 12f, 1f);

                    RectangleF ir = new RectangleF(rr.X + 12f, rr.Y + (rr.Height - 42f) / 2f, 42f, 42f);
                    Bitmap bmp = RemoteIcons.Get(rec.IconUrl);
                    if (bmp != null)
                    {
                        Images.DrawCover(g, bmp, ir, 11f);
                        Ui.DrawRound(g, Color.FromArgb(34, 255, 255, 255), ir, 11f, 1f);
                    }
                    else
                    {
                        using (LinearGradientBrush b = new LinearGradientBrush(Ui.Inflate(ir, 1f), Ui.Mix(t.Accent, Color.White, 0.05f), Ui.Mix(t.Accent2, t.Accent, 0.35f), 45f))
                            Ui.FillRound(g, b, ir, 11f);
                        string letter = !string.IsNullOrEmpty(rec.Title) ? rec.Title.Substring(0, 1).ToUpperInvariant() : "?";
                        Ui.TextC(g, letter, Ui.Semi(17f), t.OnAccent, ir.X, ir.Y, ir.Width, ir.Height);
                    }

                    float textW = rr.Width - 64f - 164f;
                    Ui.Text(g, rec.Title, Ui.Semi(13.8f), hov ? Color.White : t.Text, rr.X + 64f, rr.Y + 9f, textW, 20f);
                    string ver = string.IsNullOrEmpty(rec.VersionNumber) ? "" : "v" + rec.VersionNumber + "  •  ";
                    string sub = ver + Util.HumanSize(rec.Size);
                    if (rec.InstalledUtc > DateTime.MinValue) sub += "  •  установлен " + Util.FormatDate(rec.InstalledUtc);
                    if (!string.IsNullOrEmpty(rec.Author)) sub += "  •  " + rec.Author;
                    Ui.Text(g, sub, Ui.F(10.8f), t.TextMuted, rr.X + 64f, rr.Y + 30f, textW, 16f);

                    // бейдж типа: мод / ресурспак / шейдер
                    string kindKey = Modrinth.NormalizeKind(rec.Kind);
                    string kl = kindKey == "resourcepack" ? "ресурспак" : (kindKey == "shader" ? "шейдер" : "мод");
                    Color kc = kindKey == "resourcepack" ? t.Success : (kindKey == "shader" ? t.Warning : t.Accent);
                    Font kf = Ui.F(9.8f);
                    float ktw = Ui.Measure(g, kl, kf).Width;
                    float kpw = ktw + 20f, kph = 20f;
                    RectangleF kp = new RectangleF(rr.Right - 46f - 8f - kpw, rr.Y + (rr.Height - kph) / 2f, kpw, kph);
                    Ui.FillRound(g, t.A(kc, 22), kp, kph / 2f);
                    Ui.DrawRound(g, t.A(kc, 62), kp, kph / 2f, 1f);
                    Ui.TextC(g, kl, kf, Ui.Mix(kc, Color.White, 0.22f), kp.X, kp.Y, kp.Width, kp.Height);

                    RectangleF xr = RemoveRect(rr);
                    if (hov && _hoverRemove) Ui.FillRound(g, t.A(t.Danger, 42), xr, 8f);
                    Ui.Icon(g, "\uE74D", 12f, hov && _hoverRemove ? Ui.Lighten(t.Danger, 0.16f) : t.TextMuted, xr.X + xr.Width / 2f, xr.Y + xr.Height / 2f);
                    if (!hov) Ui.Icon(g, "\uE76C", 9f, t.TextMuted, rr.Right - 22f, rr.Y + rr.Height / 2f);
                }
            }
            g.Restore(st);

            if (MaxScroll > 0)
            {
                RectangleF tr = BarTrack;
                Ui.FillRound(g, Color.FromArgb(22, 255, 255, 255), tr, BarW / 2f);
                Ui.FillRound(g, t.A(t.Accent, _dragBar || Hover ? 230 : 150), BarThumb, BarW / 2f);
            }
        }
    }

    /// <summary>Модальное окно с подробностями мода и списком версий для установки.</summary>
    public class ModDetailOverlay : Widget
    {
        public ModHit Hit;
        public string Kind = "mod"; // mod | resourcepack | shader
        public List<ModVersion> Versions = new List<ModVersion>();
        public bool LoadingVersions = true;
        public string ErrorText = "";
        public string TargetText = "";
        public bool HasTargetVersion = true;
        public bool Installing, InstallDone;
        public string InstallStatus = "", InstallSub = "", InstallError = "";
        public string InstalledVersionId = "";
        public Action OnClose;
        public Action<ModVersion> OnInstall;
        public Action OnCancel;
        public Action OnRetry;
        public Action OnOpenSite;

        private int _hoverRow = -1, _hoverBtn = -1; // 0 — закрыть, 1 — установить (ряд), 2 — отмена, 3 — открыть сайт, 4 — повторить
        private float _scroll, _scrollTarget;
        private bool _dragBar;
        private float _dragStartY, _dragStartScroll;
        private const float RowH = 58f, ListH = 236f, ListY = 210f, PanelW = 720f, PanelH = 528f;

        public override Cursor Cursor { get { return Cursors.Hand; } }

        public RectangleF Panel { get { return new RectangleF((Ui.W - PanelW) / 2f, (Ui.H - PanelH) / 2f, PanelW, PanelH); } }
        private RectangleF ListRect { get { RectangleF p = Panel; return new RectangleF(p.X + 16f, p.Y + ListY, p.Width - 32f, ListH); } }
        private float MaxScroll { get { return Math.Max(0f, Versions.Count * RowH - ListH); } }

        private RectangleF CloseRect { get { RectangleF p = Panel; return new RectangleF(p.Right - 46f, p.Y + 16f, 30f, 30f); } }
        private RectangleF FooterBtnRect
        {
            get
            {
                RectangleF p = Panel;
                if (Installing) return new RectangleF(p.Right - 26f - 116f, p.Y + 470f, 116f, 38f);
                return new RectangleF(p.Right - 26f - 176f, p.Y + 470f, 176f, 38f);
            }
        }
        private RectangleF RetryRect
        {
            get { RectangleF l = ListRect; return new RectangleF(l.X + l.Width / 2f - 70f, l.Y + l.Height - 54f, 140f, 32f); }
        }
        private RectangleF RowRect(int i)
        {
            RectangleF p = Panel;
            float y = p.Y + ListY + i * RowH - _scroll;
            return new RectangleF(p.X + 24f, y + 2f, p.Width - 48f - 14f, RowH - 4f);
        }
        private static RectangleF RowBtnRect(RectangleF rr) { return new RectangleF(rr.Right - 112f, rr.Y + 12f, 104f, 30f); }

        public void ResetScroll() { _scroll = 0f; _scrollTarget = 0f; _hoverRow = -1; _hoverBtn = -1; _dragBar = false; }

        private int RowAt(PointF p)
        {
            RectangleF l = ListRect;
            if (!l.Contains(p)) return -1;
            if (p.X > l.Right - 10f && MaxScroll > 0) return -1;
            float y = p.Y - (l.Y + 2f) + _scroll;
            if (y < 0) return -1;
            int i = (int)(y / RowH);
            if (i < 0 || i >= Versions.Count) return -1;
            return i;
        }

        public override void Tick(double dt)
        {
            if (_scrollTarget > MaxScroll) _scrollTarget = MaxScroll;
            if (_scrollTarget < 0) _scrollTarget = 0;
            float d = _scrollTarget - _scroll;
            if (Math.Abs(d) > 0.3f) _scroll += d * Math.Min(1f, (float)(dt * 15.0));
            else _scroll = _scrollTarget;
        }

        public override void RefreshTheme() { Invalidate(); }
        public void Invalidate() { if (Host != null) Host.Invalidate(); }

        public override void MouseMove(PointF p)
        {
            _hoverRow = -1; _hoverBtn = -1;
            if (_dragBar)
            {
                RectangleF l = ListRect;
                float dy = p.Y - _dragStartY;
                float th = Math.Max(30f, l.Height * l.Height / Math.Max(1f, Versions.Count * RowH));
                float trackH = l.Height - th;
                if (trackH > 1f) _scrollTarget = _scroll = Math.Max(0f, Math.Min(MaxScroll, _dragStartScroll + dy / trackH * MaxScroll));
                return;
            }
            if (CloseRect.Contains(p)) { _hoverBtn = 0; return; }
            if (FooterBtnRect.Contains(p)) { _hoverBtn = Installing ? 2 : 3; return; }
            if (!LoadingVersions && !string.IsNullOrEmpty(ErrorText) && RetryRect.Contains(p)) { _hoverBtn = 4; return; }
            int i = RowAt(p);
            if (i >= 0)
            {
                _hoverRow = i;
                if (RowBtnRect(RowRect(i)).Contains(p)) _hoverBtn = 1;
            }
        }

        public override void Leave() { _hoverRow = -1; _hoverBtn = -1; _dragBar = false; Hover = false; }

        public override void MouseDown(PointF p)
        {
            if (!Panel.Contains(p)) { if (OnClose != null) OnClose(); return; }
            if (CloseRect.Contains(p)) { if (OnClose != null) OnClose(); return; }
            if (FooterBtnRect.Contains(p))
            {
                if (Installing) { if (OnCancel != null) OnCancel(); }
                else if (OnOpenSite != null) OnOpenSite();
                return;
            }
            if (!LoadingVersions && !string.IsNullOrEmpty(ErrorText))
            {
                if (RetryRect.Contains(p)) { if (OnRetry != null) OnRetry(); }
                return;
            }
            RectangleF l = ListRect;
            if (!l.Contains(p)) return;
            // клик по полосе прокрутки
            if (p.X > l.Right - 12f && MaxScroll > 0)
            {
                float th = Math.Max(30f, l.Height * l.Height / Math.Max(1f, Versions.Count * RowH));
                float thumbY = l.Y + 3f + (l.Height - 6f - th) * (_scroll / MaxScroll);
                if (p.Y >= thumbY && p.Y <= thumbY + th) { _dragBar = true; _dragStartY = p.Y; _dragStartScroll = _scroll; }
                else
                {
                    float frac = (p.Y - l.Y) / Math.Max(1f, l.Height);
                    _scrollTarget = Math.Max(0f, Math.Min(MaxScroll, frac * Versions.Count * RowH - l.Height / 2f));
                    _dragBar = true; _dragStartY = p.Y; _dragStartScroll = _scrollTarget;
                    _scroll = _scrollTarget;
                }
                _hoverBtn = -1;
                return;
            }
            int i = RowAt(p);
            if (i >= 0 && i < Versions.Count)
            {
                ModVersion v = Versions[i];
                if (!Installing && RowBtnRect(RowRect(i)).Contains(p) && v.Id != InstalledVersionId)
                {
                    if (OnInstall != null) OnInstall(v);
                }
            }
        }

        public override void MouseUp(PointF p) { _dragBar = false; }

        public override void MouseWheel(int delta)
        {
            if (MaxScroll <= 0) return;
            _scrollTarget = Math.Max(0f, Math.Min(MaxScroll, _scrollTarget - delta / 120f * RowH * 1.6f));
        }

        private void DrawPillButton(Graphics g, RectangleF r, string text, bool primary, bool hover, bool enabled, bool pulse, Theme t)
        {
            float rad = r.Height / 2f;
            if (primary && enabled)
            {
                Color c1 = Ui.Lighten(Ui.Mix(t.Accent, Color.White, hover ? 0.14f : 0f), 0.04f);
                Color c2 = Ui.Lighten(Ui.Mix(t.Accent2, Color.White, hover ? 0.10f : 0.0f), 0.02f);
                using (LinearGradientBrush b = new LinearGradientBrush(Ui.Inflate(r, 1f), c1, c2, 0f)) Ui.FillRound(g, b, r, rad);
                Ui.DrawRound(g, Color.FromArgb(70, 255, 255, 255), Ui.Inflate(r, -0.5f), rad, 1f);
                Ui.TextC(g, text, Ui.Semi(11.5f), t.OnAccent, r.X, r.Y, r.Width, r.Height);
            }
            else
            {
                int bgA = !enabled ? 12 : (hover ? 34 : 20);
                Ui.FillRound(g, Color.FromArgb(bgA, 255, 255, 255), r, rad);
                Ui.DrawRound(g, Color.FromArgb(!enabled ? 16 : (hover ? 54 : 34), 255, 255, 255), r, rad, 1f);
                Ui.TextC(g, text, Ui.F(11.5f), enabled ? (hover ? t.Text : t.Text2) : t.TextMuted, r.X, r.Y, r.Width, r.Height);
            }
        }

        public override void Paint(Graphics g, Theme t)
        {
            // затемнение фона
            using (SolidBrush scrim = new SolidBrush(Color.FromArgb(168, 3, 5, 8))) g.FillRectangle(scrim, 0f, 0f, Ui.W, Ui.H);
            RectangleF p = Panel;
            Ui.Shadow(g, p, 22f, 26f, 130, 10f);
            Ui.FillRound(g, t.PopupBg, p, 20f);
            Ui.DrawRound(g, Color.FromArgb(52, 255, 255, 255), p, 20f, 1f);
            if (Hit == null) return;

            // ---------- Шапка ----------
            RectangleF ir = new RectangleF(p.X + 26f, p.Y + 24f, 76f, 76f);
            Bitmap icon = RemoteIcons.Get(Hit.IconUrl);
            if (icon != null)
            {
                Images.DrawCover(g, icon, ir, 17f);
                Ui.DrawRound(g, Color.FromArgb(40, 255, 255, 255), ir, 17f, 1f);
            }
            else
            {
                using (LinearGradientBrush b = new LinearGradientBrush(Ui.Inflate(ir, 1f), Ui.Mix(t.Accent, Color.White, 0.05f), Ui.Mix(t.Accent2, t.Accent, 0.35f), 45f))
                    Ui.FillRound(g, b, ir, 17f);
                string letter = !string.IsNullOrEmpty(Hit.Title) ? Hit.Title.Substring(0, 1).ToUpperInvariant() : "?";
                Ui.TextC(g, letter, Ui.Semi(30f), t.OnAccent, ir.X, ir.Y, ir.Width, ir.Height);
            }

            float hx = p.X + 118f, hw = p.Width - 118f - 62f;
            Ui.Text(g, Hit.Title, Ui.Semi(20f), t.Text, hx, p.Y + 20f, hw, 28f);
            string sub = "автор: " + (string.IsNullOrEmpty(Hit.Author) ? "не указан" : Hit.Author);
            if (!string.IsNullOrEmpty(Hit.License)) sub += "  •  лицензия: " + Hit.License;
            Ui.Text(g, sub, Ui.F(11.5f), t.Text2, hx, p.Y + 51f, hw, 17f);
            string stats = (FormatCountStatic(Hit.Downloads) + " загрузок");
            if (Hit.UpdatedUtc > DateTime.MinValue) stats += "  •  обновлён " + Util.FormatDate(Hit.UpdatedUtc);
            if (Hit.Categories != null && Hit.Categories.Count > 0) stats += "  •  " + string.Join(", ", Hit.Categories.ToArray());
            Ui.Text(g, stats, Ui.F(10.6f), t.TextMuted, hx, p.Y + 71f, hw, 16f);

            // кнопка закрытия
            RectangleF cr = CloseRect;
            if (_hoverBtn == 0) Ui.FillRound(g, Color.FromArgb(30, 255, 255, 255), cr, 8f);
            Ui.Icon(g, "\uE711", 10f, _hoverBtn == 0 ? t.Text : t.Text2, cr.X + cr.Width / 2f, cr.Y + cr.Height / 2f);

            // описание
            if (!string.IsNullOrEmpty(Hit.Description))
                Ui.Text(g, Hit.Description, Ui.F(12f), t.Text2, p.X + 26f, p.Y + 112f, p.Width - 52f, 54f, StringAlignment.Near, StringAlignment.Near);

            // ---------- Заголовок списка версий ----------
            PaintDivider(g, p.X + 26f, p.Right - 26f, p.Y + 176f, t);
            Ui.TextSpaced(g, "ВЕРСИИ", Ui.Semi(8.8f), t.TextMuted, p.X + 26f, p.Y + 186f, 1.6f, StringAlignment.Near);
            string vi;
            if (LoadingVersions) vi = "загрузка…";
            else if (!string.IsNullOrEmpty(ErrorText)) vi = "ошибка загрузки";
            else vi = Versions.Count + " " + Plural(Versions.Count, "версия", "версии", "версий") + "  •  " + TargetText;
            Ui.TextR(g, vi, Ui.F(10.8f), t.TextMuted, p.X + 200f, p.Y + 184f, p.Width - 226f, 18f);

            // ---------- Список версий ----------
            RectangleF lr = ListRect;
            GraphicsState st = g.Save();
            using (GraphicsPath cp = Ui.Round(Ui.Inflate(lr, 2f), 12f)) g.SetClip(cp, CombineMode.Intersect);
            if (LoadingVersions)
            {
                double ph = DateTime.UtcNow.Ticks / 10000000.0 * 260.0;
                Ui.Spinner(g, lr.X + lr.Width / 2f, lr.Y + lr.Height / 2f - 14f, 13f, t.Accent, ph);
                Ui.TextC(g, "Загрузка версий…", Ui.F(12f), t.Text2, lr.X, lr.Y + lr.Height / 2f + 12f, lr.Width, 20f);
            }
            else if (!string.IsNullOrEmpty(ErrorText))
            {
                float cx = lr.X + lr.Width / 2f;
                Ui.Icon(g, "\uE7BA", 22f, t.Danger, cx, lr.Y + 48f);
                Ui.TextC(g, "Не удалось загрузить версии", Ui.Semi(13.5f), t.Text, lr.X, lr.Y + 72f, lr.Width, 22f);
                Ui.TextC(g, ErrorText, Ui.F(11f), Ui.Mix(t.Danger, t.Text2, 0.45f), lr.X + 50f, lr.Y + 96f, lr.Width - 100f, 34f);
                DrawPillButton(g, RetryRect, "Повторить", _hoverBtn == 4, _hoverBtn == 4, true, false, t);
            }
            else if (Versions.Count == 0)
            {
                float cx = lr.X + lr.Width / 2f;
                Ui.Icon(g, "\uE74C", 22f, t.TextMuted, cx, lr.Y + 62f);
                Ui.TextC(g, "Нет подходящих версий", Ui.Semi(13.5f), t.Text2, lr.X, lr.Y + 86f, lr.Width, 22f);
                string hint = HasTargetVersion ? ("Для " + TargetText + " " + KindOne() + " пока не опубликован") : "Выберите версию Minecraft на главной странице";
                Ui.TextC(g, hint, Ui.F(11f), t.TextMuted, lr.X, lr.Y + 110f, lr.Width, 18f);
                if (HasTargetVersion) Ui.TextC(g, "Попробуйте выбрать другую версию игры или зайти позже", Ui.F(11f), t.TextMuted, lr.X, lr.Y + 130f, lr.Width, 18f);
            }
            else
            {
                int first = Math.Max(0, (int)(_scroll / RowH) - 1);
                int last = Math.Min(Versions.Count - 1, (int)((_scroll + ListH) / RowH) + 1);
                for (int i = first; i <= last; i++)
                {
                    ModVersion v = Versions[i];
                    RectangleF rr = RowRect(i);
                    bool hov = i == _hoverRow && _hoverBtn != 1;
                    if (hov) Ui.FillRound(g, t.Hover, rr, 11f);
                    Ui.DrawRound(g, Color.FromArgb(hov ? 28 : 14, 255, 255, 255), rr, 11f, 1f);

                    float tx = rr.X + 12f, tw = 314f;
                    Ui.Text(g, string.IsNullOrEmpty(v.Name) ? v.VersionNumber : v.Name, Ui.Semi(13.2f), hov ? Color.White : t.Text, tx, rr.Y + 7f, tw, 20f);
                    ModFile pf = v.PrimaryFile;
                    string fname = pf != null ? pf.Filename : "";
                    Ui.Text(g, fname, Ui.F(10.3f), t.TextMuted, tx, rr.Y + 28f, tw, 16f);

                    int req = 0;
                    for (int k = 0; k < v.Dependencies.Count; k++)
                        if (string.Equals(v.Dependencies[k].DependencyType, "required", StringComparison.OrdinalIgnoreCase)) req++;
                    if (req > 0)
                    {
                        RectangleF dp = new RectangleF(rr.X + 332f, rr.Y + (rr.Height - 20f) / 2f, 92f, 20f);
                        Ui.FillRound(g, t.A(t.Accent, 24), dp, 10f);
                        Ui.DrawRound(g, t.A(t.Accent, 62), dp, 10f, 1f);
                        Ui.TextC(g, req + " " + Plural(req, "зависимость", "зависимости", "зависимостей"), Ui.F(9.2f), Ui.Mix(t.Accent, Color.White, 0.25f), dp.X - 2f, dp.Y, dp.Width + 4f, dp.Height);
                    }

                    if (v.PublishedUtc > DateTime.MinValue)
                        Ui.TextR(g, Util.FormatDate(v.PublishedUtc), Ui.F(10f), t.TextMuted, rr.Right - 112f - 118f, rr.Y + 12f, 112f, 30f);

                    RectangleF br = RowBtnRect(rr);
                    if (v.Id == InstalledVersionId)
                    {
                        Ui.FillRound(g, t.A(t.Success, 26), br, br.Height / 2f);
                        Ui.DrawRound(g, t.A(t.Success, 72), br, br.Height / 2f, 1f);
                        Ui.Icon(g, "\uE73E", 8f, t.Success, br.X + 18f, br.Y + br.Height / 2f);
                        Ui.Text(g, "Установлена", Ui.F(10.8f), Ui.Lighten(t.Success, 0.12f), br.X + 28f, br.Y, br.Width - 30f, br.Height);
                    }
                    else
                    {
                        bool btnHover = _hoverRow == i && _hoverBtn == 1;
                        DrawPillButton(g, br, Installing ? "Установка…" : "Установить", true, btnHover, !Installing, false, t);
                    }
                }
            }
            g.Restore(st);

            // полоса прокрутки списка версий
            if (!LoadingVersions && string.IsNullOrEmpty(ErrorText) && MaxScroll > 0)
            {
                RectangleF tr = new RectangleF(lr.Right - 7f, lr.Y + 3f, 5f, lr.Height - 6f);
                Ui.FillRound(g, Color.FromArgb(22, 255, 255, 255), tr, 2.5f);
                float th = Math.Max(30f, tr.Height * lr.Height / (Versions.Count * RowH));
                float ty = tr.Y + (tr.Height - th) * (_scroll / MaxScroll);
                Ui.FillRound(g, t.A(t.Accent, _dragBar || _hoverRow >= 0 ? 220 : 150), new RectangleF(tr.X, ty, tr.Width, th), 2.5f);
            }

            // ---------- Нижняя часть ----------
            PaintDivider(g, p.X + 26f, p.Right - 26f, p.Y + 458f, t);
            float fx = p.X + 26f, fy = p.Y + 467f, fw = p.Width - 52f - 190f;
            if (Installing)
            {
                double ph = DateTime.UtcNow.Ticks / 10000000.0 * 300.0;
                Ui.Spinner(g, fx + 9f, fy + 10f, 7f, t.Accent, ph);
                Ui.Text(g, InstallStatus.Length > 0 ? InstallStatus : "Установка…", Ui.Semi(12.3f), t.Text, fx + 24f, fy + 1f, fw - 24f, 18f);
                Ui.Text(g, InstallSub, Ui.F(10.5f), t.TextMuted, fx + 24f, fy + 20f, fw - 24f, 16f);
                RectangleF cb = FooterBtnRect;
                DrawPillButton(g, cb, "Отмена", false, _hoverBtn == 2, true, false, t);
            }
            else if (!string.IsNullOrEmpty(InstallError))
            {
                Ui.Icon(g, "\uE7BA", 11f, t.Danger, fx + 8f, fy + 10f);
                Ui.Text(g, "Не удалось установить", Ui.Semi(12.3f), Ui.Lighten(t.Danger, 0.08f), fx + 20f, fy + 1f, fw - 20f, 18f);
                Ui.Text(g, InstallError, Ui.F(10.5f), Ui.Mix(t.Danger, t.Text2, 0.45f), fx, fy + 20f, fw, 34f, StringAlignment.Near, StringAlignment.Near);
                RectangleF sb = FooterBtnRect;
                DrawPillButton(g, sb, "Открыть на Modrinth", false, _hoverBtn == 3, true, false, t);
            }
            else if (InstallDone)
            {
                Ui.Icon(g, "\uE73E", 10f, t.Success, fx + 8f, fy + 10f);
                Ui.Text(g, "Готово!", Ui.Semi(12.3f), Ui.Lighten(t.Success, 0.1f), fx + 20f, fy + 1f, fw - 20f, 18f);
                Ui.Text(g, InstallSub, Ui.F(10.5f), t.Text2, fx, fy + 20f, fw, 16f);
                RectangleF sb = FooterBtnRect;
                DrawPillButton(g, sb, "Открыть на Modrinth", false, _hoverBtn == 3, true, false, t);
            }
            else
            {
                string k = Modrinth.NormalizeKind(Kind);
                string folder = Modrinth.KindDirName(k);
                string ftrSub;
                if (k == "mod") ftrSub = "Зависимости скачиваются автоматически  •  файлы проверяются по SHA1";
                else if (k == "resourcepack") ftrSub = "Файл будет сохранён в папку resourcepacks  •  проверка SHA1";
                else ftrSub = "Файл будет сохранён в папку shaderpacks  •  проверка SHA1";
                Ui.Text(g, "Установка в папку " + folder, Ui.Semi(12.3f), t.Text2, fx, fy + 1f, fw, 18f);
                Ui.Text(g, ftrSub, Ui.F(10.5f), t.TextMuted, fx, fy + 20f, fw, 16f);
                RectangleF sb = FooterBtnRect;
                DrawPillButton(g, sb, "Открыть на Modrinth", false, _hoverBtn == 3, true, false, t);
            }
        }

        private string KindOne()
        {
            string k = Modrinth.NormalizeKind(Kind);
            if (k == "resourcepack") return "ресурспак";
            if (k == "shader") return "шейдер";
            return "мод";
        }

        // ---------- Локальные копии маленьких помощников (доступны без экземпляра формы) ----------
        private static string Plural(int n, string one, string few, string many)
        {
            int n10 = n % 10, n100 = n % 100;
            if (n10 == 1 && n100 != 11) return one;
            if (n10 >= 2 && n10 <= 4 && (n100 < 10 || n100 >= 20)) return few;
            return many;
        }

        private static string FormatCountStatic(long n)
        {
            CultureInfo ru = CultureInfo.GetCultureInfo("ru-RU");
            if (n >= 1000000000L) return (n / 1000000000.0).ToString("0.0", ru) + " млрд";
            if (n >= 1000000L) return (n / 1000000.0).ToString("0.0", ru) + " млн";
            if (n >= 1000L) return (n / 1000.0).ToString("0", ru) + " тыс.";
            return n.ToString(ru);
        }

        private static void PaintDivider(Graphics g, float x1, float x2, float y, Theme t)
        {
            using (Pen pen = new Pen(t.Divider, 1f)) g.DrawLine(pen, x1, y, x2, y);
        }
    }

    public partial class MainForm
    {
        private static readonly RectangleF CardMods = Ui.R(244, 156, 908, 480);
        private static readonly string[] ModSortKeys = new string[] { "relevance", "downloads", "updated", "newest" };
        private static readonly string[] ModSortTitles = new string[] { "По релевантности", "По загрузкам", "Недавно обновлённые", "Новые" };
        private static readonly string[] ModKindKeys = new string[] { "mod", "resourcepack", "shader" };
        private static readonly string[] ModKindTitles = new string[] { "Моды", "Ресурспаки", "Шейдеры" };
        private static readonly string[] ModKindSearchHints = new string[] { "Поиск модов: Sodium, Iris, Lithium…", "Поиск ресурспаков: Faithful, GUI…", "Поиск шейдеров: Complementary, BSL…" };

        private readonly List<ModHit> _modsHits = new List<ModHit>();
        private readonly List<ModInstallRecord> _modsInstalled = new List<ModInstallRecord>();
        private ModListView _modsList;
        private InstalledModsView _installedView;
        private TextInput _modsSearch;
        private DropdownWidget _modsSort;
        private Segmented _modsKindSeg;
        private Btn _btnModsInstalledChip, _btnModsFolder, _btnModsMore;
        private ModDetailOverlay _modDetail;
        private bool _modsBuilt, _modsShowInstalled;
        private bool _modsLoading, _modsLoadingMore;
        private string _modsError = "";
        private int _modsTotal, _modsSearchSeq;
        private string _modsQuery = "";
        private string _modsKind = "mod";
        private DateTime _modsDebounceAt = DateTime.MinValue;
        private string _modsTargetKey = "";
        private string _modsTargetVersion = "";
        private bool _modsTargetFabric = true;
        private bool _modsFirstSync = true;
        private CancellationTokenSource _modInstallCts;
        private bool _modInstallBusy;

        private static int ModKindIndex(string kind)
        {
            string k = Modrinth.NormalizeKind(kind);
            for (int i = 0; i < ModKindKeys.Length; i++) if (ModKindKeys[i] == k) return i;
            return 0;
        }

        private static string ModKindOne(string kind)
        {
            string k = Modrinth.NormalizeKind(kind);
            if (k == "resourcepack") return "ресурспак";
            if (k == "shader") return "шейдер";
            return "мод";
        }

        private static string ModKindOneGen(string kind)
        {
            string k = Modrinth.NormalizeKind(kind);
            if (k == "resourcepack") return "ресурспака";
            if (k == "shader") return "шейдера";
            return "мода";
        }

        private static string ModKindCap(string kind)
        {
            string one = ModKindOne(kind);
            return char.ToUpperInvariant(one[0]) + one.Substring(1);
        }

        private string ModKindPlural(int n)
        {
            string k = Modrinth.NormalizeKind(_modsKind);
            if (k == "resourcepack") return n + " " + Plural(n, "ресурспак", "ресурспака", "ресурспаков");
            if (k == "shader") return n + " " + Plural(n, "шейдер", "шейдера", "шейдеров");
            return n + " " + Plural(n, "мод", "мода", "модов");
        }

        private string InstalledSummary()
        {
            int m = 0, r = 0, s = 0;
            for (int i = 0; i < _modsInstalled.Count; i++)
            {
                string k = Modrinth.NormalizeKind(_modsInstalled[i].Kind);
                if (k == "resourcepack") r++;
                else if (k == "shader") s++;
                else m++;
            }
            List<string> parts = new List<string>();
            if (m > 0) parts.Add(m + " " + Plural(m, "мод", "мода", "модов"));
            if (r > 0) parts.Add(r + " " + Plural(r, "ресурспак", "ресурспака", "ресурспаков"));
            if (s > 0) parts.Add(s + " " + Plural(s, "шейдер", "шейдера", "шейдеров"));
            if (parts.Count == 0) return "пусто";
            return string.Join("  •  ", parts.ToArray()) + "  •  установлены через лаунчер";
        }

        // ================== Инициализация ==================
        private void InitMods()
        {
            _modsHits.Clear();
            _modsInstalled.Clear();
            _modsTargetKey = "";
            _modsFirstSync = true;
        }

        private void OnRemoteIconsChanged()
        {
            PostToUi(delegate
            {
                if (IsDisposed || Disposing) return;
                if (_modDetail != null) _modDetail.Invalidate();
                Invalidate();
            });
        }

        private string ModTargetText()
        {
            string k = Modrinth.NormalizeKind(_modsKind);
            string ver = string.IsNullOrEmpty(_modsTargetVersion) ? "версия не выбрана" : ("Minecraft " + _modsTargetVersion);
            if (k == "mod") return ver + "  •  Fabric";
            if (k == "shader") return ver + "  •  Iris";
            return ver;
        }

        private static string FormatModCount(long n)
        {
            CultureInfo ru = CultureInfo.GetCultureInfo("ru-RU");
            if (n >= 1000000000L) return (n / 1000000000.0).ToString("0.0", ru) + " млрд";
            if (n >= 1000000L) return (n / 1000000.0).ToString("0.0", ru) + " млн";
            if (n >= 1000L) return (n / 1000.0).ToString("0", ru) + " тыс.";
            return n.ToString(ru);
        }

        // ================== Построение страницы ==================
        private void BuildModsPage(List<Widget> list)
        {
            _modsBuilt = true;

            _modsKindSeg = new Segmented();
            _modsKindSeg.Bounds = Ui.R(852, 26, 300, 38);
            _modsKindSeg.Items = new string[] { "Моды", "Ресурспаки", "Шейдеры" };
            _modsKindSeg.SelectedIndex = ModKindIndex(_modsKind);
            _modsKindSeg.OnChange = delegate(int idx) { OnModsKindChanged(idx); };
            list.Add(_modsKindSeg);

            _modsSearch = new TextInput();
            _modsSearch.Bounds = Ui.R(244, 110, 356, 34);
            _modsSearch.Placeholder = ModKindSearchHints[ModKindIndex(_modsKind)];
            _modsSearch.Glyph = "search"; _modsSearch.IconSize = 13.5f;
            _modsSearch.FontPx = 12.5f; _modsSearch.PadLeft = 12f;
            _modsSearch.OnChange = delegate(string s) { _modsDebounceAt = DateTime.UtcNow.AddMilliseconds(450); };
            _modsSearch.OnEnter = delegate { _modsDebounceAt = DateTime.MinValue; RunModsSearch(true); };
            list.Add(_modsSearch);

            _modsSort = new DropdownWidget();
            _modsSort.Bounds = Ui.R(608, 110, 172, 34);
            _modsSort.FontPx = 12f;
            _modsSort.SetItems(new List<string>(ModSortTitles), 0);
            _modsSort.OnChange = delegate(int idx) { RunModsSearch(true); };
            list.Add(_modsSort);

            _btnModsInstalledChip = new Btn();
            _btnModsInstalledChip.Kind = BtnKind.Chip; _btnModsInstalledChip.Pill = true; _btnModsInstalledChip.Text = "Установленные";
            _btnModsInstalledChip.FontPx = 12f; _btnModsInstalledChip.IconKind = BtnIconKind.Glyph; _btnModsInstalledChip.Glyph = "\uE73E"; _btnModsInstalledChip.GlyphSize = 10f;
            _btnModsInstalledChip.Bounds = Ui.R(832, 110, 138, 34);
            _btnModsInstalledChip.OnClick = delegate { _modsShowInstalled = !_modsShowInstalled; RefreshInstalledMods(); SyncModsWidgets(); Invalidate(); };
            list.Add(_btnModsInstalledChip);

            _btnModsFolder = new Btn();
            _btnModsFolder.Kind = BtnKind.Secondary; _btnModsFolder.Pill = true; _btnModsFolder.Text = "Папка mods";
            _btnModsFolder.FontPx = 12.5f; _btnModsFolder.IconKind = BtnIconKind.Glyph; _btnModsFolder.Glyph = "\uE8B7"; _btnModsFolder.GlyphSize = 12.5f;
            _btnModsFolder.Bounds = Ui.R(978, 110, 174, 34);
            _btnModsFolder.OnClick = delegate { OpenModsFolder(); };
            list.Add(_btnModsFolder);

            _modsList = new ModListView();
            _modsList.Bounds = Ui.R(252, 204, 892, 396);
            _modsList.Items = _modsHits;
            _modsList.ErrorText = _modsError;
            _modsList.InstalledCheck = delegate(string id) { return Modrinth.FindInstalled(_modsInstalled, id, _modsKind) != null; };
            _modsList.OnOpen = delegate(ModHit h) { OpenModDetail(h); };
            list.Add(_modsList);

            _installedView = new InstalledModsView();
            _installedView.Bounds = Ui.R(252, 204, 892, 396);
            _installedView.Items = _modsInstalled;
            _installedView.Visible = false;
            _installedView.OnRemove = delegate(ModInstallRecord r) { RemoveInstalledMod(r); };
            _installedView.OnOpenPage = delegate(ModInstallRecord r) { OpenInstalledModPage(r); };
            list.Add(_installedView);

            _btnModsMore = new Btn();
            _btnModsMore.Kind = BtnKind.Secondary; _btnModsMore.Pill = true; _btnModsMore.Text = "Показать ещё";
            _btnModsMore.FontPx = 11.5f;
            _btnModsMore.Bounds = Ui.R(1010, 604, 134, 30);
            _btnModsMore.OnClick = delegate { if (!_modsLoading) RunModsSearch(false); };
            list.Add(_btnModsMore);

            BuildPackButtons(list);
        }

        // ================== Синхронизация ==================
        private void OnModsKindChanged(int idx)
        {
            if (idx < 0 || idx >= ModKindKeys.Length) return;
            string k = ModKindKeys[idx];
            if (k == _modsKind) return;
            _modsKind = k;
            _modsShowInstalled = false;
            if (_modsSearch != null) _modsSearch.Placeholder = ModKindSearchHints[idx];
            _modsHits.Clear();
            _modsTotal = 0;
            _modsError = "";
            _modsQuery = "\u0001";
            if (_modsList != null) _modsList.ScrollToTop();
            RefreshInstalledMods();
            SyncModsWidgets();
            LogStore.Add("Каталог Modrinth: " + ModKindTitles[idx]);
            RunModsSearch(true);
            Invalidate();
        }

        private void SyncModsPage()
        {
            if (!_modsBuilt || _modsList == null) return;
            RefreshInstalledMods();
            string ver = _s.SelectedVersion ?? "";
            bool fab = _s.FabricEnabled;
            string key = ver + "|" + (fab ? "1" : "0") + "|" + _modsKind;
            if (_modsFirstSync || key != _modsTargetKey)
            {
                _modsFirstSync = false;
                _modsTargetKey = key;
                _modsTargetVersion = ver;
                _modsTargetFabric = fab;
                _modsQuery = "\u0001"; // заставит выполнить поиск даже при пустом запросе
                RunModsSearch(true);
            }
            SyncModsWidgets();
            Invalidate();
        }

        private void RefreshInstalledMods()
        {
            List<ModInstallRecord> fresh = Modrinth.LoadInstalled();
            if (Modrinth.PruneMissing(fresh, _s)) Modrinth.SaveInstalled(fresh);
            _modsInstalled.Clear();
            _modsInstalled.AddRange(fresh);
            if (_installedView != null) _installedView.RefreshList();
            SyncModsWidgets();
        }

        private void SyncModsWidgets()
        {
            if (_modsList == null) return;
            int kindIdx = ModKindIndex(_modsKind);
            string kindKey = Modrinth.NormalizeKind(_modsKind);
            string one = ModKindOne(kindKey);
            if (_modsKindSeg != null) _modsKindSeg.SelectedIndex = kindIdx;
            _modsList.Visible = !_modsShowInstalled;
            if (_installedView != null)
            {
                _installedView.Visible = _modsShowInstalled;
                _installedView.EmptyTitle = "Установленных " + ModKindPluralAll(kindKey) + " пока нет";
                _installedView.EmptyHint = kindKey == "mod"
                    ? "Найдите мод в каталоге и нажмите «Установить» — обязательные зависимости скачаются автоматически"
                    : (kindKey == "resourcepack"
                        ? "Найдите ресурспак в каталоге и нажмите «Установить» — файл попадёт в папку resourcepacks"
                        : "Найдите шейдер в каталоге и нажмите «Установить» — файл попадёт в папку shaderpacks");
            }
            _modsList.Loading = _modsLoading && _modsHits.Count == 0;
            _modsList.ErrorText = _modsError;
            _modsList.LoadingText = "Загрузка " + (kindKey == "resourcepack" ? "ресурспаков" : (kindKey == "shader" ? "шейдеров" : "модов")) + "…";
            if (kindKey == "resourcepack")
            {
                _modsList.EmptyTitle = "Ресурспаки не найдены";
                _modsList.EmptyHint = "Попробуйте изменить запрос или выбрать другую версию игры";
            }
            else if (kindKey == "shader")
            {
                _modsList.EmptyTitle = "Шейдеры не найдены";
                _modsList.EmptyHint = "Попробуйте изменить запрос или выбрать другую версию игры";
            }
            else
            {
                _modsList.EmptyTitle = "Ничего не найдено";
                _modsList.EmptyHint = "Попробуйте изменить запрос или выбрать другую версию игры";
            }
            _modsList.ClampScroll();
            if (_btnModsInstalledChip != null) _btnModsInstalledChip.Selected = _modsShowInstalled;
            if (_btnModsFolder != null)
            {
                _btnModsFolder.Text = "Папка " + Modrinth.KindDirName(kindKey);
                _btnModsFolder.IconKind = BtnIconKind.Glyph; _btnModsFolder.Glyph = "\uE8B7"; _btnModsFolder.GlyphSize = 12.5f;
            }
            if (_btnModsMore != null)
            {
                bool show = !_modsShowInstalled && _modsHits.Count > 0 && (_modsLoadingMore || _modsHits.Count < _modsTotal);
                _btnModsMore.Visible = show;
                _btnModsMore.Enabled = !_modsLoading;
                _btnModsMore.Spinner = _modsLoadingMore;
                _btnModsMore.IconKind = _modsLoadingMore ? BtnIconKind.None : BtnIconKind.Glyph;
                _btnModsMore.Glyph = "\uE896"; _btnModsMore.GlyphSize = 11.5f;
                _btnModsMore.Text = _modsLoadingMore ? "Загрузка…" : "Показать ещё";
            }
        }

        private static string ModKindPluralAll(string kind)
        {
            string k = Modrinth.NormalizeKind(kind);
            if (k == "resourcepack") return "ресурспаков";
            if (k == "shader") return "шейдеров";
            return "модов";
        }

        private void OnTimerMods()
        {
            if (_page != NavPage.Mods || !_modsBuilt || _modsSearch == null) return;
            if (_modsDebounceAt == DateTime.MinValue || DateTime.UtcNow < _modsDebounceAt) return;
            _modsDebounceAt = DateTime.MinValue;
            string q = (_modsSearch.Text ?? "").Trim();
            if (q != _modsQuery) RunModsSearch(true);
        }

        private async void RunModsSearch(bool reset)
        {
            if (!_modsBuilt) return;
            if (_modsLoading && !reset) return;
            int seq = ++_modsSearchSeq;
            string query = (_modsSearch != null ? _modsSearch.Text : "").Trim();
            int sortIdx = _modsSort != null ? _modsSort.SelectedIndex : 0;
            if (sortIdx < 0 || sortIdx >= ModSortKeys.Length) sortIdx = 0;
            string sort = ModSortKeys[sortIdx];
            string ver = _modsTargetVersion ?? "";
            _modsQuery = query;
            _modsLoading = true;
            _modsLoadingMore = !reset && _modsHits.Count > 0;
            _modsError = "";
            if (reset)
            {
                _modsHits.Clear();
                _modsTotal = 0;
                if (_modsList != null) _modsList.ScrollToTop();
            }
            SyncModsWidgets();
            Invalidate();
            try
            {
                ModSearchResult res = await Modrinth.SearchKindAsync(query, ver, _modsKind, sort, reset ? 0 : _modsHits.Count, 20, CancellationToken.None);
                if (seq != _modsSearchSeq) return;
                if (reset) _modsHits.Clear();
                _modsHits.AddRange(res.Hits);
                _modsTotal = res.TotalHits;
                _modsError = "";
            }
            catch (Exception ex)
            {
                if (seq != _modsSearchSeq) return;
                _modsError = ex.Message;
                LogStore.Add("Ошибка поиска модов: " + ex.Message, LogKind.Warn);
            }
            _modsLoading = false;
            _modsLoadingMore = false;
            if (!IsDisposed && !Disposing)
            {
                SyncModsWidgets();
                Invalidate();
            }
        }

        // ================== Действия ==================
        private void OpenModsFolder()
        {
            string kind = Modrinth.NormalizeKind(_modsKind);
            string dir = Modrinth.KindDir(_s, kind);
            Util.EnsureDir(dir);
            Util.OpenFolder(dir);
            Flash("Папка " + Modrinth.KindDirName(kind) + " открыта", dir, false);
        }

        private void OpenModSite(string slug, string projectId, string kind)
        {
            string tail = !string.IsNullOrEmpty(slug) ? slug : projectId;
            if (string.IsNullOrEmpty(tail)) return;
            string url = Modrinth.ProjectUrl(kind, tail);
            try { if (!string.IsNullOrEmpty(url)) Util.OpenUrl(url); } catch { }
            string section = Modrinth.KindSitePath(kind);
            Flash("Страница " + ModKindOneGen(kind) + " открыта в браузере", "modrinth.com/" + section + "/" + tail, false);
        }

        private void OpenInstalledModPage(ModInstallRecord rec)
        {
            if (rec == null) return;
            if (string.IsNullOrEmpty(rec.Slug) && string.IsNullOrEmpty(rec.ProjectId))
            {
                Flash("Ссылка недоступна", "У этой записи нет идентификатора Modrinth", true);
                return;
            }
            OpenModSite(rec.Slug, rec.ProjectId, rec.Kind);
        }

        private void RemoveInstalledMod(ModInstallRecord rec)
        {
            if (rec == null) return;
            string kind = Modrinth.NormalizeKind(rec.Kind);
            string one = ModKindOne(kind);
            string folder = Modrinth.KindDirName(kind);
            bool ok = MsgDialog.Show(this, "Удалить " + one + "?",
                "Файл «" + rec.FileName + "» будет удалён из папки " + folder + ".\n\nЗависимости, установленные вместе с ним, останутся в списке — их можно удалить вручную.",
                MsgKind.Question, true, "Удалить");
            if (!ok) return;
            string path = Path.Combine(Modrinth.KindDir(_s, kind), rec.FileName);
            try
            {
                if (File.Exists(path)) File.Delete(path);
            }
            catch (Exception ex)
            {
                Flash("Не удалось удалить файл", ex.Message, true);
                return;
            }
            _modsInstalled.Remove(rec);
            Modrinth.SaveInstalled(_modsInstalled);
            LogStore.Add("Удалён " + one + " «" + rec.Title + "» (" + rec.FileName + ").");
            RefreshInstalledMods();
            Flash(ModKindCap(kind) + " удалён", rec.Title + "  •  файл удалён из папки " + folder, false);
            Invalidate();
        }

        // ================== Окно подробностей ==================
        private void UpdateModDetailInstalled(ModDetailOverlay ov)
        {
            if (ov == null || ov.Hit == null) return;
            ModInstallRecord rec = Modrinth.FindInstalled(_modsInstalled, ov.Hit.ProjectId, ov.Kind);
            ov.InstalledVersionId = rec != null ? rec.VersionId : "";
        }

        private void CloseModsOverlay()
        {
            if (_modDetail == null) return;
            if (_modDetail.Installing) return;
            _modDetail = null;
            if (Overlay != null) CloseOverlay();
        }

        private void OpenModDetail(ModHit hit)
        {
            if (hit == null) return;
            if (_modDetail != null && _modDetail.Installing) return;
            CloseOverlay();
            ModDetailOverlay ov = new ModDetailOverlay();
            ov.Bounds = Ui.R(0, 0, Ui.W, Ui.H);
            ov.Hit = hit;
            ov.Kind = Modrinth.NormalizeKind(_modsKind);
            ov.TargetText = ModTargetText();
            ov.HasTargetVersion = !string.IsNullOrEmpty(_modsTargetVersion);
            ov.OnClose = delegate { CloseModsOverlay(); };
            ov.OnInstall = delegate(ModVersion v) { InstallModFromOverlay(v); };
            ov.OnCancel = delegate { CancelModInstall(); };
            ov.OnRetry = delegate { LoadModVersionsAsync(ov); };
            ov.OnOpenSite = delegate { OpenModSite(hit.Slug, hit.ProjectId, ov.Kind); };
            _modDetail = ov;
            UpdateModDetailInstalled(ov);
            ShowOverlay(ov);
            LoadModVersionsAsync(ov);
        }

        private async void LoadModVersionsAsync(ModDetailOverlay ov)
        {
            if (ov == null) return;
            ov.LoadingVersions = true;
            ov.ErrorText = "";
            ov.Versions.Clear();
            ov.ResetScroll();
            ov.Invalidate();
            string ver = _modsTargetVersion ?? "";
            try
            {
                List<ModVersion> list = await Modrinth.GetVersionsKindAsync(ov.Hit.ProjectId, ver, ov.Kind, CancellationToken.None);
                if (_modDetail != ov || IsDisposed || Disposing) return;
                ov.Versions.Clear();
                ov.Versions.AddRange(list);
                ov.LoadingVersions = false;
                ov.ErrorText = "";
            }
            catch (Exception ex)
            {
                if (_modDetail != ov || IsDisposed || Disposing) return;
                ov.LoadingVersions = false;
                ov.ErrorText = ex.Message;
            }
            UpdateModDetailInstalled(ov);
            ov.Invalidate();
        }

        private void CancelModInstall()
        {
            if (_modInstallCts != null) { try { _modInstallCts.Cancel(); } catch { } }
        }

        private async void InstallModFromOverlay(ModVersion v)
        {
            if (_modDetail == null || v == null || _modInstallBusy) return;
            ModDetailOverlay ov = _modDetail;
            string kind = Modrinth.NormalizeKind(ov.Kind);
            string one = ModKindOne(kind);
            string oneGen = ModKindOneGen(kind);
            string kindCap = ModKindCap(kind);
            string folder = Modrinth.KindDirName(kind);
            string statusExtra = kind == "mod" ? "  •  Fabric" : (kind == "shader" ? "  •  Iris" : "");
            if (string.IsNullOrEmpty(_modsTargetVersion))
            {
                ov.InstallError = "Сначала выберите версию Minecraft на главной странице — " + one + " должен подходить к конкретной версии игры.";
                ov.InstallDone = false;
                ov.Invalidate();
                return;
            }
            string mc = _modsTargetVersion;
            _modInstallBusy = true;
            ov.Installing = true; ov.InstallDone = false; ov.InstallError = "";
            ov.InstallStatus = "Подготовка…"; ov.InstallSub = (kind == "mod" ? "Проверяем зависимости  •  " : "Проверяем файл  •  ") + "Minecraft " + mc + statusExtra;
            ov.Invalidate();
            _modInstallCts = new CancellationTokenSource();
            CancellationToken ct = _modInstallCts.Token;
            try
            {
                List<ModInstallRecord> added = await Modrinth.InstallKindAsync(v, ov.Hit, _s, mc, kind, ct, delegate(string st)
                {
                    PostToUi(delegate
                    {
                        if (_modDetail == ov) { ov.InstallStatus = st; ov.InstallSub = "Minecraft " + mc + statusExtra + "  •  проверка SHA1"; ov.Invalidate(); }
                    });
                });
                if (IsDisposed || Disposing) return;
                RefreshInstalledMods();
                int deps = Math.Max(0, added.Count - 1);
                string vname = string.IsNullOrEmpty(v.VersionNumber) ? v.Name : v.VersionNumber;
                ov.Installing = false;
                ov.InstallDone = true;
                ov.InstallError = "";
                ov.InstallStatus = "Готово!";
                ov.InstallSub = (deps > 0 ? ("Мод и зависимости (" + deps + ") установлены") : (kindCap + " установлен")) + "  •  " + Plural(added.Count, "файл", "файла", "файлов") + " в папке " + folder;
                ov.InstalledVersionId = v.Id;
                LogStore.Add("Установлен " + one + " «" + ov.Hit.Title + "» " + vname + " для Minecraft " + mc + (kind == "mod" ? " + Fabric" : (kind == "shader" ? " (Iris)" : "")) + (deps > 0 ? " (зависимостей: " + deps + ")" : "") + ".", LogKind.Ok);
                Flash(kindCap + " установлен", ov.Hit.Title + "  •  " + vname + (deps > 0 ? "  •  зависимостей: " + deps : ""), false);
            }
            catch (OperationCanceledException)
            {
                if (IsDisposed || Disposing) return;
                ov.Installing = false; ov.InstallDone = false; ov.InstallError = "";
                ov.InstallStatus = ""; ov.InstallSub = "";
                LogStore.Add("Установка " + oneGen + " «" + ov.Hit.Title + "» отменена пользователем.", LogKind.Warn);
                Flash("Установка отменена", ov.Hit.Title, false);
            }
            catch (Exception ex)
            {
                if (IsDisposed || Disposing) return;
                ov.Installing = false; ov.InstallDone = false;
                ov.InstallStatus = ""; ov.InstallSub = "";
                ov.InstallError = ex.Message;
                LogStore.Add("Не удалось установить " + one + " «" + ov.Hit.Title + "»: " + ex.Message, LogKind.Error);
                Flash("Не удалось установить " + one, ex.Message, true);
                RefreshInstalledMods();
            }
            finally
            {
                _modInstallBusy = false;
                if (_modInstallCts != null) { try { _modInstallCts.Dispose(); } catch { } _modInstallCts = null; }
                if (!IsDisposed && !Disposing)
                {
                    UpdateModDetailInstalled(ov);
                    if (_modDetail == ov) ov.Invalidate();
                    SyncModsWidgets();
                    Invalidate();
                }
            }
        }

        // ================== Отрисовка ==================
        private void PaintModsPage(Graphics g)
        {
            Theme t = T;
            string kind = Modrinth.NormalizeKind(_modsKind);
            Ui.Text(g, "Сборки", Ui.Semi(27f), t.Text, 244, 22, 560, 40);
            Ui.Text(g, "Своя сборка, импорт из других лаунчеров и каталог Modrinth", Ui.F(12.5f), t.Text2, 246, 72, 566, 20);

            PaintCard(g, CardMods);
            string cardTitle;
            if (_modsShowInstalled) cardTitle = kind == "resourcepack" ? "Установленные ресурспаки" : (kind == "shader" ? "Установленные шейдеры" : "Установленные моды");
            else cardTitle = kind == "resourcepack" ? "Каталог ресурспаков" : (kind == "shader" ? "Каталог шейдеров" : "Каталог модов");
            Ui.Text(g, cardTitle, Ui.Semi(15.5f), t.Text, 262, 168, 340, 22);

            string info = "";
            if (_modsShowInstalled)
            {
                info = InstalledSummary();
            }
            else if (!string.IsNullOrEmpty(_modsError) && _modsHits.Count == 0)
            {
                info = "ошибка соединения";
            }
            else if (_modsLoading && _modsHits.Count == 0)
            {
                info = "загрузка…";
            }
            else
            {
                info = ModKindPlural(_modsTotal);
                if (_modsHits.Count < _modsTotal) info += "  •  показано " + _modsHits.Count;
            }
            Ui.TextR(g, info, Ui.F(11.5f), t.TextMuted, 500, 169, 634, 20);

            PaintDivider(g, 262, 1134, 198);

            // нижняя строка карточки
            if (_modsShowInstalled)
            {
                string folder = Modrinth.KindDirName(kind);
                string dir = Modrinth.KindDir(_s, kind);
                Ui.Text(g, "Папка " + folder + ": " + dir, Ui.F(11f), t.TextMuted, 262, 606, 870, 26);
            }
            else
            {
                string left = "";
                Color leftC = t.TextMuted;
                bool hasError = !string.IsNullOrEmpty(_modsError) && _modsHits.Count == 0;
                if (_modsLoading) left = _modsLoadingMore ? "Загрузка следующей страницы…" : "Загрузка каталога…";
                else if (hasError) { left = "Ошибка: " + _modsError; leftC = Ui.Mix(t.Danger, t.Text2, 0.45f); }
                else if (_modsHits.Count > 0)
                {
                    if (kind == "mod" && !_modsTargetFabric)
                    {
                        left = "Fabric выключен — включите его на главной, иначе моды не загрузятся";
                        leftC = Ui.Mix(t.Warning, t.Text2, 0.15f);
                        Ui.Icon(g, "\uE7BA", 11f, t.Warning, 270f, 619f);
                        Ui.Text(g, left, Ui.F(11f), leftC, 286f, 606, 760, 26);
                        left = null;
                    }
                    else if (string.IsNullOrEmpty(_modsTargetVersion))
                    {
                        string what = kind == "resourcepack" ? "ресурспаки" : (kind == "shader" ? "шейдеры" : "моды");
                        left = "Версия игры не выбрана — показаны " + what + " для всех версий";
                        leftC = Ui.Mix(t.Warning, t.Text2, 0.15f);
                        Ui.Icon(g, "\uE7BA", 11f, t.Warning, 270f, 619f);
                        Ui.Text(g, left, Ui.F(11f), leftC, 286f, 606, 760, 26);
                        left = null;
                    }
                    else if (kind == "resourcepack")
                    {
                        left = "Источник: Modrinth API  •  файлы проверяются по SHA1  •  установка в папку resourcepacks";
                    }
                    else if (kind == "shader")
                    {
                        left = "Источник: Modrinth API  •  шейдеры для Iris  •  установка в папку shaderpacks";
                    }
                    else
                    {
                        left = "Источник: Modrinth API  •  файлы проверяются по SHA1  •  зависимости устанавливаются автоматически";
                    }
                }
                if (left != null) Ui.Text(g, left, Ui.F(11f), leftC, 262, 606, 860, 26);
            }
        }
    }
}
