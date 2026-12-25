using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;
using ZebroY.Core;

namespace ZebroY.Ui
{
    public partial class MainForm
    {
        // ===== Вкладка «Основные» =====
        private static readonly RectangleF CardSetMem = Ui.R(244, 112, 528, 238);
        private static readonly RectangleF CardSetJava = Ui.R(244, 362, 528, 150);
        private static readonly RectangleF CardSetExtra = Ui.R(244, 524, 528, 108);
        private static readonly RectangleF CardSetDir = Ui.R(788, 112, 364, 158);
        private static readonly RectangleF CardSetBehav = Ui.R(788, 282, 364, 148);
        private static readonly RectangleF CardSetActions = Ui.R(788, 442, 364, 188);

        // ===== Вкладка «Оформление» =====
        private static readonly RectangleF CardSetTheme = Ui.R(244, 112, 528, 264);
        private static readonly RectangleF CardSetAccent = Ui.R(244, 386, 528, 248);
        private static readonly RectangleF CardSetScene = Ui.R(788, 112, 364, 256);
        private static readonly RectangleF CardSetTune = Ui.R(788, 378, 364, 256);

        private static readonly string[] SetStartKeys = new string[] { "main", "music", "friends", "mods", "settings" };
        private static readonly string[] SetStartTitles = new string[] { "Главная", "Музыка", "Друзья", "Сборки", "Настройки" };

        // Общие для страницы виджеты
        private Segmented _setTab;
        private int _setTabIndex;
        private readonly List<Widget> _setGeneralW = new List<Widget>();
        private readonly List<Widget> _setLookW = new List<Widget>();

        // Основные
        private SliderWidget _setMemSlider;
        private TextInput _setJvmInput, _setJavaInput, _setClientIdInput, _setDirInput;
        private Btn _btnJavaBrowse, _btnJavaReset, _btnDirBrowse, _btnDirOpen;
        private ToggleSwitch _setMinToggle;
        private DropdownWidget _setStartPage;
        private Btn _btnSetOpenAppearance, _btnSetResetAppearance;

        // Оформление
        private ThemeList _themeList;
        private AccentSwatches _accentSwatches;
        private Btn _btnAccentReset;
        private SceneStylePicker _scenePicker;
        private Btn _btnBgPick, _btnBgClear;
        private SliderWidget _slGlow, _slDim, _slCard, _slRadius, _slSidebar;
        private ToggleSwitch _setAnimToggle, _setMiniPlayerToggle;

        private bool _setPageBuilt;

        private static int IndexOfChoice(string[] arr, string v, int fallback)
        {
            if (!string.IsNullOrEmpty(v))
                for (int i = 0; i < arr.Length; i++)
                    if (string.Equals(arr[i], v, StringComparison.OrdinalIgnoreCase)) return i;
            return fallback;
        }

