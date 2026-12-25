using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;
using ZebroY.Core;

namespace ZebroY.Ui
{
    /// <summary>Окно создания своей сборки из установленных модов, ресурспаков и шейдеров.</summary>
    public class PackCreateOverlay : Widget
    {
        public Action OnClose;
        public Action OnClosed;
        public Action<string, string, bool> OnFlash;

        private Settings _s;
        private TextInput _input;
        private readonly List<PackItem> _items = new List<PackItem>();
        private readonly List<bool> _selected = new List<bool>();
        private readonly List<int> _rows = new List<int>();
        private readonly List<float> _rowTops = new List<float>();
        private float _contentH;
        private readonly PackScroll _scroll = new PackScroll();
        private int _hoverRow = -1, _hoverBtn;
        private bool _hoverGroup, _closed, _saving;
        private string _error = "";

        private static readonly RectangleF PanelRect = Ui.R((Ui.W - 880f) / 2f, (Ui.H - 620f) / 2f, 880f, 620f);

        public override Cursor Cursor { get { return Cursors.Hand; } }

        private static RectangleF CloseRect { get { RectangleF p = PanelRect; return new RectangleF(p.Right - 46f, p.Y + 16f, 30f, 30f); } }
        private static RectangleF InputRect { get { RectangleF p = PanelRect; return new RectangleF(p.X + 26f, p.Y + 124f, 520f, 38f); } }
        private static RectangleF TargetRect { get { RectangleF p = PanelRect; return new RectangleF(p.X + 558f, p.Y + 124f, 296f, 38f); } }
        private static RectangleF RefreshRect { get { RectangleF p = PanelRect; return new RectangleF(p.Right - 26f - 92f, p.Y + 191f, 92f, 28f); } }
        private static RectangleF ListRect { get { RectangleF p = PanelRect; return new RectangleF(p.X + 26f, p.Y + 224f, p.Width - 52f, 284f); } }
        private static RectangleF EmptyRefreshRect { get { RectangleF l = ListRect; return new RectangleF(l.X + l.Width / 2f - 76f, l.Y + 196f, 152f, 32f); } }
        private static RectangleF SaveRect { get { RectangleF p = PanelRect; return new RectangleF(p.Right - 26f - 118f, p.Y + 550f, 118f, 38f); } }
        private static RectangleF ExportRect { get { RectangleF p = PanelRect; RectangleF sr = SaveRect; return new RectangleF(sr.X - 10f - 178f, p.Y + 550f, 178f, 38f); } }
        private static RectangleF CancelRect { get { RectangleF p = PanelRect; RectangleF er = ExportRect; return new RectangleF(er.X - 10f - 92f, p.Y + 550f, 92f, 38f); } }

        private float MaxScroll { get { return Math.Max(0f, _contentH - ListRect.Height); } }

        public void Begin(Settings s)
        {
            _s = s ?? Settings.Current;
            _error = "";
            _error = "";
            LoadContent();
            TextInput inp = new TextInput();
            inp.Bounds = InputRect;
            inp.FontPx = 13f;
            inp.MaxLength = OwnPacks.MaxNameLength;
            inp.Placeholder = "Например: Моя сборка для выживания";
            inp.OverlayMode = true;
            inp.OnChange = delegate(string v) { if (_error.Length > 0) { _error = ""; Refresh(); } };
            inp.OnEnter = delegate { Save(false); };
            inp.Host = Host;
            inp.Attach();
            _input = inp;
            Refresh();
        }

        public override void OverlayClosed()
        {
            _closed = true;
            if (_input != null) { _input.Detach(); _input = null; }
            if (OnClosed != null) OnClosed();
        }

        private void Refresh()
        {
            if (Host != null) Host.Invalidate();
        }

        // ================== Содержимое ==================
        private void LoadContent()
        {
            _items.Clear(); _selected.Clear();
            try
            {
                List<PackItem> found = OwnPacks.ScanGameContent(_s);
                for (int i = 0; i < found.Count; i++)
                {
                    PackItem it = found[i];
                    if (it == null) continue;
                    _items.Add(it);
                    _selected.Add(true);
                }
            }
            catch (Exception ex) { _error = ex.Message; }
            RebuildRows();
            _scroll.Reset();
            _hoverRow = -1; _hoverGroup = false; _hoverBtn = 0;
            Refresh();
        }

