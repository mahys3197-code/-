using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using ZebroY.Core;

namespace ZebroY.Ui
{
    public enum NavPage { Main = 0, Music = 1, Friends = 2, Mods = 3, Settings = 4, Logs = 5 }
    public enum RunState { Idle, Busy, Running }

    /// <summary>Главное окно лаунчера (ядро: окно, сайдбар, нижняя панель, запуск). Страницы — в отдельных partial-файлах.</summary>
    public partial class MainForm : ZForm
    {
        public const int PageCount = 6;

        private readonly Settings _s;
        private SceneRenderer _scene;
        private System.Windows.Forms.Timer _timer;
        private readonly DateTime _start = DateTime.UtcNow;
        private DateTime _lastTick = DateTime.UtcNow;
        private NavPage _page = NavPage.Main;
        private bool _pageShown;
        private readonly List<Widget>[] _pageWidgets = MakePageLists();
        private readonly bool[] _pageBuilt = new bool[PageCount];
        private readonly List<Widget> _persistent = new List<Widget>();
        private readonly Btn[] _nav = new Btn[PageCount + 1];
        private Btn _btnPlay, _btnStop;
        private HotZone _accountZone, _miniZone;
        private RunState _run = RunState.Idle;
        private readonly ProgressSink _sink = new ProgressSink();
        private CancellationTokenSource _cts;
        private GameProcess _game;
        private DateTime _gameStartUtc;
        private StreamWriter _gameLog;
        private string _gameLogPath = "";
        private string _gameVerId = "";
        private string _busySub = "";
        private float _progressShown;
        private string _flashTitle, _flashSub;
        private DateTime _flashUntil = DateTime.MinValue;
        private bool _flashError;
        private bool _settingsDirty;
        private DateTime _settingsDirtyAt;
        private int _lastSec = -1;
        private string _appliedAppearance = "";
        private string _sceneKey = "";

        private static List<Widget>[] MakePageLists()
        {
            List<Widget>[] arr = new List<Widget>[PageCount];
            for (int i = 0; i < PageCount; i++) arr[i] = new List<Widget>();
            return arr;
        }

        public MainForm() : this(NavPage.Main) { }

        public MainForm(NavPage startPage) : base(Ui.W, Ui.H)
        {
            _s = Settings.Current;
            Themes.Apply(_s.Theme, _s.AccentHex, _s.CardAlpha);
            Ui.GlowScale = Math.Max(0f, Math.Min(2f, _s.GlowIntensity / 100f));
            Text = Settings.AppName;
            Util.EnsureDir(Settings.DataDir);
            Util.EnsureDir(Settings.LogsDir);
            Util.EnsureDir(Settings.CacheDir);
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            EnableMinimize = true; EnableClose = true;
            SetupChrome();
            _scene = new SceneRenderer(T, Ui.W, Ui.H, _s.SceneStyle, _s.BgImage);
            _sceneKey = SceneKey();
            _appliedAppearance = AppearanceSignature();
            _scene.Animated = _s.SceneAnimated;
            _scene.GlowK = _s.GlowIntensity / 100f;
            _scene.DimPercent = _s.BgDim;
            BuildPersistent();
            ApplySidebarPrefs();
            PrepareLogs();
            InitMusic();
            InitFriends();
            InitMods();
            LogStore.Appended += OnLogAppended;
            LogStore.Cleared += OnLogsCleared;
            RemoteIcons.Changed += OnRemoteIconsChanged;
            _timer = new System.Windows.Forms.Timer();
            _timer.Interval = 33;
            _timer.Tick += OnTimerTick;
            _timer.Start();
            ShowPage(startPage);
            LoadManifestAsync(false);
            LogStore.Add("ZebroYLauncher " + Settings.Version + " запущен. Папка игры: " + _s.EffectiveGameDir);
        }

        public Settings SettingsRef { get { return _s; } }
        public Theme Th { get { return T; } }