        private void BuildSettingsPage(List<Widget> list)
        {
            _setPageBuilt = true;

            // Переключатель вкладок
            _setTab = new Segmented();
            _setTab.Bounds = Ui.R(872, 26, 280, 38);
            _setTab.Items = new string[] { "Основные", "Оформление" };
            _setTab.OnChange = delegate(int idx) { OnSettingsTab(idx); };
            list.Add(_setTab);

            // ================== Вкладка «Основные» ==================
            _setMemSlider = new SliderWidget();
            _setMemSlider.Bounds = Ui.R(258, 186, 500, 32);
            _setMemSlider.Min = 512; _setMemSlider.Max = Math.Max(1024, Settings.MaxMemoryMb); _setMemSlider.Step = 512;
            _setMemSlider.OnChange = delegate(double v) { _s.MemoryMb = (int)Math.Round(v); SaveSoon(); Invalidate(); };
            AddGeneral(list, _setMemSlider);

            _setJvmInput = new TextInput();
            _setJvmInput.Bounds = Ui.R(262, 282, 492, 38);
            _setJvmInput.FontPx = 12.5f;
            _setJvmInput.Placeholder = "-XX:+UseG1GC -XX:+ParallelRefProcEnabled …";
            _setJvmInput.OnChange = delegate(string s) { _s.JvmArgs = s; SaveSoon(); };
            AddGeneral(list, _setJvmInput);

            _setJavaInput = new TextInput();
            _setJavaInput.Bounds = Ui.R(262, 428, 330, 38);
            _setJavaInput.FontPx = 12f;
            _setJavaInput.Placeholder = "Автоматически (рекомендуется)";
            _setJavaInput.OnChange = delegate(string s) { _s.JavaPath = s.Trim(); SaveSoon(); };
            AddGeneral(list, _setJavaInput);

            _btnJavaBrowse = new Btn();
            _btnJavaBrowse.Kind = BtnKind.Secondary; _btnJavaBrowse.Pill = true; _btnJavaBrowse.Text = "Обзор…"; _btnJavaBrowse.FontPx = 12f;
            _btnJavaBrowse.Bounds = Ui.R(600, 428, 88, 38);
            _btnJavaBrowse.OnClick = delegate { BrowseJava(); };
            AddGeneral(list, _btnJavaBrowse);

            _btnJavaReset = new Btn();
            _btnJavaReset.Kind = BtnKind.Ghost; _btnJavaReset.Pill = true; _btnJavaReset.Text = "Сброс"; _btnJavaReset.FontPx = 11.5f;
            _btnJavaReset.Bounds = Ui.R(694, 428, 60, 38);
            _btnJavaReset.OnClick = delegate { ResetJava(); };
            AddGeneral(list, _btnJavaReset);

            _setClientIdInput = new TextInput();
            _setClientIdInput.Bounds = Ui.R(262, 562, 492, 34);
            _setClientIdInput.FontPx = 12f;
            _setClientIdInput.Placeholder = "По умолчанию — оставьте пустым";
            _setClientIdInput.OnChange = delegate(string s) { _s.ClientIdOverride = s.Trim(); SaveSoon(); Invalidate(); };
            AddGeneral(list, _setClientIdInput);

            _setDirInput = new TextInput();
            _setDirInput.Bounds = Ui.R(806, 156, 328, 36);
            _setDirInput.FontPx = 12f;
            _setDirInput.Placeholder = "Папка игры";
            _setDirInput.OnChange = delegate(string s) { _s.GameDir = s.Trim(); SaveSoon(); };
            AddGeneral(list, _setDirInput);

            _btnDirBrowse = new Btn();
            _btnDirBrowse.Kind = BtnKind.Secondary; _btnDirBrowse.Pill = true; _btnDirBrowse.Text = "Обзор…"; _btnDirBrowse.FontPx = 12f;
            _btnDirBrowse.Bounds = Ui.R(806, 200, 128, 32);
            _btnDirBrowse.OnClick = delegate { BrowseGameDir(); };
            AddGeneral(list, _btnDirBrowse);

            _btnDirOpen = new Btn();
            _btnDirOpen.Kind = BtnKind.Secondary; _btnDirOpen.Pill = true; _btnDirOpen.Text = "Открыть папку"; _btnDirOpen.FontPx = 12f;
            _btnDirOpen.IconKind = BtnIconKind.Glyph; _btnDirOpen.Glyph = "\uE8B7"; _btnDirOpen.GlyphSize = 12.5f;
            _btnDirOpen.Bounds = Ui.R(942, 200, 192, 32);
            _btnDirOpen.OnClick = delegate { OpenGameFolder(); };
            AddGeneral(list, _btnDirOpen);

            _setMinToggle = new ToggleSwitch();
            _setMinToggle.Bounds = Ui.R(1090, 322, 46, 26);
            _setMinToggle.OnChange = delegate(bool val) { _s.MinimizeOnLaunch = val; SaveSoon(); };
            AddGeneral(list, _setMinToggle);

            _setStartPage = new DropdownWidget();
            _setStartPage.Bounds = Ui.R(804, 382, 332, 34);
            _setStartPage.FontPx = 12f;
            _setStartPage.SetItems(new List<string>(SetStartTitles), 0);
            _setStartPage.OnChange = delegate(int idx)
            {
                if (idx >= 0 && idx < SetStartKeys.Length)
                {
                    _s.StartPage = SetStartKeys[idx];
                    SaveSoon();
                }
            };
            AddGeneral(list, _setStartPage);

            _btnSetOpenAppearance = new Btn();
            _btnSetOpenAppearance.Kind = BtnKind.Secondary; _btnSetOpenAppearance.Pill = true;
            _btnSetOpenAppearance.Text = "Настроить оформление"; _btnSetOpenAppearance.FontPx = 12.5f;
            _btnSetOpenAppearance.IconKind = BtnIconKind.Glyph; _btnSetOpenAppearance.Glyph = "\uE790"; _btnSetOpenAppearance.GlyphSize = 13f;
            _btnSetOpenAppearance.Bounds = Ui.R(804, 486, 332, 36);
            _btnSetOpenAppearance.OnClick = delegate { OnSettingsTab(1); };
            AddGeneral(list, _btnSetOpenAppearance);

            _btnSetResetAppearance = new Btn();
            _btnSetResetAppearance.Kind = BtnKind.Ghost; _btnSetResetAppearance.Pill = true;
            _btnSetResetAppearance.Text = "Сбросить оформление"; _btnSetResetAppearance.FontPx = 12f;
            _btnSetResetAppearance.Bounds = Ui.R(804, 530, 332, 34);
            _btnSetResetAppearance.OnClick = delegate { ResetAppearance(); };
            AddGeneral(list, _btnSetResetAppearance);

            // ================== Вкладка «Оформление» ==================
            _themeList = new ThemeList();
            _themeList.Columns = 2; _themeList.ColGap = 8f; _themeList.RowH = 38f;
            _themeList.Bounds = Ui.R(258, 152, 504, 228);
            _themeList.OnPick = delegate(int idx) { ApplyTheme(idx); };
            AddLook(list, _themeList);

            _accentSwatches = new AccentSwatches();
            _accentSwatches.D = 28f; _accentSwatches.Gap = 12f; _accentSwatches.Columns = 8; _accentSwatches.RowGap = 12f;
            _accentSwatches.Bounds = Ui.R(270, 448, 308, 68);
            _accentSwatches.OnPick = delegate(string hex) { OnAccentPicked(hex); };
            AddLook(list, _accentSwatches);

            _btnAccentReset = new Btn();
            _btnAccentReset.Kind = BtnKind.Ghost; _btnAccentReset.Pill = true;
            _btnAccentReset.Text = "Сбросить акцент"; _btnAccentReset.FontPx = 11.5f;
            _btnAccentReset.Bounds = Ui.R(262, 528, 170, 32);
            _btnAccentReset.OnClick = delegate { OnAccentPicked(""); };
            AddLook(list, _btnAccentReset);

            _scenePicker = new SceneStylePicker();
            _scenePicker.Columns = 3; _scenePicker.ColGap = 8f; _scenePicker.RowGap = 6f;
            _scenePicker.Bounds = Ui.R(804, 184, 332, 84);
            _scenePicker.OnPick = delegate(int idx)
            {
                if (idx < 0 || idx >= SceneStylePicker.Keys.Length) return;
                _s.SceneStyle = SceneStylePicker.Keys[idx];
                SaveSoon();
                ApplyAppearance();
                SyncAppearanceWidgets();
                LogStore.Add("Стиль фона: " + SceneStylePicker.Titles[idx]);
            };
            AddLook(list, _scenePicker);

            _setAnimToggle = new ToggleSwitch();
            _setAnimToggle.Bounds = Ui.R(1092, 154, 46, 26);
            _setAnimToggle.OnChange = delegate(bool val)
            {
                _s.SceneAnimated = val;
                SaveSoon();
                ApplyAppearance();
            };
            AddLook(list, _setAnimToggle);

            _btnBgPick = new Btn();
            _btnBgPick.Kind = BtnKind.Secondary; _btnBgPick.Pill = true;
            _btnBgPick.Text = "Выбрать фон…"; _btnBgPick.FontPx = 11.5f;
            _btnBgPick.IconKind = BtnIconKind.Glyph; _btnBgPick.Glyph = "\uE8B9"; _btnBgPick.GlyphSize = 12.5f;
            _btnBgPick.Bounds = Ui.R(804, 298, 158, 32);
            _btnBgPick.OnClick = delegate { BrowseBgImage(); };
            AddLook(list, _btnBgPick);

            _btnBgClear = new Btn();
            _btnBgClear.Kind = BtnKind.Ghost; _btnBgClear.Pill = true;
            _btnBgClear.Text = "Убрать"; _btnBgClear.FontPx = 11.5f;
            _btnBgClear.Bounds = Ui.R(968, 298, 84, 32);
            _btnBgClear.OnClick = delegate { ClearBgImage(); };
            AddLook(list, _btnBgClear);

            _slGlow = new SliderWidget();
            _slGlow.Bounds = Ui.R(804, 461, 332, 22);
            _slGlow.Min = 0; _slGlow.Max = 200; _slGlow.Step = 5;
            _slGlow.OnChange = delegate(double v)
            {
                _s.GlowIntensity = (int)Math.Round(v);
                SaveSoon();
                ApplyAppearance();
                Invalidate();
            };
            AddLook(list, _slGlow);

            _slDim = new SliderWidget();
            _slDim.Bounds = Ui.R(804, 497, 332, 22);
            _slDim.Min = 0; _slDim.Max = 70; _slDim.Step = 5;
            _slDim.OnChange = delegate(double v)
            {
                _s.BgDim = (int)Math.Round(v);
                SaveSoon();
                ApplyAppearance();
                Invalidate();
            };
            AddLook(list, _slDim);

            _slCard = new SliderWidget();
            _slCard.Bounds = Ui.R(804, 533, 332, 22);
            _slCard.Min = 0; _slCard.Max = 100; _slCard.Step = 5;
            _slCard.OnChange = delegate(double v)
            {
                _s.CardAlpha = (int)Math.Round(v);
                SaveSoon();
                ApplyAppearance();
                Invalidate();
            };
            AddLook(list, _slCard);

            _slRadius = new SliderWidget();
            _slRadius.Bounds = Ui.R(804, 569, 332, 22);
            _slRadius.Min = 4; _slRadius.Max = 28; _slRadius.Step = 2;
            _slRadius.OnChange = delegate(double v)
            {
                _s.CardRadius = (int)Math.Round(v);
                SaveSoon();
                ApplyAppearance();
                Invalidate();
            };
            AddLook(list, _slRadius);

            _slSidebar = new SliderWidget();
            _slSidebar.Bounds = Ui.R(804, 605, 332, 22);
            _slSidebar.Min = 50; _slSidebar.Max = 100; _slSidebar.Step = 5;
            _slSidebar.OnChange = delegate(double v)
            {
                _s.SidebarOpacity = (int)Math.Round(v);
                SaveSoon();
                ApplyAppearance();
                Invalidate();
            };
            AddLook(list, _slSidebar);

            _setMiniPlayerToggle = new ToggleSwitch();
            _setMiniPlayerToggle.Bounds = Ui.R(1092, 414, 46, 26);
            _setMiniPlayerToggle.OnChange = delegate(bool val)
            {
                _s.ShowMiniPlayer = val;
                SaveSoon();
                ApplyAppearance();
                Invalidate();
            };
            AddLook(list, _setMiniPlayerToggle);

            SetSettingsTab(_setTabIndex);
        }

