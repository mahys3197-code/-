using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using ZebroY.Core;

namespace ZebroY.Ui
{
    public partial class MainForm
    {
        private static readonly RectangleF CardLogs = Ui.R(244, 156, 908, 480);
        private LogView _logView;
        private Btn _logChipAll, _logChipLauncher, _logChipGame, _logChipErrors;
        private Btn _btnLogCopy, _btnLogClear, _btnLogFolder;
        private int _logFilter = 0;
        private bool _logsBuilt;

        private void BuildLogsPage(List<Widget> list)
        {
            _logsBuilt = true;

            _logChipAll = MakeLogChip("Все", Ui.R(244, 110, 74, 34), 0);
            _logChipLauncher = MakeLogChip("Лаунчер", Ui.R(326, 110, 108, 34), 1);
            _logChipGame = MakeLogChip("Игра", Ui.R(442, 110, 82, 34), 2);
            _logChipErrors = MakeLogChip("Ошибки", Ui.R(532, 110, 98, 34), 3);
            list.Add(_logChipAll); list.Add(_logChipLauncher); list.Add(_logChipGame); list.Add(_logChipErrors);

            _btnLogClear = new Btn();
            _btnLogClear.Kind = BtnKind.Secondary; _btnLogClear.Pill = true; _btnLogClear.Text = "Очистить"; _btnLogClear.FontPx = 12f;
            _btnLogClear.IconKind = BtnIconKind.Glyph; _btnLogClear.Glyph = "\uE74D"; _btnLogClear.GlyphSize = 11.5f;
            _btnLogClear.Bounds = Ui.R(728, 110, 100, 34);
            _btnLogClear.OnClick = delegate { ClearLogs(); };
            list.Add(_btnLogClear);

            _btnLogCopy = new Btn();
            _btnLogCopy.Kind = BtnKind.Secondary; _btnLogCopy.Pill = true; _btnLogCopy.Text = "Копировать"; _btnLogCopy.FontPx = 12f;
            _btnLogCopy.IconKind = BtnIconKind.Glyph; _btnLogCopy.Glyph = "\uE8C8"; _btnLogCopy.GlyphSize = 12f;
            _btnLogCopy.Bounds = Ui.R(836, 110, 116, 34);
            _btnLogCopy.OnClick = delegate { CopyLogs(); };
            list.Add(_btnLogCopy);

            _btnLogFolder = new Btn();
            _btnLogFolder.Kind = BtnKind.Primary; _btnLogFolder.Pill = true; _btnLogFolder.Text = "Открыть папку логов"; _btnLogFolder.FontPx = 12f;
            _btnLogFolder.IconKind = BtnIconKind.Glyph; _btnLogFolder.Glyph = "\uE8B7"; _btnLogFolder.GlyphSize = 12.5f;
            _btnLogFolder.Bounds = Ui.R(960, 110, 192, 34);
            _btnLogFolder.OnClick = delegate { OpenLogsFolder(); };
            list.Add(_btnLogFolder);

            _logView = new LogView();
            _logView.Bounds = Ui.R(252, 204, 892, 420);
            _logView.SetFilter(_logFilter);
            list.Add(_logView);
        }

        private Btn MakeLogChip(string text, RectangleF bounds, int filter)
        {
            Btn b = new Btn();
            b.Kind = BtnKind.Chip; b.Pill = true; b.Text = text; b.FontPx = 12.5f; b.Bounds = bounds;
            b.OnClick = delegate { SetLogFilter(filter); };
            return b;
        }

        private void SetLogFilter(int f)
        {
            _logFilter = f;
            if (_logView != null) _logView.SetFilter(f);
            SyncLogChips();
            Invalidate();
        }

        private void SyncLogChips()
        {
            if (_logChipAll == null) return;
            _logChipAll.Selected = _logFilter == 0;
            _logChipLauncher.Selected = _logFilter == 1;
            _logChipGame.Selected = _logFilter == 2;
            _logChipErrors.Selected = _logFilter == 3;
        }