        private void RebuildRows()
        {
            _rows.Clear(); _rowTops.Clear();
            float y = 0f;
            for (int k = 0; k < PackDraw.KindKeys.Length; k++)
            {
                string kind = PackDraw.KindKeys[k];
                int count = 0;
                for (int i = 0; i < _items.Count; i++) if (_items[i].Kind == kind) count++;
                if (count == 0) continue;
                _rows.Add(-1 - k); _rowTops.Add(y); y += 30f;
                for (int i = 0; i < _items.Count; i++)
                {
                    if (_items[i].Kind != kind) continue;
                    _rows.Add(i); _rowTops.Add(y); y += 44f;
                }
            }
            _contentH = y;
        }

        private int SelectedCount()
        {
            int n = 0;
            for (int i = 0; i < _selected.Count; i++) if (_selected[i]) n++;
            return n;
        }

        private long SelectedBytes()
        {
            long b = 0;
            for (int i = 0; i < _items.Count && i < _selected.Count; i++) if (_selected[i]) b += _items[i].Bytes;
            return b;
        }

        private int RemoteCount()
        {
            int n = 0;
            for (int i = 0; i < _items.Count && i < _selected.Count; i++)
            {
                PackItem it = _items[i];
                if (_selected[i] && it.FromModrinth && !it.IsDir && !string.IsNullOrEmpty(it.Url) && !string.IsNullOrEmpty(it.Sha1)) n++;
            }
            return n;
        }

        private void KindCounts(string kind, out int total, out int selected)
        {
            total = 0; selected = 0;
            for (int i = 0; i < _items.Count; i++)
            {
                if (_items[i].Kind != kind) continue;
                total++;
                if (i < _selected.Count && _selected[i]) selected++;
            }
        }

        private void ToggleKind(string kind)
        {
            int total, sel;
            KindCounts(kind, out total, out sel);
            bool makeSel = sel < total;
            for (int i = 0; i < _items.Count; i++)
                if (_items[i].Kind == kind) _selected[i] = makeSel;
            _error = "";
            Refresh();
        }

        private void ToggleItem(int idx)
        {
            if (idx < 0 || idx >= _selected.Count) return;
            _selected[idx] = !_selected[idx];
            _error = "";
            Refresh();
        }

        // ================== Геометрия списка ==================
        private static float RowHeight(int rowVal) { return rowVal < 0 ? 30f : 44f; }

        private RectangleF RowRect(int r)
        {
            RectangleF l = ListRect;
            return new RectangleF(l.X, l.Y + _rowTops[r] - _scroll.Scroll, l.Width - 14f, RowHeight(_rows[r]));
        }

        private static RectangleF HeaderToggleRect(RectangleF rr)
        {
            return new RectangleF(rr.Right - 104f, rr.Y + 2f, 100f, rr.Height - 4f);
        }

        private int RowAt(PointF p)
        {
            RectangleF l = ListRect;
            if (!l.Contains(p)) return -1;
            if (MaxScroll > 0f && p.X > l.Right - 14f) return -1;
            float y = p.Y - l.Y + _scroll.Scroll;
            if (y < 0f) return -1;
            for (int r = 0; r < _rows.Count; r++)
            {
                float top = _rowTops[r];
                float h = RowHeight(_rows[r]);
                if (y >= top && y < top + h) return r;
            }
            return -1;
        }

        // ================== Мышь ==================
        public override void Tick(double dt)
        {
            _scroll.Tick(dt, MaxScroll);
        }

        public override void MouseMove(PointF p)
        {
            if (_scroll.DragBar) { _scroll.Drag(p, ListRect, MaxScroll, _contentH); return; }
            _hoverRow = -1; _hoverGroup = false; _hoverBtn = 0;
            if (CloseRect.Contains(p)) { _hoverBtn = 1; return; }
            if (CancelRect.Contains(p)) { _hoverBtn = 2; return; }
            if (SaveRect.Contains(p)) { _hoverBtn = 3; return; }
            if (ExportRect.Contains(p)) { _hoverBtn = 4; return; }
            if (RefreshRect.Contains(p)) { _hoverBtn = 5; return; }
            if (_items.Count == 0 && EmptyRefreshRect.Contains(p)) { _hoverBtn = 6; return; }
            if (_items.Count > 0 && ListRect.Contains(p))
            {
                int r = RowAt(p);
                if (r >= 0)
                {
                    _hoverRow = r;
                    int v = _rows[r];
                    if (v < 0) _hoverGroup = HeaderToggleRect(RowRect(r)).Contains(p);
                }
            }
        }

