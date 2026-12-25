using System;
using System.Collections.Generic;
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
    /// <summary>Окно импорта сборок из других лаунчеров и списка сохранённых сборок.</summary>
    public class PackImportOverlay : Widget
    {
        public Action OnClose;
        public Action OnClosed;
        public Action<ImportedPackRecord> OnApply;
        public Action<string, string, bool> OnFlash;

        private Settings _s;
        private int _tab;   // 0 — импорт, 1 — сохранённые
        private int _phase; // 0 — выбор, 1 — импорт, 2 — готово, 3 — ошибка
        private readonly List<PackSource> _packs = new List<PackSource>();
        private int _selected = -1;
        private bool _scanning;
        private int _scanSeq;
        private string _scanError = "", _pickError = "";
        private bool _importing, _cancelRequested;
        private string _status = "";
        private CancellationTokenSource _importCts;
        private PackImportResult _result;
        private string _error = "";
        private volatile bool _closed;
        private readonly List<ImportedPackRecord> _saved = new List<ImportedPackRecord>();
        private readonly PackScroll _scroll = new PackScroll(), _savedScroll = new PackScroll();
        private bool _hoverClose;
        private int _hoverTab = -1, _hoverBtn, _hoverRow = -1, _savedHoverRow = -1, _savedHoverBtn;

        private const float ChooseRowH = 64f, SavedRowH = 86f;
        private static readonly RectangleF PanelRect = Ui.R((Ui.W - 880f) / 2f, (Ui.H - 620f) / 2f, 880f, 620f);

        public override Cursor Cursor { get { return Cursors.Hand; } }

        private static RectangleF CloseRect { get { RectangleF p = PanelRect; return new RectangleF(p.Right - 46f, p.Y + 16f, 30f, 30f); } }
        private static RectangleF TabRect(int i)
        {
            RectangleF p = PanelRect;
            return i == 0 ? new RectangleF(p.X + 26f, p.Y + 104f, 188f, 32f) : new RectangleF(p.X + 222f, p.Y + 104f, 164f, 32f);
        }
        private static RectangleF ChooseListRect { get { RectangleF p = PanelRect; return new RectangleF(p.X + 26f, p.Y + 190f, p.Width - 52f, 330f); } }
        private static RectangleF SavedListRect { get { RectangleF p = PanelRect; return new RectangleF(p.X + 26f, p.Y + 148f, p.Width - 52f, 372f); } }
        private static RectangleF ActionRect(int i)
        {
            RectangleF p = PanelRect;
            if (i == 0) return new RectangleF(p.X + 26f, p.Y + 146f, 178f, 34f);
            if (i == 1) return new RectangleF(p.X + 212f, p.Y + 146f, 150f, 34f);
            return new RectangleF(p.X + 370f, p.Y + 146f, 156f, 34f);
        }
        private static RectangleF FooterPrimaryRect { get { RectangleF p = PanelRect; return new RectangleF(p.Right - 26f - 164f, p.Y + 550f, 164f, 38f); } }
        private static RectangleF FooterSecondaryRect { get { RectangleF pr = FooterPrimaryRect; return new RectangleF(pr.X - 10f - 104f, pr.Y, 104f, 38f); } }
        private static RectangleF FooterRightRect { get { RectangleF p = PanelRect; return new RectangleF(p.Right - 26f - 112f, p.Y + 550f, 112f, 38f); } }
        private static RectangleF SavedEmptyImportRect { get { RectangleF l = SavedListRect; return new RectangleF(l.X + l.Width / 2f - 95f, l.Y + 238f, 190f, 36f); } }

        private float MaxScrollChoose { get { return Math.Max(0f, _packs.Count * ChooseRowH - ChooseListRect.Height); } }
        private float MaxScrollSaved { get { return Math.Max(0f, _saved.Count * SavedRowH - SavedListRect.Height); } }

        // ================== Жизненный цикл ==================
        public void Begin(Settings s)
        {
            _s = s ?? Settings.Current;
            _tab = 0; _phase = 0; _error = ""; _pickError = ""; _scanError = ""; _status = ""; _result = null;
            LoadSaved(true);
            StartScan();
        }

        public override void OverlayClosed()
        {
            _closed = true;
            if (_importCts != null) { try { _importCts.Cancel(); } catch { } }
            if (OnClosed != null) OnClosed();
        }

        private void Post(Action a)
        {
            if (a == null || _closed || Host == null) return;
            try
            {
                if (Host.IsDisposed || Host.Disposing || !Host.IsHandleCreated) return;
                if (Host.InvokeRequired) Host.BeginInvoke(a);
                else a();
            }
            catch { }
        }

        private void Refresh()
        {
            if (Host != null) Host.Invalidate();
        }

        private void LoadSaved(bool resetScroll)
        {
            _saved.Clear();
            try { _saved.AddRange(Modpacks.LoadImported()); } catch { }
            if (resetScroll) { _savedScroll.Reset(); _savedHoverRow = -1; _savedHoverBtn = 0; }
            else _savedScroll.Clamp(MaxScrollSaved);
        }

        // ================== Сканирование ==================
        private void StartScan()
        {
            if (_s == null) return;
            _scanning = true; _scanError = ""; _pickError = "";
            _packs.Clear(); _selected = -1;
            _scroll.Reset();
            int seq = ++_scanSeq;
            Refresh();
            Settings settings = _s;
            Task.Run(delegate
            {
                List<PackSource> res = new List<PackSource>();
                string err = "";
                try { res = Modpacks.Scan(settings); }
                catch (Exception ex) { err = ex.Message; }
                Post(delegate
                {
                    if (_closed || seq != _scanSeq) return;
                    _scanning = false;
                    if (err.Length > 0) _scanError = err;
                    _packs.Clear();
                    if (res != null) _packs.AddRange(res);
                    _selected = -1;
                    _scroll.Reset();
                    Refresh();
                });
            });
        }

        private void PickFile()
        {
            if (_scanning || _importing || Host == null) return;
            using (OpenFileDialog dlg = new OpenFileDialog())
            {
                dlg.Title = "Выберите сборку (.mrpack или .zip)";
                dlg.Filter = "Сборки (*.mrpack;*.zip)|*.mrpack;*.zip|Modrinth (*.mrpack)|*.mrpack|ZIP-архивы (*.zip)|*.zip|Все файлы (*.*)|*.*";
                dlg.CheckFileExists = true;
                try { dlg.InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory); } catch { }
                if (dlg.ShowDialog(Host) != DialogResult.OK) return;
                try
                {
                    AddManualSource(Modpacks.DescribeFile(dlg.FileName));
                }
                catch (Exception ex)
                {
                    _pickError = ex.Message;
                    LogStore.Add("Не удалось открыть сборку: " + ex.Message, LogKind.Warn);
                    Refresh();
                }
            }
        }

        private void PickFolder()
        {
            if (_scanning || _importing || Host == null) return;
            using (FolderBrowserDialog dlg = new FolderBrowserDialog())
            {
                dlg.Description = "Выберите папку сборки (например, .minecraft, инстанс PrismLauncher / MultiMC, папку CurseForge или Modrinth App)";
                dlg.ShowNewFolderButton = false;
                try { dlg.SelectedPath = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile); } catch { }
                if (dlg.ShowDialog(Host) != DialogResult.OK) return;
                try
                {
                    PackSource src = Modpacks.DescribeFolder(dlg.SelectedPath, "Папка", "folder");
                    if (src == null) throw new Exception("В выбранной папке не найдено модов, ресурспаков, шейдеров или конфигов.");
                    AddManualSource(src);
                }
                catch (Exception ex)
                {
                    _pickError = ex.Message;
                    LogStore.Add("Не удалось открыть папку сборки: " + ex.Message, LogKind.Warn);
                    Refresh();
                }
            }
        }

        private void AddManualSource(PackSource src)
        {
            if (src == null) return;
            _pickError = ""; _scanError = ""; _phase = 0;
            _packs.RemoveAll(delegate(PackSource p)
            {
                return p != null && string.Equals(p.Path, src.Path, StringComparison.OrdinalIgnoreCase)
                    && string.Equals(p.Kind, src.Kind, StringComparison.OrdinalIgnoreCase);
            });
            _packs.Insert(0, src);
            _selected = 0;
            _scroll.Reset();
            LogStore.Add("Выбрана сборка «" + src.Name + "» (" + src.Launcher + "). Файлов к загрузке: " + src.ListedFiles + ".");
            Refresh();
        }

        // __IMPORT_PART2__
    }
}
