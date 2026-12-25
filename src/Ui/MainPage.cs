using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Threading;
using System.Windows.Forms;
using ZebroY.Core;

namespace ZebroY.Ui
{
    public partial class MainForm
    {
        private static readonly RectangleF CardVersions = Ui.R(244, 112, 528, 410);
        private static readonly RectangleF CardFabric = Ui.R(244, 534, 528, 102);
        private static readonly RectangleF CardAccount = Ui.R(788, 112, 364, 232);
        private static readonly RectangleF CardParams = Ui.R(788, 356, 364, 280);

        private ThemeSwatches _themeSwatches;
        private VersionList _versionList;
        private TextInput _searchInput;
        private Btn _chipSnapshots, _chipOld, _chipInstalled;
        private ToggleSwitch _fabricToggle;
        private DropdownWidget _fabricDropdown;
        private string _fabricNote = "";
        private bool _fabricNoteDanger;
        private string _fabricChosenLoader = "";
        private readonly Dictionary<string, List<FabricLoaderInfo>> _fabLoaders = new Dictionary<string, List<FabricLoaderInfo>>();
        private readonly Dictionary<string, string> _fabErrors = new Dictionary<string, string>();
        private readonly HashSet<string> _fabPending = new HashSet<string>();
        private Segmented _segAccount;
        private TextInput _nickInput;
        private Btn _btnMsLogin, _btnMsRefresh, _btnMsLogout;
        private SliderWidget _memSlider;
        private ToggleSwitch _resToggle, _minToggle;
        private TextInput _resWInput, _resHInput;
        private Btn _btnSettingsLink;
        private VersionManifest _manifest;
        private bool _manifestLoading;
        private bool _onlyInstalled;
        private int _filteredCount;

