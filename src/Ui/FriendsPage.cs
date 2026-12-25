using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using ZebroY.Core;

namespace ZebroY.Ui
{
    /// <summary>Прокручиваемый список друзей: аватар (скин), ник, UUID, статус и действия.</summary>
    public class FriendListView : Widget
    {
        public List<Friend> Items = new List<Friend>();
        public Dictionary<string, Bitmap> Skins = new Dictionary<string, Bitmap>(StringComparer.OrdinalIgnoreCase);
        public Action<Friend> OnRemove;
        public Action<Friend> OnProfile;
        public Action<Friend> OnCopy;
        public float RowH = 70f;
        private float _scroll, _scrollTarget;
        private int _hoverRow = -1;
        private int _hoverBtn = -1; // 0 — копировать, 1 — профиль, 2 — удалить
        private bool _dragBar;
        private float _dragStartY, _dragStartScroll;
        private const float BarW = 6f;
        private const float AvatarSize = 46f;

        public override Cursor Cursor { get { return Cursors.Hand; } }

        private float RowsW { get { return Bounds.Width - 16f; } }
        private float ContentH { get { return Items.Count * RowH; } }
        private float MaxScroll { get { return Math.Max(0f, ContentH - Bounds.Height); } }

        public void RefreshList()
        {
            if (_scrollTarget > MaxScroll) _scrollTarget = MaxScroll;
            if (_scroll > MaxScroll) _scroll = MaxScroll;
            _hoverRow = -1; _hoverBtn = -1;
        }

        public void Invalidate() { if (Host != null) Host.Invalidate(); }

        private RectangleF RowRect(int i)
        {
            float ry = Bounds.Y + i * RowH - _scroll;
            return new RectangleF(Bounds.X, ry + 2f, RowsW, RowH - 4f);
        }

        private static RectangleF RemoveRect(RectangleF rr) { return new RectangleF(rr.Right - 38f, rr.Y + (rr.Height - 28f) / 2f, 28f, 28f); }
        private static RectangleF ProfileRect(RectangleF rr) { return new RectangleF(rr.Right - 130f, rr.Y + (rr.Height - 28f) / 2f, 86f, 28f); }
        private static RectangleF CopyRect(RectangleF rr) { return new RectangleF(rr.Right - 162f, rr.Y + (rr.Height - 28f) / 2f, 28f, 28f); }

        private RectangleF BarTrack { get { return new RectangleF(Bounds.Right - BarW - 1f, Bounds.Y + 2f, BarW, Bounds.Height - 4f); } }

        private RectangleF BarThumb
        {
            get
            {
                RectangleF tr = BarTrack;
                float ch = Math.Max(ContentH, 1f);
                float th = Math.Max(34f, tr.Height * Bounds.Height / ch);
                float y = tr.Y + (tr.Height - th) * (MaxScroll > 0 ? _scroll / MaxScroll : 0f);
                return new RectangleF(tr.X, y, tr.Width, th);
            }
        }

        private int RowAt(PointF p)
        {
            if (!Bounds.Contains(p)) return -1;
            if (p.X > Bounds.Right - 16f && MaxScroll > 0) return -1;
            float y = p.Y - Bounds.Y + _scroll;
            if (y < 0) return -1;
            int i = (int)(y / RowH);
            if (i < 0 || i >= Items.Count) return -1;
            return i;
        }

        private int BtnAt(int row, PointF p)
        {
            if (row < 0 || row >= Items.Count) return -1;
            RectangleF rr = RowRect(row);
            if (CopyRect(rr).Contains(p)) return 0;
            if (ProfileRect(rr).Contains(p)) return 1;
            if (RemoveRect(rr).Contains(p)) return 2;
            return -1;
        }

        public override void Tick(double dt)
        {
            if (_scrollTarget > MaxScroll) _scrollTarget = MaxScroll;
            if (_scrollTarget < 0) _scrollTarget = 0;
            float d = _scrollTarget - _scroll;
            if (Math.Abs(d) > 0.3f) _scroll += d * Math.Min(1f, (float)(dt * 15.0));
            else _scroll = _scrollTarget;
        }

