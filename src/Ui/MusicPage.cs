using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;
using ZebroY.Core;

namespace ZebroY.Ui
{
    /// <summary>Прокручиваемый список треков плейлиста с обложками и кнопкой удаления.</summary>
    public class TrackListView : Widget
    {
        public List<MusicTrack> Source = new List<MusicTrack>();
        public List<MusicTrack> View = new List<MusicTrack>();
        public string SelectedPath = "";
        public string PlayingPath = "";
        public bool Playing;
        public Action<MusicTrack> OnPlay;
        public Action<MusicTrack> OnRemove;
        public string EmptyTitle = "Плейлист пока пуст";
        public string EmptyHint = "Нажмите «Добавить треки» или «Добавить папку» — MP3, WAV, WMA, M4A, AAC";
        public float RowH = 58f;
        private float _scroll, _scrollTarget;
        private int _hover = -1;
        private int _hoverRemove = -1;
        private bool _dragBar;
        private float _dragStartY, _dragStartScroll;
        private const float BarW = 6f;
        private readonly Dictionary<string, Bitmap> _covers = new Dictionary<string, Bitmap>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _coverFailed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public override Cursor Cursor { get { return Cursors.Hand; } }

        private float RowsW { get { return Bounds.Width - 16f; } }
        private float ContentH { get { return View.Count * RowH; } }
        private float MaxScroll { get { return Math.Max(0f, ContentH - Bounds.Height); } }

        /// <summary>Задаёт исходный список и фильтр по подстроке (название, исполнитель, альбом, имя файла).</summary>
        public void SetSource(List<MusicTrack> source, string query)
        {
            Source = source ?? new List<MusicTrack>();
            View = new List<MusicTrack>();
            string q = (query ?? "").Trim();
            for (int i = 0; i < Source.Count; i++)
            {
                MusicTrack t = Source[i];
                if (q.Length == 0 || Matches(t, q)) View.Add(t);
            }
            if (_scrollTarget > MaxScroll) _scrollTarget = MaxScroll;
            if (_scroll > MaxScroll) _scroll = MaxScroll;
            _hover = -1; _hoverRemove = -1;
        }