        public override void Leave()
        {
            _hoverRow = -1; _hoverBtn = 0; _hoverGroup = false; _scroll.DragBar = false; Hover = false;
        }

        public override void MouseDown(PointF p)
        {
            if (!PanelRect.Contains(p)) { if (OnClose != null) OnClose(); return; }
            if (CloseRect.Contains(p)) { if (OnClose != null) OnClose(); return; }
            if (CancelRect.Contains(p)) { if (OnClose != null) OnClose(); return; }
            if (SaveRect.Contains(p)) { Save(false); return; }
            if (ExportRect.Contains(p)) { Save(true); return; }
            if (RefreshRect.Contains(p)) { _error = ""; LoadContent(); return; }
            if (_input != null && _input.Bounds.Contains(p)) { _input.MouseDown(p); return; }
            if (_items.Count == 0)
            {
                if (EmptyRefreshRect.Contains(p)) { _error = ""; LoadContent(); }
                return;
            }
            RectangleF l = ListRect;
            if (l.Contains(p))
            {
                if (MaxScroll > 0f && p.X >= l.Right - 14f) { _scroll.BeginScrollbar(p, l, MaxScroll, _contentH); return; }
                int r = RowAt(p);
                if (r >= 0)
                {
                    int v = _rows[r];
                    if (v < 0)
                    {
                        if (HeaderToggleRect(RowRect(r)).Contains(p)) ToggleKind(PackDraw.KindKeys[-1 - v]);
                    }
                    else ToggleItem(v);
                }
            }
        }

        public override void MouseUp(PointF p) { _scroll.DragBar = false; }

        public override void MouseWheel(int delta)
        {
            _scroll.Wheel(delta, MaxScroll, 70f);
        }

        // ================== Сохранение ==================
        private void Save(bool withExport)
        {
            if (_saving || _closed) return;
            _error = "";
            string name;
            try { name = OwnPacks.NormalizePackName(_input != null ? _input.Text : ""); }
            catch (Exception ex) { _error = ex.Message; Refresh(); return; }
            List<PackItem> sel = new List<PackItem>();
            for (int i = 0; i < _items.Count; i++) if (i < _selected.Count && _selected[i]) sel.Add(_items[i]);
            if (sel.Count == 0) { _error = "Выберите хотя бы один мод, ресурспак или шейдер."; Refresh(); return; }
            if (_s == null || string.IsNullOrEmpty(_s.SelectedVersion))
            {
                _error = "Версия Minecraft не выбрана — выберите её на главной странице и повторите.";
                Refresh(); return;
            }
            string exportPath = "";
            bool exportZip = false;
            if (withExport)
            {
                if (Host == null) return;
                using (SaveFileDialog dlg = new SaveFileDialog())
                {
                    dlg.Title = "Сохранить и экспортировать сборку";
                    dlg.Filter = "Сборка Modrinth (*.mrpack)|*.mrpack|ZIP-архив (*.zip)|*.zip";
                    dlg.FileName = PackDraw.SafeFileName(name) + ".mrpack";
                    dlg.AddExtension = true;
                    dlg.OverwritePrompt = true;
                    try { dlg.InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory); } catch { }
                    if (dlg.ShowDialog(Host) != DialogResult.OK) return;
                    exportPath = dlg.FileName;
                    exportZip = exportPath.EndsWith(".zip", StringComparison.OrdinalIgnoreCase);
                    if (!exportZip && !exportPath.EndsWith(".mrpack", StringComparison.OrdinalIgnoreCase)) exportPath += ".mrpack";
                }
            }
            _saving = true;
            try
            {
                ImportedPackRecord rec = OwnPacks.CreatePack(name, _s, sel);
                string counts = PackDraw.CountsText(rec.Mods, rec.ResourcePacks, rec.Shaders, 0);
                LogStore.Add("Создана своя сборка «" + rec.Name + "»: " + counts + " (Minecraft " + rec.McVersion + (rec.Loader == "fabric" ? " + Fabric" : "") + ").", LogKind.Ok);
                bool exportFailed = false;
                string exportErr = "", exportSub = "";
                if (withExport)
                {
                    try
                    {
                        PackExportResult er = exportZip ? OwnPacks.ExportZip(rec, _s, exportPath) : OwnPacks.ExportMrpack(rec, _s, exportPath);
                        for (int i = 0; i < er.Warnings.Count; i++) LogStore.Add("Экспорт сборки «" + rec.Name + "»: " + er.Warnings[i], LogKind.Warn);
                        string extra = exportZip
                            ? ("ZIP  •  файлов: " + er.Overrides)
                            : ("MRPACK  •  ссылок Modrinth: " + er.RemoteFiles + ", overrides: " + er.Overrides);
                        LogStore.Add("Сборка «" + rec.Name + "» экспортирована: " + exportPath + " (" + extra + ").", LogKind.Ok);
                        exportSub = Path.GetFileName(exportPath) + "  •  " + extra + (er.Warnings.Count > 0 ? "  •  предупреждений: " + er.Warnings.Count : "");
                    }
                    catch (Exception ex)
                    {
                        exportFailed = true; exportErr = ex.Message;
                        LogStore.Add("Сборка «" + rec.Name + "» сохранена, но экспорт не удался: " + ex.Message, LogKind.Error);
                    }
                }
                if (OnFlash != null)
                {
                    if (!withExport) OnFlash("Сборка создана", rec.Name + "  •  " + counts, false);
                    else if (exportFailed) OnFlash("Сборка сохранена, но экспорт не удался", exportErr, true);
                    else OnFlash("Сборка создана и экспортирована", rec.Name + "  •  " + exportSub, false);
                }
                if (OnClose != null) OnClose();
            }
            catch (Exception ex)
            {
                _error = ex.Message;
                LogStore.Add("Не удалось создать сборку: " + ex.Message, LogKind.Error);
                Refresh();
            }
            finally { _saving = false; }
        }