        public override void MouseMove(PointF p)
        {
            if (_dragBar)
            {
                float dy = p.Y - _dragStartY;
                float trackH = BarTrack.Height - BarThumb.Height;
                if (trackH > 1f) _scrollTarget = _scroll = Math.Max(0f, Math.Min(MaxScroll, _dragStartScroll + dy / trackH * MaxScroll));
                return;
            }
            _hoverRow = RowAt(p);
            _hoverBtn = BtnAt(_hoverRow, p);
        }

        public override void Leave() { _hoverRow = -1; _hoverBtn = -1; _dragBar = false; Hover = false; }

        public override void MouseDown(PointF p)
        {
            if (MaxScroll > 0 && p.X >= Bounds.Right - 18f && p.X <= Bounds.Right && p.Y >= Bounds.Y && p.Y <= Bounds.Bottom)
            {
                RectangleF th = BarThumb;
                if (p.Y >= th.Y && p.Y <= th.Bottom) { _dragBar = true; _dragStartY = p.Y; _dragStartScroll = _scroll; }
                else
                {
                    float frac = (p.Y - Bounds.Y) / Math.Max(1f, Bounds.Height);
                    _scrollTarget = Math.Max(0f, Math.Min(MaxScroll, frac * ContentH - Bounds.Height / 2f));
                    _dragBar = true; _dragStartY = p.Y; _dragStartScroll = _scrollTarget;
                }
                return;
            }
            int i = RowAt(p);
            if (i < 0 || i >= Items.Count) return;
            Friend f = Items[i];
            int b = BtnAt(i, p);
            if (b == 2) { if (OnRemove != null) OnRemove(f); }
            else if (b == 1) { if (OnProfile != null) OnProfile(f); }
            else if (b == 0) { if (OnCopy != null) OnCopy(f); }
        }

        public override void MouseUp(PointF p) { _dragBar = false; }

        public override void MouseWheel(int delta)
        {
            if (MaxScroll <= 0) return;
            _scrollTarget = Math.Max(0f, Math.Min(MaxScroll, _scrollTarget - delta / 120f * RowH * 1.5f));
        }

        private void DrawSmallBtn(Graphics g, RectangleF r, string glyph, float glyphSize, bool hover, bool danger, Theme t)
        {
            if (hover)
            {
                if (danger) Ui.FillRound(g, t.A(t.Danger, 42), r, 8f);
                else Ui.FillRound(g, Color.FromArgb(28, 255, 255, 255), r, 8f);
            }
            Color fg = hover ? (danger ? Ui.Lighten(t.Danger, 0.16f) : t.Text) : t.TextMuted;
            Ui.Icon(g, glyph, glyphSize, fg, r.X + r.Width / 2f, r.Y + r.Height / 2f);
        }