        // ================== Построение главной страницы ==================
        private void BuildMainPage(List<Widget> list)
        {
            _themeSwatches = new ThemeSwatches();
            _themeSwatches.D = 26f; _themeSwatches.Gap = 7f;
            _themeSwatches.Bounds = Ui.R(956, 56, Themes.All.Count * 26f + (Themes.All.Count - 1) * 7f, 38);
            _themeSwatches.OnPick = delegate(int idx) { ApplyTheme(idx); };
            list.Add(_themeSwatches);

            _searchInput = new TextInput();
            _searchInput.Placeholder = "Поиск версии…";
            _searchInput.Glyph = "search";
            _searchInput.IconSize = 14f;
            _searchInput.FontPx = 13f;
            _searchInput.PadLeft = 12f;
            _searchInput.Bounds = Ui.R(262, 156, 492, 38);
            _searchInput.OnChange = delegate(string s) { RefilterVersions(); };
            list.Add(_searchInput);

            _chipSnapshots = MakeChip("Снапшоты", Ui.R(262, 202, 108, 30), delegate { _s.IncludeSnapshots = !_s.IncludeSnapshots; SaveSoon(); SyncFilterChips(); RefilterVersions(); });
            _chipOld = MakeChip("Старые версии", Ui.R(378, 202, 128, 30), delegate { _s.IncludeOld = !_s.IncludeOld; SaveSoon(); SyncFilterChips(); RefilterVersions(); });
            _chipInstalled = MakeChip("Установленные", Ui.R(514, 202, 128, 30), delegate { _onlyInstalled = !_onlyInstalled; SyncFilterChips(); RefilterVersions(); });
            list.Add(_chipSnapshots); list.Add(_chipOld); list.Add(_chipInstalled);

            _versionList = new VersionList();
            _versionList.Bounds = Ui.R(256, 240, 504, 270);
            _versionList.EmptyText = _manifestLoading ? "Загрузка списка версий…" : "Ничего не найдено";
            _versionList.InstalledCheck = delegate(string id) { return MinecraftInstaller.IsInstalled(new GamePaths(_s.EffectiveGameDir), id); };
            _versionList.OnSelect = delegate(VersionEntry v) { OnVersionSelected(v); };
            list.Add(_versionList);

            _fabricToggle = new ToggleSwitch();
            _fabricToggle.Bounds = Ui.R(706, 553, 46, 26);
            _fabricToggle.OnChange = delegate(bool val) { OnFabricToggle(val); };
            list.Add(_fabricToggle);

            _fabricDropdown = new DropdownWidget();
            _fabricDropdown.Bounds = Ui.R(584, 588, 168, 34);
            _fabricDropdown.FontPx = 12f;
            _fabricDropdown.Placeholder = "Загрузчик";
            _fabricDropdown.OnChange = delegate(int idx) { OnFabricLoaderPicked(idx); };
            list.Add(_fabricDropdown);

            _segAccount = new Segmented();
            _segAccount.Bounds = Ui.R(806, 156, 328, 40);
            _segAccount.Items = new string[] { "Офлайн", "Microsoft" };
            _segAccount.Glyphs = new string[] { "", "ms" };
            _segAccount.OnChange = delegate(int idx) { OnAccountSegChanged(idx); };
            list.Add(_segAccount);

            _nickInput = new TextInput();
            _nickInput.Bounds = Ui.R(806, 208, 328, 40);
            _nickInput.Glyph = "\uE77B";
            _nickInput.IconSize = 15f;
            _nickInput.PadLeft = 14f;
            _nickInput.MaxLength = 16;
            _nickInput.Placeholder = "Никнейм (3–16 символов)";
            _nickInput.OnChange = delegate(string s) { OnNickChanged(s); };
            list.Add(_nickInput);

            _btnMsLogin = new Btn();
            _btnMsLogin.Kind = BtnKind.Primary; _btnMsLogin.Pill = true; _btnMsLogin.IconKind = BtnIconKind.Microsoft;
            _btnMsLogin.Text = "Войти через Microsoft"; _btnMsLogin.FontPx = 13.5f;
            _btnMsLogin.Bounds = Ui.R(806, 288, 328, 42);
            _btnMsLogin.OnClick = delegate { OpenMsLogin(); };
            list.Add(_btnMsLogin);

            _btnMsRefresh = new Btn();
            _btnMsRefresh.Kind = BtnKind.Secondary; _btnMsRefresh.Pill = true; _btnMsRefresh.IconKind = BtnIconKind.Glyph;
            _btnMsRefresh.Glyph = "\uE72C"; _btnMsRefresh.GlyphSize = 12f;
            _btnMsRefresh.Text = "Обновить"; _btnMsRefresh.FontPx = 12.5f;
            _btnMsRefresh.Bounds = Ui.R(806, 286, 160, 36);
            _btnMsRefresh.OnClick = delegate { RefreshMsToken(); };
            list.Add(_btnMsRefresh);

            _btnMsLogout = new Btn();
            _btnMsLogout.Kind = BtnKind.Danger; _btnMsLogout.Pill = true;
            _btnMsLogout.Text = "Выйти"; _btnMsLogout.FontPx = 12.5f;
            _btnMsLogout.Bounds = Ui.R(974, 286, 160, 36);
            _btnMsLogout.OnClick = delegate { LogoutMs(); };
            list.Add(_btnMsLogout);

            _btnSettingsLink = new Btn();
            _btnSettingsLink.Kind = BtnKind.Ghost;
            _btnSettingsLink.Text = "Все настройки ›"; _btnSettingsLink.FontPx = 11.5f;
            _btnSettingsLink.Bounds = Ui.R(1028, 367, 108, 26);
            _btnSettingsLink.OnClick = delegate { ShowPage(NavPage.Settings); };
            list.Add(_btnSettingsLink);

            _memSlider = new SliderWidget();
            _memSlider.Bounds = Ui.R(802, 428, 336, 32);
            _memSlider.Min = 512; _memSlider.Max = Math.Max(1024, Settings.MaxMemoryMb); _memSlider.Step = 512;
            _memSlider.OnChange = delegate(double v) { _s.MemoryMb = (int)Math.Round(v); SaveSoon(); Invalidate(); };
            list.Add(_memSlider);

            _resToggle = new ToggleSwitch();
            _resToggle.Bounds = Ui.R(1088, 489, 46, 26);
            _resToggle.OnChange = delegate(bool val) { _s.CustomResolution = val; SaveSoon(); SetResInputsEnabled(val); };
            list.Add(_resToggle);

            _resWInput = new TextInput();
            _resWInput.Bounds = Ui.R(806, 522, 104, 36);
            _resWInput.NumbersOnly = true; _resWInput.MaxLength = 5; _resWInput.FontPx = 13f; _resWInput.PadLeft = 12f;
            _resWInput.Placeholder = "1280";
            _resWInput.OnChange = delegate(string s) { OnResInputsChanged(); };
            _resWInput.OnFocusLost = delegate { ClampResInputs(); };
            list.Add(_resWInput);

            _resHInput = new TextInput();
            _resHInput.Bounds = Ui.R(938, 522, 104, 36);
            _resHInput.NumbersOnly = true; _resHInput.MaxLength = 5; _resHInput.FontPx = 13f; _resHInput.PadLeft = 12f;
            _resHInput.Placeholder = "720";
            _resHInput.OnChange = delegate(string s) { OnResInputsChanged(); };
            _resHInput.OnFocusLost = delegate { ClampResInputs(); };
            list.Add(_resHInput);

            _minToggle = new ToggleSwitch();
            _minToggle.Bounds = Ui.R(1088, 578, 46, 26);
            _minToggle.OnChange = delegate(bool val) { _s.MinimizeOnLaunch = val; SaveSoon(); };
            list.Add(_minToggle);
        }