        // ================== Постоянные элементы (сайдбар, нижняя панель) ==================
        private void BuildPersistent()
        {
            string[] glyphs = new string[] { "\uE80F", "\uE8D6", "\uE716", "\uE74C", "\uE713", "\uE8A5", "\uE8B7" };
            string[] texts = new string[] { "Главная", "Музыка", "Друзья", "Сборки", "Настройки", "Логи", "Папка игры" };
            for (int i = 0; i < texts.Length; i++)
            {
                Btn b = new Btn();
                b.Kind = BtnKind.Nav; b.IconKind = BtnIconKind.Glyph; b.Glyph = glyphs[i]; b.Text = texts[i]; b.FontPx = 13f;
                b.Bounds = Ui.R(14, 124 + i * 42, 196, 40);
                int idx = i;
                b.OnClick = delegate { OnNavClick(idx); };
                _nav[i] = b;
                _persistent.Add(b);
            }

            // мини-плеер в сайдбаре
            _miniZone = new HotZone();
            _miniZone.Bounds = Ui.R(14, 432, 196, 168);
            _miniZone.OnClick = delegate { ShowPage(NavPage.Music); };
            _persistent.Add(_miniZone);

            _miniPrev = new Btn();
            _miniPrev.Kind = BtnKind.Icon; _miniPrev.IconKind = BtnIconKind.Glyph; _miniPrev.Glyph = "\uE892"; _miniPrev.GlyphSize = 12.5f;
            _miniPrev.Bounds = Ui.R(52, 558, 30, 30);
            _miniPrev.OnClick = delegate { OnMusicPrev(); };
            _persistent.Add(_miniPrev);

            _miniPlay = new Btn();
            _miniPlay.Kind = BtnKind.Primary; _miniPlay.Pill = true; _miniPlay.Glow = false;
            _miniPlay.IconKind = BtnIconKind.Glyph; _miniPlay.Glyph = "\uE768"; _miniPlay.GlyphSize = 14f;
            _miniPlay.Bounds = Ui.R(95, 553, 40, 40);
            _miniPlay.OnClick = delegate { OnMusicPlayClick(); };
            _persistent.Add(_miniPlay);

            _miniNext = new Btn();
            _miniNext.Kind = BtnKind.Icon; _miniNext.IconKind = BtnIconKind.Glyph; _miniNext.Glyph = "\uE893"; _miniNext.GlyphSize = 12.5f;
            _miniNext.Bounds = Ui.R(148, 558, 30, 30);
            _miniNext.OnClick = delegate { OnMusicNext(); };
            _persistent.Add(_miniNext);

            _btnPlay = new Btn();
            _btnPlay.Kind = BtnKind.Primary; _btnPlay.Pill = true; _btnPlay.IconKind = BtnIconKind.Play; _btnPlay.Text = "ИГРАТЬ"; _btnPlay.FontPx = 17f;
            _btnPlay.Bounds = Ui.R(922, 654, 230, 60);
            _btnPlay.OnClick = delegate { OnPlayClick(); };
            _persistent.Add(_btnPlay);

            _btnStop = new Btn();
            _btnStop.Kind = BtnKind.Secondary; _btnStop.Pill = true; _btnStop.Text = "Остановить игру"; _btnStop.IconKind = BtnIconKind.Stop; _btnStop.FontPx = 12.5f;
            _btnStop.Bounds = Ui.R(766, 664, 150, 40);
            _btnStop.Visible = false;
            _btnStop.OnClick = delegate { OnStopClick(); };
            _persistent.Add(_btnStop);

            _accountZone = new HotZone();
            _accountZone.Bounds = Ui.R(14, 606, 196, 72);
            _accountZone.OnClick = delegate { ShowPage(NavPage.Main); };
            _persistent.Add(_accountZone);
        }

        private void OnNavClick(int i)
        {
            if (i == PageCount) { OpenGameFolder(); return; }
            ShowPage((NavPage)i);
        }

        public void OpenGameFolder()
        {
            Util.OpenFolder(_s.EffectiveGameDir);
            Flash("Папка игры открыта", _s.EffectiveGameDir, false);
        }

        // ================== Страницы ==================
        public void ShowPage(NavPage p)
        {
            CloseOverlay();
            if (_pageShown)
            {
                List<Widget> old = _pageWidgets[(int)_page];
                for (int i = 0; i < old.Count; i++) old[i].Detach();
            }
            _page = p;
            int pi = (int)p;
            if (!_pageBuilt[pi])
            {
                _pageBuilt[pi] = true;
                List<Widget> fresh = _pageWidgets[pi];
                if (p == NavPage.Main) BuildMainPage(fresh);
                else if (p == NavPage.Music) BuildMusicPage(fresh);
                else if (p == NavPage.Friends) BuildFriendsPage(fresh);
                else if (p == NavPage.Mods) BuildModsPage(fresh);
                else if (p == NavPage.Settings) BuildSettingsPage(fresh);
                else BuildLogsPage(fresh);
                for (int i = 0; i < fresh.Count; i++) fresh[i].Host = this;
            }
            Widgets.Clear();
            for (int i = 0; i < _persistent.Count; i++) Widgets.Add(_persistent[i]);
            List<Widget> cur = _pageWidgets[pi];
            for (int i = 0; i < cur.Count; i++) { Widgets.Add(cur[i]); cur[i].Attach(); }
            _pageShown = true;
            for (int i = 0; i < _nav.Length; i++) _nav[i].Active = (i == pi);
            _hot = null; _pressedWidget = null; Cursor = Cursors.Default;
            if (p == NavPage.Main) SyncMainPage();
            else if (p == NavPage.Music) SyncMusicPage();
            else if (p == NavPage.Friends) SyncFriendsPage();
            else if (p == NavPage.Mods) SyncModsPage();
            else if (p == NavPage.Settings) SyncSettingsPage();
            else SyncLogsPage();
            Invalidate();
        }