        private void AddGeneral(List<Widget> list, Widget w)
        {
            list.Add(w);
            _setGeneralW.Add(w);
        }

        private void AddLook(List<Widget> list, Widget w)
        {
            list.Add(w);
            _setLookW.Add(w);
            w.Visible = false;
        }

        private void OnSettingsTab(int idx)
        {
            if (idx == _setTabIndex) { SetSettingsTab(idx); return; }
            SetSettingsTab(idx);
            LogStore.Add("Настройки: вкладка «" + (idx == 0 ? "Основные" : "Оформление") + "»");
        }

        private void SetSettingsTab(int idx)
        {
            if (idx < 0 || idx > 1) idx = 0;
            _setTabIndex = idx;
            if (_setTab != null) _setTab.SelectedIndex = idx;
            for (int i = 0; i < _setGeneralW.Count; i++) _setGeneralW[i].Visible = idx == 0;
            for (int i = 0; i < _setLookW.Count; i++) _setLookW[i].Visible = idx == 1;
            Invalidate();
        }

        // ================== Синхронизация ==================
        private void SyncSettingsPage()
        {
            if (!_setPageBuilt) return;
            int maxMem = Math.Max(1024, Settings.MaxMemoryMb);
            _setMemSlider.Min = 512; _setMemSlider.Max = maxMem; _setMemSlider.Step = 512;
            _setMemSlider.SetValueSilent(Math.Min(_s.EffectiveMemoryMb, maxMem));
            _setJvmInput.SetTextSilent(_s.JvmArgs ?? "");
            _setJavaInput.SetTextSilent(_s.JavaPath ?? "");
            _setClientIdInput.SetTextSilent(_s.ClientIdOverride ?? "");
            _setDirInput.SetTextSilent(_s.EffectiveGameDir);
            _setMinToggle.SetValueSilent(_s.MinimizeOnLaunch);
            _setStartPage.SetItems(new List<string>(SetStartTitles), IndexOfChoice(SetStartKeys, _s.StartPage, 0));
            SyncAppearanceWidgets();
            SetSettingsTab(_setTabIndex);
        }

