using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Text;
using ZebroY.Core;

namespace ZebroY.Ui
{
    /// <summary>Прокрутка и перетаскивание полосы прокрутки внутри оверлеев сборок.</summary>
    internal class PackScroll
    {
        public float Scroll, Target;
        public bool DragBar;
        public float DragStartY, DragStartScroll;

        public void Reset() { Scroll = 0f; Target = 0f; DragBar = false; }
        public void Clamp(float max)
        {
            if (max < 0f) max = 0f;
            if (Target > max) Target = max;
            if (Target < 0f) Target = 0f;
            if (Scroll > max) Scroll = max;
            if (Scroll < 0f) Scroll = 0f;
        }
        public void Tick(double dt, float max)
        {
            Clamp(max);
            float d = Target - Scroll;
            if (Math.Abs(d) > 0.3f) Scroll += d * Math.Min(1f, (float)(dt * 15.0));
            else Scroll = Target;
            Clamp(max);
        }
        public void Wheel(int delta, float max, float step)
        {
            Clamp(max);
            Target = Math.Max(0f, Math.Min(max, Target - delta / 120f * step));
        }
        public void BeginScrollbar(PointF p, RectangleF list, float max, float contentH)
        {
            float trackH = list.Height - 6f;
            float th = Math.Max(30f, trackH * list.Height / Math.Max(1f, contentH));
            float thumbY = list.Y + 3f + (trackH - th) * (max > 0f ? Scroll / max : 0f);
            if (p.Y >= thumbY && p.Y <= thumbY + th) { DragBar = true; DragStartY = p.Y; DragStartScroll = Scroll; }
            else
            {
                float frac = (p.Y - list.Y) / Math.Max(1f, list.Height);
                Target = Math.Max(0f, Math.Min(max, frac * contentH - list.Height / 2f));
                Scroll = Target;
                DragBar = true; DragStartY = p.Y; DragStartScroll = Target;
            }
        }
        public void Drag(PointF p, RectangleF list, float max, float contentH)
        {
            if (!DragBar) return;
            float trackH = list.Height - 6f;
            float th = Math.Max(30f, trackH * list.Height / Math.Max(1f, contentH));
            float usable = trackH - th;
            if (usable > 1f)
                Target = Scroll = Math.Max(0f, Math.Min(max, DragStartScroll + (p.Y - DragStartY) / usable * max));
        }
    }

    /// <summary>Общие элементы отрисовки оверлеев раздела «Сборки».</summary>
    internal static class PackDraw
    {
        public static readonly string[] KindKeys = new string[] { "mod", "resourcepack", "shader" };
        public static readonly string[] KindLabelsUp = new string[] { "МОДЫ", "РЕСУРСПАКИ", "ШЕЙДЕРЫ" };