        // ================== Отрисовка ==================
        public override void Paint(Graphics g, Theme t)
        {
            using (SolidBrush scrim = new SolidBrush(Color.FromArgb(168, 3, 5, 8))) g.FillRectangle(scrim, 0f, 0f, Ui.W, Ui.H);
            RectangleF p = PanelRect;
            Ui.Shadow(g, p, 22f, 26f, 130, 10f);
            Ui.FillRound(g, t.PopupBg, p, 20f);
            Ui.DrawRound(g, Color.FromArgb(52, 255, 255, 255), p, 20f, 1f);
            PackDraw.DrawHeader(g, t, p, "\uE710", "Создать свою сборку", "Отметьте моды, ресурспаки и шейдеры — сборка сохранится в списке и её можно экспортировать", _hoverBtn == 1);

            Ui.Text(g, "Название сборки", Ui.Semi(11.3f), t.Text2, p.X + 26f, p.Y + 101f, 360f, 18f);
            if (_input != null) _input.Paint(g, t);
            PaintTarget(g, t, TargetRect);

            if (_error.Length > 0)
            {
                Ui.Icon(g, "\uE7BA", 10.5f, t.Danger, p.X + 33f, p.Y + 176f);
                Ui.Text(g, _error, Ui.F(11f), Ui.Lighten(t.Danger, 0.1f), p.X + 46f, p.Y + 166f, p.Width - 78f, 20f);
            }
            else
            {
                Ui.Text(g, "Сборка сохраняется в списке «Сохранённые» вместе с версией Minecraft и Fabric; файлы из папки игры не копируются.", Ui.F(10.5f), t.TextMuted, p.X + 26f, p.Y + 166f, p.Width - 52f, 20f);
            }

            Ui.TextSpaced(g, "СОДЕРЖИМОЕ ПАПКИ ИГРЫ", Ui.Semi(8.8f), t.TextMuted, p.X + 26f, p.Y + 194f, 1.6f, StringAlignment.Center, 22f);
            int selCount = SelectedCount();
            float cntRight = RefreshRect.X - 10f;
            float cntLeft = p.X + 300f;
            Ui.TextR(g, "Выбрано: " + selCount + " из " + _items.Count, Ui.F(10.8f), selCount > 0 ? t.Text2 : t.TextMuted, cntLeft, p.Y + 194f, cntRight - cntLeft, 22f);
            PackDraw.ActionPill(g, t, RefreshRect, "\uE72C", "Обновить", _hoverBtn == 5, false, true, false, 0.0);

            PaintList(g, t);

            PackDraw.Divider(g, t, p.X + 26f, p.Right - 26f, p.Y + 534f);
            float fx = p.X + 26f, fw = CancelRect.X - 12f - fx;
            bool hasVersion = _s != null && !string.IsNullOrEmpty(_s.SelectedVersion);
            if (_items.Count == 0)
            {
                Ui.Text(g, "Нет файлов для сборки", Ui.Semi(12.2f), t.Text2, fx, p.Y + 546f, fw, 18f);
                Ui.Text(g, "Установите контент или скопируйте файлы в папку игры", Ui.F(10.4f), t.TextMuted, fx, p.Y + 566f, fw, 16f);
            }
            else
            {
                Ui.Text(g, "Выбрано: " + selCount + " из " + _items.Count + "  •  " + Util.HumanSize(SelectedBytes()), Ui.Semi(12.2f), selCount > 0 ? t.Text : t.Text2, fx, p.Y + 546f, fw, 18f);
                int rc = RemoteCount();
                string l2 = selCount == 0
                    ? "Отметьте хотя бы один элемент в списке"
                    : ("Экспорт .mrpack: Modrinth " + rc + "  •  overrides " + (selCount - rc));
                Ui.Text(g, l2, Ui.F(10.4f), t.TextMuted, fx, p.Y + 566f, fw, 16f);
            }
            bool canSave = _items.Count > 0 && selCount > 0 && hasVersion;
            PackDraw.Pill(g, t, CancelRect, "Отмена", false, _hoverBtn == 2, false, true);
            PackDraw.Pill(g, t, ExportRect, "Сохранить и экспорт…", false, _hoverBtn == 4 && canSave, false, canSave);
            PackDraw.Pill(g, t, SaveRect, "Сохранить", true, _hoverBtn == 3 && canSave, false, canSave);
        }