        private Btn MakeChip(string text, RectangleF bounds, Action onClick)
        {
            Btn b = new Btn();
            b.Kind = BtnKind.Chip; b.Pill = true; b.Text = text; b.FontPx = 12f; b.Bounds = bounds;
            b.OnClick = onClick;
            return b;
        }

        private void SetResInputsEnabled(bool on)
        {
            _resWInput.Enabled = on; _resHInput.Enabled = on;
            _resWInput.SyncLayout(); _resHInput.SyncLayout();
            Invalidate();
        }

        // ================== Синхронизация ==================
        private void SyncFilterChips()
        {
            if (_chipSnapshots == null) return;
            _chipSnapshots.Selected = _s.IncludeSnapshots;
            _chipOld.Selected = _s.IncludeOld;
            _chipInstalled.Selected = _onlyInstalled;
        }

        private void SyncMainPage()
        {
            if (_versionList == null) return;
            SyncFilterChips();
            _versionList.InstalledCheck = delegate(string id) { return MinecraftInstaller.IsInstalled(new GamePaths(_s.EffectiveGameDir), id); };
            if (_manifest != null) RefilterVersions();
            // аккаунт
            _nickInput.SetTextSilent(_s.Nickname);
            SyncAccountUi();
            // параметры
            int maxMem = Math.Max(1024, Settings.MaxMemoryMb);
            _memSlider.Min = 512; _memSlider.Max = maxMem; _memSlider.Step = 512;
            _memSlider.SetValueSilent(Math.Min(_s.EffectiveMemoryMb, maxMem));
            _resToggle.SetValueSilent(_s.CustomResolution);
            _resWInput.SetTextSilent(_s.ResWidth.ToString());
            _resHInput.SetTextSilent(_s.ResHeight.ToString());
            SetResInputsEnabled(_s.CustomResolution);
            _minToggle.SetValueSilent(_s.MinimizeOnLaunch);
            SyncFabricUi();
        }

        private void SyncAccountUi()
        {
            if (_segAccount == null) return;
            bool ms = _s.AccountType == "microsoft";
            _segAccount.SelectedIndex = ms ? 1 : 0;
            _nickInput.Visible = !ms;
            _nickInput.SyncLayout();
            bool logged = _s.HasMicrosoftAccount;
            _btnMsLogin.Visible = ms && !logged;
            _btnMsRefresh.Visible = ms && logged;
            _btnMsLogout.Visible = ms && logged;
            Invalidate();
        }

        // ================== Версии ==================
        private VersionEntry CurrentSelectedEntry()
        {
            if (_manifest == null || string.IsNullOrEmpty(_s.SelectedVersion)) return null;
            return _manifest.Find(_s.SelectedVersion);
        }