        private static bool Matches(MusicTrack t, string q)
        {
            if (t == null) return false;
            if (!string.IsNullOrEmpty(t.Title) && t.Title.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            if (!string.IsNullOrEmpty(t.Artist) && t.Artist.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            if (!string.IsNullOrEmpty(t.Album) && t.Album.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            string fn = Path.GetFileName(t.Path ?? "");
            return fn.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        public void EnsureVisible(string path, bool center)
        {
            if (string.IsNullOrEmpty(path)) return;
            for (int i = 0; i < View.Count; i++)
            {
                if (!string.Equals(View[i].Path, path, StringComparison.OrdinalIgnoreCase)) continue;
                float top = i * RowH, bottom = top + RowH;
                if (center) _scrollTarget = Math.Max(0f, Math.Min(MaxScroll, top - (Bounds.Height - RowH) / 2f));
                else
                {
                    if (top < _scrollTarget) _scrollTarget = top;
                    else if (bottom > _scrollTarget + Bounds.Height) _scrollTarget = bottom - Bounds.Height;
                    _scrollTarget = Math.Max(0f, Math.Min(MaxScroll, _scrollTarget));
                }
                return;
            }
        }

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
            if (i < 0 || i >= View.Count) return -1;
            return i;
        }

        private RectangleF RowRect(int i)
        {
            float ry = Bounds.Y + i * RowH - _scroll;
            return new RectangleF(Bounds.X, ry + 2f, RowsW, RowH - 4f);
        }

        private RectangleF RemoveRect(int i)
        {
            RectangleF rr = RowRect(i);
            return new RectangleF(rr.Right - 34f, rr.Y + (rr.Height - 26f) / 2f, 26f, 26f);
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
            _hover = RowAt(p);
            _hoverRemove = (_hover >= 0 && RemoveRect(_hover).Contains(p)) ? _hover : -1;
        }

        public override void Leave() { _hover = -1; _hoverRemove = -1; _dragBar = false; Hover = false; }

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
            if (i >= 0 && i < View.Count)
            {
                MusicTrack t = View[i];
                if (RemoveRect(i).Contains(p))
                {
                    if (OnRemove != null) OnRemove(t);
                    return;
                }
                if (OnPlay != null) OnPlay(t);
            }
        }

        public override void MouseUp(PointF p) { _dragBar = false; }

        public override void MouseWheel(int delta)
        {
            if (MaxScroll <= 0) return;
            _scrollTarget = Math.Max(0f, Math.Min(MaxScroll, _scrollTarget - delta / 120f * RowH * 1.5f));
        }

        private Bitmap CoverFor(MusicTrack t)
        {
            if (t == null || string.IsNullOrEmpty(t.CoverPath)) return null;
            Bitmap bmp;
            if (_covers.TryGetValue(t.CoverPath, out bmp)) return bmp;
            if (_coverFailed.Contains(t.CoverPath)) return null;
            bmp = Images.LoadFile(t.CoverPath, 128);
            if (bmp != null) _covers[t.CoverPath] = bmp; else _coverFailed.Add(t.CoverPath);
            return bmp;
        }

        public override void Paint(Graphics g, Theme t)
        {
            if (!Visible) return;
            GraphicsState st = g.Save();
            using (GraphicsPath cp = Ui.Round(Ui.Inflate(Bounds, 4f), 14f)) g.SetClip(cp, CombineMode.Intersect);
            if (View.Count == 0)
            {
                bool filtered = Source.Count > 0;
                float cy = Bounds.Y + Bounds.Height / 2f;
                float cx = Bounds.X + RowsW / 2f;
                if (filtered)
                {
                    Ui.FillRound(g, Color.FromArgb(20, 255, 255, 255), new RectangleF(cx - 28f, cy - 66f, 56f, 56f), 18f);
                    Ui.Icon(g, "\uE721", 22f, t.TextMuted, cx, cy - 38f);
                    Ui.TextC(g, "Ничего не найдено", Ui.Semi(14.5f), t.Text2, Bounds.X, cy + 2f, RowsW, 22f);
                    Ui.TextC(g, "Попробуйте изменить запрос", Ui.F(11.5f), t.TextMuted, Bounds.X + 20f, cy + 26f, RowsW - 40f, 18f);
                }
                else
                {
                    Ui.FillRound(g, Color.FromArgb(20, 255, 255, 255), new RectangleF(cx - 31f, cy - 84f, 62f, 62f), 18f);
                    Ui.DrawRound(g, Color.FromArgb(30, 255, 255, 255), new RectangleF(cx - 31f, cy - 84f, 62f, 62f), 18f, 1f);
                    Ui.Icon(g, "\uE8D6", 26f, t.TextMuted, cx, cy - 53f);
                    Ui.TextC(g, EmptyTitle, Ui.Semi(14.5f), t.Text2, Bounds.X, cy - 10f, RowsW, 24f);
                    Ui.TextC(g, EmptyHint, Ui.F(11.5f), t.TextMuted, Bounds.X + 20f, cy + 16f, RowsW - 40f, 18f);
                    Ui.TextC(g, "Плейлист, громкость и текущий трек сохраняются между запусками", Ui.F(10.8f), t.TextMuted, Bounds.X, cy + 36f, RowsW, 18f);
                }
            }
            else
            {
                int first = Math.Max(0, (int)(_scroll / RowH) - 1);
                int last = Math.Min(View.Count - 1, (int)((_scroll + Bounds.Height) / RowH) + 1);
                double time = DateTime.UtcNow.Ticks / 10000000.0;
                for (int i = first; i <= last; i++)
                {
                    MusicTrack tr = View[i];
                    RectangleF rr = RowRect(i);
                    bool sel = string.Equals(tr.Path, SelectedPath, StringComparison.OrdinalIgnoreCase);
                    bool isPlaying = sel && Playing;
                    bool hov = i == _hover;
                    if (sel)
                    {
                        Ui.FillRound(g, t.Selection(34), rr, 12f);
                        Ui.DrawRound(g, t.A(t.Accent, 125), rr, 12f, 1.1f);
                        Ui.FillRound(g, t.Accent, new RectangleF(rr.X + 0.5f, rr.Y + 11f, 3f, rr.Height - 22f), 1.5f);
                    }
                    else if (hov) Ui.FillRound(g, t.Hover, rr, 12f);

                    // обложка
                    RectangleF cr = new RectangleF(rr.X + 12f, rr.Y + (rr.Height - 42f) / 2f, 42f, 42f);
                    Bitmap cov = CoverFor(tr);
                    if (cov != null) Images.DrawCover(g, cov, cr, 10f);
                    else
                    {
                        Ui.FillRound(g, sel ? t.A(t.Accent, 30) : Color.FromArgb(22, 255, 255, 255), cr, 10f);
                        Ui.DrawRound(g, Color.FromArgb(26, 255, 255, 255), cr, 10f, 1f);
                        Ui.Icon(g, "\uE8D6", 17f, sel ? Ui.Mix(t.Accent, Color.White, 0.3f) : t.TextMuted, cr.X + 21f, cr.Y + 21f);
                    }
                    if (isPlaying)
                    {
                        // мини-эквалайзер поверх обложки
                        RectangleF badge = new RectangleF(cr.X + 23f, cr.Y + 25f, 17f, 15f);
                        Ui.FillRound(g, Color.FromArgb(205, 10, 12, 16), badge, 5f);
                        for (int b = 0; b < 3; b++)
                        {
                            double ph = time * (3.2 + b * 0.7) + b * 1.3;
                            float bh = 3f + 6.5f * (float)(0.5 + 0.5 * Math.Sin(ph));
                            Ui.FillRound(g, Ui.Mix(t.Accent, Color.White, 0.35f), new RectangleF(badge.X + 3.2f + b * 4.2f, badge.Bottom - 3f - bh, 2.6f, bh), 1.3f);
                        }
                    }
                    else if (sel)
                    {
                        // отметка текущего трека
                        RectangleF badge = new RectangleF(cr.X + 25f, cr.Y + 27f, 14f, 14f);
                        Ui.FillRound(g, Color.FromArgb(210, 10, 12, 16), badge, 7f);
                        Ui.Icon(g, "\uE768", 7f, t.Accent, badge.X + 7f, badge.Y + 7f);
                    }

                    bool missing = !File.Exists(tr.Path);
                    float rightW = 104f;
                    float titleW = rr.Width - 66f - rightW;
                    Color titleC = missing ? t.TextMuted : (sel ? Ui.Mix(t.Accent, Color.White, 0.45f) : t.Text);
                    Ui.Text(g, tr.DisplayTitle, Ui.Semi(13.5f), titleC, rr.X + 64f, rr.Y + 7f, titleW, 21f);
                    string sub = missing ? "Файл не найден  •  " + tr.Path : tr.DisplaySub;
                    Ui.Text(g, sub, Ui.F(11f), sel ? t.Text2 : t.TextMuted, rr.X + 64f, rr.Y + 28f, titleW, 16f);

                    // длительность
                    int dur = tr.DurationSec;
                    string ds = dur > 0 ? MusicMeta.FormatDuration(dur) : "";
                    Ui.TextR(g, ds, Ui.F(11.5f), t.TextMuted, rr.Right - 40f - 50f, rr.Y + 7f, 48f, 18f);

                    // кнопка удаления (по наведению или у выбранного трека)
                    RectangleF xr = RemoveRect(i);
                    if (hov || sel)
                    {
                        bool xh = _hoverRemove == i;
                        if (xh) Ui.FillRound(g, t.A(t.Danger, 40), xr, 8f);
                        Ui.Icon(g, "\uE711", 9.5f, xh ? Ui.Lighten(t.Danger, 0.15f) : t.TextMuted, xr.X + xr.Width / 2f, xr.Y + xr.Height / 2f);
                    }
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
        private static readonly RectangleF CardMusicList = Ui.R(244, 156, 560, 472);
        private static readonly RectangleF CardMusicNow = Ui.R(820, 156, 324, 472);
        private static readonly RectangleF MusicCoverRect = Ui.R(892, 186, 180, 180);

        private MusicState _musicState;
        private readonly List<MusicTrack> _musicTracks = new List<MusicTrack>();
        private MusicPlayer _player;
        private TrackListView _trackList;
        private TextInput _musicSearch;
        private Btn _btnMusicAdd, _btnMusicFolder, _btnMusicClear;
        private Btn _btnMusicPlay, _btnMusicPrev, _btnMusicNext, _btnMusicShuffle, _btnMusicRepeat;
        private Btn _miniPrev, _miniNext, _miniPlay;
        private HotZone _musicZone;
        private SliderWidget _musicSeek, _musicVolume;
        private bool _musicBuilt;
        private bool _musicDirty;
        private DateTime _musicDirtyAt;
        private readonly Random _musicRng = new Random();
        private string _nowCoverKey = "";
        private Bitmap _nowCoverBmp;

        // ================== Инициализация ==================
        private void InitMusic()
        {
            _musicState = MusicState.Load();
            _musicTracks.Clear();
            for (int i = 0; i < _musicState.Tracks.Count; i++)
            {
                MusicTrack t = new MusicTrack();
                t.Path = _musicState.Tracks[i];
                int dur;
                if (_musicState.Durations.TryGetValue(t.Path, out dur)) t.DurationSec = dur;
                _musicTracks.Add(t);
            }
            if (_musicTracks.Count == 0) _musicState.Index = -1;
            else if (_musicState.Index < 0 || _musicState.Index >= _musicTracks.Count) _musicState.Index = 0;
            if (_musicTracks.Count > 0) LoadMusicMetaAsync(_musicTracks);
            UpdateMiniPlayerWidgets();
        }

        /// <summary>Фоновое чтение тегов и обложек; интерфейс обновляется по завершении.</summary>
        private void LoadMusicMetaAsync(List<MusicTrack> tracks)
        {
            if (tracks == null || tracks.Count == 0) return;
            List<MusicTrack> snapshot = new List<MusicTrack>(tracks);
            Task.Run(delegate
            {
                try
                {
                    for (int i = 0; i < snapshot.Count; i++)
                    {
                        MusicTrack t = snapshot[i];
                        try
                        {
                            MusicTrack full = MusicMeta.Read(t.Path);
                            if (!string.IsNullOrEmpty(full.Title)) t.Title = full.Title;
                            if (!string.IsNullOrEmpty(full.Artist)) t.Artist = full.Artist;
                            if (!string.IsNullOrEmpty(full.Album)) t.Album = full.Album;
                            if (!string.IsNullOrEmpty(full.CoverPath)) t.CoverPath = full.CoverPath;
                            if (full.DurationSec > 0) t.DurationSec = full.DurationSec;
                        }
                        catch { }
                    }
                }
                catch { }
                PostToUi(delegate { OnMusicMetaUpdated(); });
            });
        }

        private void PostToUi(Action a)
        {
            try
            {
                if (a == null || IsDisposed || Disposing || !IsHandleCreated) return;
                if (InvokeRequired) BeginInvoke(a); else a();
            }
            catch { }
        }

        private void OnMusicMetaUpdated()
        {
            FilterMusic();
            SyncMusicUi();
            Invalidate();
        }

        private MusicTrack CurrentMusicTrack()
        {
            if (_musicState == null) return null;
            int idx = _musicState.Index;
            if (idx < 0 || idx >= _musicTracks.Count) return null;
            return _musicTracks[idx];
        }

        private void EnsureMusicPlayer()
        {
            if (_player != null) return;
            _player = new MusicPlayer();
            _player.Volume = _musicState.Volume;
            _player.Changed += delegate { OnMusicPlayerChanged(); };
            _player.Ended += delegate { OnMusicEnded(); };
            _player.Failed += delegate(string msg) { OnMusicFailed(msg); };
        }

        // ================== Построение страницы ==================
        private void BuildMusicPage(List<Widget> list)
        {
            _musicBuilt = true;

            _btnMusicAdd = new Btn();
            _btnMusicAdd.Kind = BtnKind.Primary; _btnMusicAdd.Pill = true; _btnMusicAdd.Text = "Добавить треки"; _btnMusicAdd.FontPx = 12.5f;
            _btnMusicAdd.IconKind = BtnIconKind.Glyph; _btnMusicAdd.Glyph = "\uE710"; _btnMusicAdd.GlyphSize = 12f;
            _btnMusicAdd.Bounds = Ui.R(244, 110, 164, 34);
            _btnMusicAdd.OnClick = delegate { AddMusicFiles(); };
            list.Add(_btnMusicAdd);

            _btnMusicFolder = new Btn();
            _btnMusicFolder.Kind = BtnKind.Secondary; _btnMusicFolder.Pill = true; _btnMusicFolder.Text = "Добавить папку"; _btnMusicFolder.FontPx = 12.5f;
            _btnMusicFolder.IconKind = BtnIconKind.Glyph; _btnMusicFolder.Glyph = "\uE8B7"; _btnMusicFolder.GlyphSize = 12.5f;
            _btnMusicFolder.Bounds = Ui.R(416, 110, 164, 34);
            _btnMusicFolder.OnClick = delegate { AddMusicFolder(); };
            list.Add(_btnMusicFolder);

            _btnMusicClear = new Btn();
            _btnMusicClear.Kind = BtnKind.Secondary; _btnMusicClear.Pill = true; _btnMusicClear.Text = "Очистить"; _btnMusicClear.FontPx = 12f;
            _btnMusicClear.IconKind = BtnIconKind.Glyph; _btnMusicClear.Glyph = "\uE74D"; _btnMusicClear.GlyphSize = 11.5f;
            _btnMusicClear.Bounds = Ui.R(588, 110, 112, 34);
            _btnMusicClear.OnClick = delegate { ClearMusicPlaylist(); };
            list.Add(_btnMusicClear);

            _musicSearch = new TextInput();
            _musicSearch.Placeholder = "Поиск в плейлисте…";
            _musicSearch.Glyph = "search";
            _musicSearch.IconSize = 13f;
            _musicSearch.FontPx = 12.5f;
            _musicSearch.PadLeft = 12f;
            _musicSearch.Bounds = Ui.R(888, 110, 264, 34);
            _musicSearch.OnChange = delegate(string s) { FilterMusic(); };
            list.Add(_musicSearch);

            _trackList = new TrackListView();
            _trackList.Bounds = Ui.R(252, 202, 544, 418);
            _trackList.OnPlay = delegate(MusicTrack t) { PlayMusicTrack(t); };
            _trackList.OnRemove = delegate(MusicTrack t) { RemoveMusicTrack(t); };
            list.Add(_trackList);

            _musicSeek = new SliderWidget();
            _musicSeek.Bounds = Ui.R(840, 416, 284, 30);
            _musicSeek.Min = 0; _musicSeek.Max = 100; _musicSeek.Step = 0.1; _musicSeek.Value = 0;
            _musicSeek.OnChange = delegate(double v) { OnMusicSeek(v); };
            list.Add(_musicSeek);

            _btnMusicPrev = new Btn();
            _btnMusicPrev.Kind = BtnKind.Icon; _btnMusicPrev.IconKind = BtnIconKind.Glyph; _btnMusicPrev.Glyph = "\uE892"; _btnMusicPrev.GlyphSize = 15f;
            _btnMusicPrev.Bounds = Ui.R(899, 478, 38, 38);
            _btnMusicPrev.OnClick = delegate { OnMusicPrev(); };
            list.Add(_btnMusicPrev);

            _btnMusicPlay = new Btn();
            _btnMusicPlay.Kind = BtnKind.Primary; _btnMusicPlay.Pill = true; _btnMusicPlay.IconKind = BtnIconKind.Glyph; _btnMusicPlay.Glyph = "\uE768"; _btnMusicPlay.GlyphSize = 17f;
            _btnMusicPlay.Bounds = Ui.R(954, 470, 54, 54);
            _btnMusicPlay.OnClick = delegate { OnMusicPlayClick(); };
            list.Add(_btnMusicPlay);

            _btnMusicNext = new Btn();
            _btnMusicNext.Kind = BtnKind.Icon; _btnMusicNext.IconKind = BtnIconKind.Glyph; _btnMusicNext.Glyph = "\uE893"; _btnMusicNext.GlyphSize = 15f;
            _btnMusicNext.Bounds = Ui.R(1025, 478, 38, 38);
            _btnMusicNext.OnClick = delegate { OnMusicNext(); };
            list.Add(_btnMusicNext);

            _btnMusicShuffle = new Btn();
            _btnMusicShuffle.Kind = BtnKind.Icon; _btnMusicShuffle.IconKind = BtnIconKind.Glyph; _btnMusicShuffle.Glyph = "\uE8EE"; _btnMusicShuffle.GlyphSize = 13.5f;
            _btnMusicShuffle.Bounds = Ui.R(846, 481, 32, 32);
            _btnMusicShuffle.OnClick = delegate { OnMusicShuffleClick(); };
            list.Add(_btnMusicShuffle);

            _btnMusicRepeat = new Btn();
            _btnMusicRepeat.Kind = BtnKind.Icon; _btnMusicRepeat.IconKind = BtnIconKind.Glyph; _btnMusicRepeat.Glyph = "\uE8EE"; _btnMusicRepeat.GlyphSize = 13.5f;
            _btnMusicRepeat.Bounds = Ui.R(1086, 481, 32, 32);
            _btnMusicRepeat.OnClick = delegate { OnMusicRepeatClick(); };
            list.Add(_btnMusicRepeat);

            _musicVolume = new SliderWidget();
            _musicVolume.Bounds = Ui.R(870, 553, 218, 28);
            _musicVolume.Min = 0; _musicVolume.Max = 1; _musicVolume.Step = 0.01; _musicVolume.Value = _musicState.Volume;
            _musicVolume.OnChange = delegate(double v) { OnMusicVolume(v); };
            list.Add(_musicVolume);
        }

        // ================== Мини-плеер в сайдбаре ==================
        private void UpdateMiniPlayerWidgets()
        {
            if (_miniPlay == null) return;
            bool has = _musicTracks.Count > 0;
            bool playing = _player != null && _player.IsPlaying;
            _miniPlay.Enabled = has; _miniPlay.Glyph = playing ? "\uE769" : "\uE768";
            _miniPrev.Enabled = has; _miniNext.Enabled = has;
        }

        private Bitmap GetNowCover(MusicTrack t)
        {
            if (t == null) return null;
            string key = (t.Path ?? "") + "|" + (t.CoverPath ?? "");
            if (key != _nowCoverKey)
            {
                _nowCoverKey = key;
                _nowCoverBmp = null;
                if (!string.IsNullOrEmpty(t.CoverPath)) _nowCoverBmp = Images.LoadFile(t.CoverPath, 360);
            }
            return _nowCoverBmp;
        }

        private void PaintMiniPlayer(Graphics g, Theme t)
        {
            RectangleF card = Ui.R(14, 432, 196, 168);
            Ui.FillRound(g, Color.FromArgb(18, 255, 255, 255), card, 14f);
            Ui.DrawRound(g, Color.FromArgb(26, 255, 255, 255), card, 14f, 1f);
            Color lbl = CurrentMusicTrack() != null && _player != null && _player.IsPlaying ? t.Accent : t.TextMuted;
            Ui.TextSpaced(g, "СЕЙЧАС ИГРАЕТ", Ui.Semi(8f), lbl, 26f, 441f, 1.4f, StringAlignment.Near);

            MusicTrack cur = CurrentMusicTrack();
            RectangleF cover = Ui.R(89, 454, 46, 46);
            if (cur != null)
            {
                Bitmap bmp = GetNowCover(cur);
                if (bmp != null) Images.DrawCover(g, bmp, cover, 10f);
                else
                {
                    Ui.FillRound(g, t.A(t.Accent, 26), cover, 10f);
                    Ui.DrawRound(g, t.A(t.Accent, 60), cover, 10f, 1f);
                    Ui.Icon(g, "\uE8D6", 18f, Ui.Mix(t.Accent, Color.White, 0.3f), cover.X + 23f, cover.Y + 23f);
                }
                Ui.TextC(g, cur.DisplayTitle, Ui.Semi(12.5f), t.Text, 16f, 503f, 192f, 18f);
                Ui.TextC(g, cur.DisplaySub, Ui.F(10f), t.TextMuted, 16f, 519f, 192f, 15f);
            }
            else
            {
                Ui.FillRound(g, Color.FromArgb(22, 255, 255, 255), cover, 10f);
                Ui.Icon(g, "\uE8D6", 18f, t.TextMuted, cover.X + 23f, cover.Y + 23f);
                Ui.TextC(g, "Плейлист пуст", Ui.Semi(12.5f), t.Text2, 16f, 503f, 192f, 18f);
                Ui.TextC(g, "Добавьте свою музыку", Ui.F(10f), t.TextMuted, 16f, 519f, 192f, 15f);
            }

            // прогресс текущего трека
            RectangleF track = Ui.R(26, 543, 172, 4);
            Ui.FillRound(g, Color.FromArgb(28, 255, 255, 255), track, 2f);
            if (cur != null)
            {
                double dur = cur.DurationSec, pos = 0;
                if (_player != null && _player.CurrentPath == cur.Path)
                {
                    if (_player.DurationSec > 0) dur = _player.DurationSec;
                    pos = _player.PositionSec;
                }
                if (dur > 0)
                {
                    float f = (float)Math.Max(0.0, Math.Min(1.0, pos / dur));
                    if (f > 0.004f)
                    {
                        RectangleF fill = new RectangleF(track.X, track.Y, Math.Max(3f, track.Width * f), track.Height);
                        using (LinearGradientBrush b = new LinearGradientBrush(track, t.Accent, t.Accent2, 0f)) Ui.FillRound(g, b, fill, 2f);
                    }
                }
            }
        }

        /// <summary>Блок сайдбара вместо мини-плеера (настройка «Часы вместо плеера»): время, дата и выбранная версия.</summary>
        private void PaintSidebarClock(Graphics g, Theme t)
        {
            RectangleF card = Ui.R(14, 432, 196, 168);
            Ui.FillRound(g, Color.FromArgb(18, 255, 255, 255), card, 14f);
            Ui.DrawRound(g, Color.FromArgb(26, 255, 255, 255), card, 14f, 1f);
            DateTime now = DateTime.Now;
            Ui.TextSpaced(g, "СЕЙЧАС", Ui.Semi(8f), t.TextMuted, 26f, 441f, 1.4f, StringAlignment.Near);
            Ui.Glow(g, 112f, 500f, 100f, t.Accent, 30);
            Ui.TextC(g, now.ToString("HH:mm"), Ui.Semi(38f), t.Text, 14f, 460f, 196f, 52f);
            string[] months = { "января", "февраля", "марта", "апреля", "мая", "июня", "июля", "августа", "сентября", "октября", "ноября", "декабря" };
            string[] days = { "воскресенье", "понедельник", "вторник", "среда", "четверг", "пятница", "суббота" };
            string date = now.Day + " " + months[now.Month - 1] + ", " + days[(int)now.DayOfWeek];
            Ui.TextC(g, date, Ui.F(11f), t.Text2, 14f, 512f, 196f, 17f);
            using (Pen p = new Pen(t.Divider, 1f)) g.DrawLine(p, 30f, 541f, 194f, 541f);
            string ver = _s.SelectedVersion ?? "";
            string label;
            if (string.IsNullOrEmpty(ver)) label = "Версия не выбрана";
            else label = "Minecraft " + ver + (_s.FabricEnabled ? " • Fabric" : "");
            RectangleF pill = Ui.R(28, 555, 168, 28);
            Ui.FillRound(g, t.A(t.Accent, 22), pill, 14f);
            Ui.DrawRound(g, t.A(t.Accent, 56), pill, 14f, 1f);
            Ui.Icon(g, "\uE823", 8.5f, t.Accent, pill.X + 17f, pill.Y + 14f);
            Ui.Text(g, label, Ui.F(10.2f), Ui.Mix(t.Accent, Color.White, 0.25f), pill.X + 29f, pill.Y, 132f, 28f);
        }

        // ================== Синхронизация ==================
        private void SyncMusicPage()
        {
            if (!_musicBuilt || _trackList == null) return;
            FilterMusic();
            SyncMusicUi();
        }

        private void FilterMusic()
        {
            if (_trackList == null) return;
            string q = _musicSearch != null ? (_musicSearch.Text ?? "") : "";
            _trackList.SetSource(_musicTracks, q);
            _trackList.SelectedPath = CurrentMusicTrack() != null ? CurrentMusicTrack().Path : "";
            _trackList.PlayingPath = (_player != null && _player.IsPlaying) ? _player.CurrentPath : "";
            _trackList.Playing = _player != null && _player.IsPlaying;
            Invalidate();
        }

        private void SyncMusicUi()
        {
            MusicTrack cur = CurrentMusicTrack();
            bool playing = _player != null && _player.IsPlaying;
            bool has = _musicTracks.Count > 0;
            if (_btnMusicPlay != null)
            {
                _btnMusicPlay.Enabled = has;
                _btnMusicPlay.Glyph = playing ? "\uE769" : "\uE768";
                _btnMusicPrev.Enabled = has; _btnMusicNext.Enabled = has;
                _btnMusicShuffle.Selected = _musicState.Shuffle;
                _musicState.Repeat = string.IsNullOrEmpty(_musicState.Repeat) ? "all" : _musicState.Repeat;
                _btnMusicRepeat.Selected = _musicState.Repeat != "off";
                _btnMusicRepeat.Glyph = _musicState.Repeat == "one" ? "\uE8ED" : "\uE8EE";
            }
            if (_musicVolume != null && Math.Abs(_musicVolume.Value - _musicState.Volume) > 0.002) _musicVolume.SetValueSilent(_musicState.Volume);
            if (_musicSeek != null)
            {
                bool match = cur != null && _player != null && _player.CurrentPath == cur.Path;
                double dur = 0;
                if (match && _player.DurationSec > 0) dur = _player.DurationSec;
                else if (match && cur.DurationSec > 0) dur = cur.DurationSec;
                if (dur > 0.2)
                {
                    if (Math.Abs(_musicSeek.Max - dur) > 0.01) { _musicSeek.Max = dur; _musicSeek.Step = 0.1; }
                    _musicSeek.Enabled = match;
                    if (!_musicSeek.IsDragging)
                    {
                        double pos = match ? _player.PositionSec : 0;
                        if (Math.Abs(_musicSeek.Value - pos) > 0.05) _musicSeek.SetValueSilent(Math.Min(dur, pos));
                    }
                }
                else
                {
                    _musicSeek.Enabled = false;
                    if (!_musicSeek.IsDragging) _musicSeek.SetValueSilent(0);
                }
            }
            if (_trackList != null)
            {
                _trackList.SelectedPath = cur != null ? cur.Path : "";
                _trackList.PlayingPath = (_player != null && _player.IsPlaying) ? _player.CurrentPath : "";
                _trackList.Playing = _player != null && _player.IsPlaying;
            }
            UpdateMiniPlayerWidgets();
            Invalidate();
        }

        private void OnMusicPlayerChanged()
        {
            // длительность стала известна — запоминаем для списка
            MusicTrack cur = CurrentMusicTrack();
            if (cur != null && _player != null && _player.CurrentPath == cur.Path && _player.IsReady && _player.DurationSec > 0.2)
            {
                int dur = (int)Math.Round(_player.DurationSec);
                if (cur.DurationSec != dur)
                {
                    cur.DurationSec = dur;
                    _musicState.Durations[cur.Path] = dur;
                    SaveMusicSoon();
                }
            }
            SyncMusicUi();
        }

        private void UpdateMusicProgress()
        {
            if (_player == null) return;
            MusicTrack cur = CurrentMusicTrack();
            if (cur == null || _player.CurrentPath != cur.Path) return;
            if (_musicSeek != null && _musicSeek.Enabled && !_musicSeek.IsDragging && _player.DurationSec > 0.2)
            {
                double pos = Math.Min(_player.DurationSec, _player.PositionSec);
                if (Math.Abs(_musicSeek.Value - pos) > 0.04) _musicSeek.SetValueSilent(pos);
            }
        }

        // ================== Управление воспроизведением ==================
        private void PlayMusicTrack(MusicTrack t)
        {
            int idx = _musicTracks.IndexOf(t);
            if (idx >= 0) PlayMusicIndex(idx, true);
        }

        private bool PlayMusicIndex(int idx, bool autoPlay)
        {
            if (idx < 0 || idx >= _musicTracks.Count) return false;
            MusicTrack t = _musicTracks[idx];
            if (!File.Exists(t.Path))
            {
                Flash("Файл не найден", t.Path, true);
                return false;
            }
            EnsureMusicPlayer();
            _player.Volume = _musicState.Volume;
            _player.Open(t.Path, autoPlay);
            _musicState.Index = idx;
            SaveMusicSoon();
            SyncMusicUi();
            return true;
        }

        private void OnMusicPlayClick()
        {
            if (_musicTracks.Count == 0)
            {
                Flash("Плейлист пуст", "Добавьте треки или папку с музыкой", false);
                return;
            }
            MusicTrack cur = CurrentMusicTrack();
            if (cur == null) { PlayMusicIndex(0, true); return; }
            EnsureMusicPlayer();
            if (_player.CurrentPath == cur.Path)
            {
                if (!File.Exists(cur.Path)) { Flash("Файл не найден", cur.Path, true); return; }
                if (_player.IsPlaying) _player.Pause();
                else if (_player.DurationSec > 0 && _player.PositionSec >= _player.DurationSec - 0.6) PlayMusicIndex(_musicState.Index, true);
                else _player.Play();
            }
            else PlayMusicIndex(_musicState.Index, true);
        }

        private int NextMusicIndex(bool manual)
        {
            int n = _musicTracks.Count;
            if (n == 0) return -1;
            int cur = _musicState.Index;
            if (_musicState.Shuffle && n > 1)
            {
                int r = cur;
                for (int k = 0; k < 8 && r == cur; k++) r = _musicRng.Next(n);
                if (r == cur) r = (cur + 1) % n;
                return r;
            }
            if (cur < 0) return 0;
            int next = cur + 1;
            if (next >= n)
            {
                if (manual || _musicState.Repeat == "all") return 0;
                return -1;
            }
            return next;
        }

        private int PrevMusicIndex()
        {
            int n = _musicTracks.Count;
            if (n == 0) return -1;
            int cur = _musicState.Index;
            if (cur < 0) return 0;
            if (_musicState.Shuffle && n > 1)
            {
                int r = cur;
                for (int k = 0; k < 8 && r == cur; k++) r = _musicRng.Next(n);
                if (r == cur) r = (cur + n - 1) % n;
                return r;
            }
            return (cur + n - 1) % n;
        }

        private void OnMusicNext()
        {
            if (_musicTracks.Count == 0) return;
            int next = NextMusicIndex(true);
            if (next >= 0) PlayMusicIndex(next, true);
        }

        private void OnMusicPrev()
        {
            if (_musicTracks.Count == 0) return;
            MusicTrack cur = CurrentMusicTrack();
            if (cur != null && _player != null && _player.CurrentPath == cur.Path && _player.IsPlaying && _player.PositionSec > 3.0)
            {
                _player.Seek(0);
                return;
            }
            int prev = PrevMusicIndex();
            if (prev >= 0) PlayMusicIndex(prev, true);
        }

        private void OnMusicEnded()
        {
            if (_musicTracks.Count == 0) return;
            if (_musicState.Repeat == "one")
            {
                PlayMusicIndex(_musicState.Index, true);
                return;
            }
            int next = NextMusicIndex(false);
            if (next >= 0) PlayMusicIndex(next, true);
            else
            {
                if (_player != null) _player.Stop();
                SyncMusicUi();
                Flash("Плейлист завершён", "Включите повтор или выберите другой трек", false);
            }
        }

        private void OnMusicFailed(string msg)
        {
            MusicTrack cur = CurrentMusicTrack();
            string name = cur != null ? cur.DisplayTitle : "трек";
            LogStore.Add("Не удалось воспроизвести «" + name + "»: " + msg, LogKind.Warn);
            Flash("Не удалось воспроизвести трек", msg, true);
            SyncMusicUi();
        }

        private void OnMusicShuffleClick()
        {
            _musicState.Shuffle = !_musicState.Shuffle;
            _musicState.Save();
            SyncMusicUi();
            Flash(_musicState.Shuffle ? "Перемешивание включено" : "Перемешивание выключено", _musicState.Shuffle ? "Следующий трек выбирается случайно" : "Треки играют по порядку", false);
        }

        private void OnMusicRepeatClick()
        {
            string r = _musicState.Repeat;
            if (r == "all") r = "one";
            else if (r == "one") r = "off";
            else r = "all";
            _musicState.Repeat = r;
            _musicState.Save();
            SyncMusicUi();
            if (r == "all") Flash("Повтор: весь плейлист", "После последнего трека плейлист начнётся заново", false);
            else if (r == "one") Flash("Повтор: один трек", "Текущий трек будет повторяться", false);
            else Flash("Повтор выключен", "Воспроизведение остановится после последнего трека", false);
        }

        private void OnMusicSeek(double v)
        {
            MusicTrack cur = CurrentMusicTrack();
            if (cur == null || _player == null || _player.CurrentPath != cur.Path) return;
            if (_player.DurationSec > 0) _player.Seek(v);
        }

        private void OnMusicVolume(double v)
        {
            _musicState.Volume = Math.Max(0.0, Math.Min(1.0, v));
            if (_player != null) _player.Volume = _musicState.Volume;
            SaveMusicSoon();
            Invalidate();
        }

        // ================== Плейлист ==================
        private void AddMusicFiles()
        {
            using (OpenFileDialog dlg = new OpenFileDialog())
            {
                dlg.Title = "Добавить аудиофайлы в плейлист";
                dlg.Filter = MusicMeta.OpenFileFilter;
                dlg.Multiselect = true;
                if (dlg.ShowDialog(this) == DialogResult.OK) AddMusicPaths(dlg.FileNames);
            }
        }

        private void AddMusicFolder()
        {
            using (FolderBrowserDialog dlg = new FolderBrowserDialog())
            {
                dlg.Description = "Выберите папку с музыкой (включая вложенные папки)";
                dlg.ShowNewFolderButton = false;
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                List<string> files = new List<string>();
                Stack<string> stack = new Stack<string>();
                stack.Push(dlg.SelectedPath);
                while (stack.Count > 0)
                {
                    string dir = stack.Pop();
                    try
                    {
                        foreach (string f in Directory.GetFiles(dir))
                            if (MusicMeta.IsSupported(f)) files.Add(f);
                        foreach (string d in Directory.GetDirectories(dir)) stack.Push(d);
                    }
                    catch { }
                }
                files.Sort(StringComparer.OrdinalIgnoreCase);
                AddMusicPaths(files.ToArray());
            }
        }

        private void AddMusicPaths(string[] paths)
        {
            if (paths == null || paths.Length == 0) return;
            HashSet<string> existing = new HashSet<string>(_musicState.Tracks, StringComparer.OrdinalIgnoreCase);
            List<MusicTrack> added = new List<MusicTrack>();
            int skipped = 0;
            for (int i = 0; i < paths.Length; i++)
            {
                string p = paths[i];
                try { p = Path.GetFullPath(p); } catch { }
                if (!MusicMeta.IsSupported(p) || !File.Exists(p)) { skipped++; continue; }
                if (!existing.Add(p)) { skipped++; continue; }
                MusicTrack t = new MusicTrack();
                t.Path = p;
                _musicTracks.Add(t);
                _musicState.Tracks.Add(p);
                added.Add(t);
            }
            if (added.Count == 0)
            {
                Flash("Треки не добавлены", "Все выбранные файлы уже в плейлисте или не поддерживаются", false);
                return;
            }
            if (_musicState.Index < 0) _musicState.Index = 0;
            _musicState.Save();
            LogStore.Add("В плейлист добавлено треков: " + added.Count + ".");
            Flash("Плейлист пополнен", added.Count + " " + Plural(added.Count, "трек", "трека", "треков") + (skipped > 0 ? "  •  пропущено: " + skipped : ""), false);
            LoadMusicMetaAsync(added);
            FilterMusic();
            SyncMusicUi();
        }

        private void RemoveMusicTrack(MusicTrack t)
        {
            int idx = _musicTracks.IndexOf(t);
            if (idx < 0) return;
            bool wasCurrent = idx == _musicState.Index;
            bool wasPlaying = _player != null && _player.IsPlaying;
            _musicTracks.RemoveAt(idx);
            _musicState.Tracks.RemoveAt(idx);
            _musicState.Durations.Remove(t.Path);
            if (_musicTracks.Count == 0)
            {
                _musicState.Index = -1;
                if (_player != null) _player.CloseSource();
            }
            else if (wasCurrent)
            {
                _musicState.Index = Math.Min(idx, _musicTracks.Count - 1);
                if (_player != null) _player.CloseSource();
                if (wasPlaying)
                {
                    _musicState.Save();
                    PlayMusicIndex(_musicState.Index, true);
                    FilterMusic();
                    SyncMusicUi();
                    return;
                }
            }
            else if (idx < _musicState.Index) _musicState.Index--;
            _musicState.Save();
            FilterMusic();
            SyncMusicUi();
        }

        private void ClearMusicPlaylist()
        {
            if (_musicTracks.Count == 0)
            {
                Flash("Плейлист уже пуст", "Добавьте треки или папку с музыкой", false);
                return;
            }
            bool ok = MsgDialog.Show(this, "Очистить плейлист?", "Все треки будут убраны из плейлиста лаунчера. Сами аудиофайлы на диске останутся нетронутыми.", MsgKind.Question, true, "Очистить");
            if (!ok) return;
            if (_player != null) _player.CloseSource();
            _musicTracks.Clear();
            _musicState.Tracks.Clear();
            _musicState.Durations.Clear();
            _musicState.Index = -1;
            _musicState.Save();
            LogStore.Add("Плейлист очищен пользователем.");
            FilterMusic();
            SyncMusicUi();
            Flash("Плейлист очищен", "Файлы на диске не тронуты", false);
        }

        // ================== Сохранение ==================
        private void SaveMusicSoon()
        {
            _musicDirty = true;
            _musicDirtyAt = DateTime.UtcNow;
        }

        private void SaveMusicNow()
        {
            _musicDirty = false;
            if (_musicState != null) _musicState.Save();
        }

        // ================== Отрисовка страницы ==================
        private void PaintMusicPage(Graphics g)
        {
            Theme t = T;
            Ui.Text(g, "Музыка", Ui.Semi(27f), t.Text, 244, 22, 500, 40);
            Ui.Text(g, "Слушайте свои треки прямо в лаунчере — плейлист сохраняется автоматически", Ui.F(12.5f), t.Text2, 246, 63, 760, 20);

            // ---------- Карточка плейлиста ----------
            PaintCard(g, CardMusicList);
            Ui.Text(g, "Плейлист", Ui.Semi(15.5f), t.Text, 262, 168, 220, 22);
            int total = 0;
            for (int i = 0; i < _musicTracks.Count; i++)
            {
                if (_musicTracks[i].DurationSec > 0) total += _musicTracks[i].DurationSec;
                else total += 0; // неизвестная длительность появится после первого воспроизведения
            }
            int n = _musicTracks.Count;
            string info = n == 0 ? "пусто" : (n + " " + Plural(n, "трек", "трека", "треков") + (total > 0 ? "  •  " + MusicMeta.FormatDuration(total) : ""));
            Ui.TextR(g, info, Ui.F(11.5f), t.TextMuted, 520, 169, 266, 20);
            PaintDivider(g, 262, 786, 198);

            // ---------- Карточка «сейчас играет» ----------
            PaintCard(g, CardMusicNow);
            Ui.TextSpaced(g, "СЕЙЧАС ИГРАЕТ", Ui.Semi(8.5f), t.TextMuted, 842f, 167f, 1.5f, StringAlignment.Near);

            MusicTrack cur = CurrentMusicTrack();
            bool match = cur != null && _player != null && _player.CurrentPath == cur.Path;
            bool playing = _player != null && _player.IsPlaying;
            RectangleF cr = MusicCoverRect;
            if (cur != null)
            {
                Bitmap bmp = GetNowCover(cur);
                if (bmp != null)
                {
                    // лёгкое свечение и тень под обложкой
                    Ui.Shadow(g, cr, 18f, 12f, 90, 6f);
                    Images.DrawCover(g, bmp, cr, 18f);
                    Ui.DrawRound(g, Color.FromArgb(50, 255, 255, 255), cr, 18f, 1f);
                }
                else
                {
                    PaintMusicCoverPlaceholder(g, cr, t, cur);
                }
            }
            else
            {
                PaintMusicCoverPlaceholder(g, cr, t, null);
            }

            string title = cur != null ? cur.DisplayTitle : "Ничего не играет";
            string sub = cur != null ? cur.DisplaySub : "Добавьте треки в плейлист и нажмите Play";
            Ui.TextC(g, title, Ui.Semi(15.5f), cur != null ? t.Text : t.Text2, 836, 374, 292, 24);
            Ui.TextC(g, sub, Ui.F(11.5f), t.TextMuted, 836, 398, 292, 18);

            // время
            double dur = 0, pos = 0;
            if (cur != null)
            {
                if (match && _player.DurationSec > 0.2) dur = _player.DurationSec;
                else if (cur.DurationSec > 0) dur = cur.DurationSec;
                if (match) pos = Math.Min(dur > 0 ? dur : _player.PositionSec, _player.PositionSec);
            }
            Ui.Text(g, MusicMeta.FormatDuration(pos), Ui.F(11f), match ? t.Text2 : t.TextMuted, 842, 444, 80, 16);
            Ui.TextR(g, dur > 0 ? MusicMeta.FormatDuration(dur) : "--:--", Ui.F(11f), t.TextMuted, 1042, 444, 80, 16);

            // громкость
            Ui.Icon(g, _musicState.Volume <= 0.001 ? "\uE74F" : "\uE767", 14.5f, t.Text2, 852f, 567f);
            Ui.TextR(g, ((int)Math.Round(_musicState.Volume * 100)) + "%", Ui.F(11f), t.TextMuted, 1088, 553, 38, 28);

            // подсказка о текущем режиме
            string mode = "";
            if (_musicState.Shuffle) mode = "перемешивание";
            if (_musicState.Repeat == "one") mode = mode.Length > 0 ? mode + "  •  повтор одного" : "повтор одного трека";
            else if (_musicState.Repeat == "all") mode = mode.Length > 0 ? mode + "  •  повтор всего" : "повтор всего плейлиста";
            if (mode.Length > 0) Ui.TextC(g, mode, Ui.F(10.3f), t.TextMuted, 836, 604, 292, 14);
        }

        private void PaintMusicCoverPlaceholder(Graphics g, RectangleF cr, Theme t, MusicTrack cur)
        {
            Ui.FillRound(g, t.A(t.Accent, 20), cr, 18f);
            Ui.DrawRound(g, t.A(t.Accent, 54), cr, 18f, 1f);
            Ui.Glow(g, cr.X + cr.Width / 2f, cr.Y + cr.Height / 2f, 74f, t.Accent, 30);
            Ui.Icon(g, "\uE8D6", 44f, Ui.Mix(t.Accent, Color.White, 0.3f), cr.X + cr.Width / 2f, cr.Y + cr.Height / 2f - 4f);
            if (cur != null) Ui.TextC(g, "Нет обложки", Ui.F(10.5f), t.TextMuted, cr.X, cr.Bottom - 28f, cr.Width, 16f);
        }
    }
}