        private void PaintTarget(Graphics g, Theme t, RectangleF r)
        {
            Ui.FillRound(g, Color.FromArgb(14, 255, 255, 255), r, 10f);
            Ui.DrawRound(g, Color.FromArgb(28, 255, 255, 255), r, 10f, 1f);
            string mc = _s != null ? (_s.SelectedVersion ?? "") : "";
            if (mc.Length == 0)
            {
                Ui.Icon(g, "\uE7BA", 11f, t.Warning, r.X + 18f, r.Y + r.Height / 2f);
                Ui.Text(g, "Версия Minecraft не выбрана — укажите её на главной", Ui.F(10.6f), Ui.Mix(t.Warning, t.Text2, 0.2f), r.X + 32f, r.Y, r.Width - 40f, r.Height);
                return;
            }
            Ui.Text(g, "Цель сборки", Ui.F(9.4f), t.TextMuted, r.X + 14f, r.Y + 4f, r.Width - 28f, 12f);
            string val = "Minecraft " + mc;
            if (_s.FabricEnabled) val += "  •  Fabric" + (string.IsNullOrEmpty(_s.FabricLoader) ? "" : " " + _s.FabricLoader);
            else val += "  •  ванилла";
            Ui.Text(g, val, Ui.Semi(11.3f), t.Text, r.X + 14f, r.Y + 16f, r.Width - 24f, 18f);
        }

        private void PaintList(Graphics g, Theme t)
        {
            RectangleF l = ListRect;
            GraphicsState st = g.Save();
            using (GraphicsPath cp = Ui.Round(Ui.Inflate(l, 2f), 12f)) g.SetClip(cp, CombineMode.Intersect);
            if (_items.Count == 0)
            {
                float cx = l.X + l.Width / 2f;
                PackDraw.EmptyTile(g, t, cx, l.Y + 76f, 48f, "\uE74C", t.Accent);
                Ui.TextC(g, "В папке игры нет контента для сборки", Ui.Semi(14f), t.Text2, l.X + 20f, l.Y + 112f, l.Width - 40f, 22f);
                Ui.TextC(g, "Установите моды, ресурспаки или шейдеры из каталога на этой странице", Ui.F(11f), t.TextMuted, l.X + 20f, l.Y + 136f, l.Width - 40f, 18f);
                Ui.TextC(g, "или скопируйте файлы в папку игры — затем нажмите «Обновить список»", Ui.F(11f), t.TextMuted, l.X + 20f, l.Y + 154f, l.Width - 40f, 18f);
                PackDraw.Pill(g, t, EmptyRefreshRect, "Обновить список", false, _hoverBtn == 6, false, true);
            }
            else
            {
                int first = 0;
                while (first < _rows.Count && _rowTops[first] + RowHeight(_rows[first]) < _scroll.Scroll - 2f) first++;
                for (int r = first; r < _rows.Count; r++)
                {
                    float top = _rowTops[r];
                    if (top - _scroll.Scroll > l.Height + 2f) break;
                    int v = _rows[r];
                    RectangleF rr = RowRect(r);
                    if (v < 0) PaintGroupHeader(g, t, rr, -1 - v);
                    else PaintItemRow(g, t, rr, v, r);
                }
            }
            g.Restore(st);
            PackDraw.PaintScrollbar(g, t, l, MaxScroll, _contentH, _scroll);
        }