        public override void Paint(Graphics g, Theme t)
        {
            if (!Visible) return;
            GraphicsState st = g.Save();
            using (GraphicsPath cp = Ui.Round(Ui.Inflate(Bounds, 4f), 14f)) g.SetClip(cp, CombineMode.Intersect);
            if (Items.Count == 0)
            {
                float cx = Bounds.X + RowsW / 2f;
                float cy = Bounds.Y + Bounds.Height / 2f;
                Ui.FillRound(g, Color.FromArgb(20, 255, 255, 255), new RectangleF(cx - 34f, cy - 86f, 68f, 68f), 20f);
                Ui.DrawRound(g, Color.FromArgb(30, 255, 255, 255), new RectangleF(cx - 34f, cy - 86f, 68f, 68f), 20f, 1f);
                Ui.Icon(g, "\uE716", 28f, t.TextMuted, cx, cy - 52f);
                Ui.TextC(g, "Пока нет друзей", Ui.Semi(15f), t.Text2, Bounds.X, cy - 6f, RowsW, 24f);
                Ui.TextC(g, "Введите ник игрока в поле выше и нажмите «Добавить»", Ui.F(12f), t.TextMuted, Bounds.X, cy + 20f, RowsW, 20f);
                Ui.TextC(g, "Ник проверится через Mojang, а скин персонажа загрузится автоматически", Ui.F(11.2f), t.TextMuted, Bounds.X, cy + 40f, RowsW, 18f);
            }
            else
            {
                int first = Math.Max(0, (int)(_scroll / RowH) - 1);
                int last = Math.Min(Items.Count - 1, (int)((_scroll + Bounds.Height) / RowH) + 1);
                for (int i = first; i <= last; i++)
                {
                    Friend f = Items[i];
                    RectangleF rr = RowRect(i);
                    bool hov = i == _hoverRow;
                    if (hov) Ui.FillRound(g, t.Hover, rr, 12f);
                    Ui.DrawRound(g, Color.FromArgb(hov ? 26 : 14, 255, 255, 255), rr, 12f, 1f);

                    // аватар: скин (лицо персонажа) или процедурный аватар
                    RectangleF ar = new RectangleF(rr.X + 12f, rr.Y + (rr.Height - AvatarSize) / 2f, AvatarSize, AvatarSize);
                    Bitmap skin = null;
                    if (!string.IsNullOrEmpty(f.Uuid)) Skins.TryGetValue(f.Uuid, out skin);
                    if (skin == null || !Images.DrawSkinFace(g, ar, skin, t)) Ui.PixelAvatar(g, ar, f.Nickname, t);

                    // текст
                    bool verified = !string.IsNullOrEmpty(f.Uuid);
                    float textW = RowsW - 72f - 262f;
                    Ui.Text(g, f.Nickname, Ui.Semi(14.5f), hov ? Color.White : t.Text, rr.X + 72f, rr.Y + 9f, textW, 20f);
                    if (verified) Ui.Text(g, "UUID: " + Util.DashUuid(f.Uuid), Ui.F(10.8f), t.Text2, rr.X + 72f, rr.Y + 30f, textW, 16f);
                    else Ui.Text(g, "Не подтверждён Mojang  •  скин недоступен", Ui.F(10.8f), Ui.Mix(t.Warning, t.Text2, 0.25f), rr.X + 72f, rr.Y + 30f, textW, 16f);
                    string since = f.AddedUtc > DateTime.MinValue ? ("в списке с " + Util.FormatDate(f.AddedUtc)) : "";
                    if (since.Length > 0) Ui.Text(g, since, Ui.F(10f), t.TextMuted, rr.X + 72f, rr.Y + 47f, textW, 14f);

                    // статус-пилюля
                    float pw = 86f, ph = 22f;
                    RectangleF pill = new RectangleF(rr.Right - 162f - 8f - pw, rr.Y + (rr.Height - ph) / 2f, pw, ph);
                    if (verified)
                    {
                        Ui.FillRound(g, t.A(t.Success, 26), pill, ph / 2f);
                        Ui.DrawRound(g, t.A(t.Success, 70), pill, ph / 2f, 1f);
                        Ui.Icon(g, "\uE73E", 8f, t.Success, pill.X + 14f, pill.Y + ph / 2f);
                        Ui.Text(g, "лицензия", Ui.F(10.5f), Ui.Lighten(t.Success, 0.12f), pill.X + 23f, pill.Y, pw - 26f, ph);
                    }
                    else
                    {
                        Ui.FillRound(g, t.A(t.Warning, 24), pill, ph / 2f);
                        Ui.DrawRound(g, t.A(t.Warning, 60), pill, ph / 2f, 1f);
                        Ui.Icon(g, "\uE7BA", 8.5f, t.Warning, pill.X + 14f, pill.Y + ph / 2f);
                        Ui.Text(g, "не найден", Ui.F(10.5f), Ui.Mix(t.Warning, t.Text, 0.25f), pill.X + 23f, pill.Y, pw - 26f, ph);
                    }

                    // кнопки действий
                    RectangleF cr = CopyRect(rr);
                    DrawSmallBtn(g, cr, "\uE8C8", 11.5f, hov && _hoverBtn == 0, false, t);

                    RectangleF pr = ProfileRect(rr);
                    bool phov = hov && _hoverBtn == 1;
                    if (verified)
                    {
                        Ui.FillRound(g, Color.FromArgb(phov ? 34 : 18, 255, 255, 255), pr, pr.Height / 2f);
                        Ui.DrawRound(g, Color.FromArgb(phov ? 56 : 30, 255, 255, 255), pr, pr.Height / 2f, 1f);
                        Ui.TextC(g, "Профиль", Ui.F(11f), phov ? t.Text : t.Text2, pr.X, pr.Y, pr.Width, pr.Height);
                    }
                    else
                    {
                        Ui.FillRound(g, Color.FromArgb(10, 255, 255, 255), pr, pr.Height / 2f);
                        Ui.DrawRound(g, Color.FromArgb(16, 255, 255, 255), pr, pr.Height / 2f, 1f);
                        Ui.TextC(g, "Профиль", Ui.F(11f), t.TextMuted, pr.X, pr.Y, pr.Width, pr.Height);
                    }

                    DrawSmallBtn(g, RemoveRect(rr), "\uE74D", 12f, hov && _hoverBtn == 2, true, t);
                }
            }
            g.Restore(st);

            if (MaxScroll > 0)
            {
                RectangleF tr = BarTrack;
                Ui.FillRound(g, Color.FromArgb(22, 255, 255, 255), tr, BarW / 2f);
                Ui.FillRound(g, t.A(t.Accent, _dragBar || Hover ? 230 : 150), BarThumb, BarW / 2f);
            }
        }
    }