        private void SyncAppearanceWidgets()
        {
            if (!_setPageBuilt) return;
            if (_accentSwatches != null) _accentSwatches.Selected = _s.AccentHex ?? "";
            if (_btnAccentReset != null) _btnAccentReset.Enabled = !string.IsNullOrEmpty(_s.AccentHex);
            if (_scenePicker != null) _scenePicker.SelectedKey = _s.SceneStyle;
            if (_btnBgClear != null) _btnBgClear.Enabled = !string.IsNullOrEmpty(_s.BgImage);
            if (_slGlow != null) _slGlow.SetValueSilent(_s.GlowIntensity);
            if (_slDim != null) _slDim.SetValueSilent(_s.BgDim);
            if (_slCard != null) _slCard.SetValueSilent(_s.CardAlpha);
            if (_slRadius != null) _slRadius.SetValueSilent(_s.CardRadius);
            if (_slSidebar != null) _slSidebar.SetValueSilent(_s.SidebarOpacity);
            if (_setAnimToggle != null) _setAnimToggle.SetValueSilent(_s.SceneAnimated);
            if (_setMiniPlayerToggle != null) _setMiniPlayerToggle.SetValueSilent(_s.ShowMiniPlayer);
        }

        // ================== Действия: оформление ==================
        private void OnAccentPicked(string hex)
        {
            _s.AccentHex = AccentSwatches.NormalizeKey(hex);
            SaveSoon();
            ApplyAppearance();
            SyncAppearanceWidgets();
            LogStore.Add("Акцент оформления: " + AccentSwatches.NameFor(_s.AccentHex));
            Invalidate();
        }