        private void PaintGroupHeader(Graphics g, Theme t, RectangleF rr, int k)
        {
            string kind = PackDraw.KindKeys[k];
            Color kc = PackDraw.KindColor(t, kind);
            float cy = rr.Y + rr.Height / 2f;
            Ui.FillRound(g, kc, new RectangleF(rr.X + 4f, cy - 3f, 6f, 6f), 3f);
            Ui.TextSpaced(g, PackDraw.KindLabelsUp[k], Ui.Semi(8.8f), Ui.Mix(kc, t.Text2, 0.35f), rr.X + 18f, rr.Y, 1.6f, StringAlignment.Center, rr.Height);
            int total, sel;
            KindCounts(kind, out total, out sel);
            RectangleF tr = HeaderToggleRect(rr);
            Ui.TextR(g, sel + " из " + total, Ui.F(10.2f), t.TextMuted, tr.X - 92f, rr.Y, 84f, rr.Height);
            bool hov = _hoverRow >= 0 && _hoverRow < _rows.Count && _rows[_hoverRow] == (-1 - k) && _hoverGroup;
            if (hov) Ui.FillRound(g, Color.FromArgb(26, 255, 255, 255), tr, 8f);
            Ui.TextC(g, sel == total ? "Снять все" : "Выбрать все", Ui.F(10.2f), hov ? t.Text : Ui.Mix(kc, Color.White, 0.25f), tr.X, tr.Y, tr.Width, tr.Height);
        }

        private void PaintItemRow(Graphics g, Theme t, RectangleF rr, int i, int r)
        {
            PackItem it = _items[i];
            bool sel = i < _selected.Count && _selected[i];
            RectangleF box = new RectangleF(rr.X, rr.Y + 2f, rr.Width, rr.Height - 4f);
            bool hov = _hoverRow == r;
            if (sel)
            {
                Ui.FillRound(g, t.A(t.Accent, hov ? 30 : 22), box, 10f);
                Ui.DrawRound(g, t.A(t.Accent, hov ? 130 : 86), box, 10f, 1f);
            }
            else
            {
                Ui.FillRound(g, Color.FromArgb(hov ? 22 : 10, 255, 255, 255), box, 10f);
                Ui.DrawRound(g, Color.FromArgb(hov ? 42 : 20, 255, 255, 255), box, 10f, 1f);
            }
            PackDraw.Check(g, t, new RectangleF(rr.X + 10f, rr.Y + (rr.Height - 20f) / 2f, 20f, 20f), sel);
            float tx = rr.X + 40f, sizeW = 88f;
            float tw = rr.Width - 40f - sizeW - 20f;
            Ui.Text(g, it.Title, Ui.Semi(11.8f), sel ? Color.White : t.Text, tx, rr.Y + 4f, tw, 17f);
            string meta = "";
            if (it.FromModrinth) PackDraw.Meta(ref meta, "Modrinth");
            if (!string.IsNullOrEmpty(it.Author)) PackDraw.Meta(ref meta, it.Author);
            if (!string.IsNullOrEmpty(it.VersionNumber)) PackDraw.Meta(ref meta, it.VersionNumber);
            if (it.IsDir) PackDraw.Meta(ref meta, "папка");
            else if (!string.Equals(it.FileName, it.Title, StringComparison.OrdinalIgnoreCase)) PackDraw.Meta(ref meta, it.FileName);
            Ui.Text(g, meta, Ui.F(10.2f), it.FromModrinth ? Ui.Mix(t.Accent, t.Text2, 0.45f) : t.TextMuted, tx, rr.Y + 21f, tw, 15f);
            Ui.TextR(g, Util.HumanSize(it.Bytes), Ui.F(10.4f), t.TextMuted, rr.Right - 12f - sizeW, rr.Y, sizeW, rr.Height);
        }
    }
}