    public partial class MainForm
    {
        private static readonly RectangleF CardFriends = Ui.R(244, 156, 908, 480);

        private readonly List<Friend> _friends = new List<Friend>();
        private FriendListView _friendList;
        private TextInput _friendInput;
        private Btn _btnFriendAdd, _btnFriendRefresh;
        private bool _friendsBuilt;
        private bool _friendBusy, _friendRefreshBusy;
        private readonly Dictionary<string, Bitmap> _friendSkins = new Dictionary<string, Bitmap>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _friendSkinPending = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _friendSkinFailed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // ================== Инициализация ==================
        private void InitFriends()
        {
            _friends.Clear();
            _friends.AddRange(FriendsStore.Load());
        }

        // ================== Построение страницы ==================
        private void BuildFriendsPage(List<Widget> list)
        {
            _friendsBuilt = true;

            _friendInput = new TextInput();
            _friendInput.Bounds = Ui.R(244, 110, 300, 34);
            _friendInput.Placeholder = "Ник игрока в Minecraft";
            _friendInput.Glyph = "\uE77B"; _friendInput.IconSize = 14f;
            _friendInput.FontPx = 12.5f; _friendInput.PadLeft = 12f;
            _friendInput.MaxLength = 16;
            _friendInput.OnEnter = delegate { AddFriendClick(); };
            list.Add(_friendInput);

            _btnFriendAdd = new Btn();
            _btnFriendAdd.Kind = BtnKind.Primary; _btnFriendAdd.Pill = true; _btnFriendAdd.Text = "Добавить";
            _btnFriendAdd.FontPx = 12.5f; _btnFriendAdd.IconKind = BtnIconKind.Glyph; _btnFriendAdd.Glyph = "\uE710"; _btnFriendAdd.GlyphSize = 12f;
            _btnFriendAdd.Bounds = Ui.R(552, 110, 132, 34);
            _btnFriendAdd.OnClick = delegate { AddFriendClick(); };
            list.Add(_btnFriendAdd);

            _btnFriendRefresh = new Btn();
            _btnFriendRefresh.Kind = BtnKind.Secondary; _btnFriendRefresh.Pill = true; _btnFriendRefresh.Text = "Обновить скины";
            _btnFriendRefresh.FontPx = 12.5f; _btnFriendRefresh.IconKind = BtnIconKind.Glyph; _btnFriendRefresh.Glyph = "\uE72C"; _btnFriendRefresh.GlyphSize = 12f;
            _btnFriendRefresh.Bounds = Ui.R(692, 110, 168, 34);
            _btnFriendRefresh.OnClick = delegate { RefreshAllFriends(); };
            list.Add(_btnFriendRefresh);

            _friendList = new FriendListView();
            _friendList.Bounds = Ui.R(252, 204, 892, 420);
            _friendList.Items = _friends;
            _friendList.Skins = _friendSkins;
            _friendList.OnRemove = delegate(Friend f) { RemoveFriend(f); };
            _friendList.OnProfile = delegate(Friend f) { OpenFriendProfile(f); };
            _friendList.OnCopy = delegate(Friend f) { CopyFriendNick(f); };
            list.Add(_friendList);
        }

