using System;
using System.Windows.Media;
using System.Windows.Threading;

namespace ZebroY.Ui
{
    /// <summary>
    /// Обёртка над WPF MediaPlayer для воспроизведения аудио (MP3, WAV, WMA, M4A) внутри WinForms-лаунчера.
    /// События WPF доставляются через «прокачку» очереди Dispatcher в Pump() (вызывается из таймера формы).
    /// </summary>
    public class MusicPlayer : IDisposable
    {
        private MediaPlayer _mp;
        private Dispatcher _disp;
        private bool _closing;
        private bool _waitingOpen;
        private double _volume = 0.8;

        public string CurrentPath = "";
        public bool IsPlaying;
        public bool IsPaused;
        public bool IsReady;
        public double DurationSec;

        /// <summary>Любое изменение состояния (открыт файл, play/pause, конец трека, ошибка).</summary>
        public event Action Changed;
        /// <summary>Трек доиграл до конца.</summary>
        public event Action Ended;
        /// <summary>Не удалось открыть/воспроизвести файл; аргумент — текст ошибки.</summary>
        public event Action<string> Failed;

        public double Volume
        {
            get { return _volume; }
            set
            {
                if (value < 0) value = 0;
                if (value > 1) value = 1;
                _volume = value;
                if (_mp != null) { try { _mp.Volume = value; } catch { } }
            }
        }

        public double PositionSec
        {
            get
            {
                if (_mp == null) return 0;
                try { return _mp.Position.TotalSeconds; } catch { return 0; }
            }
        }

        /// <summary>Нужно ли прокачивать очередь Dispatcher (идёт воспроизведение или ждём открытия файла).</summary>
        public bool NeedsPump { get { return _mp != null && (IsPlaying || _waitingOpen); } }

        private void EnsureCreated()
        {
            if (_mp != null) return;
            _disp = Dispatcher.CurrentDispatcher;
            _mp = new MediaPlayer();
            _mp.Volume = _volume;
            _mp.MediaOpened += OnMediaOpened;
            _mp.MediaEnded += OnMediaEnded;
            _mp.MediaFailed += OnMediaFailed;
        }

        private void OnMediaOpened(object sender, EventArgs e)
        {
            if (_closing) return;
            _waitingOpen = false;
            IsReady = true;
            try { DurationSec = _mp.NaturalDuration.HasTimeSpan ? _mp.NaturalDuration.TimeSpan.TotalSeconds : 0; }
            catch { DurationSec = 0; }
            if (DurationSec < 0 || double.IsNaN(DurationSec) || double.IsInfinity(DurationSec)) DurationSec = 0;
            RaiseChanged();
        }

        private void OnMediaEnded(object sender, EventArgs e)
        {
            if (_closing) return;
            IsPlaying = false;
            IsPaused = false;
            Action h = Ended;
            if (h != null) h();
            RaiseChanged();
        }

        private void OnMediaFailed(object sender, ExceptionEventArgs e)
        {
            if (_closing) return;
            _waitingOpen = false;
            IsPlaying = false;
            IsPaused = false;
            string msg = (e != null && e.ErrorException != null && !string.IsNullOrEmpty(e.ErrorException.Message)) ? e.ErrorException.Message : "не удалось открыть аудиофайл";
            Action<string> h = Failed;
            if (h != null) h(msg);
            RaiseChanged();
        }

        private void RaiseChanged()
        {
            Action h = Changed;
            if (h != null) h();
        }

        /// <summary>Открывает файл. Если autoPlay = true — сразу начинает воспроизведение, иначе готовит трек к запуску.</summary>
        public void Open(string path, bool autoPlay)
        {
            EnsureCreated();
            _closing = true;
            try { _mp.Stop(); _mp.Close(); } catch { }
            _closing = false;
            CurrentPath = path ?? "";
            IsReady = false;
            IsPlaying = false;
            IsPaused = false;
            DurationSec = 0;
            _waitingOpen = true;
            try
            {
                _mp.Open(new Uri(CurrentPath));
                if (autoPlay) { _mp.Play(); IsPlaying = true; } else { IsPaused = true; }
            }
            catch
            {
                _waitingOpen = false;
                IsPlaying = false; IsPaused = false; IsReady = false;
                Action<string> h = Failed;
                if (h != null) h("не удалось открыть файл");
            }
            RaiseChanged();
        }

        public void Play()
        {
            if (_mp == null || string.IsNullOrEmpty(CurrentPath)) return;
            try { _mp.Play(); } catch { }
            IsPlaying = true;
            IsPaused = false;
            RaiseChanged();
        }

        public void Pause()
        {
            if (_mp == null) return;
            try { _mp.Pause(); } catch { }
            IsPlaying = false;
            IsPaused = true;
            RaiseChanged();
        }

        public void TogglePlay()
        {
            if (IsPlaying) Pause(); else Play();
        }

        public void Stop()
        {
            if (_mp == null) return;
            try { _mp.Stop(); } catch { }
            IsPlaying = false;
            IsPaused = false;
            RaiseChanged();
        }

        public void Seek(double seconds)
        {
            if (_mp == null || string.IsNullOrEmpty(CurrentPath)) return;
            if (seconds < 0) seconds = 0;
            if (DurationSec > 0 && seconds > DurationSec) seconds = DurationSec;
            try { _mp.Position = TimeSpan.FromSeconds(seconds); } catch { }
        }

        /// <summary>Освобождает текущий источник (файл больше не удерживается плеером).</summary>
        public void CloseSource()
        {
            if (_mp == null) return;
            _closing = true;
            try { _mp.Stop(); _mp.Close(); } catch { }
            _closing = false;
            CurrentPath = "";
            IsPlaying = false;
            IsPaused = false;
            IsReady = false;
            DurationSec = 0;
            _waitingOpen = false;
            RaiseChanged();
        }

        /// <summary>Обрабатывает накопившиеся события WPF (MediaOpened, MediaEnded, MediaFailed).</summary>
        public void Pump()
        {
            if (_disp == null) return;
            try
            {
                DispatcherFrame frame = new DispatcherFrame();
                _disp.BeginInvoke(DispatcherPriority.Background,
                    new DispatcherOperationCallback(delegate(object o) { ((DispatcherFrame)o).Continue = false; return null; }), frame);
                Dispatcher.PushFrame(frame);
            }
            catch { }
        }

        public void Dispose()
        {
            if (_mp != null)
            {
                _closing = true;
                try { _mp.Stop(); _mp.Close(); } catch { }
                _mp = null;
            }
            CurrentPath = "";
            IsPlaying = false;
            IsPaused = false;
            IsReady = false;
            _waitingOpen = false;
        }
    }
}
