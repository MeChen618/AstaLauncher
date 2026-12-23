using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using AstaPSLauncher.Models;

namespace AstaPSLauncher.UI
{
    /// <summary>
    /// GPU VSync-locked (CompositionTarget.Rendering) full-bleed background animation stage:
    /// - True dual-buffer A/B ping-pong MP4/WebM/WMV/AVI/MOV video looping with zero black-flash EOF handoff
    /// - Frame-accurate animated GIF player
    /// - Static PNG/JPG artwork with Ken Burns breathing drift
    /// - Built-in FrostStar/CelestialGold/AbyssViolet crystal starlight scene
    /// - Delicate foreground frost-sparkle bokeh particles with 2.5D counter-parallax
    /// </summary>
    public class AnimatedBackgroundHost : Grid
    {
        private class ParticleItem
        {
            public Shape Visual;
            public double X;
            public double Y;
            public double Vx;
            public double Vy;
            public double Depth;
            public double BaseOpacity;
            public double Phase;
            public double Speed;
        }

        private class CrystalShard
        {
            public Polygon Visual;
            public RotateTransform Rotate;
            public TranslateTransform Translate;
            public double BaseX;
            public double BaseY;
            public double BaseAngle;
            public double Phase;
            public double FloatAmp;
        }

        private const int ZIndexBuiltin = 1;
        private const int ZIndexPoster = 5;
        private const int ZIndexStandbyVideo = 10;
        private const int ZIndexActiveVideo = 20;
        private const int ZIndexImage = 30;

        private const int HandoffIdle = 0;
        private const int HandoffPrewarming = 1;
        private const int HandoffCrossfading = 2;

        private readonly Border _baseGradientLayer;
        private readonly Grid _parallaxMediaLayer;
        private readonly ScaleTransform _parallaxScale;
        private readonly TranslateTransform _parallaxTranslate;

        private readonly Grid _builtinArtLayer;
        private readonly Image _videoPosterImage;
        private readonly MediaElement _videoA;
        private readonly MediaElement _videoB;
        private MediaElement _activeVideo;
        private MediaElement _standbyVideo;
        private bool _videoAOpened;
        private bool _videoBOpened;
        private TimeSpan _videoDuration = TimeSpan.Zero;
        private int _handoffState = HandoffIdle;
        private double _prewarmElapsedSec;
        private double _crossfadeElapsedSec;
        private double _crossfadeDurationSec = 0.09;

        private readonly Image _imageElement;
        private readonly ScaleTransform _imageScale;
        private readonly TranslateTransform _imageTranslate;

        private readonly Canvas _particleCanvas;
        private readonly TranslateTransform _particleParallax;
        private readonly Border _leftVignetteLayer;

        private readonly DispatcherTimer _gifTimer;
        private readonly DispatcherTimer _videoRetryTimer;
        private readonly DispatcherTimer _videoWatchdogTimer;
        private readonly DispatcherTimer _posterCaptureTimer;
        private readonly Stopwatch _frameWatch = new Stopwatch();
        private long _lastTicks;
        private bool _renderingHooked;

        private readonly List<ParticleItem> _particles = new List<ParticleItem>();
        private readonly List<CrystalShard> _shards = new List<CrystalShard>();
        private readonly Random _rng = new Random();

        private List<BitmapSource> _gifFrames;
        private List<int> _gifDelaysMs;
        private int _gifFrameIndex;

        private string _currentMode = "Builtin"; // Builtin | Video | Gif | Image
        private string _currentMediaPath = string.Empty;
        private bool _currentRightFocus = true;
        private bool _isPaused;
        private bool _videoFailedPendingRecovery;
        private int _videoRetryCount;
        private TimeSpan _lastWatchdogPos = TimeSpan.MinValue;
        private int _videoStallTicks;
        private bool _enableParticles = true;
        private double _elapsedSec;
        private double _canvasW = 1200;
        private double _canvasH = 675;

        // Smooth damped mouse parallax (-1..+1 normalized)
        private double _targetMouseX;
        private double _targetMouseY;
        private double _smoothMouseX;
        private double _smoothMouseY;

        private Ellipse _orbPrimary;
        private Ellipse _orbSecondary;
        private Ellipse _orbAccent;

        public bool IsPaused
        {
            get { return _isPaused; }
        }