        // ================== Синхронизация ==================
        private void SyncFriendsPage()
        {
            if (!_friendsBuilt || _friendList == null) return;
            _friendList.RefreshList();
            SyncFriendButtons();
            EnsureSkinsForAll();
            Invalidate();
        }

        private void SyncFriendButtons()
        {
            if (_btnFriendAdd == null) return;
            _btnFriendAdd.Enabled = !_friendBusy;
            _btnFriendAdd.Spinner = _friendBusy;
            _btnFriendAdd.Text = _friendBusy ? "Поиск…" : "Добавить";
            _btnFriendAdd.IconKind = _friendBusy ? BtnIconKind.None : BtnIconKind.Glyph;
            _btnFriendAdd.Glyph = "\uE710";
            bool busy = _friendBusy || _friendRefreshBusy;
            _btnFriendRefresh.Enabled = !busy && _friends.Count > 0;
            _btnFriendRefresh.Spinner = _friendRefreshBusy;
            _btnFriendRefresh.Text = _friendRefreshBusy ? "Обновление…" : "Обновить скины";
            _btnFriendRefresh.IconKind = _friendRefreshBusy ? BtnIconKind.None : BtnIconKind.Glyph;
            _btnFriendRefresh.Glyph = "\uE72C";
        }

        private Friend FindFriendByNick(string nick)
        {
            if (string.IsNullOrEmpty(nick)) return null;
            for (int i = 0; i < _friends.Count; i++)
            {
                if (string.Equals(_friends[i].Nickname, nick, StringComparison.OrdinalIgnoreCase)) return _friends[i];
            }
            return null;
        }

        // ================== Добавление и действия ==================
        private async void AddFriendClick()
        {
            if (_friendBusy) return;
            string nick = (_friendInput != null ? _friendInput.Text : "").Trim();
            if (!Util.IsValidNickname(nick))
            {
                Flash("Некорректный никнейм", "3–16 символов: латинские буквы, цифры и «_»", true);
                return;
            }
            Friend exists = FindFriendByNick(nick);
            if (exists != null)
            {
                Flash("Уже в списке друзей", exists.Nickname + " уже добавлен", false);
                return;
            }
            _friendBusy = true;
            SyncFriendButtons();
            Invalidate();
            try
            {
                MojangNameInfo info = await MojangApi.LookupNameAsync(nick, CancellationToken.None);
                if (IsDisposed || Disposing) return;
                if (info == null)
                {
                    _friendBusy = false;
                    SyncFriendButtons();
                    bool ok = MsgDialog.Show(this, "Игрок не найден в Mojang",
                        "Ник «" + nick + "» не найден среди лицензионных аккаунтов Minecraft.\n\nМожно добавить его как офлайн-ник: он останется в списке, но скин и профиль будут недоступны, пока ник не подтвердится.",
                        MsgKind.Question, true, "Добавить всё равно");
                    if (!ok)
                    {
                        Flash("Игрок не найден", "Проверьте написание ника", true);
                        return;
                    }
                    if (FindFriendByNick(nick) != null) return;
                    AddFriendEntry(nick, "");
                    Flash("Друг добавлен", nick + "  •  без проверки Mojang", false);
                    return;
                }
                if (FindFriendByNick(info.Name) != null)
                {
                    Flash("Уже в списке друзей", info.Name + " уже добавлен", false);
                    return;
                }
                AddFriendEntry(info.Name, info.Uuid);
                LogStore.Add("В список друзей добавлен " + info.Name + " (" + Util.DashUuid(info.Uuid) + ").");
                if (_friendInput != null) _friendInput.SetTextSilent("");
                Flash("Друг добавлен", info.Name + "  •  лицензионный аккаунт", false);
                EnsureFriendSkin(info.Uuid);
            }
            catch (Exception ex)
            {
                if (!IsDisposed && !Disposing)
                {
                    Flash("Не удалось проверить ник", ex.Message, true);
                    LogStore.Add("Ошибка проверки ника «" + nick + "»: " + ex.Message, LogKind.Warn);
                }
            }
            finally
            {
                _friendBusy = false;
                if (!IsDisposed && !Disposing)
                {
                    SyncFriendButtons();
                    if (_friendList != null) _friendList.RefreshList();
                    Invalidate();
                }
            }
        }