        // ================== Таймер и анимация ==================
        private void OnTimerTick(object sender, EventArgs e)
        {
            DateTime now = DateTime.UtcNow;
            double dt = (now - _lastTick).TotalSeconds; _lastTick = now;
            if (dt < 0) dt = 0; if (dt > 0.1) dt = 0.1;
            for (int i = 0; i < Widgets.Count; i++) Widgets[i].Tick(dt);
            for (int i = 0; i < Chrome.Count; i++) Chrome[i].Tick(dt);
            if (Overlay != null) Overlay.Tick(dt);
            if (_run == RunState.Busy)
            {
                double f = _sink.Fraction;
                _progressShown += ((float)f - _progressShown) * Math.Min(1f, (float)(dt * 9.0));
                if (Math.Abs(_progressShown - (float)f) < 0.002f) _progressShown = (float)f;
            }
            if (_settingsDirty && (now - _settingsDirtyAt).TotalSeconds > 0.6)
            {
                _settingsDirty = false;
                _s.Save();
            }
            // музыка: доставка событий WPF MediaPlayer и сохранение плейлиста
            if (_player != null)
            {
                if (_player.NeedsPump) _player.Pump();
                if (_player.IsPlaying) UpdateMusicProgress();
            }
            if (_musicDirty && (now - _musicDirtyAt).TotalSeconds > 0.8)
            {
                _musicDirty = false;
                if (_musicState != null) _musicState.Save();
            }
            OnTimerMods();
            if (!Visible || WindowState == FormWindowState.Minimized) return;
            // во время работы игры перерисовываем реже (раз в секунду), чтобы не тратить ресурсы
            if (_run == RunState.Running)
            {
                int sec = (int)(now - _gameStartUtc).TotalSeconds;
                if (sec != _lastSec) { _lastSec = sec; Invalidate(); }
                return;
            }
            Invalidate();
        }

        private void SaveSoon()
        {
            _settingsDirty = true;
            _settingsDirtyAt = DateTime.UtcNow;
        }

        private void Flash(string title, string sub, bool error)
        {
            _flashTitle = title; _flashSub = sub ?? ""; _flashError = error;
            _flashUntil = DateTime.UtcNow.AddSeconds(error ? 9 : 5);
        }

        // ================== Отрисовка ==================
        protected override void OnPaintScene(Graphics g)
        {
            if (_scene != null)
            {
                _scene.Draw(g, (DateTime.UtcNow - _start).TotalSeconds);
                _scene.DrawDim(g);
            }
        }

        protected override void OnPaintBack(Graphics g)
        {
            PaintSidebar(g);
            if (_page == NavPage.Main) PaintMainPage(g);
            else if (_page == NavPage.Music) PaintMusicPage(g);
            else if (_page == NavPage.Friends) PaintFriendsPage(g);
            else if (_page == NavPage.Mods) PaintModsPage(g);
            else if (_page == NavPage.Settings) PaintSettingsPage(g);
            else PaintLogsPage(g);
        }

        protected override void OnPaintFront(Graphics g)
        {
            PaintBottomBar(g);
        }