        public static int KindIndex(string kind)
        {
            string k = Modrinth.NormalizeKind(kind);
            for (int i = 0; i < KindKeys.Length; i++) if (KindKeys[i] == k) return i;
            return 0;
        }
        public static Color KindColor(Theme t, string kind)
        {
            int i = KindIndex(kind);
            if (i == 1) return t.Success;
            if (i == 2) return t.Warning;
            return t.Accent;
        }
        public static string CountText(int n, string one, string few, string many)
        {
            return n + " " + Modpacks.Plural(n, one, few, many);
        }
        public static string CountsText(int mods, int rp, int shaders, int configs)
        {
            List<string> parts = new List<string>();
            if (mods > 0) parts.Add(CountText(mods, "мод", "мода", "модов"));
            if (rp > 0) parts.Add(CountText(rp, "ресурспак", "ресурспака", "ресурспаков"));
            if (shaders > 0) parts.Add(CountText(shaders, "шейдер", "шейдера", "шейдеров"));
            if (configs > 0) parts.Add(CountText(configs, "конфиг", "конфига", "конфигов"));
            if (parts.Count == 0) return "нет файлов";
            return string.Join("  •  ", parts.ToArray());
        }
        public static string LoaderDisplay(string loader, string ver)
        {
            if (string.IsNullOrEmpty(loader)) return "";
            string l = loader;
            if (string.Equals(l, "fabric", StringComparison.OrdinalIgnoreCase)) l = "Fabric";
            else if (string.Equals(l, "forge", StringComparison.OrdinalIgnoreCase)) l = "Forge";
            else if (string.Equals(l, "quilt", StringComparison.OrdinalIgnoreCase)) l = "Quilt";
            else if (string.Equals(l, "neoforge", StringComparison.OrdinalIgnoreCase)) l = "NeoForge";
            if (!string.IsNullOrEmpty(ver)) l += " " + ver;
            return l;
        }
        public static string VersionLine(string mc, string loader, string loaderVer)
        {
            List<string> parts = new List<string>();
            if (!string.IsNullOrEmpty(mc)) parts.Add("Minecraft " + mc);
            string l = LoaderDisplay(loader, loaderVer);
            if (l.Length > 0) parts.Add(l);
            return string.Join("  •  ", parts.ToArray());
        }
        public static string SourceKindLabel(string kind)
        {
            string k = (kind ?? "").ToLowerInvariant();
            if (k == "mrpack") return "Modrinth .mrpack";
            if (k == "curseforge") return "CurseForge";
            if (k == "multimc_zip") return "MultiMC / Prism";
            if (k == "zip") return "ZIP-архив";
            if (k == "minecraft" || k == "folder") return "Папка сборки";
            if (k == "own") return "Своя сборка";
            return k.Length > 0 ? k : "Импорт";
        }
        public static string SourceBadge(PackSource p)
        {
            if (p == null) return "";
            string k = (p.Kind ?? "").ToLowerInvariant();
            if (k == "mrpack") return "MRPACK";
            if (k == "curseforge") return "CURSEFORGE";
            if (k == "multimc_zip") return "MMC ZIP";
            if (k == "zip") return "ZIP";
            if (k == "minecraft") return ".MINECRAFT";
            return "ПАПКА";
        }
        public static int WarningsCount(ImportedPackRecord rec)
        {
            if (rec == null || string.IsNullOrEmpty(rec.WarningsText)) return 0;
            int n = 0;
            string[] parts = rec.WarningsText.Split(new char[] { '\n' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < parts.Length; i++) if (parts[i].Trim().Length > 0) n++;
            return n;
        }
        public static string SafeFileName(string name)
        {
            string s = string.IsNullOrEmpty(name) ? "pack" : name.Trim();
            StringBuilder sb = new StringBuilder();
            char[] bad = Path.GetInvalidFileNameChars();
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                bool ok = true;
                for (int j = 0; j < bad.Length; j++) if (bad[j] == c) { ok = false; break; }
                sb.Append(ok ? c : '_');
            }
            string res = sb.ToString().Trim().TrimEnd('.');
            if (res.Length == 0) res = "pack";
            return res;
        }
        public static void Meta(ref string meta, string part)
        {
            if (string.IsNullOrEmpty(part)) return;
            if (meta.Length > 0) meta += "  •  ";
            meta += part;
        }
        public static void Divider(Graphics g, Theme t, float x1, float x2, float y)
        {
            using (Pen pen = new Pen(t.Divider, 1f)) g.DrawLine(pen, x1, y, x2, y);
        }

