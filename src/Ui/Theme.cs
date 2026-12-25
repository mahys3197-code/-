using System;
using System.Collections.Generic;
using System.Drawing;

namespace ZebroY.Ui
{
    /// <summary>Цветовая тема оформления лаунчера.</summary>
    public class Theme
    {
        public string Key, Name, Tag;

        // Фон окна и сцена
        public Color BgTop, BgBottom;
        public Color SkyTop, SkyBottom;
        public Color Star;
        public Color Glow1, Glow2, Glow3;
        public Color RidgeFar, RidgeMid, RidgeNear, RidgeRim;

        // Панели
        public Color SidebarTop, SidebarBottom;
        public Color CardBg, CardBorder, CardBorderHi;
        public Color InputBg, PopupBg;
        public Color Hover, Divider;

        // Акценты
        public Color Accent, Accent2, OnAccent;
        public Color Text, Text2, TextMuted;
        public Color Success, Warning, Danger;

        public Color A(Color c, int alpha) { return Color.FromArgb(alpha, c.R, c.G, c.B); }

        public static Color Hex(string hex)
        {
            return ColorTranslator.FromHtml(hex);
        }

        public Color Selection(int alpha = 30) { return A(Accent, alpha); }

        public Theme Clone() { return (Theme)MemberwiseClone(); }

        /// <summary>Перекрашивает копию темы под пользовательский акцент (основной цвет, второй цвет градиента и контраст текста).</summary>
        public void ApplyAccent(Color accent)
        {
            Accent = Color.FromArgb(255, accent);
            Color second = ShiftHue(accent, 46f, 1.02f, 0.02f);
            // если акцент почти серый (например, тема «Зебра») — второй цвет делаем заметно цветным
            if (Math.Abs(accent.R - accent.G) < 12 && Math.Abs(accent.G - accent.B) < 12)
                second = ShiftHue(Color.FromArgb(accent.R, 120, 190, 255), 0f, 1f, 0f);
            Accent2 = second;
            double lum = 0.299 * Accent.R + 0.587 * Accent.G + 0.114 * Accent.B;
            OnAccent = lum > 142 ? Hex("#0A1118") : Hex("#F8FBFF");
            RidgeRim = Ui.Mix(RidgeRim, Accent, 0.45f);
            Glow1 = Ui.Mix(Glow1, Accent, 0.42f);
            Glow3 = Ui.Mix(Glow3, Accent2, 0.35f);
        }