        private void PaintSidebar(Graphics g)
        {
            Theme t = T;
            float sbw = 224f, h = Ui.H;
            // прозрачность сайдбара (настройка «Прозрачность сайдбара», 50..100%)
            float sbK = Math.Max(0.5f, Math.Min(1f, _s.SidebarOpacity / 100f));
            Color sbTop = Color.FromArgb((int)Math.Round(t.SidebarTop.A * sbK), t.SidebarTop.R, t.SidebarTop.G, t.SidebarTop.B);
            Color sbBot = Color.FromArgb((int)Math.Round(t.SidebarBottom.A * sbK), t.SidebarBottom.R, t.SidebarBottom.G, t.SidebarBottom.B);
            using (LinearGradientBrush bg = new LinearGradientBrush(new RectangleF(0, -1, sbw, h + 2), sbTop, sbBot, 90f))
                g.FillRectangle(bg, 0f, 0f, sbw, h);
            using (LinearGradientBrush edge = new LinearGradientBrush(new RectangleF(sbw - 1, 0, 1.6f, h), Color.FromArgb(40, 255, 255, 255), Color.FromArgb(10, 255, 255, 255), 90f))
                g.FillRectangle(edge, sbw - 0.8f, 0f, 1.2f, h);

            // Логотип
            Ui.ZLogo(g, Ui.R(20, 26, 46, 46), t, 14f, 0.8f);
            Ui.TextSpaced(g, "ZEBROY", Ui.Semi(18f), t.Text, 78f, 31f, 1.6f, StringAlignment.Near);
            Ui.TextSpaced(g, "LAUNCHER", Ui.Semi(9f), t.Accent, 79f, 55f, 2.5f, StringAlignment.Near);

            // Заголовок меню
            Ui.TextSpaced(g, "МЕНЮ", Ui.Semi(9.5f), t.TextMuted, 24f, 101f, 2.2f, StringAlignment.Near);
            using (Pen p = new Pen(Color.FromArgb(18, 255, 255, 255), 1f)) g.DrawLine(p, 76f, 107f, 206f, 107f);

            if (_s.ShowMiniPlayer) PaintMiniPlayer(g, t);
            else PaintSidebarClock(g, t);

            // Карточка аккаунта
            RectangleF chip = Ui.R(14, 606, 196, 72);
            Ui.FillRound(g, Color.FromArgb(18, 255, 255, 255), chip, 14f);
            Ui.DrawRound(g, Color.FromArgb(26, 255, 255, 255), chip, 14f, 1f);
            string name, sub; Color subC;
            if (_s.AccountType == "microsoft")
            {
                if (_s.HasMicrosoftAccount) { name = _s.MsName; sub = "Microsoft • лицензия"; subC = t.Accent; }
                else { name = "Аккаунт"; sub = "Вход не выполнен"; subC = t.TextMuted; }
            }
            else { name = _s.Nickname; sub = "Офлайн-аккаунт"; subC = t.Text2; }
            Ui.PixelAvatar(g, Ui.R(24, 622, 40, 40), _s.AccountType == "microsoft" && _s.HasMicrosoftAccount ? _s.MsName : _s.Nickname, t);
            Ui.Text(g, name, Ui.Semi(13.5f), t.Text, 72, 622, 116, 20);
            Ui.Text(g, sub, Ui.F(10.5f), subC, 72, 641, 118, 16);
            if (_s.AccountType == "microsoft" && _s.HasMicrosoftAccount)
            {
                using (SolidBrush dot = new SolidBrush(t.Success)) g.FillEllipse(dot, 26.5f, 646f, 9f, 9f);
                using (Pen dp = new Pen(t.SidebarBottom, 1.8f)) g.DrawEllipse(dp, 26.5f, 646f, 9f, 9f);
            }
            Ui.Icon(g, "\uE76C", 8f, t.TextMuted, 194f, 642f);

            // Версия
            Ui.TextSpaced(g, "ZEBROYLAUNCHER  V" + Settings.Version, Ui.Semi(8.5f), t.TextMuted, 24f, 702f, 1.3f, StringAlignment.Near);
        }

        private string IdleSubtitle()
        {
            string v = _s.SelectedVersion;
            if (string.IsNullOrEmpty(v)) return "Выберите версию игры";
            string mem = _s.EffectiveMemoryMb + " МБ памяти";
            if (_s.FabricEnabled)
            {
                string loader = _fabricChosenLoader;
                if (string.IsNullOrEmpty(loader)) loader = "авто";
                return "Minecraft " + v + "  •  Fabric " + loader + "  •  " + mem;
            }
            return "Minecraft " + v + "  •  " + mem;
        }