        private async void LoadManifestAsync(bool force)
        {
            if (_manifestLoading) return;
            _manifestLoading = true;
            if (_versionList != null) { _versionList.EmptyText = "Загрузка списка версий…"; Invalidate(); }
            try
            {
                VersionManifest m = await VersionManifest.LoadAsync(force, CancellationToken.None);
                _manifest = m;
                if (_versionList != null) _versionList.EmptyText = "Ничего не найдено";
                bool has = !string.IsNullOrEmpty(_s.SelectedVersion) && m.Find(_s.SelectedVersion) != null;
                if (!has)
                {
                    VersionEntry latest = m.Latest;
                    if (latest != null) { _s.SelectedVersion = latest.Id; SaveSoon(); }
                }
                LogStore.Add("Список версий: " + m.Versions.Count + " шт., последний релиз " + m.LatestRelease + ", снапшот " + m.LatestSnapshot + ".");
                _manifestLoading = false;
                RefilterVersions();
                SyncFabricUi();
            }
            catch (Exception ex)
            {
                _manifestLoading = false;
                if (_versionList != null) _versionList.EmptyText = "Нет связи с Mojang";
                LogStore.Add("Не удалось загрузить список версий: " + ex.Message, LogKind.Error);
                Flash("Нет связи с Mojang", ex.Message, true);
            }
            if (_versionList != null) Invalidate();
        }