        public static void DrawHeader(Graphics g, Theme t, RectangleF p, string glyph, string title, string sub, bool closeHover)
        {
            RectangleF ir = new RectangleF(p.X + 26f, p.Y + 22f, 56f, 56f);
            using (LinearGradientBrush b = new LinearGradientBrush(Ui.Inflate(ir, 1f), Ui.Lighten(Ui.Mix(t.Accent, Color.White, 0.04f), 0.05f), Ui.Mix(t.Accent2, t.Accent, 0.3f), 45f))
                Ui.FillRound(g, b, ir, 16f);
            GraphicsState st = g.Save();
            using (GraphicsPath cp = Ui.Round(ir, 16f)) g.SetClip(cp, CombineMode.Intersect);
            RectangleF hi = new RectangleF(ir.X, ir.Y, ir.Width, ir.Height * 0.5f);
            using (LinearGradientBrush hb = new LinearGradientBrush(new RectangleF(hi.X, hi.Y, hi.Width, hi.Height + 1f), Color.FromArgb(64, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90f))
                g.FillRectangle(hb, hi);
            g.Restore(st);
            Ui.DrawRound(g, Color.FromArgb(70, 255, 255, 255), Ui.Inflate(ir, -0.5f), 16f, 1f);
            Ui.Icon(g, glyph, 23f, t.OnAccent, ir.X + ir.Width / 2f, ir.Y + ir.Height / 2f);

            Ui.Text(g, title, Ui.Semi(19.5f), t.Text, p.X + 98f, p.Y + 18f, p.Width - 98f - 130f, 28f);
            Ui.Text(g, sub, Ui.F(11.8f), t.Text2, p.X + 98.5f, p.Y + 47f, p.Width - 98f - 130f, 18f);

            RectangleF cr = new RectangleF(p.Right - 46f, p.Y + 16f, 30f, 30f);
            if (closeHover) Ui.FillRound(g, Color.FromArgb(30, 255, 255, 255), cr, 8f);
            Ui.Icon(g, "\uE711", 10f, closeHover ? t.Text : t.Text2, cr.X + cr.Width / 2f, cr.Y + cr.Height / 2f);
            Divider(g, t, p.X + 26f, p.Right - 26f, p.Y + 92f);
        }

        public static void Pill(Graphics g, Theme t, RectangleF r, string text, bool primary, bool hover, bool pressed, bool enabled)
        {
            float rad = r.Height / 2f;
            Font font = primary ? Ui.Semi(11.8f) : Ui.F(11.8f);
            Color fg;
            if (primary && enabled)
            {
                Color c1 = Ui.Lighten(Ui.Mix(t.Accent, Color.White, hover ? 0.14f : 0f), 0.04f);
                Color c2 = Ui.Lighten(Ui.Mix(t.Accent2, Color.White, hover ? 0.10f : 0f), 0.02f);
                if (pressed) { c1 = Ui.Darken(c1, 0.07f); c2 = Ui.Darken(c2, 0.07f); }
                using (LinearGradientBrush b = new LinearGradientBrush(Ui.Inflate(r, 1f), c1, c2, 0f)) Ui.FillRound(g, b, r, rad);
                Ui.DrawRound(g, Color.FromArgb(70, 255, 255, 255), Ui.Inflate(r, -0.5f), rad, 1f);
                fg = t.OnAccent;
            }
            else
            {
                int bgA = !enabled ? 12 : (pressed ? 42 : (hover ? 34 : 20));
                Ui.FillRound(g, Color.FromArgb(bgA, 255, 255, 255), r, rad);
                Ui.DrawRound(g, Color.FromArgb(!enabled ? 16 : (pressed ? 64 : (hover ? 54 : 34)), 255, 255, 255), r, rad, 1f);
                fg = !enabled ? t.TextMuted : (hover ? t.Text : t.Text2);
            }
            Ui.TextC(g, text, font, fg, r.X, r.Y, r.Width, r.Height);
        }

        public static void ActionPill(Graphics g, Theme t, RectangleF r, string glyph, string text, bool hover, bool pressed, bool enabled, bool spinner, double phase)
        {
            int bgA = !enabled ? 10 : (pressed ? 40 : (hover ? 32 : 18));
            Ui.FillRound(g, Color.FromArgb(bgA, 255, 255, 255), r, 10f);
            Ui.DrawRound(g, Color.FromArgb(!enabled ? 14 : (hover ? 52 : 32), 255, 255, 255), r, 10f, 1f);
            Font f = Ui.F(11.5f);
            float tw = string.IsNullOrEmpty(text) ? 0f : Ui.Measure(g, text, f).Width + 2f;
            float iw = spinner ? 14f : (string.IsNullOrEmpty(glyph) ? 0f : 12f);
            float gap = (iw > 0f && tw > 0f) ? 8f : 0f;
            float total = iw + gap + tw;
            float x = r.X + (r.Width - total) / 2f;
            Color fg = enabled ? (hover ? t.Text : t.Text2) : t.TextMuted;
            float cy = r.Y + r.Height / 2f;
            if (spinner) Ui.Spinner(g, x + 7f, cy, 5.5f, enabled ? t.Accent : t.TextMuted, phase);
            else if (iw > 0f) Ui.Icon(g, glyph, 10.5f, (hover && enabled) ? t.Accent : fg, x + 6f, cy);
            if (tw > 0f) Ui.Text(g, text, f, fg, x + iw + gap, r.Y, tw + 6f, r.Height);
        }

        public static void TabPill(Graphics g, Theme t, RectangleF r, string text, bool selected, bool hover)
        {
            float rad = r.Height / 2f;
            if (selected)
            {
                Color c1 = Ui.Lighten(t.Accent, 0.05f);
                Color c2 = t.Accent2;
                using (LinearGradientBrush b = new LinearGradientBrush(Ui.Inflate(r, 1f), c1, c2, 0f)) Ui.FillRound(g, b, r, rad);
                Ui.DrawRound(g, Color.FromArgb(70, 255, 255, 255), Ui.Inflate(r, -0.5f), rad, 1f);
                Ui.TextC(g, text, Ui.Semi(11.8f), t.OnAccent, r.X, r.Y, r.Width, r.Height);
            }
            else
            {
                Ui.FillRound(g, Color.FromArgb(hover ? 28 : 14, 255, 255, 255), r, rad);
                Ui.DrawRound(g, Color.FromArgb(hover ? 48 : 28, 255, 255, 255), r, rad, 1f);
                Ui.TextC(g, text, Ui.F(11.5f), hover ? t.Text : t.Text2, r.X, r.Y, r.Width, r.Height);
            }
        }

        public static void Check(Graphics g, Theme t, RectangleF r, bool on)
        {
            if (on)
            {
                using (LinearGradientBrush b = new LinearGradientBrush(Ui.Inflate(r, 1f), Ui.Lighten(Ui.Mix(t.Accent, Color.White, 0.05f), 0.05f), Ui.Mix(t.Accent2, t.Accent, 0.25f), 45f))
                    Ui.FillRound(g, b, r, 6f);
                Ui.DrawRound(g, Color.FromArgb(70, 255, 255, 255), Ui.Inflate(r, -0.5f), 6f, 1f);
                Ui.Icon(g, "\uE73E", 9.5f, t.OnAccent, r.X + r.Width / 2f, r.Y + r.Height / 2f);
            }
            else
            {
                Ui.FillRound(g, Color.FromArgb(18, 255, 255, 255), r, 6f);
                Ui.DrawRound(g, Color.FromArgb(76, 255, 255, 255), r, 6f, 1.2f);
            }
        }

        public static void IconButton(Graphics g, Theme t, RectangleF r, string glyph, float size, bool hover, bool danger)
        {
            if (hover) Ui.FillRound(g, danger ? t.A(t.Danger, 38) : Color.FromArgb(30, 255, 255, 255), r, 8f);
            Color c = hover ? (danger ? Ui.Lighten(t.Danger, 0.16f) : t.Text) : (danger ? Ui.Mix(t.Danger, t.Text2, 0.45f) : t.Text2);
            Ui.Icon(g, glyph, size, c, r.X + r.Width / 2f, r.Y + r.Height / 2f);
        }

        public static void PaintScrollbar(Graphics g, Theme t, RectangleF list, float max, float contentH, PackScroll st)
        {
            if (max <= 0f) return;
            RectangleF tr = new RectangleF(list.Right - 7f, list.Y + 3f, 5f, list.Height - 6f);
            Ui.FillRound(g, Color.FromArgb(22, 255, 255, 255), tr, 2.5f);
            float th = Math.Max(30f, tr.Height * list.Height / Math.Max(1f, contentH));
            float k = Math.Max(0f, Math.Min(1f, st.Scroll / max));
            float ty = tr.Y + (tr.Height - th) * k;
            Ui.FillRound(g, t.A(t.Accent, st.DragBar ? 230 : 150), new RectangleF(tr.X, ty, tr.Width, th), 2.5f);
        }

        public static void EmptyTile(Graphics g, Theme t, float cx, float cy, float size, string glyph, Color tint)
        {
            RectangleF r = new RectangleF(cx - size / 2f, cy - size / 2f, size, size);
            Ui.FillRound(g, t.A(tint, 24), r, size * 0.28f);
            Ui.DrawRound(g, t.A(tint, 64), r, size * 0.28f, 1f);
            Ui.Icon(g, glyph, size * 0.4f, tint, cx, cy);
        }
    }
}