        private void PaintBottomBar(Graphics g)
        {
            Theme t = T;
            RectangleF area = Ui.R(224, 636, 956, 104);
            using (LinearGradientBrush bg = new LinearGradientBrush(new RectangleF(224, 636, 956, 106), Color.FromArgb(0, 0, 0, 0), Color.FromArgb(150, 0, 0, 0), 90f))
                g.FillRectangle(bg, area);
            string title, sub;
            Color titleC = t.Text, subC = t.Text2;
            if (_run == RunState.Busy)
            {
                title = _sink.Status; if (string.IsNullOrEmpty(title)) title = "Подготовка…";
                sub = _busySub;
                titleC = t.Text;
            }
            else if (_run == RunState.Running)
            {
                title = "Игра запущена";
                int pid = 0; try { if (_game != null && _game.Process != null) pid = _game.Process.Id; } catch { }
                sub = "Minecraft " + _gameVerId + "  •  PID " + pid + "  •  " + (int)(DateTime.UtcNow - _gameStartUtc).TotalSeconds + " с";
                titleC = t.Accent;
            }
            else
            {
                if (_flashUntil > DateTime.UtcNow && _flashTitle != null)
                {
                    title = _flashTitle; sub = _flashSub;
                    if (_flashError) { titleC = t.Danger; subC = Ui.Mix(t.Danger, t.Text2, 0.5f); }
                }
                else { title = "Готов к запуску"; sub = IdleSubtitle(); }
            }
            Ui.Text(g, title, Ui.Semi(14f), titleC, 248, 646, 500, 22);
            Ui.Text(g, sub, Ui.F(11.5f), subC, 248, 668, 510, 18);

            RectangleF track = Ui.R(248, 700, 498, 6);
            Ui.FillRound(g, Color.FromArgb(30, 255, 255, 255), track, 3f);
            if (_run == RunState.Busy)
            {
                float f = _progressShown;
                if (f > 0.006f)
                {
                    RectangleF fill = Ui.R(248, 700, Math.Max(10f, 498f * f), 6);
                    using (LinearGradientBrush b = new LinearGradientBrush(track, t.Accent, t.Accent2, 0f)) Ui.FillRound(g, b, fill, 3f);
                }
                // бегущий блик
                double ph = ((DateTime.UtcNow - _start).TotalSeconds * 0.7) % 1.0;
                float sw = 70f;
                float sx = 248f - sw + (float)ph * (498f + sw);
                using (GraphicsPath cp = Ui.Round(track, 3f))
                {
                    GraphicsState st = g.Save();
                    g.SetClip(cp, CombineMode.Intersect);
                    using (LinearGradientBrush sb = new LinearGradientBrush(new RectangleF(sx - sw, 700, sw * 2, 6), Color.FromArgb(0, 255, 255, 255), Color.FromArgb(135, 255, 255, 255), 0f))
                    {
                        sb.SetSigmaBellShape(0.5f);
                        g.FillRectangle(sb, sx - sw, 700, sw * 2, 6);
                    }
                    g.Restore(st);
                }
            }
            else if (_run == RunState.Running)
            {
                using (LinearGradientBrush b = new LinearGradientBrush(track, Ui.A(t.Accent, 150), Ui.A(t.Accent2, 150), 0f)) Ui.FillRound(g, b, track, 3f);
            }
        }

        // ================== Запуск игры ==================
        private void UpdatePlayButton()
        {
            if (_run == RunState.Idle)
            {
                _btnPlay.Enabled = true; _btnPlay.Spinner = false; _btnPlay.IconKind = BtnIconKind.Play; _btnPlay.Glyph = ""; _btnPlay.Text = "ИГРАТЬ";
                _btnStop.Visible = false; _btnStop.Enabled = true;
            }
            else if (_run == RunState.Busy)
            {
                _btnPlay.Enabled = false; _btnPlay.Spinner = true; _btnPlay.IconKind = BtnIconKind.None; _btnPlay.Text = "ЗАПУСК…";
                _btnStop.Visible = true; _btnStop.Enabled = true; _btnStop.Text = "Отмена"; _btnStop.IconKind = BtnIconKind.None;
            }
            else
            {
                _btnPlay.Enabled = false; _btnPlay.Spinner = false; _btnPlay.IconKind = BtnIconKind.Play; _btnPlay.Text = "ИГРА ЗАПУЩЕНА";
                _btnStop.Visible = true; _btnStop.Enabled = true; _btnStop.Text = "Остановить игру"; _btnStop.IconKind = BtnIconKind.Stop;
            }
        }