        public AnimatedBackgroundHost()
        {
            ClipToBounds = true;

            _baseGradientLayer = new Border();
            Children.Add(_baseGradientLayer);

            // Parallax container (slight 1.028 overscan guarantees zero edge reveal while shifting smoothly!)
            _parallaxMediaLayer = new Grid();
            TransformGroup ptg = new TransformGroup();
            _parallaxScale = new ScaleTransform(1.028, 1.028);
            _parallaxTranslate = new TranslateTransform(0, 0);
            ptg.Children.Add(_parallaxScale);
            ptg.Children.Add(_parallaxTranslate);
            _parallaxMediaLayer.RenderTransformOrigin = new Point(0.5, 0.5);
            _parallaxMediaLayer.RenderTransform = ptg;

            _builtinArtLayer = new Grid();
            Panel.SetZIndex(_builtinArtLayer, ZIndexBuiltin);
            _parallaxMediaLayer.Children.Add(_builtinArtLayer);

            // Frozen snapshot layer directly underneath dual MediaElements so D3D/EVR resets never flash geometric fallback
            _videoPosterImage = new Image();
            _videoPosterImage.Stretch = Stretch.UniformToFill;
            _videoPosterImage.Visibility = Visibility.Collapsed;
            RenderOptions.SetBitmapScalingMode(_videoPosterImage, BitmapScalingMode.HighQuality);
            Panel.SetZIndex(_videoPosterImage, ZIndexPoster);
            _parallaxMediaLayer.Children.Add(_videoPosterImage);

            // Dual-buffer A/B MediaElements for guaranteed zero-black-flash looping across any container/duration
            _videoA = CreateVideoPlayer();
            _videoB = CreateVideoPlayer();
            _activeVideo = _videoA;
            _standbyVideo = _videoB;
            Panel.SetZIndex(_activeVideo, ZIndexActiveVideo);
            Panel.SetZIndex(_standbyVideo, ZIndexStandbyVideo);
            _parallaxMediaLayer.Children.Add(_videoA);
            _parallaxMediaLayer.Children.Add(_videoB);

            _imageElement = new Image();
            _imageElement.Visibility = Visibility.Collapsed;
            RenderOptions.SetBitmapScalingMode(_imageElement, BitmapScalingMode.HighQuality);
            TransformGroup tg = new TransformGroup();
            _imageScale = new ScaleTransform(1.03, 1.03);
            _imageTranslate = new TranslateTransform(0, 0);
            tg.Children.Add(_imageScale);
            tg.Children.Add(_imageTranslate);
            _imageElement.RenderTransformOrigin = new Point(0.62, 0.5);
            _imageElement.RenderTransform = tg;
            Panel.SetZIndex(_imageElement, ZIndexImage);
            _parallaxMediaLayer.Children.Add(_imageElement);

            Children.Add(_parallaxMediaLayer);

            _particleCanvas = new Canvas();
            _particleCanvas.IsHitTestVisible = false;
            _particleParallax = new TranslateTransform(0, 0);
            _particleCanvas.RenderTransform = _particleParallax;
            Children.Add(_particleCanvas);

            _leftVignetteLayer = new Border();
            _leftVignetteLayer.IsHitTestVisible = false;
            Children.Add(_leftVignetteLayer);

            BuildBuiltinScene("FrostStar");
            InitParticles();
            ApplyLeftVignette(0.42);

            _gifTimer = new DispatcherTimer();
            _gifTimer.Tick += OnGifTick;

            _videoRetryTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1200) };
            _videoRetryTimer.Tick += (s, e) =>
            {
                _videoRetryTimer.Stop();
                if (_currentMode == "Video" && !string.IsNullOrWhiteSpace(_currentMediaPath) && File.Exists(_currentMediaPath))
                {
                    ReloadVideoSource();
                }
            };