        private void BrowseBgImage()
        {
            using (OpenFileDialog dlg = new OpenFileDialog())
            {
                dlg.Title = "Выберите фоновое изображение";
                dlg.Filter = "Изображения (*.png;*.jpg;*.jpeg;*.bmp;*.gif)|*.png;*.jpg;*.jpeg;*.bmp;*.gif|Все файлы (*.*)|*.*";
                dlg.CheckFileExists = true;
                string cur = _s.BgImage;
                if (!string.IsNullOrEmpty(cur) && File.Exists(cur)) { try { dlg.InitialDirectory = Path.GetDirectoryName(cur); } catch { } }
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    _s.BgImage = dlg.FileName;
                    SaveSoon();
                    ApplyAppearance();
                    SyncAppearanceWidgets();
                    LogStore.Add("Фоновое изображение: " + dlg.FileName);
                    Flash("Фон обновлён", Path.GetFileName(dlg.FileName), false);
                    Invalidate();
                }
            }
        }

        private void ClearBgImage()
        {
            if (string.IsNullOrEmpty(_s.BgImage)) return;
            _s.BgImage = "";
            SaveSoon();
            ApplyAppearance();
            SyncAppearanceWidgets();
            LogStore.Add("Собственный фон убран — используется стиль сцены.");
            Flash("Фон сброшен", "Снова работает выбранный стиль сцены", false);
            Invalidate();
        }

        private void ResetAppearance()
        {
            bool ok = MsgDialog.Show(this, "Сбросить оформление?",
                "Тема, акцент, фон, свечение, плотность и скругление карточек, прозрачность сайдбара и вид мини-плеера вернутся к стандартным значениям.\n\nОстальные настройки (аккаунт, память, Java, папка игры) не изменятся.",
                MsgKind.Question, true, "Сбросить");
            if (!ok) return;
            _s.Theme = "emerald";
            _s.SceneStyle = "mountains";
            _s.AccentHex = "";
            _s.GlowIntensity = 100;
            _s.BgDim = 0;
            _s.CardAlpha = 50;
            _s.CardRadius = 18;
            _s.SidebarOpacity = 100;
            _s.SceneAnimated = true;
            _s.ShowMiniPlayer = true;
            _s.BgImage = "";
            SaveSoon();
            ApplyAppearance();
            SyncAppearanceWidgets();
            LogStore.Add("Оформление сброшено к стандартному.");
            Flash("Оформление сброшено", "Тема «Изумруд», стандартный фон и свечение", false);
            Invalidate();
        }