        private void AddFriendEntry(string nick, string uuid)
        {
            Friend f = new Friend();
            f.Nickname = nick;
            f.Uuid = string.IsNullOrEmpty(uuid) ? "" : uuid.ToLowerInvariant();
            f.AddedUtc = DateTime.UtcNow;
            _friends.Add(f);
            FriendsStore.Save(_friends);
            if (_friendList != null) _friendList.RefreshList();
            SyncFriendButtons();
            Invalidate();
        }

        private void RemoveFriend(Friend f)
        {
            if (f == null || !_friends.Contains(f)) return;
            bool ok = MsgDialog.Show(this, "Удалить друга?", "Игрок «" + f.Nickname + "» будет убран из списка друзей.", MsgKind.Question, true, "Удалить");
            if (!ok) return;
            _friends.Remove(f);
            FriendsStore.Save(_friends);
            LogStore.Add("Из списка друзей удалён " + f.Nickname + ".");
            if (_friendList != null) _friendList.RefreshList();
            SyncFriendButtons();
            Flash("Друг удалён", f.Nickname + " больше не в списке", false);
        }

        private void CopyFriendNick(Friend f)
        {
            if (f == null) return;
            bool ok = false;
            try { Clipboard.SetDataObject(f.Nickname, true, 4, 120); ok = true; } catch { }
            if (ok) Flash("Ник скопирован", f.Nickname + " — в буфере обмена", false);
            else Flash("Не удалось скопировать", "Буфер обмена занят другим приложением — попробуйте ещё раз", true);
        }

        private void OpenFriendProfile(Friend f)
        {
            if (f == null) return;
            if (string.IsNullOrEmpty(f.Uuid))
            {
                Flash("Профиль недоступен", "Ник не подтверждён Mojang — профиля нет", true);
                return;
            }
            try { Util.OpenUrl("https://ru.namemc.com/profile/" + f.Uuid); } catch { }
            Flash("Профиль открыт в браузере", "ru.namemc.com/profile/" + Util.DashUuid(f.Uuid), false);
        }

        // ================== Скины ==================
        private static Bitmap LoadSkinBitmap(string path)
        {
            try
            {
                if (!File.Exists(path)) return null;
                byte[] data = File.ReadAllBytes(path);
                if (data.Length < 64) return null;
                return Images.FromBytes(data);
            }
            catch { return null; }
        }

        private void EnsureSkinsForAll()
        {
            for (int i = 0; i < _friends.Count; i++)
            {
                string uuid = _friends[i].Uuid;
                if (!string.IsNullOrEmpty(uuid)) EnsureFriendSkin(uuid);
            }
        }

        private void EnsureFriendSkin(string uuid)
        {
            if (string.IsNullOrEmpty(uuid)) return;
            string key = uuid.ToLowerInvariant();
            if (_friendSkins.ContainsKey(key) || _friendSkinPending.Contains(key) || _friendSkinFailed.Contains(key)) return;
            string path = MojangApi.SkinCachePath(key);
            if (File.Exists(path))
            {
                Bitmap bmp = LoadSkinBitmap(path);
                if (bmp != null) { _friendSkins[key] = bmp; return; }
                try { File.Delete(path); } catch { }
            }
            _friendSkinPending.Add(key);
            FetchSingleFriendSkinAsync(key);
        }

        private async void FetchSingleFriendSkinAsync(string key)
        {
            await FetchFriendSkinOnceAsync(key, false);
            PostToUi(delegate { if (_friendList != null) _friendList.Invalidate(); Invalidate(); });
        }