            _posterCaptureTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(450) };
            _posterCaptureTimer.Tick += (s, e) =>
            {
                _posterCaptureTimer.Stop();
                TryCaptureVideoPosterFrame();
            };

            _videoWatchdogTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4.0) };
            _videoWatchdogTimer.Tick += (s, e) =>
            {
                CheckVideoWatchdog();
            };
            _videoWatchdogTimer.Start();

            SizeChanged += (s, e) =>
            {
                if (ActualWidth > 100 && ActualHeight > 100)
                {
                    _canvasW = ActualWidth;
                    _canvasH = ActualHeight;
                }
            };

            Loaded += (s, e) => HookVSync();
            Unloaded += (s, e) => UnhookVSync();
        }

        private MediaElement CreateVideoPlayer()
        {
            MediaElement player = new MediaElement();
            player.LoadedBehavior = MediaState.Manual;
            player.UnloadedBehavior = MediaState.Manual;
            player.ScrubbingEnabled = true;
            player.IsMuted = true;
            player.Volume = 0;
            player.Stretch = Stretch.UniformToFill;
            player.Visibility = Visibility.Collapsed;
            player.MediaOpened += (s, e) => OnVideoMediaOpened(player);
            player.MediaEnded += (s, e) => OnVideoMediaEnded(player);
            player.MediaFailed += (s, e) => OnVideoMediaFailed(player);
            return player;
        }

        private bool IsPlayerOpened(MediaElement player)
        {
            return ReferenceEquals(player, _videoA) ? _videoAOpened : _videoBOpened;
        }

        private void SetPlayerOpened(MediaElement player, bool opened)
        {
            if (ReferenceEquals(player, _videoA)) _videoAOpened = opened;
            else _videoBOpened = opened;
        }

        private void OnVideoMediaOpened(MediaElement player)
        {
            if (_currentMode != "Video") return;

            SetPlayerOpened(player, true);
            if (player.NaturalDuration.HasTimeSpan && player.NaturalDuration.TimeSpan.TotalMilliseconds > 50)
            {
                _videoDuration = player.NaturalDuration.TimeSpan;
            }

            if (ReferenceEquals(player, _activeVideo))
            {
                _videoFailedPendingRecovery = false;
                _videoRetryCount = 0;
                _videoStallTicks = 0;
                _lastWatchdogPos = TimeSpan.MinValue;
                _videoRetryTimer.Stop();
                _builtinArtLayer.Visibility = Visibility.Collapsed;
                _activeVideo.Opacity = 1.0;
                _activeVideo.Visibility = Visibility.Visible;
                Panel.SetZIndex(_activeVideo, ZIndexActiveVideo);

                if (_isPaused)
                {
                    try
                    {
                        _activeVideo.Position = TimeSpan.Zero;
                        _activeVideo.Pause();
                    }
                    catch { }
                }
                else
                {
                    try { _activeVideo.Play(); } catch { }
                }

                if (_videoPosterImage.Source == null)
                {
                    _posterCaptureTimer.Stop();
                    _posterCaptureTimer.Start();
                }
            }
            else if (ReferenceEquals(player, _standbyVideo))
            {
                // Keep standby visible underneath active player with frame 0 decoded & parked in EVR surface
                _standbyVideo.Opacity = 1.0;
                _standbyVideo.Visibility = Visibility.Visible;
                Panel.SetZIndex(_standbyVideo, ZIndexStandbyVideo);
                if (_handoffState == HandoffIdle)
                {
                    try
                    {
                        _standbyVideo.Position = TimeSpan.Zero;
                        _standbyVideo.Pause();
                    }
                    catch { }
                }
            }
        }

        private void OnVideoMediaEnded(MediaElement player)
        {
            if (_currentMode != "Video") return;

            // Ignore EOF on standby unless it somehow ran ahead while hidden
            if (ReferenceEquals(player, _standbyVideo))
            {
                try
                {
                    _standbyVideo.Pause();
                    _standbyVideo.Position = TimeSpan.Zero;
                }
                catch { }
                return;
            }

            // Fallback safety net if active player ever reaches EOF before VSync handoff completes
            try
            {
                if (IsPlayerOpened(_standbyVideo))
                {
                    if (!_isPaused)
                    {
                        _standbyVideo.Play();
                    }
                    CompletePingPongSwap();
                    return;
                }

                // Single-player emergency fallback: show frozen poster while seeking so black frame is covered
                if (_videoPosterImage.Source != null)
                {
                    _videoPosterImage.Visibility = Visibility.Visible;
                }
                _activeVideo.Position = TimeSpan.FromMilliseconds(1);
                if (!_isPaused) _activeVideo.Play();
            }
            catch
            {
                ScheduleVideoRecovery();
            }
        }

        private void OnVideoMediaFailed(MediaElement player)
        {
            SetPlayerOpened(player, false);

            // If only standby failed, silently reopen standby without disturbing active playback
            if (ReferenceEquals(player, _standbyVideo) && IsPlayerOpened(_activeVideo))
            {
                if (_currentMode == "Video" && !string.IsNullOrWhiteSpace(_currentMediaPath) && File.Exists(_currentMediaPath))
                {
                    _handoffState = HandoffIdle;
                    _activeVideo.Opacity = 1.0;
                    PrepareStandbySource();
                }
                return;
            }

            // Do NOT permanently kill video mode on transient DX11/EVR device loss
            if (_currentMode == "Video" && !string.IsNullOrWhiteSpace(_currentMediaPath) && File.Exists(_currentMediaPath))
            {
                _videoFailedPendingRecovery = true;
                if (_videoPosterImage.Source != null)
                {
                    _videoPosterImage.Visibility = Visibility.Visible;
                    _builtinArtLayer.Visibility = Visibility.Collapsed;
                }
                _videoA.Visibility = Visibility.Collapsed;
                _videoB.Visibility = Visibility.Collapsed;
                ScheduleVideoRecovery();
            }
            else
            {
                _videoA.Visibility = Visibility.Collapsed;
                _videoB.Visibility = Visibility.Collapsed;
                _videoPosterImage.Visibility = Visibility.Collapsed;
                _currentMode = "Builtin";
                _builtinArtLayer.Visibility = Visibility.Visible;
            }
        }

        private void PrepareStandbySource()
        {
            if (_currentMode != "Video" || string.IsNullOrWhiteSpace(_currentMediaPath) || !File.Exists(_currentMediaPath))
                return;
            try
            {
                SetPlayerOpened(_standbyVideo, false);
                _standbyVideo.Stop();
                _standbyVideo.Source = null;
                _standbyVideo.Stretch = Stretch.UniformToFill;
                _standbyVideo.HorizontalAlignment = _currentRightFocus ? HorizontalAlignment.Right : HorizontalAlignment.Stretch;
                _standbyVideo.Opacity = 1.0;
                _standbyVideo.Visibility = Visibility.Visible;
                Panel.SetZIndex(_standbyVideo, ZIndexStandbyVideo);
                _standbyVideo.Source = new Uri(_currentMediaPath, UriKind.Absolute);
                // Play+Pause kicks WPF/EVR into opening the file and decoding frame 0 immediately
                _standbyVideo.Play();
                _standbyVideo.Pause();
            }
            catch { }
        }

        private void UpdateDualVideoLoop(double dt)
        {
            if (_currentMode != "Video" || _isPaused || _videoFailedPendingRecovery) return;
            if (!IsPlayerOpened(_activeVideo)) return;

            double durMs = _videoDuration.TotalMilliseconds;
            if (durMs <= 0 && _activeVideo.NaturalDuration.HasTimeSpan)
            {
                _videoDuration = _activeVideo.NaturalDuration.TimeSpan;
                durMs = _videoDuration.TotalMilliseconds;
            }
            // Need at least 0.8s duration + opened standby for pre-EOF ping-pong handoff
            if (durMs < 800.0 || !IsPlayerOpened(_standbyVideo)) return;

            double activePosMs;
            try
            {
                activePosMs = _activeVideo.Position.TotalMilliseconds;
            }
            catch
            {
                return;
            }

            double remainingMs = durMs - activePosMs;

            // Dynamic lead margins scaled to actual video duration so short & long clips both loop seamlessly
            double prewarmLeadMs = Math.Min(420.0, Math.Max(200.0, durMs * 0.055));
            double crossfadeDurationMs = Math.Min(110.0, Math.Max(60.0, durMs * 0.014));
            double crossfadeStartLeadMs = Math.Min(230.0, crossfadeDurationMs + 110.0);

            if (_handoffState == HandoffIdle)
            {
                if (remainingMs <= prewarmLeadMs && activePosMs > 200.0)
                {
                    _handoffState = HandoffPrewarming;
                    _prewarmElapsedSec = 0;
                    _crossfadeDurationSec = crossfadeDurationMs / 1000.0;
                    try
                    {
                        Panel.SetZIndex(_activeVideo, ZIndexActiveVideo);
                        Panel.SetZIndex(_standbyVideo, ZIndexStandbyVideo);
                        _standbyVideo.Opacity = 1.0;
                        _standbyVideo.Visibility = Visibility.Visible;
                        if (_standbyVideo.Position.TotalMilliseconds > 50.0)
                        {
                            _standbyVideo.Position = TimeSpan.Zero;
                        }
                        _standbyVideo.Play();
                    }
                    catch
                    {
                        _handoffState = HandoffIdle;
                    }
                }
            }
            else if (_handoffState == HandoffPrewarming)
            {
                _prewarmElapsedSec += dt;
                double standbyPosMs = 0;
                try { standbyPosMs = _standbyVideo.Position.TotalMilliseconds; } catch { }

                // Start opacity fade ONLY once standby has proven live decoded playback (>= 20ms)
                // or as a last-chance handoff 65ms before EOF (after giving standby >= 120ms to decode).
                bool standbyLive = standbyPosMs >= 20.0;
                bool urgentReady = remainingMs <= 65.0 && (standbyPosMs > 0.0 || _prewarmElapsedSec >= 0.14);

                if ((standbyLive && remainingMs <= crossfadeStartLeadMs) || urgentReady)
                {
                    _handoffState = HandoffCrossfading;
                    _crossfadeElapsedSec = 0;
                }
                else if (remainingMs > prewarmLeadMs + 500.0)
                {
                    // Active jumped back unexpectedly; cancel prewarm cleanly
                    _handoffState = HandoffIdle;
                    try
                    {
                        _standbyVideo.Pause();
                        _standbyVideo.Position = TimeSpan.Zero;
                    }
                    catch { }
                }
            }
            else if (_handoffState == HandoffCrossfading)
            {
                _crossfadeElapsedSec += dt;
                double t = _crossfadeDurationSec > 0.001 ? (_crossfadeElapsedSec / _crossfadeDurationSec) : 1.0;
                if (t >= 1.0 || remainingMs <= 25.0)
                {
                    CompletePingPongSwap();
                }
                else
                {
                    // Smoothstep ease so active melts cleanly onto already-running standby with zero cut or flash
                    double smooth = t * t * (3.0 - 2.0 * t);
                    _activeVideo.Opacity = 1.0 - smooth;
                }
            }
        }

        private void CompletePingPongSwap()
        {
            MediaElement oldActive = _activeVideo;
            MediaElement newActive = _standbyVideo;

            _activeVideo = newActive;
            _standbyVideo = oldActive;
            _handoffState = HandoffIdle;
            _prewarmElapsedSec = 0;
            _crossfadeElapsedSec = 0;
            _lastWatchdogPos = TimeSpan.MinValue;
            _videoStallTicks = 0;

            // Promote new active to front immediately at full opacity
            _activeVideo.Opacity = 1.0;
            _activeVideo.Visibility = Visibility.Visible;
            Panel.SetZIndex(_activeVideo, ZIndexActiveVideo);

            // Demote old active behind new active BEFORE rewinding so any EVR seek/flush is 100% hidden!
            Panel.SetZIndex(_standbyVideo, ZIndexStandbyVideo);
            _standbyVideo.Opacity = 1.0;
            _standbyVideo.Visibility = Visibility.Visible;
            try
            {
                _standbyVideo.Pause();
                _standbyVideo.Position = TimeSpan.Zero;
            }
            catch { }

            if (!_isPaused)
            {
                try { _activeVideo.Play(); } catch { }
            }
        }

        public void EnsureVideoAlive(bool forceReloadIfFailed)
        {
            if (_currentMode != "Video" || string.IsNullOrWhiteSpace(_currentMediaPath) || !File.Exists(_currentMediaPath))
                return;

            if (_videoFailedPendingRecovery || _activeVideo.Visibility != Visibility.Visible)
            {
                if (forceReloadIfFailed)
                {
                    _videoRetryCount = 0;
                    _videoRetryTimer.Stop();
                    ReloadVideoSource();
                }
                else
                {
                    ScheduleVideoRecovery();
                }
                return;
            }

            if (!_isPaused)
            {
                try { _activeVideo.Play(); } catch { ScheduleVideoRecovery(); }
            }
        }

        private void ScheduleVideoRecovery()
        {
            if (_currentMode != "Video" || string.IsNullOrWhiteSpace(_currentMediaPath) || !File.Exists(_currentMediaPath))
                return;

            _videoRetryCount++;
            double delaySec = _videoRetryCount <= 2 ? 1.2 : (_videoRetryCount <= 5 ? 3.0 : 6.0);
            _videoRetryTimer.Stop();
            _videoRetryTimer.Interval = TimeSpan.FromSeconds(delaySec);
            _videoRetryTimer.Start();
        }

        private void ReloadVideoSource()
        {
            if (_currentMode != "Video" || string.IsNullOrWhiteSpace(_currentMediaPath) || !File.Exists(_currentMediaPath))
                return;

            try
            {
                _handoffState = HandoffIdle;
                _prewarmElapsedSec = 0;
                _crossfadeElapsedSec = 0;
                _videoDuration = TimeSpan.Zero;
                _videoAOpened = false;
                _videoBOpened = false;
                _activeVideo = _videoA;
                _standbyVideo = _videoB;

                Uri uri = new Uri(_currentMediaPath, UriKind.Absolute);
                HorizontalAlignment align = _currentRightFocus ? HorizontalAlignment.Right : HorizontalAlignment.Stretch;

                _activeVideo.Stop();
                _activeVideo.Source = null;
                _activeVideo.Stretch = Stretch.UniformToFill;
                _activeVideo.HorizontalAlignment = align;
                _activeVideo.Opacity = 1.0;
                _activeVideo.Visibility = Visibility.Visible;
                Panel.SetZIndex(_activeVideo, ZIndexActiveVideo);
                _activeVideo.Source = uri;

                _standbyVideo.Stop();
                _standbyVideo.Source = null;
                _standbyVideo.Stretch = Stretch.UniformToFill;
                _standbyVideo.HorizontalAlignment = align;
                _standbyVideo.Opacity = 1.0;
                _standbyVideo.Visibility = Visibility.Visible;
                Panel.SetZIndex(_standbyVideo, ZIndexStandbyVideo);
                _standbyVideo.Source = uri;

                _builtinArtLayer.Visibility = Visibility.Collapsed;

                if (_isPaused)
                {
                    _activeVideo.Play();
                    _activeVideo.Pause();
                }
                else
                {
                    _activeVideo.Play();
                }

                // Trigger standby decoder initialization and immediately park on frame 0 behind active player
                _standbyVideo.Play();
                _standbyVideo.Pause();
            }
            catch
            {
                _videoFailedPendingRecovery = true;
                ScheduleVideoRecovery();
            }
        }

        private void CheckVideoWatchdog()
        {
            if (_currentMode != "Video" || _isPaused || string.IsNullOrWhiteSpace(_currentMediaPath) || !File.Exists(_currentMediaPath))
                return;

            if (_videoFailedPendingRecovery || _activeVideo.Visibility != Visibility.Visible)
            {
                if (!_videoRetryTimer.IsEnabled) ScheduleVideoRecovery();
                return;
            }

            if (_handoffState != HandoffIdle) return;

            try
            {
                if (!_activeVideo.NaturalDuration.HasTimeSpan) return;
                TimeSpan pos = _activeVideo.Position;
                if (pos == _lastWatchdogPos)
                {
                    _videoStallTicks++;
                    if (_videoStallTicks >= 2)
                    {
                        _videoStallTicks = 0;
                        ReloadVideoSource();
                    }
                }
                else
                {
                    _videoStallTicks = 0;
                    _lastWatchdogPos = pos;
                }
            }
            catch
            {
                ScheduleVideoRecovery();
            }
        }

        private void TryCaptureVideoPosterFrame()
        {
            try
            {
                if (_currentMode != "Video" || _activeVideo.Visibility != Visibility.Visible) return;
                if (_activeVideo.NaturalVideoWidth <= 0 || _activeVideo.ActualWidth < 100 || _activeVideo.ActualHeight < 60) return;

                int w = (int)Math.Round(_activeVideo.ActualWidth);
                int h = (int)Math.Round(_activeVideo.ActualHeight);
                if (w <= 0 || h <= 0) return;

                RenderTargetBitmap rtb = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
                rtb.Render(_activeVideo);
                rtb.Freeze();

                _videoPosterImage.HorizontalAlignment = _activeVideo.HorizontalAlignment;
                _videoPosterImage.Source = rtb;
                _videoPosterImage.Visibility = Visibility.Visible;
            }
            catch
            {
            }
        }

        public void SetMouseParallax(double normalizedX, double normalizedY)
        {
            _targetMouseX = Math.Max(-1.0, Math.Min(1.0, normalizedX));
            _targetMouseY = Math.Max(-1.0, Math.Min(1.0, normalizedY));
        }

        private void HookVSync()
        {
            if (_renderingHooked) return;
            _frameWatch.Restart();
            _lastTicks = _frameWatch.ElapsedTicks;
            CompositionTarget.Rendering += OnVSyncFrame;
            _renderingHooked = true;
        }

        private void UnhookVSync()
        {
            if (!_renderingHooked) return;
            CompositionTarget.Rendering -= OnVSyncFrame;
            _renderingHooked = false;
        }

        public void ApplyConfig(LauncherConfig config)
        {
            if (config == null) return;

            _enableParticles = config.EnableAmbientParticles;
            _particleCanvas.Visibility = _enableParticles ? Visibility.Visible : Visibility.Collapsed;
            ApplyLeftVignette(config.LeftVignetteOpacity);
            BuildBuiltinScene(config.BuiltinThemeStyle);

            bool rightFocus = !string.Equals(config.BackgroundFitMode, "Fill", StringComparison.OrdinalIgnoreCase);
            string mediaPath = config.BackgroundMediaPath ?? string.Empty;

            if (!string.IsNullOrWhiteSpace(mediaPath) && File.Exists(mediaPath))
            {
                LoadCustomMedia(mediaPath, rightFocus);
            }
            else
            {
                StopCustomMedia();
                _currentMode = "Builtin";
                _currentMediaPath = string.Empty;
                _builtinArtLayer.Visibility = Visibility.Visible;
            }

            SetPaused(config.AnimationPaused);
        }

        public void SetPaused(bool paused)
        {
            _isPaused = paused;
            if (_currentMode == "Video")
            {
                try
                {
                    if (_isPaused)
                    {
                        if (_handoffState == HandoffCrossfading)
                        {
                            // Snap cleanly onto whichever player is dominant so pause never leaves a translucent frame
                            _activeVideo.Opacity = 1.0;
                            _handoffState = HandoffIdle;
                        }
                        _activeVideo.Pause();
                        _standbyVideo.Pause();
                    }
                    else
                    {
                        _activeVideo.Play();
                        if (_handoffState != HandoffIdle)
                        {
                            _standbyVideo.Play();
                        }
                    }
                }
                catch { }
            }
            else if (_currentMode == "Gif")
            {
                if (_isPaused) _gifTimer.Stop();
                else if (_gifFrames != null && _gifFrames.Count > 1) _gifTimer.Start();
            }
        }

        private void ApplyLeftVignette(double opacity)
        {
            // Neutral smoked-obsidian soft vignette: keeps left hero text crisp without washing the 2K artwork in artificial blue
            double clamped = Math.Max(0.15, Math.Min(0.95, opacity));
            byte a0 = (byte)(clamped * 205);
            byte a1 = (byte)(clamped * 115);
            byte a2 = (byte)(clamped * 24);

            LinearGradientBrush vig = new LinearGradientBrush();
            vig.StartPoint = new Point(0, 0.5);
            vig.EndPoint = new Point(1, 0.5);
            vig.GradientStops.Add(new GradientStop(Color.FromArgb(a0, 8, 9, 12), 0.0));
            vig.GradientStops.Add(new GradientStop(Color.FromArgb(a1, 10, 11, 15), 0.26));
            vig.GradientStops.Add(new GradientStop(Color.FromArgb(a2, 10, 11, 15), 0.46));
            vig.GradientStops.Add(new GradientStop(Color.FromArgb(0, 8, 9, 12), 0.72));
            _leftVignetteLayer.Background = vig;
        }

        private void BuildBuiltinScene(string themeStyle)
        {
            _builtinArtLayer.Children.Clear();
            _shards.Clear();

            Color bgLeft, bgMid, bgRight, glowA, glowB, shardFill, shardStroke;

            if (string.Equals(themeStyle, "CelestialGold", StringComparison.OrdinalIgnoreCase))
            {
                bgLeft = UiTheme.ColorFromHex("#FF121728");
                bgMid = UiTheme.ColorFromHex("#FF222947");
                bgRight = UiTheme.ColorFromHex("#FF353D63");
                glowA = UiTheme.ColorFromHex("#55FFCF5C");
                glowB = UiTheme.ColorFromHex("#4470B5FF");
                shardFill = UiTheme.ColorFromHex("#28FFE49B");
                shardStroke = UiTheme.ColorFromHex("#66FFE7A6");
            }
            else if (string.Equals(themeStyle, "AbyssViolet", StringComparison.OrdinalIgnoreCase))
            {
                bgLeft = UiTheme.ColorFromHex("#FF0F1024");
                bgMid = UiTheme.ColorFromHex("#FF211C4A");
                bgRight = UiTheme.ColorFromHex("#FF3B2A72");
                glowA = UiTheme.ColorFromHex("#55B388FF");
                glowB = UiTheme.ColorFromHex("#4460D5FF");
                shardFill = UiTheme.ColorFromHex("#24C8A6FF");
                shardStroke = UiTheme.ColorFromHex("#66D8BFFF");
            }
            else
            {
                bgLeft = UiTheme.ColorFromHex("#FF131D35");
                bgMid = UiTheme.ColorFromHex("#FF1C2E57");
                bgRight = UiTheme.ColorFromHex("#FF294680");
                glowA = UiTheme.ColorFromHex("#666BC7FF");
                glowB = UiTheme.ColorFromHex("#48A8E2FF");
                shardFill = UiTheme.ColorFromHex("#22A9E1FF");
                shardStroke = UiTheme.ColorFromHex("#5CC8EEFF");
            }

            LinearGradientBrush bgBrush = new LinearGradientBrush();
            bgBrush.StartPoint = new Point(0, 0.2);
            bgBrush.EndPoint = new Point(1, 0.85);
            bgBrush.GradientStops.Add(new GradientStop(bgLeft, 0.0));
            bgBrush.GradientStops.Add(new GradientStop(bgMid, 0.52));
            bgBrush.GradientStops.Add(new GradientStop(bgRight, 1.0));
            _baseGradientLayer.Background = bgBrush;

            Canvas artCanvas = new Canvas { IsHitTestVisible = false };

            _orbPrimary = CreateGlowOrb(540, glowA);
            Canvas.SetLeft(_orbPrimary, 590);
            Canvas.SetTop(_orbPrimary, 60);
            artCanvas.Children.Add(_orbPrimary);

            _orbSecondary = CreateGlowOrb(420, glowB);
            Canvas.SetLeft(_orbSecondary, 740);
            Canvas.SetTop(_orbSecondary, 240);
            artCanvas.Children.Add(_orbSecondary);

            _orbAccent = CreateGlowOrb(320, Color.FromArgb(65, 255, 215, 115));
            Canvas.SetLeft(_orbAccent, 670);
            Canvas.SetTop(_orbAccent, 160);
            artCanvas.Children.Add(_orbAccent);

            double centerX = 835;
            double centerY = 335;

            Ellipse outerRing = new Ellipse();
            outerRing.Width = 370;
            outerRing.Height = 370;
            outerRing.Stroke = new SolidColorBrush(Color.FromArgb(45, 195, 232, 255));
            outerRing.StrokeThickness = 1.2;
            outerRing.StrokeDashArray = new DoubleCollection(new double[] { 10, 6 });
            Canvas.SetLeft(outerRing, centerX - 185);
            Canvas.SetTop(outerRing, centerY - 185);
            artCanvas.Children.Add(outerRing);

            Ellipse innerRing = new Ellipse();
            innerRing.Width = 240;
            innerRing.Height = 240;
            innerRing.Stroke = new SolidColorBrush(Color.FromArgb(72, 215, 242, 255));
            innerRing.StrokeThickness = 1.4;
            Canvas.SetLeft(innerRing, centerX - 120);
            Canvas.SetTop(innerRing, centerY - 120);
            artCanvas.Children.Add(innerRing);

            double[,] shardDefs = new double[,]
            {
                { 835, 335, 0, 125, 28 },
                { 835, 335, 45, 92, 18 },
                { 835, 335, 90, 118, 24 },
                { 835, 335, 135, 86, 16 },
                { 690, 215, -24, 72, 17 },
                { 985, 210, 28, 80, 19 },
                { 990, 465, -35, 68, 16 },
                { 700, 495, 18, 62, 15 }
            };

            for (int i = 0; i < shardDefs.GetLength(0); i++)
            {
                double sx = shardDefs[i, 0];
                double sy = shardDefs[i, 1];
                double ang = shardDefs[i, 2];
                double len = shardDefs[i, 3];
                double halfW = shardDefs[i, 4];

                Polygon poly = new Polygon();
                poly.Points = new PointCollection(new Point[]
                {
                    new Point(0, -len),
                    new Point(halfW, 0),
                    new Point(0, len * 0.72),
                    new Point(-halfW, 0)
                });
                poly.Fill = new SolidColorBrush(shardFill);
                poly.Stroke = new SolidColorBrush(shardStroke);
                poly.StrokeThickness = 1.1;

                TransformGroup stg = new TransformGroup();
                RotateTransform rt = new RotateTransform(ang);
                TranslateTransform tt = new TranslateTransform(sx, sy);
                stg.Children.Add(rt);
                stg.Children.Add(tt);
                poly.RenderTransform = stg;
                artCanvas.Children.Add(poly);

                CrystalShard cs = new CrystalShard();
                cs.Visual = poly;
                cs.Rotate = rt;
                cs.Translate = tt;
                cs.BaseX = sx;
                cs.BaseY = sy;
                cs.BaseAngle = ang;
                cs.Phase = i * 0.9;
                cs.FloatAmp = i < 4 ? 5.0 : 12.0;
                _shards.Add(cs);
            }

            _builtinArtLayer.Children.Add(artCanvas);
        }

        private Ellipse CreateGlowOrb(double size, Color centerColor)
        {
            RadialGradientBrush rad = new RadialGradientBrush();
            rad.GradientStops.Add(new GradientStop(centerColor, 0.0));
            rad.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(centerColor.A / 3), centerColor.R, centerColor.G, centerColor.B), 0.55));
            rad.GradientStops.Add(new GradientStop(Color.FromArgb(0, centerColor.R, centerColor.G, centerColor.B), 1.0));
            return new Ellipse { Width = size, Height = size, Fill = rad };
        }

        private void InitParticles()
        {
            _particleCanvas.Children.Clear();
            _particles.Clear();

            for (int i = 0; i < 34; i++)
            {
                bool isDiamond = (i % 3 == 0);
                double size = 2.0 + _rng.NextDouble() * 4.5;
                Shape shape;
                if (isDiamond)
                {
                    Polygon p = new Polygon();
                    p.Points = new PointCollection(new Point[]
                    {
                        new Point(size, 0),
                        new Point(size * 2, size),
                        new Point(size, size * 2),
                        new Point(0, size)
                    });
                    shape = p;
                }
                else
                {
                    shape = new Ellipse { Width = size, Height = size };
                }

                byte blue = (byte)(225 + _rng.Next(30));
                RadialGradientBrush softGlow = new RadialGradientBrush(
                    Color.FromArgb(220, 235, 248, blue),
                    Color.FromArgb(0, 180, 228, 255));
                softGlow.Freeze();
                shape.Fill = isDiamond
                    ? (Brush)new SolidColorBrush(Color.FromArgb(185, 225, 244, blue))
                    : softGlow;

                double x = 220 + _rng.NextDouble() * 960;
                double y = _rng.NextDouble() * 680;
                Canvas.SetLeft(shape, x);
                Canvas.SetTop(shape, y);
                _particleCanvas.Children.Add(shape);

                ParticleItem item = new ParticleItem();
                item.Visual = shape;
                item.X = x;
                item.Y = y;
                item.Vx = -9.0 + _rng.NextDouble() * 18.0; // pixels per second
                item.Vy = -14.0 - _rng.NextDouble() * 24.0;
                item.Depth = 0.5 + _rng.NextDouble() * 0.9;
                item.BaseOpacity = 0.18 + _rng.NextDouble() * 0.45;
                item.Phase = _rng.NextDouble() * Math.PI * 2;
                item.Speed = 1.1 + _rng.NextDouble() * 2.0;
                _particles.Add(item);
            }
        }

        private void LoadCustomMedia(string path, bool rightFocus)
        {
            string ext = System.IO.Path.GetExtension(path).ToLowerInvariant();
            bool isVideo = (ext == ".mp4" || ext == ".wmv" || ext == ".avi" || ext == ".mov" || ext == ".mkv" || ext == ".webm");
            bool isGif = (ext == ".gif");

            bool pathChanged = !string.Equals(_currentMediaPath, path, StringComparison.OrdinalIgnoreCase);
            _currentMediaPath = path;

            if (isVideo)
            {
                _gifTimer.Stop();
                _imageElement.Visibility = Visibility.Collapsed;
                _builtinArtLayer.Visibility = Visibility.Collapsed;
                _currentRightFocus = rightFocus;

                HorizontalAlignment align = rightFocus ? HorizontalAlignment.Right : HorizontalAlignment.Stretch;
                _videoA.Stretch = Stretch.UniformToFill;
                _videoB.Stretch = Stretch.UniformToFill;
                _videoA.HorizontalAlignment = align;
                _videoB.HorizontalAlignment = align;
                _videoPosterImage.HorizontalAlignment = align;
                _activeVideo.Visibility = Visibility.Visible;
                _standbyVideo.Visibility = Visibility.Visible;
                _currentMode = "Video";

                if (pathChanged || _videoFailedPendingRecovery)
                {
                    if (pathChanged)
                    {
                        _videoPosterImage.Source = null;
                        _videoPosterImage.Visibility = Visibility.Collapsed;
                    }
                    _videoRetryCount = 0;
                    _videoFailedPendingRecovery = false;
                    ReloadVideoSource();
                }
            }
            else if (isGif)
            {
                StopVideoPlayers();
                _builtinArtLayer.Visibility = Visibility.Collapsed;
                _imageElement.Visibility = Visibility.Visible;
                _imageElement.Stretch = Stretch.UniformToFill;
                _imageElement.HorizontalAlignment = rightFocus ? HorizontalAlignment.Right : HorizontalAlignment.Center;

                if (pathChanged || _gifFrames == null)
                {
                    LoadGifFrames(path);
                }
                _currentMode = "Gif";
                if (!_isPaused && _gifFrames != null && _gifFrames.Count > 1)
                {
                    _gifTimer.Start();
                }
            }
            else
            {
                StopVideoPlayers();
                _gifTimer.Stop();
                _builtinArtLayer.Visibility = Visibility.Collapsed;

                try
                {
                    BitmapImage bmp = new BitmapImage();
                    bmp.BeginInit();
                    bmp.CacheOption = BitmapCacheOption.OnLoad;
                    bmp.UriSource = new Uri(path, UriKind.Absolute);
                    bmp.EndInit();
                    bmp.Freeze();

                    _imageElement.Source = bmp;
                    _imageElement.Stretch = Stretch.UniformToFill;
                    _imageElement.HorizontalAlignment = rightFocus ? HorizontalAlignment.Right : HorizontalAlignment.Center;
                    _imageElement.Visibility = Visibility.Visible;
                    _currentMode = "Image";
                }
                catch
                {
                    _imageElement.Visibility = Visibility.Collapsed;
                    _builtinArtLayer.Visibility = Visibility.Visible;
                    _currentMode = "Builtin";
                }
            }
        }

        private void StopVideoPlayers()
        {
            _videoRetryTimer.Stop();
            _posterCaptureTimer.Stop();
            _videoFailedPendingRecovery = false;
            _handoffState = HandoffIdle;
            _prewarmElapsedSec = 0;
            _crossfadeElapsedSec = 0;
            _videoAOpened = false;
            _videoBOpened = false;
            _videoDuration = TimeSpan.Zero;

            try { _videoA.Stop(); } catch { }
            try { _videoB.Stop(); } catch { }
            _videoA.Source = null;
            _videoB.Source = null;
            _videoA.Opacity = 1.0;
            _videoB.Opacity = 1.0;
            _videoA.Visibility = Visibility.Collapsed;
            _videoB.Visibility = Visibility.Collapsed;
            _videoPosterImage.Source = null;
            _videoPosterImage.Visibility = Visibility.Collapsed;
        }

        private void LoadGifFrames(string path)
        {
            _gifTimer.Stop();
            _gifFrames = new List<BitmapSource>();
            _gifDelaysMs = new List<int>();
            _gifFrameIndex = 0;

            try
            {
                byte[] bytes = File.ReadAllBytes(path);
                MemoryStream ms = new MemoryStream(bytes);
                GifBitmapDecoder decoder = new GifBitmapDecoder(ms, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                foreach (BitmapFrame frame in decoder.Frames)
                {
                    int delayMs = 80;
                    try
                    {
                        BitmapMetadata meta = frame.Metadata as BitmapMetadata;
                        if (meta != null && meta.ContainsQuery("/grctlext/Delay"))
                        {
                            object val = meta.GetQuery("/grctlext/Delay");
                            if (val != null)
                            {
                                int centisec = Convert.ToInt32(val);
                                delayMs = Math.Max(25, centisec * 10);
                            }
                        }
                    }
                    catch { }
                    _gifFrames.Add(frame);
                    _gifDelaysMs.Add(delayMs);
                }

                if (_gifFrames.Count > 0)
                {
                    _imageElement.Source = _gifFrames[0];
                    _gifTimer.Interval = TimeSpan.FromMilliseconds(_gifDelaysMs[0]);
                }
            }
            catch
            {
                _gifFrames = null;
            }
        }

        private void OnGifTick(object sender, EventArgs e)
        {
            if (_gifFrames == null || _gifFrames.Count == 0) return;
            _gifFrameIndex = (_gifFrameIndex + 1) % _gifFrames.Count;
            _imageElement.Source = _gifFrames[_gifFrameIndex];
            _gifTimer.Interval = TimeSpan.FromMilliseconds(_gifDelaysMs[_gifFrameIndex]);
        }

        private void StopCustomMedia()
        {
            StopVideoPlayers();
            _gifTimer.Stop();
            _gifFrames = null;
            _imageElement.Source = null;
            _imageElement.Visibility = Visibility.Collapsed;
        }

        private void OnVSyncFrame(object sender, EventArgs e)
        {
            long nowTicks = _frameWatch.ElapsedTicks;
            double dt = (nowTicks - _lastTicks) / (double)Stopwatch.Frequency;
            _lastTicks = nowTicks;
            if (dt <= 0 || dt > 0.1) dt = 0.016;

            // Smooth damped mouse parallax even when subtle (gives alive HoYoPlay 2.5D depth!)
            double damp = 1.0 - Math.Exp(-5.5 * dt);
            _smoothMouseX += (_targetMouseX - _smoothMouseX) * damp;
            _smoothMouseY += (_targetMouseY - _smoothMouseY) * damp;

            _parallaxTranslate.X = -_smoothMouseX * 7.0;
            _parallaxTranslate.Y = -_smoothMouseY * 4.5;
            _particleParallax.X = _smoothMouseX * 13.0;
            _particleParallax.Y = _smoothMouseY * 8.0;

            if (_isPaused) return;
            _elapsedSec += dt;

            if (_currentMode == "Video")
            {
                UpdateDualVideoLoop(dt);
            }
            else if (_currentMode == "Builtin")
            {
                if (_orbPrimary != null)
                {
                    Canvas.SetTop(_orbPrimary, 60 + Math.Sin(_elapsedSec * 0.7) * 18);
                    Canvas.SetLeft(_orbPrimary, 590 + Math.Cos(_elapsedSec * 0.5) * 14);
                }
                if (_orbSecondary != null)
                {
                    Canvas.SetTop(_orbSecondary, 240 + Math.Cos(_elapsedSec * 0.65) * 20);
                }
                if (_orbAccent != null)
                {
                    _orbAccent.Opacity = 0.55 + Math.Sin(_elapsedSec * 1.1) * 0.28;
                }

                for (int i = 0; i < _shards.Count; i++)
                {
                    CrystalShard s = _shards[i];
                    if (i < 4)
                    {
                        s.Rotate.Angle = s.BaseAngle + _elapsedSec * (i % 2 == 0 ? 5.0 : -3.5);
                    }
                    else
                    {
                        s.Rotate.Angle = s.BaseAngle + Math.Sin(_elapsedSec * 0.9 + s.Phase) * 6.5;
                        s.Translate.Y = s.BaseY + Math.Sin(_elapsedSec * 1.2 + s.Phase) * s.FloatAmp;
                    }
                    s.Visual.Opacity = 0.62 + Math.Sin(_elapsedSec * 1.3 + s.Phase) * 0.25;
                }
            }
            else if (_currentMode == "Image")
            {
                double scale = 1.035 + Math.Sin(_elapsedSec * 0.38) * 0.022;
                _imageScale.ScaleX = scale;
                _imageScale.ScaleY = scale;
                _imageTranslate.X = Math.Cos(_elapsedSec * 0.28) * 7.0;
                _imageTranslate.Y = Math.Sin(_elapsedSec * 0.32) * 5.0;
            }

            if (_enableParticles)
            {
                for (int i = 0; i < _particles.Count; i++)
                {
                    ParticleItem p = _particles[i];
                    p.X += (p.Vx + Math.Sin(_elapsedSec * 0.9 + p.Phase) * 9.0) * dt;
                    p.Y += p.Vy * dt;

                    if (p.Y < -14)
                    {
                        p.Y = _canvasH + 12;
                        p.X = 200 + _rng.NextDouble() * Math.Max(320, _canvasW - 220);
                    }
                    if (p.X < 64) p.X = _canvasW - 10;
                    if (p.X > _canvasW + 14) p.X = 220;

                    Canvas.SetLeft(p.Visual, p.X);
                    Canvas.SetTop(p.Visual, p.Y);
                    p.Visual.Opacity = Math.Max(0.04, Math.Min(0.95, p.BaseOpacity + Math.Sin(_elapsedSec * p.Speed + p.Phase) * 0.24));
                }
            }
        }
    }
}
