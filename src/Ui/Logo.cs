using System;
using System.Drawing;
using System.IO;
using System.Reflection;

namespace ZebroY.Ui
{
    /// <summary>
    /// Логотип лаунчера. PNG встроен в exe как управляемый ресурс (zl_logo.png);
    /// если ресурса нет (например, при запуске из исходников) — ищем файл рядом с exe.
    /// </summary>
    public static class Logo
    {
        private static bool _tried;
        private static Bitmap _image;
        private static readonly object Lock = new object();

        public static Bitmap Image
        {
            get
            {
                if (!_tried) Load();
                return _image;
            }
        }

        private static void Load()
        {
            lock (Lock)
            {
                if (_tried) return;
                _tried = true;
                try
                {
                    Assembly asm = Assembly.GetExecutingAssembly();
                    using (Stream s = asm.GetManifestResourceStream("zl_logo.png"))
                    {
                        if (s != null)
                        {
                            using (Bitmap raw = new Bitmap(s))
                                _image = new Bitmap(raw); // копия, не зависящая от потока ресурса
                        }
                    }
                }
                catch { _image = null; }
                if (_image != null) return;
                try
                {
                    string dir = AppDomain.CurrentDomain.BaseDirectory;
                    string[] candidates = new string[]
                    {
                        Path.Combine(dir, "zl_logo.png"),
                        Path.Combine(dir, "assets", "zl_logo.png"),
                        Path.Combine(dir, "..", "assets", "zl_logo.png")
                    };
                    for (int i = 0; i < candidates.Length && _image == null; i++)
                    {
                        try
                        {
                            if (!File.Exists(candidates[i])) continue;
                            using (Bitmap raw = new Bitmap(candidates[i]))
                                _image = new Bitmap(raw);
                        }
                        catch { }
                    }
                }
                catch { }
            }
        }
    }
}