        // ================== Действия: основные ==================
        private void BrowseJava()
        {
            using (OpenFileDialog dlg = new OpenFileDialog())
            {
                dlg.Title = "Выберите java.exe или javaw.exe";
                dlg.Filter = "Java (java.exe; javaw.exe)|java.exe;javaw.exe|Все файлы (*.*)|*.*";
                dlg.CheckFileExists = true;
                string cur = _s.JavaPath;
                if (!string.IsNullOrEmpty(cur) && File.Exists(cur)) dlg.InitialDirectory = Path.GetDirectoryName(cur);
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    _s.JavaPath = dlg.FileName;
                    _setJavaInput.SetTextSilent(dlg.FileName);
                    SaveSoon();
                    LogStore.Add("Указан путь к Java: " + dlg.FileName);
                }
            }
        }

        private void ResetJava()
        {
            _s.JavaPath = "";
            _setJavaInput.SetTextSilent("");
            SaveSoon();
            LogStore.Add("Путь к Java сброшен — используется автоматическая загрузка.");
            Flash("Java: автоматический выбор", "Лаунчер сам скачает подходящую версию", false);
        }

        private void BrowseGameDir()
        {
            using (FolderBrowserDialog dlg = new FolderBrowserDialog())
            {
                dlg.Description = "Выберите папку игры (здесь будут храниться версии, ресурсы и моды)";
                dlg.ShowNewFolderButton = true;
                try { dlg.SelectedPath = _s.EffectiveGameDir; } catch { }
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    _s.GameDir = dlg.SelectedPath;
                    _setDirInput.SetTextSilent(_s.EffectiveGameDir);
                    SaveSoon();
                    GamePaths gp = new GamePaths(_s.EffectiveGameDir);
                    MinecraftInstaller.EnsureBaseDirs(gp);
                    LogStore.Add("Папка игры изменена: " + _s.EffectiveGameDir);
                }
            }
        }

        // ================== Отрисовка ==================
        private void PaintSettingsPage(Graphics g)
        {
            Theme t = T;
            Ui.Text(g, "Настройки", Ui.Semi(27f), t.Text, 244, 22, 500, 40);
            if (_setTabIndex == 0)
                Ui.Text(g, "Память, Java, папка игры и поведение лаунчера", Ui.F(12.5f), t.Text2, 246, 63, 660, 20);
            else
                Ui.Text(g, "Тема, акценты, фон и свечение — настройте лаунчер под себя", Ui.F(12.5f), t.Text2, 246, 63, 660, 20);
            if (_setTabIndex == 0) PaintSettingsGeneral(g);
            else PaintSettingsLook(g);
        }

        private void PaintSettingsGeneral(Graphics g)
        {
            Theme t = T;

            // ---------- Память и JVM ----------
            PaintCard(g, CardSetMem);
            Ui.Text(g, "Память и JVM", Ui.Semi(15.5f), t.Text, 262, 126, 300, 22);
            Ui.Text(g, "Оперативная память", Ui.F(12.5f), t.Text2, 262, 160, 220, 22);
            Ui.TextR(g, _s.EffectiveMemoryMb + " МБ", Ui.Semi(14f), Ui.Mix(t.Accent, Color.White, 0.22f), 598, 159, 156, 24);
            int totalGb = Math.Max(1, (int)Math.Round(Util.TotalRamMb() / 1024.0));
            Ui.Text(g, "Шаг 512 МБ  •  всего " + totalGb + " ГБ  •  советуем " + Settings.DefaultMemoryMb() + " МБ  •  максимум " + Settings.MaxMemoryMb + " МБ", Ui.F(10.5f), t.TextMuted, 262, 222, 492, 16);
            PaintDivider(g, 262, 754, 250);
            Ui.Text(g, "Аргументы JVM (необязательно)", Ui.F(12f), t.Text2, 262, 256, 492, 20);
            Ui.Text(g, "Дополнительные параметры Java. Оставьте пустым, если не уверены.", Ui.F(10.5f), t.TextMuted, 262, 325, 492, 16);

            // ---------- Java ----------
            PaintCard(g, CardSetJava);
            Ui.Text(g, "Java", Ui.Semi(15.5f), t.Text, 262, 376, 200, 22);
            Ui.Text(g, "Путь к java.exe или javaw.exe", Ui.F(11.5f), t.Text2, 262, 405, 400, 18);
            Ui.Text(g, "Пусто — лаунчер сам скачает нужную версию Java (рекомендуется).", Ui.F(10.5f), t.TextMuted, 262, 474, 492, 16);

            // ---------- Дополнительно ----------
            PaintCard(g, CardSetExtra);
            Ui.Text(g, "Дополнительно", Ui.Semi(15f), t.Text, 262, 536, 240, 20);
            bool customId = !string.IsNullOrWhiteSpace(_s.ClientIdOverride) && _s.ClientIdOverride.Trim() != Settings.DefaultClientId;
            if (customId)
                Ui.Text(g, "Используется пользовательский Client ID для входа Microsoft.", Ui.F(10.5f), Ui.Lighten(t.Warning, 0.05f), 262, 601, 492, 16);
            else
                Ui.Text(g, "Client ID приложения для входа через Microsoft. Меняйте, только если знаете зачем.", Ui.F(10.5f), t.TextMuted, 262, 601, 492, 16);

            // ---------- Папка игры ----------
            PaintCard(g, CardSetDir);
            Ui.Text(g, "Папка игры", Ui.Semi(15.5f), t.Text, 806, 126, 200, 22);
            Ui.Text(g, "Версии, ресурсы, библиотеки и моды", Ui.F(10.5f), t.TextMuted, 806, 240, 328, 14);
            Ui.Text(g, "Изменения применятся при следующем запуске", Ui.F(10.5f), t.TextMuted, 806, 254, 328, 14);

            // ---------- Поведение ----------
            PaintCard(g, CardSetBehav);
            Ui.Text(g, "Поведение", Ui.Semi(15.5f), t.Text, 806, 296, 200, 22);
            Ui.Text(g, "Сворачивать при запуске игры", Ui.F(12f), t.Text, 806, 322, 278, 26);
            Ui.Text(g, "Стартовая страница", Ui.F(11.5f), t.Text2, 806, 360, 300, 18);

            // ---------- Быстрые действия ----------
            PaintCard(g, CardSetActions);
            Ui.Text(g, "Быстрые действия", Ui.Semi(15.5f), t.Text, 806, 456, 260, 22);
            Ui.Text(g, "Сброс вернёт стандартную тему, акцент, фон, свечение и сайдбар. Аккаунт, память и папка игры останутся прежними.", Ui.F(10.3f), t.TextMuted, 806, 576, 328, 42, StringAlignment.Near, StringAlignment.Near);
        }

        private void PaintSettingsLook(Graphics g)
        {
            Theme t = T;

            // ---------- Тема оформления ----------
            PaintCard(g, CardSetTheme);
            Ui.Text(g, "Тема оформления", Ui.Semi(15.5f), t.Text, 262, 126, 300, 22);
            Ui.TextR(g, Themes.All.Count + " " + Plural(Themes.All.Count, "тема", "темы", "тем") + "  •  нажмите, чтобы применить", Ui.F(10.8f), t.TextMuted, 520, 129, 238, 18);

            // ---------- Акцентный цвет ----------
            PaintCard(g, CardSetAccent);
            Ui.Text(g, "Акцентный цвет", Ui.Semi(15.5f), t.Text, 262, 400, 280, 22);
            Ui.TextR(g, AccentSwatches.NameFor(_s.AccentHex), Ui.F(11.5f), Ui.Mix(t.Accent, Color.White, 0.2f), 598, 403, 160, 18);
            Ui.Text(g, "Один цвет перекрасит кнопки, ползунки, графики и подсветку на всех страницах.", Ui.F(10.6f), t.TextMuted, 262, 425, 496, 18);
            Ui.Text(g, "Акцент: " + AccentSwatches.NameFor(_s.AccentHex), Ui.F(11.3f), t.Text2, 262, 572, 300, 20);
            Theme baseTheme = Themes.ByKey(_s.Theme);
            string accNote = string.IsNullOrEmpty(_s.AccentHex)
                ? "Авто — цвет из выбранной темы"
                : "Вручную — поверх темы «" + (baseTheme != null ? baseTheme.Name : "—") + "»";
            Ui.Text(g, accNote, Ui.F(10.3f), t.TextMuted, 440, 535, 236, 18);
            PaintAccentPreview(g, new RectangleF(624f, 562f, 134f, 40f), t);

            // ---------- Фон и сцена ----------
            PaintCard(g, CardSetScene);
            Ui.Text(g, "Фон и сцена", Ui.Semi(15.5f), t.Text, 806, 126, 220, 22);
            Ui.Text(g, "Стиль фона", Ui.F(11.5f), t.Text2, 806, 159, 140, 18);
            Ui.TextR(g, "Анимация", Ui.F(11.5f), t.Text2, 926, 159, 142, 18);
            Ui.Text(g, "Своё фоновое изображение", Ui.F(11.5f), t.Text2, 806, 274, 300, 18);
            bool hasBg = !string.IsNullOrEmpty(_s.BgImage);
            string bgText;
            Color bgColor;
            if (hasBg)
            {
                bgText = "Фон: " + Path.GetFileName(_s.BgImage);
                bgColor = Ui.Mix(t.Accent, Color.White, 0.12f);
            }
            else
            {
                bgText = "Не выбрано — работает выбранный стиль сцены";
                bgColor = t.TextMuted;
            }
            Ui.Text(g, bgText, Ui.F(10.5f), bgColor, 806, 336, 328, 18);

            // ---------- Свечение, плотность и формы ----------
            PaintCard(g, CardSetTune);
            Ui.Text(g, "Свечение и формы", Ui.Semi(15.5f), t.Text, 806, 390, 260, 22);
            Ui.TextR(g, "Мини-плеер", Ui.F(11.5f), t.Text2, 960, 417, 122, 18);
            PaintSliderLabel(g, "Яркость свечения", _s.GlowIntensity + "%", 444, t);
            PaintSliderLabel(g, "Затемнение фона", _s.BgDim + "%", 480, t);
            PaintSliderLabel(g, "Плотность карточек", _s.CardAlpha + "%", 516, t);
            PaintSliderLabel(g, "Скругление карточек", _s.CardRadius + "px", 552, t);
            PaintSliderLabel(g, "Прозрачность сайдбара", _s.SidebarOpacity + "%", 588, t);
        }

        private void PaintSliderLabel(Graphics g, string label, string value, float y, Theme t)
        {
            Ui.Text(g, label, Ui.F(11.5f), t.Text2, 806, y, 220, 18);
            Ui.TextR(g, value, Ui.Semi(12.3f), Ui.Mix(t.Accent, Color.White, 0.22f), 1030, y - 1, 106, 20);
        }

        private void PaintAccentPreview(Graphics g, RectangleF r, Theme t)
        {
            // мини-кнопка «ИГРАТЬ» в пользовательском акценте — наглядный предпросмотр
            Ui.Glow(g, r.X + r.Width / 2f, r.Y + r.Height / 2f, r.Width + 26f, t.Accent, 44);
            using (LinearGradientBrush b = new LinearGradientBrush(Ui.Inflate(r, 1f), Ui.Lighten(t.Accent, 0.06f), t.Accent2, 0f))
                Ui.FillRound(g, b, r, r.Height / 2f);
            Ui.DrawRound(g, Color.FromArgb(60, 255, 255, 255), Ui.Inflate(r, -0.5f), r.Height / 2f, 1f);
            // треугольник «play»
            PointF[] tri = new PointF[] { new PointF(r.X + 24f, r.Y + 13f), new PointF(r.X + 24f, r.Y + 27f), new PointF(r.X + 36f, r.Y + 20f) };
            using (SolidBrush sb = new SolidBrush(t.OnAccent)) g.FillPolygon(sb, tri);
            Ui.Text(g, "ИГРАТЬ", Ui.Semi(12.5f), t.OnAccent, r.X + 42f, r.Y, r.Width - 50f, r.Height);
        }
    }
}