        private void RefilterVersions()
        {
            if (_versionList == null) return;
            List<VersionEntry> res = new List<VersionEntry>();
            if (_manifest != null)
            {
                GamePaths paths = new GamePaths(_s.EffectiveGameDir);
                string q = _searchInput != null ? (_searchInput.Text ?? "").Trim() : "";
                foreach (VersionEntry v in _manifest.Versions)
                {
                    if (v.Type == "release") { }
                    else if (v.Type == "snapshot") { if (!_s.IncludeSnapshots) continue; }
                    else { if (!_s.IncludeOld) continue; }
                    if (q.Length > 0 && v.Id.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    if (_onlyInstalled && !MinecraftInstaller.IsInstalled(paths, v.Id)) continue;
                    res.Add(v);
                }
            }
            _filteredCount = res.Count;
            _versionList.SelectedId = _s.SelectedVersion ?? "";
            _versionList.SetItems(res);
            int idx = _versionList.IndexOfId(_s.SelectedVersion ?? "");
            if (idx >= 0) _versionList.EnsureVisible(idx, true);
            Invalidate();
        }

        private void OnVersionSelected(VersionEntry v)
        {
            if (v == null) return;
            if (_s.SelectedVersion != v.Id)
            {
                _s.SelectedVersion = v.Id;
                SaveSoon();
                LogStore.Add("Выбрана версия Minecraft " + v.Id + ".");
            }
            SyncFabricUi();
            Invalidate();
        }

        // ================== Fabric ==================
        private async void EnsureFabricLoadersAsync(string v)
        {
            if (_fabPending.Contains(v)) return;
            _fabPending.Add(v);
            try
            {
                List<FabricLoaderInfo> list = await Fabric.GetLoadersAsync(v, CancellationToken.None);
                _fabPending.Remove(v);
                _fabLoaders[v] = list;
                _fabErrors.Remove(v);
            }
            catch (Exception ex)
            {
                _fabPending.Remove(v);
                _fabErrors[v] = ex.Message;
            }
            if (v == _s.SelectedVersion)
            {
                SyncFabricUi();
                Invalidate();
            }
        }

        private void SyncFabricUi()
        {
            if (_fabricToggle == null || _fabricDropdown == null) return;
            string v = _s.SelectedVersion;
            if (string.IsNullOrEmpty(v))
            {
                _fabricToggle.Enabled = false; _fabricToggle.SetValueSilent(false);
                _fabricDropdown.Enabled = false; _fabricDropdown.SetItems(new List<string>(), -1); _fabricDropdown.Placeholder = "—";
                _fabricNote = "Сначала выберите версию Minecraft"; _fabricNoteDanger = false; _fabricChosenLoader = "";
                return;
            }
            List<FabricLoaderInfo> list;
            string err;
            bool hasList = _fabLoaders.TryGetValue(v, out list);
            bool hasErr = _fabErrors.TryGetValue(v, out err);
            if (_fabPending.Contains(v) || (!hasList && !hasErr))
            {
                if (!hasList && !hasErr && !_fabPending.Contains(v)) EnsureFabricLoadersAsync(v);
                _fabricToggle.Enabled = false; _fabricToggle.SetValueSilent(false);
                _fabricDropdown.Enabled = false; _fabricDropdown.SetItems(new List<string>(), -1); _fabricDropdown.Placeholder = "Загрузка…";
                _fabricNote = "Проверяем доступность Fabric для " + v + "…"; _fabricNoteDanger = false; _fabricChosenLoader = "";
                return;
            }
            if (hasErr && !hasList)
            {
                _fabricToggle.Enabled = false; _fabricToggle.SetValueSilent(false);
                _fabricDropdown.Enabled = false; _fabricDropdown.SetItems(new List<string>(), -1); _fabricDropdown.Placeholder = "Недоступно";
                _fabricNote = "Не удалось проверить Fabric: " + err; _fabricNoteDanger = true; _fabricChosenLoader = "";
                return;
            }
            if (list == null || list.Count == 0)
            {
                _fabricToggle.Enabled = false; _fabricToggle.SetValueSilent(false);
                _fabricDropdown.Enabled = false; _fabricDropdown.SetItems(new List<string>(), -1); _fabricDropdown.Placeholder = "Недоступно";
                _fabricNote = "Fabric недоступен для этой версии"; _fabricNoteDanger = true; _fabricChosenLoader = "";
                if (_s.FabricEnabled) { _s.FabricEnabled = false; SaveSoon(); }
                return;
            }
            string chosen = Fabric.PickLoader(list, _s.FabricLoader);
            _fabricChosenLoader = _s.FabricEnabled ? chosen : "";
            _fabricToggle.Enabled = true; _fabricToggle.SetValueSilent(_s.FabricEnabled);
            List<string> disp = new List<string>();
            int sel = -1;
            for (int i = 0; i < list.Count; i++)
            {
                disp.Add(list[i].Version + (list[i].Stable ? "  •  стабильная" : ""));
                if (list[i].Version == chosen) sel = i;
            }
            _fabricDropdown.Placeholder = "Загрузчик";
            _fabricDropdown.Enabled = _s.FabricEnabled;
            _fabricDropdown.SetItems(disp, sel);
            if (_s.FabricEnabled) { _fabricNote = "Fabric " + chosen + " установится автоматически"; _fabricNoteDanger = false; }
            else { _fabricNote = "Включите, чтобы играть с модами на Fabric"; _fabricNoteDanger = false; }
        }

        private void OnFabricToggle(bool val)
        {
            string v = _s.SelectedVersion;
            List<FabricLoaderInfo> list;
            if (val && (string.IsNullOrEmpty(v) || !_fabLoaders.TryGetValue(v, out list) || list == null || list.Count == 0))
            {
                SyncFabricUi();
                return;
            }
            _s.FabricEnabled = val;
            SaveSoon();
            SyncFabricUi();
            if (val) LogStore.Add("Fabric Loader включён (" + _fabricChosenLoader + ")."); else LogStore.Add("Fabric Loader выключен.");
            Invalidate();
        }

        private void OnFabricLoaderPicked(int idx)
        {
            string v = _s.SelectedVersion;
            List<FabricLoaderInfo> list;
            if (string.IsNullOrEmpty(v) || !_fabLoaders.TryGetValue(v, out list) || list == null || idx < 0 || idx >= list.Count) return;
            _s.FabricLoader = list[idx].Version;
            SaveSoon();
            SyncFabricUi();
            Invalidate();
        }

        // ================== Аккаунт ==================
        private void OnAccountSegChanged(int idx)
        {
            string type = idx == 1 ? "microsoft" : "offline";
            if (_s.AccountType != type)
            {
                _s.AccountType = type;
                SaveSoon();
                LogStore.Add(idx == 1 ? "Выбран аккаунт Microsoft." : "Выбран офлайн-аккаунт (" + _s.Nickname + ").");
            }
            SyncAccountUi();
        }

        private void OnNickChanged(string text)
        {
            if (Util.IsValidNickname(text))
            {
                if (_s.Nickname != text) { _s.Nickname = text; SaveSoon(); }
            }
            Invalidate();
        }

        private void OpenMsLogin()
        {
            if (_run == RunState.Busy) return;
            LoginDialog dlg = new LoginDialog(_s);
            dlg.StartPosition = FormStartPosition.CenterParent;
            DialogResult dr = dlg.ShowDialog(this);
            dlg.Dispose();
            if (dr == DialogResult.OK)
            {
                _s.AccountType = "microsoft";
                SaveSoon();
                Flash("Вход выполнен", "Аккаунт " + _s.MsName + " готов к игре", false);
            }
            SyncAccountUi();
        }

        private void LogoutMs()
        {
            if (_run == RunState.Busy) return;
            bool ok = MsgDialog.Show(this, "Выйти из аккаунта?", "Токены Microsoft будут удалены с этого компьютера. Для игры с лицензией понадобится войти заново.", MsgKind.Question, true, "Выйти");
            if (!ok) return;
            _s.RefreshToken = "";
            _s.McToken = "";
            _s.McTokenExpires = "";
            _s.MsName = "";
            _s.MsUuid = "";
            _s.MsXuid = "";
            _s.Save();
            LogStore.Add("Выход из аккаунта Microsoft.");
            SyncAccountUi();
            Flash("Вы вышли из аккаунта Microsoft", "Можно войти снова в любой момент", false);
        }

        private async void RefreshMsToken()
        {
            if (_run == RunState.Busy) return;
            _btnMsRefresh.Enabled = false;
            try
            {
                McAccount acc = await MsAuth.RefreshMicrosoftAsync(_s, CancellationToken.None);
                LogStore.Add("Токен Microsoft обновлён для " + acc.Name + ".", LogKind.Ok);
                Flash("Токен обновлён", "Аккаунт " + acc.Name + " подтверждён", false);
            }
            catch (Exception ex)
            {
                LogStore.Add("Не удалось обновить токен: " + ex.Message, LogKind.Error);
                MsgDialog.Show(this, "Не удалось обновить вход", ex.Message, MsgKind.Error, false, null);
            }
            _btnMsRefresh.Enabled = true;
            SyncAccountUi();
        }

        // ================== Параметры ==================
        private static int ParseRes(string s, int fallback)
        {
            int v;
            if (int.TryParse(s, out v) && v >= 320 && v <= 7680) return v;
            return -1;
        }

        private void OnResInputsChanged()
        {
            int w = ParseRes(_resWInput.Text, -1), h = ParseRes(_resHInput.Text, -1);
            if (w > 0) _s.ResWidth = w;
            if (h > 0) _s.ResHeight = h;
            SaveSoon();
            Invalidate();
        }

        private void ClampResInputs()
        {
            int w = ParseRes(_resWInput.Text, -1), h = ParseRes(_resHInput.Text, -1);
            if (w < 0) w = _s.ResWidth; else _s.ResWidth = w;
            if (h < 0) h = _s.ResHeight; else _s.ResHeight = h;
            if (_resWInput.Text != w.ToString()) _resWInput.SetTextSilent(w.ToString());
            if (_resHInput.Text != h.ToString()) _resHInput.SetTextSilent(h.ToString());
            SaveSoon();
        }

        // ================== Отрисовка главной страницы ==================
        private static string Plural(int n, string one, string few, string many)
        {
            int n10 = n % 10, n100 = n % 100;
            if (n10 == 1 && n100 != 11) return one;
            if (n10 >= 2 && n10 <= 4 && (n100 < 10 || n100 >= 20)) return few;
            return many;
        }

        private void PaintCard(Graphics g, RectangleF r)
        {
            Theme t = T;
            float rad = Math.Max(4f, Math.Min(28f, _s.CardRadius));
            // мягкая тень под карточкой
            Ui.Shadow(g, r, rad, 14f, 48, 6f);
            // заливка: чуть светлее сверху
            Color top = Ui.Mix(t.CardBg, Color.FromArgb(t.CardBg.A, 255, 255, 255), 0.045f);
            using (LinearGradientBrush lb = new LinearGradientBrush(new RectangleF(r.X, r.Y - 1f, r.Width, r.Height + 2f), top, t.CardBg, 90f))
                Ui.FillRound(g, lb, r, rad);
            // рамка: сверху светлее, книзу растворяется
            using (LinearGradientBrush lb = new LinearGradientBrush(new RectangleF(r.X, r.Y - 1f, r.Width, r.Height + 2f), Color.FromArgb(62, 255, 255, 255), Color.FromArgb(14, 255, 255, 255), 90f))
            using (GraphicsPath p = Ui.Round(r, rad))
            using (Pen pen = new Pen(lb, 1f)) g.DrawPath(pen, p);
            // тонкий акцентный блик по верхней кромке
            GraphicsState st = g.Save();
            using (GraphicsPath cp = Ui.Round(r, rad)) g.SetClip(cp, CombineMode.Intersect);
            float gw = Math.Min(r.Width * 0.55f, 280f);
            using (LinearGradientBrush ab = new LinearGradientBrush(new RectangleF(r.X, r.Y, gw + 40f, 2f), Color.FromArgb(0, t.Accent), Color.FromArgb(0, t.Accent), 0f))
            {
                ColorBlend cb = new ColorBlend(4);
                cb.Colors = new Color[] { Color.FromArgb(0, t.Accent), Ui.A(t.Accent, 170), Ui.A(t.Accent2, 110), Color.FromArgb(0, t.Accent2) };
                cb.Positions = new float[] { 0f, 0.22f, 0.62f, 1f };
                ab.InterpolationColors = cb;
                g.FillRectangle(ab, r.X + 10f, r.Y, gw, 1.6f);
            }
            g.Restore(st);
        }

        private void PaintDivider(Graphics g, float x1, float x2, float y)
        {
            using (Pen p = new Pen(T.Divider, 1f)) g.DrawLine(p, x1, y, x2, y);
        }

        private string HeaderSubtitle()
        {
            string v = _s.SelectedVersion;
            if (string.IsNullOrEmpty(v))
                return _manifestLoading ? "Загрузка списка версий Minecraft…" : "Выберите версию, чтобы начать";
            string mode = _s.FabricEnabled ? "Fabric Loader" : "Ванилла";
            return "Minecraft " + v + "  •  " + mode + "  •  " + _s.EffectiveMemoryMb + " МБ памяти";
        }

        private void PaintMainPage(Graphics g)
        {
            Theme t = T;
            // ---------- Заголовок ----------
            Ui.Text(g, "Твой мир. Твои правила.", Ui.Semi(27f), t.Text, 244, 22, 720, 40);
            Ui.Text(g, HeaderSubtitle(), Ui.F(12.5f), t.Text2, 246, 63, 720, 20);
            Ui.TextR(g, "Тема", Ui.F(11.5f), t.TextMuted, 866, 61, 82, 24);

            // ---------- Карточка версий ----------
            PaintCard(g, CardVersions);
            Ui.Text(g, "Версия игры", Ui.Semi(15.5f), t.Text, 262, 126, 220, 22);
            string cnt = _manifest == null ? (_manifestLoading ? "загрузка…" : "") : (_filteredCount + " " + Plural(_filteredCount, "версия", "версии", "версий"));
            Ui.TextR(g, cnt, Ui.F(11.5f), t.TextMuted, 580, 127, 174, 20);

            // ---------- Карточка Fabric ----------
            PaintCard(g, CardFabric);
            RectangleF fib = Ui.R(262, 565, 40, 40);
            Ui.FillRound(g, t.A(t.Accent, 28), fib, 13f);
            Ui.DrawRound(g, t.A(t.Accent, 72), fib, 13f, 1f);
            Ui.FabricIcon(g, 282, 585, 22f, Ui.Lighten(t.Accent, 0.15f), t.Accent2);
            Ui.Text(g, "Fabric Loader", Ui.Semi(15.5f), t.Text, 314, 556, 250, 22);
            Ui.Text(g, _fabricNote, Ui.F(11.3f), _fabricNoteDanger ? Ui.Lighten(t.Danger, 0.1f) : t.Text2, 314, 579, 262, 18);

            // ---------- Карточка аккаунта ----------
            PaintCard(g, CardAccount);
            Ui.Text(g, "Аккаунт", Ui.Semi(15.5f), t.Text, 806, 126, 200, 22);
            if (_s.AccountType == "microsoft")
            {
                if (_s.HasMicrosoftAccount)
                {
                    Ui.PixelAvatar(g, Ui.R(806, 208, 48, 48), _s.MsName, t);
                    Ui.Text(g, _s.MsName, Ui.Semi(16f), t.Text, 866, 207, 262, 23);
                    using (SolidBrush dot = new SolidBrush(t.Success)) g.FillEllipse(dot, 866.5f, 238.5f, 7f, 7f);
                    Ui.Text(g, "Лицензия активна", Ui.F(11.5f), Ui.Lighten(t.Success, 0.08f), 879, 232, 200, 18);
                    Ui.Text(g, "UUID: " + Util.DashUuid(_s.MsUuid), Ui.F(10.3f), t.TextMuted, 866, 251, 262, 16);
                }
                else
                {
                    Ui.Text(g, "Войдите через аккаунт Microsoft, чтобы играть с лицензией и своим скином.", Ui.F(12f), t.Text2, 806, 206, 328, 40, StringAlignment.Near, StringAlignment.Near);
                }
            }
            else
            {
                bool valid = Util.IsValidNickname(_nickInput.Text);
                if (valid)
                    Ui.Text(g, "UUID: " + Util.DashUuid(Util.OfflineUuid(_nickInput.Text)), Ui.F(11f), t.TextMuted, 806, 255, 328, 18);
                else
                    Ui.Text(g, "3–16 символов: латинские буквы, цифры и «_»", Ui.F(11.3f), Ui.Lighten(t.Danger, 0.08f), 806, 255, 328, 18);
                Ui.Text(g, "Офлайн-режим подходит для одиночной игры и серверов без проверки лицензии.", Ui.F(11.3f), t.Text2, 806, 282, 328, 38, StringAlignment.Near, StringAlignment.Near);
            }

            // ---------- Карточка параметров ----------
            PaintCard(g, CardParams);
            Ui.Text(g, "Параметры запуска", Ui.Semi(15.5f), t.Text, 806, 370, 230, 22);
            Ui.Text(g, "Оперативная память", Ui.F(12.5f), t.Text2, 806, 402, 200, 22);
            Ui.TextR(g, _s.EffectiveMemoryMb + " МБ", Ui.Semi(14f), Ui.Mix(t.Accent, Color.White, 0.22f), 986, 401, 148, 24);
            int totalGb = Math.Max(1, (int)Math.Round(Util.TotalRamMb() / 1024.0));
            Ui.Text(g, "Шаг 512 МБ  •  всего " + totalGb + " ГБ  •  советуем " + Settings.DefaultMemoryMb() + " МБ", Ui.F(10.5f), t.TextMuted, 806, 459, 328, 16);
            PaintDivider(g, 806, 1134, 482);
            Ui.Text(g, "Своё разрешение окна", Ui.F(12.5f), t.Text, 806, 489, 230, 24);
            Ui.TextC(g, "×", Ui.Semi(13f), t.TextMuted, 908, 522, 30, 36);
            Ui.Text(g, "пикс.", Ui.F(10.5f), t.TextMuted, 1052, 522, 82, 36);
            PaintDivider(g, 806, 1134, 568);
            Ui.Text(g, "Сворачивать лаунчер при запуске", Ui.F(12.5f), t.Text, 806, 579, 270, 24);
        }
    }
}