        /// <summary>Скачивает скин одного друга. Возвращает true, если скин доступен и загружен в память.</summary>
        private async Task<bool> FetchFriendSkinOnceAsync(string key, bool force)
        {
            try
            {
                if (force)
                {
                    try { string p = MojangApi.SkinCachePath(key); if (File.Exists(p)) File.Delete(p); } catch { }
                }
                bool ok = await MojangApi.EnsureSkinAsync(key, CancellationToken.None);
                _friendSkinPending.Remove(key);
                if (ok)
                {
                    Bitmap bmp = LoadSkinBitmap(MojangApi.SkinCachePath(key));
                    if (bmp != null)
                    {
                        _friendSkins[key] = bmp;
                        _friendSkinFailed.Remove(key);
                        return true;
                    }
                }
            }
            catch
            {
                _friendSkinPending.Remove(key);
            }
            if (!force) _friendSkinFailed.Add(key);
            return false;
        }

        private async void RefreshAllFriends()
        {
            if (_friendBusy || _friendRefreshBusy) return;
            List<string> todo = new List<string>();
            for (int i = 0; i < _friends.Count; i++)
            {
                string uuid = _friends[i].Uuid;
                if (string.IsNullOrEmpty(uuid)) continue;
                string key = uuid.ToLowerInvariant();
                if (_friendSkinPending.Contains(key) || todo.Contains(key)) continue;
                todo.Add(key);
                _friendSkinFailed.Remove(key);
                _friendSkinPending.Add(key);
            }
            if (todo.Count == 0)
            {
                if (_friends.Count == 0) Flash("Список друзей пуст", "Сначала добавьте хотя бы одного друга", false);
                else Flash("Нет друзей с подтверждённым ником", "Для офлайн-ников скин недоступен", false);
                return;
            }
            _friendRefreshBusy = true;
            SyncFriendButtons();
            Invalidate();
            int okCount = 0, failCount = 0;
            for (int i = 0; i < todo.Count; i++)
            {
                if (IsDisposed || Disposing) return;
                bool ok = await FetchFriendSkinOnceAsync(todo[i], true);
                if (ok) okCount++; else failCount++;
                if (_friendList != null) _friendList.Invalidate();
                Invalidate();
            }
            _friendRefreshBusy = false;
            LogStore.Add("Обновление скинов друзей: успешно " + okCount + ", ошибок " + failCount + ".");
            SyncFriendButtons();
            if (failCount == 0) Flash("Скины обновлены", "Загружено: " + okCount, false);
            else if (okCount == 0) Flash("Не удалось обновить скины", "Mojang не вернул данные — попробуйте позже", true);
            else Flash("Скины обновлены частично", "Загружено: " + okCount + "  •  не удалось: " + failCount, false);
            Invalidate();
        }

        // ================== Отрисовка ==================
        private void PaintFriendsPage(Graphics g)
        {
            Theme t = T;
            Ui.Text(g, "Друзья", Ui.Semi(27f), t.Text, 244, 22, 500, 40);
            Ui.Text(g, "Список друзей и их скины — ники проверяются через официальный API Mojang", Ui.F(12.5f), t.Text2, 246, 63, 780, 20);
            Ui.TextR(g, "Проверка ников: Mojang API", Ui.F(11f), t.TextMuted, 880, 110, 272, 34);

            PaintCard(g, CardFriends);
            Ui.Text(g, "Список друзей", Ui.Semi(15.5f), t.Text, 262, 168, 240, 22);
            int n = _friends.Count, verified = 0;
            for (int i = 0; i < n; i++) if (!string.IsNullOrEmpty(_friends[i].Uuid)) verified++;
            string info = n == 0 ? "пусто" : (n + " " + Plural(n, "друг", "друга", "друзей") + (verified > 0 ? "  •  с лицензией: " + verified : ""));
            Ui.TextR(g, info, Ui.F(11.5f), t.TextMuted, 700, 169, 434, 20);
            PaintDivider(g, 262, 1134, 198);
        }
    }
}