        private async void OnPlayClick()
        {
            if (_run != RunState.Idle) return;
            CloseOverlay();
            if (_manifest == null)
            {
                Flash("Список версий ещё не загружен", "Проверьте подключение к интернету — список загрузится автоматически", true);
                if (!_manifestLoading) LoadManifestAsync(true);
                return;
            }
            VersionEntry entry = CurrentSelectedEntry();
            if (entry == null)
            {
                Flash("Версия не выбрана", "Выберите версию Minecraft в списке слева", true);
                ShowPage(NavPage.Main);
                return;
            }
            if (_s.AccountType == "microsoft")
            {
                if (!_s.HasMicrosoftAccount || (string.IsNullOrEmpty(_s.McToken) && string.IsNullOrEmpty(_s.RefreshToken)))
                {
                    Flash("Вход не выполнен", "Войдите через аккаунт Microsoft, чтобы играть с лицензией", true);
                    ShowPage(NavPage.Main);
                    MsgDialog.Show(this, "Нужен вход в Microsoft", "Чтобы играть с лицензионным аккаунтом, войдите через Microsoft. Это можно сделать в карточке «Аккаунт» на главной странице.", MsgKind.Info, false, null);
                    return;
                }
            }
            else if (!Util.IsValidNickname(_s.Nickname))
            {
                Flash("Некорректный никнейм", "3–16 символов: латинские буквы, цифры и «_»", true);
                ShowPage(NavPage.Main);
                return;
            }
            _busySub = _s.FabricEnabled ? ("Minecraft " + entry.Id + " + Fabric Loader") : ("Minecraft " + entry.Id);
            _cts = new CancellationTokenSource();
            _sink.Set("Подготовка к запуску…", 0.0);
            _progressShown = 0f;
            _run = RunState.Busy;
            _flashUntil = DateTime.MinValue;
            UpdatePlayButton();
            Invalidate();
            await RunLaunchAsync(entry, _s, _cts.Token);
        }

        private async Task RunLaunchAsync(VersionEntry entry, Settings s, CancellationToken ct)
        {
            try
            {
                _sink.Set("Проверка аккаунта…", 0.005);
                McAccount acc = await MsAuth.EnsureAccountAsync(s, ct);
                InstallResult inst = await MinecraftInstaller.InstallAsync(s, _manifest, entry, _sink, ct);
                GamePaths paths = new GamePaths(s.EffectiveGameDir);
                LaunchPlan plan = LaunchBuilder.Build(s, paths, inst, acc);
                LogStore.Add("Запуск Minecraft " + entry.Id + (inst.UsedFabric ? " + Fabric Loader " + inst.FabricLoaderUsed : "") + " (" + acc.Name + ")", LogKind.Ok);
                StartGameProcess(plan, inst, entry, s);
            }
            catch (OperationCanceledException)
            {
                LogStore.Add("Запуск отменён пользователем.", LogKind.Warn);
                FinishBusy("Запуск отменён", "Нажмите «Играть», чтобы попробовать снова", false);
            }
            catch (Exception ex)
            {
                LogStore.Add("Ошибка запуска: " + ex.Message, LogKind.Error);
                FinishBusy("Не удалось запустить игру", ex.Message, true);
                if (_cts != null) { try { _cts.Dispose(); } catch { } _cts = null; }
                _run = RunState.Idle; UpdatePlayButton();
                MsgDialog.Show(this, "Не удалось запустить игру", ex.Message, MsgKind.Error, false, null);
            }
        }

        private void FinishBusy(string title, string sub, bool error)
        {
            _run = RunState.Idle;
            if (_cts != null) { try { _cts.Dispose(); } catch { } _cts = null; }
            UpdatePlayButton();
            Flash(title, sub, error);
            Invalidate();
        }