        private void SyncLogsPage()
        {
            if (!_logsBuilt || _logView == null) return;
            SyncLogChips();
            _logView.SetFilter(_logFilter);
            _logView.Reload();
            Invalidate();
        }

        private void CopyLogs()
        {
            string text = _logView != null ? _logView.VisibleText() : LogStore.AllText();
            if (string.IsNullOrEmpty(text) || text.Trim().Length == 0)
            {
                Flash("Журнал пуст", "Нечего копировать", false);
                return;
            }
            bool ok = false;
            try { Clipboard.SetDataObject(text, true, 4, 120); ok = true; } catch { ok = false; }
            if (ok) Flash("Журнал скопирован", "Записей в буфере обмена: " + text.Split(new string[] { Environment.NewLine }, StringSplitOptions.RemoveEmptyEntries).Length, false);
            else Flash("Не удалось скопировать", "Буфер обмена занят другим приложением — попробуйте ещё раз", true);
        }

        private void ClearLogs()
        {
            if (_logView != null && _logView.TotalCount == 0)
            {
                Flash("Журнал уже пуст", "Новых записей нет", false);
                return;
            }
            bool ok = MsgDialog.Show(this, "Очистить журнал?", "Записи в окне лаунчера будут удалены. Файлы logs\\launcher.log и logs\\game-*.log на диске останутся нетронутыми.", MsgKind.Question, true, "Очистить");
            if (!ok) return;
            LogStore.Clear();
            LogStore.Add("Журнал очищен пользователем.");
        }

        private void OpenLogsFolder()
        {
            Util.EnsureDir(Settings.LogsDir);
            Util.OpenFolder(Settings.LogsDir);
            Flash("Папка логов открыта", Settings.LogsDir, false);
        }

        private void OnLogsCleared()
        {
            LogView lv = _logView;
            if (lv == null) return;
            if (IsHandleCreated && InvokeRequired)
            {
                try { BeginInvoke((Action)delegate { lv.Reload(); Invalidate(); }); } catch { }
            }
            else { lv.Reload(); Invalidate(); }
        }

        private void PaintLogsPage(Graphics g)
        {
            Theme t = T;
            Ui.Text(g, "Логи", Ui.Semi(27f), t.Text, 244, 22, 500, 40);
            Ui.Text(g, "Журнал лаунчера и вывод игры — всё, что нужно, чтобы разобраться в проблеме", Ui.F(12.5f), t.Text2, 246, 63, 760, 20);

            PaintCard(g, CardLogs);
            Ui.Text(g, "Журнал событий", Ui.Semi(15.5f), t.Text, 262, 168, 260, 22);
            int vis = _logView != null ? _logView.VisibleCount : 0;
            int tot = _logView != null ? _logView.TotalCount : 0;
            string count = vis == tot ? (tot + " " + Plural(tot, "запись", "записи", "записей")) : ("показано " + vis + " из " + tot);
            Ui.TextR(g, count, Ui.F(11.5f), t.TextMuted, 700, 169, 320, 20);

            // пульсирующая точка «живого» журнала
            double pulse = 0.5 + 0.5 * Math.Sin((DateTime.UtcNow - _start).TotalSeconds * 3.2);
            float px = 1040f, py = 179f;
            Ui.Glow(g, px, py, 10f, t.Accent, (int)(40 + 60 * pulse));
            using (SolidBrush b = new SolidBrush(t.Accent)) g.FillEllipse(b, px - 3.5f, py - 3.5f, 7f, 7f);
            Ui.TextR(g, _run == RunState.Running ? "игра запущена" : "в реальном времени", Ui.F(11f), t.Text2, 908, 169, 122, 20);

            using (Pen p = new Pen(t.Divider, 1f)) g.DrawLine(p, 262f, 198f, 1134f, 198f);
        }
    }
}