        /// <summary>Сдвиг оттенка в HSL; satMul — множитель насыщенности, lightAdd — добавка к светлоте (-1..1).</summary>
        public static Color ShiftHue(Color c, float deg, float satMul, float lightAdd)
        {
            float r = c.R / 255f, g = c.G / 255f, b = c.B / 255f;
            float max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b));
            float l = (max + min) / 2f, h = 0f, s = 0f;
            if (max - min > 0.0001f)
            {
                float d = max - min;
                s = l > 0.5f ? d / (2f - max - min) : d / (max + min);
                if (max == r) h = (g - b) / d + (g < b ? 6f : 0f);
                else if (max == g) h = (b - r) / d + 2f;
                else h = (r - g) / d + 4f;
                h /= 6f;
            }
            h = (h + deg / 360f) % 1f;
            if (h < 0f) h += 1f;
            s = s * satMul; if (s < 0f) s = 0f; if (s > 1f) s = 1f;
            l = l + lightAdd; if (l < 0.05f) l = 0.05f; if (l > 0.95f) l = 0.95f;
            float q = l < 0.5f ? l * (1f + s) : l + s - l * s;
            float p = 2f * l - q;
            return Color.FromArgb(255,
                (int)Math.Round(HueToRgb(p, q, h + 1f / 3f) * 255f),
                (int)Math.Round(HueToRgb(p, q, h) * 255f),
                (int)Math.Round(HueToRgb(p, q, h - 1f / 3f) * 255f));
        }

        private static float HueToRgb(float p, float q, float t)
        {
            if (t < 0f) t += 1f;
            if (t > 1f) t -= 1f;
            if (t < 1f / 6f) return p + (q - p) * 6f * t;
            if (t < 0.5f) return q;
            if (t < 2f / 3f) return p + (q - p) * (2f / 3f - t) * 6f;
            return p;
        }
    }

    public static class Themes
    {
        public static readonly List<Theme> All = new List<Theme>();
        /// <summary>Активная (эффективная) тема — с учётом пользовательского акцента и плотности карточек.</summary>
        public static Theme Current;
        /// <summary>Выбранная базовая тема из списка (без пользовательских переопределений).</summary>
        public static Theme BaseCurrent;

        static Themes()
        {
            // 1. Изумруд — мятный неон на глубоком сине-зелёном (вдохновлено RichLauncher)
            Theme emerald = new Theme();
            emerald.Key = "emerald";
            emerald.Name = "Изумруд";
            emerald.Tag = "мятный неон и ночные горы";
            emerald.BgTop = Theme.Hex("#060D10");
            emerald.BgBottom = Theme.Hex("#081513");
            emerald.SkyTop = Theme.Hex("#061019");
            emerald.SkyBottom = Theme.Hex("#0C2A26");
            emerald.Star = Theme.Hex("#CFFAFE");
            emerald.Glow1 = Theme.Hex("#2DD4BF");
            emerald.Glow2 = Theme.Hex("#34D399");
            emerald.Glow3 = Theme.Hex("#0EA5E9");
            emerald.RidgeFar = Theme.Hex("#0E2A2C");
            emerald.RidgeMid = Theme.Hex("#0A1E21");
            emerald.RidgeNear = Theme.Hex("#061215");
            emerald.RidgeRim = Theme.Hex("#5EEAD4");
            emerald.SidebarTop = Color.FromArgb(214, 6, 12, 15);
            emerald.SidebarBottom = Color.FromArgb(226, 5, 11, 13);
            emerald.CardBg = Color.FromArgb(172, 10, 18, 21);
            emerald.CardBorder = Color.FromArgb(30, 255, 255, 255);
            emerald.CardBorderHi = Color.FromArgb(60, 255, 255, 255);
            emerald.InputBg = Theme.Hex("#0D181C");
            emerald.PopupBg = Theme.Hex("#101E22");
            emerald.Hover = Color.FromArgb(16, 255, 255, 255);
            emerald.Divider = Color.FromArgb(18, 255, 255, 255);
            emerald.Accent = Theme.Hex("#3EE6B0");
            emerald.Accent2 = Theme.Hex("#19C3F0");
            emerald.OnAccent = Theme.Hex("#03231C");
            emerald.Text = Theme.Hex("#F1F7F6");
            emerald.Text2 = Theme.Hex("#9FB4B6");
            emerald.TextMuted = Theme.Hex("#678085");
            emerald.Success = Theme.Hex("#4ADE80");
            emerald.Warning = Theme.Hex("#FBBF24");
            emerald.Danger = Theme.Hex("#F87171");
            All.Add(emerald);

            // 2. Зебра — графит и серебро
            Theme zebra = new Theme();
            zebra.Key = "zebra";
            zebra.Name = "Зебра";
            zebra.Tag = "графит, серебро и полосы";
            zebra.BgTop = Theme.Hex("#07080A");
            zebra.BgBottom = Theme.Hex("#0E1014");
            zebra.SkyTop = Theme.Hex("#0A0B0E");
            zebra.SkyBottom = Theme.Hex("#1A1D24");
            zebra.Star = Theme.Hex("#FFFFFF");
            zebra.Glow1 = Theme.Hex("#E4E4E7");
            zebra.Glow2 = Theme.Hex("#A1A1AA");
            zebra.Glow3 = Theme.Hex("#71717A");
            zebra.RidgeFar = Theme.Hex("#1F2229");
            zebra.RidgeMid = Theme.Hex("#15171C");
            zebra.RidgeNear = Theme.Hex("#0B0C0F");
            zebra.RidgeRim = Theme.Hex("#E4E4E7");
            zebra.SidebarTop = Color.FromArgb(214, 8, 9, 12);
            zebra.SidebarBottom = Color.FromArgb(228, 6, 7, 9);
            zebra.CardBg = Color.FromArgb(176, 14, 15, 20);
            zebra.CardBorder = Color.FromArgb(32, 255, 255, 255);
            zebra.CardBorderHi = Color.FromArgb(66, 255, 255, 255);
            zebra.InputBg = Theme.Hex("#111318");
            zebra.PopupBg = Theme.Hex("#15171D");
            zebra.Hover = Color.FromArgb(18, 255, 255, 255);
            zebra.Divider = Color.FromArgb(20, 255, 255, 255);
            zebra.Accent = Theme.Hex("#FAFAFA");
            zebra.Accent2 = Theme.Hex("#A1A1AA");
            zebra.OnAccent = Theme.Hex("#09090B");
            zebra.Text = Theme.Hex("#F4F4F5");
            zebra.Text2 = Theme.Hex("#A1A1AA");
            zebra.TextMuted = Theme.Hex("#6B6B76");
            zebra.Success = Theme.Hex("#4ADE80");
            zebra.Warning = Theme.Hex("#FBBF24");
            zebra.Danger = Theme.Hex("#F87171");
            All.Add(zebra);

            // 3. Аметист — фиолетовый туман
            Theme amethyst = new Theme();
            amethyst.Key = "amethyst";
            amethyst.Name = "Аметист";
            amethyst.Tag = "фиолетовый туман и неон";
            amethyst.BgTop = Theme.Hex("#0C0818");
            amethyst.BgBottom = Theme.Hex("#120B24");
            amethyst.SkyTop = Theme.Hex("#0D0820");
            amethyst.SkyBottom = Theme.Hex("#2A1450");
            amethyst.Star = Theme.Hex("#F5D0FE");
            amethyst.Glow1 = Theme.Hex("#A78BFA");
            amethyst.Glow2 = Theme.Hex("#F472B6");
            amethyst.Glow3 = Theme.Hex("#818CF8");
            amethyst.RidgeFar = Theme.Hex("#2A1B52");
            amethyst.RidgeMid = Theme.Hex("#1B1140");
            amethyst.RidgeNear = Theme.Hex("#0F0A24");
            amethyst.RidgeRim = Theme.Hex("#C4B5FD");
            amethyst.SidebarTop = Color.FromArgb(214, 11, 7, 23);
            amethyst.SidebarBottom = Color.FromArgb(228, 9, 6, 19);
            amethyst.CardBg = Color.FromArgb(174, 19, 13, 38);
            amethyst.CardBorder = Color.FromArgb(34, 255, 255, 255);
            amethyst.CardBorderHi = Color.FromArgb(70, 255, 255, 255);
            amethyst.InputBg = Theme.Hex("#171030");
            amethyst.PopupBg = Theme.Hex("#1C143A");
            amethyst.Hover = Color.FromArgb(18, 255, 255, 255);
            amethyst.Divider = Color.FromArgb(20, 255, 255, 255);
            amethyst.Accent = Theme.Hex("#B69CFF");
            amethyst.Accent2 = Theme.Hex("#F472B6");
            amethyst.OnAccent = Theme.Hex("#190A38");
            amethyst.Text = Theme.Hex("#F7F3FF");
            amethyst.Text2 = Theme.Hex("#B5A8D4");
            amethyst.TextMuted = Theme.Hex("#7B6E9E");
            amethyst.Success = Theme.Hex("#4ADE80");
            amethyst.Warning = Theme.Hex("#FBBF24");
            amethyst.Danger = Theme.Hex("#FB7185");
            All.Add(amethyst);

            // 4. Закат — тёплый оранжево-розовый
            Theme sunset = new Theme();
            sunset.Key = "sunset";
            sunset.Name = "Закат";
            sunset.Tag = "оранжевый закат и дымка";
            sunset.BgTop = Theme.Hex("#130A10");
            sunset.BgBottom = Theme.Hex("#1B0D12");
            sunset.SkyTop = Theme.Hex("#1A0B1A");
            sunset.SkyBottom = Theme.Hex("#4A1A24");
            sunset.Star = Theme.Hex("#FFE4C4");
            sunset.Glow1 = Theme.Hex("#FB923C");
            sunset.Glow2 = Theme.Hex("#F43F5E");
            sunset.Glow3 = Theme.Hex("#FBBF24");
            sunset.RidgeFar = Theme.Hex("#4A1E2A");
            sunset.RidgeMid = Theme.Hex("#2C121B");
            sunset.RidgeNear = Theme.Hex("#160A0E");
            sunset.RidgeRim = Theme.Hex("#FDBA74");
            sunset.SidebarTop = Color.FromArgb(214, 17, 8, 13);
            sunset.SidebarBottom = Color.FromArgb(228, 13, 6, 10);
            sunset.CardBg = Color.FromArgb(176, 27, 13, 18);
            sunset.CardBorder = Color.FromArgb(34, 255, 240, 230);
            sunset.CardBorderHi = Color.FromArgb(66, 255, 240, 230);
            sunset.InputBg = Theme.Hex("#1E1117");
            sunset.PopupBg = Theme.Hex("#24141B");
            sunset.Hover = Color.FromArgb(18, 255, 240, 230);
            sunset.Divider = Color.FromArgb(22, 255, 240, 230);
            sunset.Accent = Theme.Hex("#FFA25C");
            sunset.Accent2 = Theme.Hex("#FB5E7E");
            sunset.OnAccent = Theme.Hex("#2A0C06");
            sunset.Text = Theme.Hex("#FFF5EF");
            sunset.Text2 = Theme.Hex("#D2ADA4");
            sunset.TextMuted = Theme.Hex("#94716C");
            sunset.Success = Theme.Hex("#4ADE80");
            sunset.Warning = Theme.Hex("#FCD34D");
            sunset.Danger = Theme.Hex("#FDA4AF");
            All.Add(sunset);

            // 5. Арктика — лёд и полярное сияние
            Theme arctic = new Theme();
            arctic.Key = "arctic";
            arctic.Name = "Арктика";
            arctic.Tag = "лёд и полярное сияние";
            arctic.BgTop = Theme.Hex("#050E1C");
            arctic.BgBottom = Theme.Hex("#081627");
            arctic.SkyTop = Theme.Hex("#061226");
            arctic.SkyBottom = Theme.Hex("#0E2F58");
            arctic.Star = Theme.Hex("#E0F2FE");
            arctic.Glow1 = Theme.Hex("#38BDF8");
            arctic.Glow2 = Theme.Hex("#818CF8");
            arctic.Glow3 = Theme.Hex("#22D3EE");
            arctic.RidgeFar = Theme.Hex("#14365E");
            arctic.RidgeMid = Theme.Hex("#0C2442");
            arctic.RidgeNear = Theme.Hex("#06142A");
            arctic.RidgeRim = Theme.Hex("#7DD3FC");
            arctic.SidebarTop = Color.FromArgb(214, 5, 13, 26);
            arctic.SidebarBottom = Color.FromArgb(228, 4, 10, 21);
            arctic.CardBg = Color.FromArgb(174, 9, 19, 36);
            arctic.CardBorder = Color.FromArgb(32, 220, 240, 255);
            arctic.CardBorderHi = Color.FromArgb(66, 220, 240, 255);
            arctic.InputBg = Theme.Hex("#0C1C33");
            arctic.PopupBg = Theme.Hex("#10233F");
            arctic.Hover = Color.FromArgb(18, 220, 240, 255);
            arctic.Divider = Color.FromArgb(20, 220, 240, 255);
            arctic.Accent = Theme.Hex("#5CD0FF");
            arctic.Accent2 = Theme.Hex("#8B9CFF");
            arctic.OnAccent = Theme.Hex("#04192E");
            arctic.Text = Theme.Hex("#F0F8FF");
            arctic.Text2 = Theme.Hex("#9DB6D4");
            arctic.TextMuted = Theme.Hex("#64809F");
            arctic.Success = Theme.Hex("#4ADE80");
            arctic.Warning = Theme.Hex("#FBBF24");
            arctic.Danger = Theme.Hex("#FB7185");
            All.Add(arctic);

            // 6. Неон — киберпанк: электрик и маджента
            Theme neon = new Theme();
            neon.Key = "neon";
            neon.Name = "Неон";
            neon.Tag = "электрик, маджента, ночь";
            neon.BgTop = Theme.Hex("#050812");
            neon.BgBottom = Theme.Hex("#0A0E20");
            neon.SkyTop = Theme.Hex("#06081A");
            neon.SkyBottom = Theme.Hex("#1B1046");
            neon.Star = Theme.Hex("#D8F3FF");
            neon.Glow1 = Theme.Hex("#22D3EE");
            neon.Glow2 = Theme.Hex("#F472B6");
            neon.Glow3 = Theme.Hex("#818CF8");
            neon.RidgeFar = Theme.Hex("#1A1B4A");
            neon.RidgeMid = Theme.Hex("#111236");
            neon.RidgeNear = Theme.Hex("#080A1E");
            neon.RidgeRim = Theme.Hex("#67E8F9");
            neon.SidebarTop = Color.FromArgb(216, 6, 8, 20);
            neon.SidebarBottom = Color.FromArgb(230, 5, 6, 16);
            neon.CardBg = Color.FromArgb(178, 11, 14, 34);
            neon.CardBorder = Color.FromArgb(36, 190, 230, 255);
            neon.CardBorderHi = Color.FromArgb(76, 190, 230, 255);
            neon.InputBg = Theme.Hex("#0E1228");
            neon.PopupBg = Theme.Hex("#121634");
            neon.Hover = Color.FromArgb(20, 190, 230, 255);
            neon.Divider = Color.FromArgb(22, 190, 230, 255);
            neon.Accent = Theme.Hex("#2DE2E6");
            neon.Accent2 = Theme.Hex("#F857A6");
            neon.OnAccent = Theme.Hex("#03181C");
            neon.Text = Theme.Hex("#F2F8FF");
            neon.Text2 = Theme.Hex("#A3B3CE");
            neon.TextMuted = Theme.Hex("#64799A");
            neon.Success = Theme.Hex("#4ADE80");
            neon.Warning = Theme.Hex("#FBBF24");
            neon.Danger = Theme.Hex("#FB7185");
            All.Add(neon);

            // 7. Океан — глубина и бирюза
            Theme ocean = new Theme();
            ocean.Key = "ocean";
            ocean.Name = "Океан";
            ocean.Tag = "глубина океана и бирюза";
            ocean.BgTop = Theme.Hex("#04111F");
            ocean.BgBottom = Theme.Hex("#061B2E");
            ocean.SkyTop = Theme.Hex("#051526");
            ocean.SkyBottom = Theme.Hex("#0C3B5E");
            ocean.Star = Theme.Hex("#D6F4FF");
            ocean.Glow1 = Theme.Hex("#22D3EE");
            ocean.Glow2 = Theme.Hex("#38BDF8");
            ocean.Glow3 = Theme.Hex("#0E7490");
            ocean.RidgeFar = Theme.Hex("#113B5C");
            ocean.RidgeMid = Theme.Hex("#0B2842");
            ocean.RidgeNear = Theme.Hex("#051525");
            ocean.RidgeRim = Theme.Hex("#67E8F9");
            ocean.SidebarTop = Color.FromArgb(214, 4, 16, 31);
            ocean.SidebarBottom = Color.FromArgb(228, 3, 12, 24);
            ocean.CardBg = Color.FromArgb(174, 7, 24, 42);
            ocean.CardBorder = Color.FromArgb(32, 200, 240, 255);
            ocean.CardBorderHi = Color.FromArgb(68, 200, 240, 255);
            ocean.InputBg = Theme.Hex("#0A2238");
            ocean.PopupBg = Theme.Hex("#0C2942");
            ocean.Hover = Color.FromArgb(18, 180, 240, 255);
            ocean.Divider = Color.FromArgb(20, 180, 240, 255);
            ocean.Accent = Theme.Hex("#29D3F0");
            ocean.Accent2 = Theme.Hex("#3B82F6");
            ocean.OnAccent = Theme.Hex("#04202C");
            ocean.Text = Theme.Hex("#EFF9FF");
            ocean.Text2 = Theme.Hex("#9CC0D6");
            ocean.TextMuted = Theme.Hex("#5F829B");
            ocean.Success = Theme.Hex("#4ADE80");
            ocean.Warning = Theme.Hex("#FBBF24");
            ocean.Danger = Theme.Hex("#FB7185");
            All.Add(ocean);

            // 8. Сакура — сливовый вечер и лепестки
            Theme sakura = new Theme();
            sakura.Key = "sakura";
            sakura.Name = "Сакура";
            sakura.Tag = "сливовый вечер и лепестки";
            sakura.BgTop = Theme.Hex("#140912");
            sakura.BgBottom = Theme.Hex("#1D0C19");
            sakura.SkyTop = Theme.Hex("#170B18");
            sakura.SkyBottom = Theme.Hex("#4A1836");
            sakura.Star = Theme.Hex("#FFE4EF");
            sakura.Glow1 = Theme.Hex("#F472B6");
            sakura.Glow2 = Theme.Hex("#FB7185");
            sakura.Glow3 = Theme.Hex("#C084FC");
            sakura.RidgeFar = Theme.Hex("#4B1D3B");
            sakura.RidgeMid = Theme.Hex("#2D1126");
            sakura.RidgeNear = Theme.Hex("#170A14");
            sakura.RidgeRim = Theme.Hex("#F9A8D4");
            sakura.SidebarTop = Color.FromArgb(214, 17, 9, 16);
            sakura.SidebarBottom = Color.FromArgb(228, 13, 6, 12);
            sakura.CardBg = Color.FromArgb(174, 30, 14, 26);
            sakura.CardBorder = Color.FromArgb(34, 255, 220, 235);
            sakura.CardBorderHi = Color.FromArgb(70, 255, 220, 235);
            sakura.InputBg = Theme.Hex("#24101E");
            sakura.PopupBg = Theme.Hex("#2A1324");
            sakura.Hover = Color.FromArgb(18, 255, 220, 235);
            sakura.Divider = Color.FromArgb(20, 255, 220, 235);
            sakura.Accent = Theme.Hex("#F9A8D4");
            sakura.Accent2 = Theme.Hex("#FB7185");
            sakura.OnAccent = Theme.Hex("#3A0E24");
            sakura.Text = Theme.Hex("#FFF3F8");
            sakura.Text2 = Theme.Hex("#D4A9BE");
            sakura.TextMuted = Theme.Hex("#946B80");
            sakura.Success = Theme.Hex("#4ADE80");
            sakura.Warning = Theme.Hex("#FCD34D");
            sakura.Danger = Theme.Hex("#FDA4AF");
            All.Add(sakura);

            // 9. Магма — чёрный камень и лава
            Theme magma = new Theme();
            magma.Key = "magma";
            magma.Name = "Магма";
            magma.Tag = "чёрный камень и лава";
            magma.BgTop = Theme.Hex("#120806");
            magma.BgBottom = Theme.Hex("#1B0B07");
            magma.SkyTop = Theme.Hex("#160907");
            magma.SkyBottom = Theme.Hex("#4A1608");
            magma.Star = Theme.Hex("#FFE8D6");
            magma.Glow1 = Theme.Hex("#F97316");
            magma.Glow2 = Theme.Hex("#EF4444");
            magma.Glow3 = Theme.Hex("#FBBF24");
            magma.RidgeFar = Theme.Hex("#4A1C0E");
            magma.RidgeMid = Theme.Hex("#2A100A");
            magma.RidgeNear = Theme.Hex("#140806");
            magma.RidgeRim = Theme.Hex("#FDBA74");
            magma.SidebarTop = Color.FromArgb(216, 15, 8, 6);
            magma.SidebarBottom = Color.FromArgb(230, 11, 5, 4);
            magma.CardBg = Color.FromArgb(176, 27, 13, 9);
            magma.CardBorder = Color.FromArgb(36, 255, 200, 170);
            magma.CardBorderHi = Color.FromArgb(74, 255, 200, 170);
            magma.InputBg = Theme.Hex("#1E0E0A");
            magma.PopupBg = Theme.Hex("#24110C");
            magma.Hover = Color.FromArgb(20, 255, 200, 170);
            magma.Divider = Color.FromArgb(22, 255, 200, 170);
            magma.Accent = Theme.Hex("#FF7A3D");
            magma.Accent2 = Theme.Hex("#EF4444");
            magma.OnAccent = Theme.Hex("#2B0A04");
            magma.Text = Theme.Hex("#FFF4EE");
            magma.Text2 = Theme.Hex("#D9B0A0");
            magma.TextMuted = Theme.Hex("#9A6F60");
            magma.Success = Theme.Hex("#4ADE80");
            magma.Warning = Theme.Hex("#FCD34D");
            magma.Danger = Theme.Hex("#FF6B6B");
            All.Add(magma);

            // 10. Хвоя — хвойный лес и лайм
            Theme forest = new Theme();
            forest.Key = "forest";
            forest.Name = "Хвоя";
            forest.Tag = "хвойный лес и лайм";
            forest.BgTop = Theme.Hex("#06120B");
            forest.BgBottom = Theme.Hex("#0A1A10");
            forest.SkyTop = Theme.Hex("#07150D");
            forest.SkyBottom = Theme.Hex("#123A22");
            forest.Star = Theme.Hex("#E4FFE9");
            forest.Glow1 = Theme.Hex("#84CC16");
            forest.Glow2 = Theme.Hex("#22C55E");
            forest.Glow3 = Theme.Hex("#A3E635");
            forest.RidgeFar = Theme.Hex("#1A4528");
            forest.RidgeMid = Theme.Hex("#0F2B19");
            forest.RidgeNear = Theme.Hex("#07140C");
            forest.RidgeRim = Theme.Hex("#BEF264");
            forest.SidebarTop = Color.FromArgb(214, 6, 15, 10);
            forest.SidebarBottom = Color.FromArgb(228, 4, 11, 7);
            forest.CardBg = Color.FromArgb(174, 10, 26, 17);
            forest.CardBorder = Color.FromArgb(32, 210, 255, 210);
            forest.CardBorderHi = Color.FromArgb(68, 210, 255, 210);
            forest.InputBg = Theme.Hex("#0D2416");
            forest.PopupBg = Theme.Hex("#102B1B");
            forest.Hover = Color.FromArgb(18, 200, 255, 200);
            forest.Divider = Color.FromArgb(20, 200, 255, 200);
            forest.Accent = Theme.Hex("#7ED957");
            forest.Accent2 = Theme.Hex("#22C55E");
            forest.OnAccent = Theme.Hex("#08210C");
            forest.Text = Theme.Hex("#F1FBF2");
            forest.Text2 = Theme.Hex("#A6C9AC");
            forest.TextMuted = Theme.Hex("#688B70");
            forest.Success = Theme.Hex("#4ADE80");
            forest.Warning = Theme.Hex("#FBBF24");
            forest.Danger = Theme.Hex("#FB7185");
            All.Add(forest);

            // 11. Янтарь — чёрное золото и янтарь
            Theme amber = new Theme();
            amber.Key = "amber";
            amber.Name = "Янтарь";
            amber.Tag = "чёрное золото и янтарь";
            amber.BgTop = Theme.Hex("#110C04");
            amber.BgBottom = Theme.Hex("#1A1207");
            amber.SkyTop = Theme.Hex("#150E05");
            amber.SkyBottom = Theme.Hex("#46300C");
            amber.Star = Theme.Hex("#FFF1C9");
            amber.Glow1 = Theme.Hex("#F59E0B");
            amber.Glow2 = Theme.Hex("#FBBF24");
            amber.Glow3 = Theme.Hex("#D97706");
            amber.RidgeFar = Theme.Hex("#453010");
            amber.RidgeMid = Theme.Hex("#291C0A");
            amber.RidgeNear = Theme.Hex("#130C04");
            amber.RidgeRim = Theme.Hex("#FCD34D");
            amber.SidebarTop = Color.FromArgb(216, 15, 10, 4);
            amber.SidebarBottom = Color.FromArgb(230, 11, 8, 3);
            amber.CardBg = Color.FromArgb(176, 27, 19, 8);
            amber.CardBorder = Color.FromArgb(36, 255, 225, 160);
            amber.CardBorderHi = Color.FromArgb(76, 255, 225, 160);
            amber.InputBg = Theme.Hex("#1D1408");
            amber.PopupBg = Theme.Hex("#23180A");
            amber.Hover = Color.FromArgb(20, 255, 225, 160);
            amber.Divider = Color.FromArgb(22, 255, 225, 160);
            amber.Accent = Theme.Hex("#FFC24A");
            amber.Accent2 = Theme.Hex("#F59E0B");
            amber.OnAccent = Theme.Hex("#2B1D04");
            amber.Text = Theme.Hex("#FFF8EA");
            amber.Text2 = Theme.Hex("#D6BE92");
            amber.TextMuted = Theme.Hex("#93805E");
            amber.Success = Theme.Hex("#4ADE80");
            amber.Warning = Theme.Hex("#FDE047");
            amber.Danger = Theme.Hex("#FB7185");
            All.Add(amber);

            // 12. Индиго — глубокий индиго и золото
            Theme indigo = new Theme();
            indigo.Key = "indigo";
            indigo.Name = "Индиго";
            indigo.Tag = "глубокий индиго и золото";
            indigo.BgTop = Theme.Hex("#080B1C");
            indigo.BgBottom = Theme.Hex("#0D1130");
            indigo.SkyTop = Theme.Hex("#090C20");
            indigo.SkyBottom = Theme.Hex("#1D2466");
            indigo.Star = Theme.Hex("#E0E7FF");
            indigo.Glow1 = Theme.Hex("#818CF8");
            indigo.Glow2 = Theme.Hex("#FBBF24");
            indigo.Glow3 = Theme.Hex("#6366F1");
            indigo.RidgeFar = Theme.Hex("#1F2670");
            indigo.RidgeMid = Theme.Hex("#12173F");
            indigo.RidgeNear = Theme.Hex("#080B1E");
            indigo.RidgeRim = Theme.Hex("#FDE68A");
            indigo.SidebarTop = Color.FromArgb(214, 8, 10, 27);
            indigo.SidebarBottom = Color.FromArgb(228, 6, 8, 21);
            indigo.CardBg = Color.FromArgb(174, 14, 18, 50);
            indigo.CardBorder = Color.FromArgb(36, 210, 215, 255);
            indigo.CardBorderHi = Color.FromArgb(74, 210, 215, 255);
            indigo.InputBg = Theme.Hex("#11163C");
            indigo.PopupBg = Theme.Hex("#151B4A");
            indigo.Hover = Color.FromArgb(20, 200, 210, 255);
            indigo.Divider = Color.FromArgb(22, 200, 210, 255);
            indigo.Accent = Theme.Hex("#F5C451");
            indigo.Accent2 = Theme.Hex("#818CF8");
            indigo.OnAccent = Theme.Hex("#2A1F04");
            indigo.Text = Theme.Hex("#F3F5FF");
            indigo.Text2 = Theme.Hex("#A8B0DC");
            indigo.TextMuted = Theme.Hex("#6C74A8");
            indigo.Success = Theme.Hex("#4ADE80");
            indigo.Warning = Theme.Hex("#FBBF24");
            indigo.Danger = Theme.Hex("#FB7185");
            All.Add(indigo);

            Current = emerald;
            BaseCurrent = emerald;
        }

        /// <summary>Применяет базовую тему и пользовательские переопределения (акцент, плотность карточек).</summary>
        public static void Apply(string key, string accentHex, int cardAlpha)
        {
            BaseCurrent = ByKey(key);
            Color accent = Color.Empty;
            bool hasAccent = false;
            if (!string.IsNullOrEmpty(accentHex))
            {
                try
                {
                    accent = ColorTranslator.FromHtml(accentHex.Trim());
                    hasAccent = true;
                }
                catch { hasAccent = false; }
            }
            if (!hasAccent && cardAlpha < 0)
            {
                Current = BaseCurrent;
                return;
            }
            Theme t = BaseCurrent.Clone();
            if (hasAccent) t.ApplyAccent(accent);
            if (cardAlpha >= 0)
            {
                int a = Math.Max(0, Math.Min(100, cardAlpha));
                int alpha = 110 + (int)Math.Round(a * 1.3f);
                t.CardBg = Color.FromArgb(Math.Max(0, Math.Min(255, alpha)), t.CardBg.R, t.CardBg.G, t.CardBg.B);
            }
            Current = t;
        }

        public static Theme ByKey(string key)
        {
            if (!string.IsNullOrEmpty(key))
            {
                foreach (Theme t in All) if (string.Equals(t.Key, key, StringComparison.OrdinalIgnoreCase)) return t;
            }
            return All[0];
        }

        public static int IndexOf(Theme t)
        {
            for (int i = 0; i < All.Count; i++) if (All[i] == t) return i;
            return 0;
        }
    }
}