        private void StartGameProcess(LaunchPlan plan, InstallResult inst, VersionEntry entry, Settings s)
        {
            GamePaths paths = new GamePaths(s.EffectiveGameDir);
            Util.EnsureDir(paths.LogsDir);
            _gameLogPath = Path.Combine(paths.LogsDir, "game-" + entry.Id + "-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".log");
            try { _gameLog = new StreamWriter(_gameLogPath, false, new UTF8Encoding(false)); _gameLog.AutoFlush = true; } catch { _gameLog = null; }
            _gameVerId = entry.Id;
            _gameStartUtc = DateTime.UtcNow;
            _lastSec = -1;
            GameProcess gp = new GameProcess();
            try
            {
                gp.Start(plan, inst.Version.JavaMajor,
                    delegate(string line, LogKind kind)
                    {
                        StreamWriter w = _gameLog;
                        if (w != null) { lock (w) { try { w.WriteLine(line); } catch { } } }
                        LogStore.Add(line, kind == LogKind.GameOut ? LogKind.GameOut : kind);
                    },
                    delegate(int code)
                    {
                        try { BeginInvoke((Action)delegate { OnGameExited(code); }); } catch { }
                    });
            }
            catch (Exception ex)
            {
                if (_gameLog != null) { try { _gameLog.Dispose(); } catch { } _gameLog = null; }
                throw new Exception("Не удалось запустить процесс Java: " + ex.Message, ex);
            }
            _game = gp;
            _run = RunState.Running;
            _sink.Set("Игра запущена", 1.0);
            if (_cts != null) { try { _cts.Dispose(); } catch { } _cts = null; }
            UpdatePlayButton();
            LogStore.Add("Игра запущена (PID " + gp.Process.Id + "). Лог игры: " + _gameLogPath, LogKind.Ok);
            if (s.MinimizeOnLaunch)
            {
                try { WindowState = FormWindowState.Minimized; } catch { }
            }
            Invalidate();
        }

        private void OnGameExited(int code)
        {
            _game = null;
            StreamWriter w = _gameLog;
            _gameLog = null;
            if (w != null) { try { w.Flush(); w.Dispose(); } catch { } }
            _run = RunState.Idle;
            UpdatePlayButton();
            LogStore.Add("Игра завершена. Код выхода: " + code, code == 0 ? LogKind.Ok : LogKind.Warn);
            Flash(code == 0 ? "Игра закрыта" : "Игра завершилась с ошибкой", "Код выхода: " + code + (_gameLogPath.Length > 0 ? "  •  лог: logs\\" + Path.GetFileName(_gameLogPath) : ""), code != 0);
            try
            {
                if (WindowState == FormWindowState.Minimized) { WindowState = FormWindowState.Normal; Activate(); }
            }
            catch { }
            Invalidate();
        }

        private void OnStopClick()
        {
            if (_run == RunState.Busy)
            {
                if (_cts != null) { try { _cts.Cancel(); } catch { } }
                return;
            }
            if (_run == RunState.Running && _game != null)
            {
                bool ok = MsgDialog.Show(this, "Завершить игру?", "Процесс Minecraft будет остановлен. Несохранённый прогресс может быть потерян.", MsgKind.Question, true, "Завершить");
                if (ok) { LogStore.Add("Остановка игры по запросу пользователя…", LogKind.Warn); _game.Stop(); }
            }
        }

        // ================== Темы и оформление ==================
        private string AppearanceSignature()
        {
            return (_s.Theme ?? "") + "|" + (_s.AccentHex ?? "") + "|" + _s.CardAlpha + "|" + SceneRenderer.NormalizeStyle(_s.SceneStyle) + "|" + (_s.BgImage ?? "")
                + "|" + _s.CardRadius + "|" + _s.SidebarOpacity;
        }

        private string SceneKey()
        {
            Theme t = T;
            return t.Key + "|" + t.Accent.ToArgb() + "|" + t.Accent2.ToArgb() + "|" + t.Glow1.ToArgb()
                + "|" + t.RidgeRim.ToArgb() + "|" + t.SkyTop.ToArgb() + "|" + t.SkyBottom.ToArgb()
                + "|" + SceneRenderer.NormalizeStyle(_s.SceneStyle) + "|" + (_s.BgImage ?? "") + "|" + (int)Math.Round(Ui.K * 100f);
        }

        /// <summary>Применяет все настройки внешнего вида (тема, акцент, сцена, свечение, фон, сайдбар) без перезапуска.</summary>
        public void ApplyAppearance()
        {
            Ui.GlowScale = Math.Max(0f, Math.Min(2f, _s.GlowIntensity / 100f));
            string sig = AppearanceSignature();
            if (sig != _appliedAppearance)
            {
                _appliedAppearance = sig;
                Themes.Apply(_s.Theme, _s.AccentHex, _s.CardAlpha);
                string sk = SceneKey();
                bool rebuild = _scene == null || sk != _sceneKey;
                _sceneKey = sk;
                RefreshThemes();
                if (rebuild)
                {
                    if (_scene != null) { _scene.Dispose(); _scene = null; }
                    _scene = new SceneRenderer(T, Ui.W, Ui.H, _s.SceneStyle, _s.BgImage);
                }
            }
            if (_scene != null)
            {
                _scene.Animated = _s.SceneAnimated;
                _scene.GlowK = _s.GlowIntensity / 100f;
                _scene.DimPercent = _s.BgDim;
            }
            ApplySidebarPrefs();
            Invalidate();
        }

        private void ApplySidebarPrefs()
        {
            bool show = _s.ShowMiniPlayer;
            if (_miniZone != null) _miniZone.Visible = show;
            if (_miniPrev != null) _miniPrev.Visible = show;
            if (_miniPlay != null) _miniPlay.Visible = show;
            if (_miniNext != null) _miniNext.Visible = show;
        }

        public void ApplyTheme(int index)
        {
            if (index < 0 || index >= Themes.All.Count) return;
            Theme th = Themes.All[index];
            if (th == Themes.BaseCurrent) return;
            _s.Theme = th.Key;
            SaveSoon();
            ApplyAppearance();
            LogStore.Add("Тема оформления: " + th.Name);
        }

        private void RefreshThemes()
        {
            for (int i = 0; i < Widgets.Count; i++) Widgets[i].RefreshTheme();
            for (int i = 0; i < Chrome.Count; i++) Chrome[i].RefreshTheme();
            if (Overlay != null) Overlay.RefreshTheme();
            // виджеты ещё не открытых страниц
            for (int p = 0; p < PageCount; p++)
            {
                if (!_pageBuilt[p]) continue;
                List<Widget> list = _pageWidgets[p];
                for (int i = 0; i < list.Count; i++) if (list[i].Host == null) list[i].Host = this;
                for (int i = 0; i < list.Count; i++) list[i].RefreshTheme();
            }
            if (_logView != null) _logView.OnThemeChanged();
            if (Overlay != null) Overlay.RefreshTheme();
        }

        // ================== Журнал ==================
        private void PrepareLogs()
        {
            Util.EnsureDir(Settings.LogsDir);
            try
            {
                // чистим игровые логи старше 30 дней, чтобы папка logs не разрасталась
                DateTime cutoff = DateTime.UtcNow.AddDays(-30);
                foreach (string f in Directory.GetFiles(Settings.LogsDir, "game-*.log"))
                {
                    try { if (File.GetLastWriteTimeUtc(f) < cutoff) File.Delete(f); } catch { }
                }
            }
            catch { }
        }

        private void OnLogAppended(LogEntry e)
        {
            LogView lv = _logView;
            if (lv == null) return;
            if (IsHandleCreated && InvokeRequired)
            {
                try { BeginInvoke((Action)delegate { lv.Append(e); }); } catch { }
            }
            else lv.Append(e);
        }

        // ================== Закрытие ==================
        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            _s.Save();
            if (_musicState != null) { try { _musicState.Save(); } catch { } }
            if (_cts != null) { try { _cts.Cancel(); } catch { } }
            if (_player != null) { try { _player.Dispose(); } catch { } _player = null; }
            CloseModsOverlay();
            if (_timer != null) _timer.Stop();
            base.OnFormClosing(e);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            LogStore.Appended -= OnLogAppended;
            LogStore.Cleared -= OnLogsCleared;
            RemoteIcons.Changed -= OnRemoteIconsChanged;
            if (_scene != null) { _scene.Dispose(); _scene = null; }
            if (_gameLog != null) { try { _gameLog.Dispose(); } catch { } _gameLog = null; }
            base.OnFormClosed(e);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (_page == NavPage.Logs && _logView != null && Overlay == null)
            {
                if (e.Control && e.KeyCode == Keys.C) { CopyLogs(); e.Handled = true; return; }
                _logView.KeyDown(e);
                if (e.Handled) { Invalidate(); return; }
            }
            if (_page == NavPage.Music && Overlay == null && !(ActiveControl is TextBox) && e.KeyCode == Keys.Space)
            {
                OnMusicPlayClick();
                e.Handled = true;
                return;
            }
            base.OnKeyDown(e);
        }

        protected override void OnEscape()
        {
            // Esc на главном окне ничего не закрывает (случайное нажатие не должно выключать лаунчер)
            if (Overlay != null) { CloseOverlay(); return; }
        }

        protected override bool OnEnterKey()
        {
            if (_run == RunState.Idle && _page == NavPage.Main && Overlay == null && ActiveControl == null)
            {
                OnPlayClick();
                return true;
            }
            return false;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            // клик по пустому месту снимает фокус с текстовых полей
            if (ActiveControl is TextBox && Overlay == null)
            {
                PointF p = new PointF(e.X / Ui.K, e.Y / Ui.K);
                Widget w = HitWidget(p);
                if (w == null || !(w is TextInput)) { try { ActiveControl = null; } catch { } }
            }
            base.OnMouseDown(e);
        }
    }
}
