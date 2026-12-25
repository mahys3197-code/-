using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;
using ZebroY.Core;

namespace ZebroY.Ui
{
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            string themeArg = null, pageArg = null, shotPath = null, dialogArg = null;
            int delayMs = 1800;
            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i];
                if (a == "--theme" && i + 1 < args.Length) themeArg = args[++i];
                else if (a == "--page" && i + 1 < args.Length) pageArg = args[++i];
                else if (a == "--shot" && i + 1 < args.Length) shotPath = args[++i];
                else if (a == "--shot-delay" && i + 1 < args.Length) { int.TryParse(args[++i], out delayMs); }
                else if (a == "--dialog" && i + 1 < args.Length) dialogArg = args[++i];
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += delegate(object sender, System.Threading.ThreadExceptionEventArgs e)
            {
                try { LogStore.Add("Непредвиденная ошибка: " + e.Exception.Message, LogKind.Error); } catch { }
                try { MsgDialog.Show(null, "Непредвиденная ошибка", e.Exception.Message, MsgKind.Error, false, null); } catch { }
            };
            AppDomain.CurrentDomain.UnhandledException += delegate(object sender, UnhandledExceptionEventArgs e)
            {
                try { LogStore.Add("Критическая ошибка: " + e.ExceptionObject, LogKind.Error); } catch { }
            };

            // Масштаб под DPI системы (system DPI aware)
            try
            {
                using (Graphics g = Graphics.FromHwnd(IntPtr.Zero))
                {
                    float k = g.DpiX / 96f;
                    if (k < 1f) k = 1f;
                    if (k > 3f) k = 3f;
                    Ui.K = k;
                }
            }
            catch { Ui.K = 1f; }

            Settings s;
            try { s = Settings.Current; }
            catch { s = new Settings(); }

            if (!string.IsNullOrEmpty(themeArg))
            {
                Theme th = Themes.ByKey(themeArg);
                s.Theme = th.Key;
            }
            Themes.Apply(s.Theme, s.AccentHex, s.CardAlpha);
            Ui.GlowScale = Math.Max(0f, Math.Min(2f, s.GlowIntensity / 100f));
            try
            {
                Util.EnsureDir(Settings.DataDir);
                Util.EnsureDir(Settings.LogsDir);
                Util.EnsureDir(Settings.CacheDir);
            }
            catch { }

            try
            {
                // ---- демонстрационный режим диалога (используется для проверки оформления) ----
                if (!string.IsNullOrEmpty(dialogArg) && !string.IsNullOrEmpty(shotPath))
                {
                    Form dlg = null;
                    if (dialogArg == "login") dlg = new LoginDialog(s);
                    else if (dialogArg == "question") dlg = MsgDialog.Create("Завершить игру?", "Процесс Minecraft будет остановлен. Несохранённый прогресс может быть потерян.", MsgKind.Question, true, "Завершить");
                    else if (dialogArg == "error") dlg = MsgDialog.Create("Не удалось запустить игру", "Не удалось скачать libraries\\com\\example\\demo.jar: сервер перестал отвечать (таймаут 30 с). Проверьте подключение к интернету и попробуйте снова.", MsgKind.Error, false, null);
                    else if (dialogArg == "success") dlg = MsgDialog.Create("Вход выполнен", "Аккаунт Steve готов к игре. Приятной игры!", MsgKind.Success, false, null);
                    else dlg = MsgDialog.Create("Нужен вход в Microsoft", "Чтобы играть с лицензионным аккаунтом, войдите через Microsoft. Это можно сделать в карточке «Аккаунт» на главной странице.", MsgKind.Info, false, null);
                    int d = Math.Max(300, delayMs);
                    dlg.Shown += delegate
                    {
                        Timer tm = new Timer();
                        tm.Interval = d;
                        tm.Tick += delegate
                        {
                            tm.Stop(); tm.Dispose();
                            Capture(dlg, shotPath);
                            dlg.Close();
                        };
                        tm.Start();
                    };
                    Application.Run(dlg);
                    return;
                }

                NavPage start = StartPageFromKey(s.StartPage);
                if (!string.IsNullOrEmpty(pageArg))
                {
                    if (string.Equals(pageArg, "settings", StringComparison.OrdinalIgnoreCase)) start = NavPage.Settings;
                    else if (string.Equals(pageArg, "logs", StringComparison.OrdinalIgnoreCase)) start = NavPage.Logs;
                    else if (string.Equals(pageArg, "music", StringComparison.OrdinalIgnoreCase)) start = NavPage.Music;
                    else if (string.Equals(pageArg, "friends", StringComparison.OrdinalIgnoreCase)) start = NavPage.Friends;
                    else if (string.Equals(pageArg, "mods", StringComparison.OrdinalIgnoreCase)) start = NavPage.Mods;
                    else if (string.Equals(pageArg, "main", StringComparison.OrdinalIgnoreCase)) start = NavPage.Main;
                }

                MainForm form = new MainForm(start);
                if (!string.IsNullOrEmpty(shotPath))
                {
                    int d = Math.Max(300, delayMs);
                    form.Shown += delegate
                    {
                        Timer tm = new Timer();
                        tm.Interval = d;
                        tm.Tick += delegate
                        {
                            tm.Stop(); tm.Dispose();
                            Capture(form, shotPath);
                            form.Close();
                        };
                        tm.Start();
                    };
                }
                Application.Run(form);
            }
            catch (Exception ex)
            {
                try { LogStore.Add("Критическая ошибка запуска: " + ex, LogKind.Error); } catch { }
                try { MessageBox.Show("Не удалось запустить " + Settings.AppName + ":\n\n" + ex.Message, Settings.AppName, MessageBoxButtons.OK, MessageBoxIcon.Error); } catch { }
            }
        }

        private static NavPage StartPageFromKey(string key)
        {
            if (string.Equals(key, "music", StringComparison.OrdinalIgnoreCase)) return NavPage.Music;
            if (string.Equals(key, "friends", StringComparison.OrdinalIgnoreCase)) return NavPage.Friends;
            if (string.Equals(key, "mods", StringComparison.OrdinalIgnoreCase)) return NavPage.Mods;
            if (string.Equals(key, "settings", StringComparison.OrdinalIgnoreCase)) return NavPage.Settings;
            return NavPage.Main;
        }

        private static void Capture(Form f, string path)
        {
            try
            {
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                using (Bitmap bmp = new Bitmap(f.Width, f.Height, PixelFormat.Format32bppArgb))
                {
                    f.DrawToBitmap(bmp, new Rectangle(0, 0, f.Width, f.Height));
                    bmp.Save(path, ImageFormat.Png);
                }
            }
            catch (Exception ex)
            {
                try { File.WriteAllText(path + ".error.txt", ex.ToString()); } catch { }
            }
        }
    }
}
