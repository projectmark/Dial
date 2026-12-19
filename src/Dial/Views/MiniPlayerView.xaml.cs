using System.Diagnostics;
using Chassis.Core.Localization;
using Chassis.Core.Settings;
using Chassis.UI.Theme;
using Dial.Modules.Radio;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace Dial.Views;

public sealed partial class MiniPlayerView : UserControl
{
    private readonly IRadioPlayerService _player;
    private readonly IAudioMeterService _audioMeter;
    private readonly ISleepTimerService _sleepTimer;
    private readonly ISettingsService _settings;
    private readonly ILocalizationService _localization;
    private readonly ThemeManager _theme;
    private readonly DispatcherQueueTimer _vuTimer;
    private readonly OnAirGlowPulseController _glowPulse;

    private bool _isSubscribed;
    private bool _lastShowVu;
    private bool _isSyncingVolume;
    private bool _isUpdatingSliderFromInput;
    private bool? _lastRenderedMuted;
    private float _smoothedLeft;
    private float _smoothedRight;
    private SolidColorBrush? _darkVuTrackBrush;
    private SolidColorBrush? _lightVuTrackBrush;
    private LinearGradientBrush? _retroVuFillBrush;

    public MiniPlayerView()
    {
        InitializeComponent();

        _player = App.Services.GetRequiredService<IRadioPlayerService>();
        _audioMeter = App.Services.GetRequiredService<IAudioMeterService>();
        _sleepTimer = App.Services.GetRequiredService<ISleepTimerService>();
        _settings = App.Services.GetRequiredService<ISettingsService>();
        _localization = App.Services.GetRequiredService<ILocalizationService>();
        _theme = App.Services.GetRequiredService<ThemeManager>();

        _lastShowVu = _settings.GetOption(RadioOptions.MiniShowVuMeter, true);
        _vuTimer = DispatcherQueue.CreateTimer();
        _vuTimer.Interval = TimeSpan.FromMilliseconds(16);
        _vuTimer.Tick += OnVuTimerTick;
        _glowPulse = new OnAirGlowPulseController(DispatcherQueue, () => _settings.Current.AnimationsEnabled);

        _theme.BindInteractiveButton(PrevBtn, () => false, FluentButtonStyle.Subtle);
        _theme.BindInteractiveButton(PlayPauseBtn, () => _player.Current.State is RadioPlaybackState.Playing or RadioPlaybackState.Buffering, FluentButtonStyle.Accent);
        _theme.BindInteractiveButton(NextBtn, () => false, FluentButtonStyle.Subtle);
        _theme.BindInteractiveButton(MuteBtn, () => _player.Current.IsMuted, FluentButtonStyle.Subtle);
        _theme.BindInteractiveButton(PinBtn, () => _settings.GetOption(RadioModule.MiniAlwaysOnTopOptionKey, true), FluentButtonStyle.Subtle);
        _theme.BindInteractiveButton(ExpandBtn, () => false, FluentButtonStyle.Subtle);
        _theme.BindInteractiveButton(OpenTrackLookupBtn, () => false, FluentButtonStyle.Subtle);

        Loaded += OnLoaded;
        Unloaded += OnUnloaded;

        ApplyLocalization();
        RenderState(_player.Current);
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (!_isSubscribed)
        {
            _player.StateChanged += OnPlayerStateChanged;
            _player.VolumeChanged += OnPlayerVolumeChanged;
            _sleepTimer.RemainingChanged += OnSleepRemainingChanged;
            _settings.SettingsChanged += OnSettingsChanged;
            _theme.ThemeChanged += OnThemeChanged;
            _localization.LanguageChanged += OnLanguageChanged;
            _isSubscribed = true;
        }

        ApplyLocalization();
        RenderState(_player.Current);
        EnsureVuTimerState();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        _vuTimer.Stop();
        _glowPulse.Stop();
        if (_isSubscribed)
        {
            _player.StateChanged -= OnPlayerStateChanged;
            _player.VolumeChanged -= OnPlayerVolumeChanged;
            _sleepTimer.RemainingChanged -= OnSleepRemainingChanged;
            _settings.SettingsChanged -= OnSettingsChanged;
            _theme.ThemeChanged -= OnThemeChanged;
            _localization.LanguageChanged -= OnLanguageChanged;
            _isSubscribed = false;
        }
    }

    private void EnsureVuTimerState()
    {
        var showVu = _settings.GetOption(RadioOptions.MiniShowVuMeter, true);
        VuMeterPanel.Visibility = showVu ? Visibility.Visible : Visibility.Collapsed;
        if (showVu != _lastShowVu)
        {
            _lastShowVu = showVu;
            MainWindow.Instance?.ApplyMiniWindowSize();
        }
        if (!showVu)
        {
            _vuTimer.Stop();
            _smoothedLeft = 0f;
            _smoothedRight = 0f;
            UpdateVuClips();
            return;
        }

        var snap = _player.Current;
        if (snap.State == RadioPlaybackState.Playing && !snap.IsMuted && !_vuTimer.IsRunning)
        {
            _vuTimer.Start();
        }
    }

    private void OnVuTimerTick(DispatcherQueueTimer sender, object args)
    {
        var snap = _player.Current;
        float targetL = 0f;
        float targetR = 0f;

        var isActive = snap.State == RadioPlaybackState.Playing && !snap.IsMuted;
        if (isActive)
        {
            (targetL, targetR) = _audioMeter.SampleCurrentProcessLevels();
        }

        _smoothedLeft = SmoothVuLevel(_smoothedLeft, targetL);
        _smoothedRight = SmoothVuLevel(_smoothedRight, targetR);

        UpdateVuClips();

        if (!isActive && _smoothedLeft == 0f && _smoothedRight == 0f)
        {
            _vuTimer.Stop();
        }
    }

    private static float SmoothVuLevel(float current, float target)
    {
        const float attackFactor = 0.30f;
        const float releaseFactor = 0.11f;

        var factor = target >= current ? attackFactor : releaseFactor;
        var next = current + ((target - current) * factor);
        return next < 0.005f ? 0f : Math.Clamp(next, 0f, 1f);
    }

    private void OnPlayerStateChanged(RadioStateSnapshot snapshot)
        => DispatcherQueue?.TryEnqueue(() =>
        {
            if (_isSubscribed)
            {
                RenderState(snapshot);
                EnsureVuTimerState();
            }
        });

    private void OnPlayerVolumeChanged(double volume, bool isMuted)
        => DispatcherQueue?.TryEnqueue(() =>
        {
            if (_isSubscribed && !_isUpdatingSliderFromInput)
            {
                ApplyVolumeUi(volume, isMuted, updateSlider: true);
                EnsureVuTimerState();
            }
        });

    private void OnSettingsChanged(AppSettings _)
        => DispatcherQueue?.TryEnqueue(() =>
        {
            if (_isSubscribed)
            {
                UpdateTrackLookupButton(_player.Current);
                UpdateGlowPulseState(_player.Current);
                EnsureVuTimerState();
            }
        });

    private void OnSleepRemainingChanged(TimeSpan? remaining)
        => DispatcherQueue?.TryEnqueue(() =>
        {
            if (_isSubscribed)
            {
                UpdateSleepReadout(remaining);
            }
        });

    private void OnThemeChanged() => RenderState(_player.Current);

    private void OnLanguageChanged(string _)
    {
        ApplyLocalization();
        RenderState(_player.Current);
    }

    private void ApplyLocalization()
    {
        AutomationProperties.SetName(PrevBtn, _localization["Radio.Previous"]);
        ToolTipService.SetToolTip(PrevBtn, _localization["Radio.Previous"]);
        AutomationProperties.SetName(NextBtn, _localization["Radio.Next"]);
        ToolTipService.SetToolTip(NextBtn, _localization["Radio.Next"]);
        AutomationProperties.SetName(VolumeSlider, _localization["Radio.Volume"]);
        ToolTipService.SetToolTip(VolumeSlider, _localization["Radio.Volume"]);
        AutomationProperties.SetName(PinBtn, _localization["Radio.MiniPlayer.Pin"]);
        ToolTipService.SetToolTip(PinBtn, _localization["Radio.MiniPlayer.Pin"]);
        AutomationProperties.SetName(ExpandBtn, _localization["Radio.MiniPlayer.Expand"]);
        ToolTipService.SetToolTip(ExpandBtn, _localization["Radio.MiniPlayer.Expand"]);
        AutomationProperties.SetName(LeftVuTrack, _localization["Radio.Vu.Left"]);
        AutomationProperties.SetName(RightVuTrack, _localization["Radio.Vu.Right"]);
    }

    private void RenderState(RadioStateSnapshot snapshot)
    {
        var primary = _theme.GetTextPrimaryBrush();
        var secondary = _theme.GetTextSecondaryBrush();
        var accent = _theme.GetAdaptiveAccentBrush();

        MiniCard.Background = _theme.GetCardBackgroundBrush();
        MiniCard.BorderBrush = _theme.GetCardBorderBrush();

        var showVu = _settings.GetOption(RadioOptions.MiniShowVuMeter, true);
        VuMeterPanel.Visibility = showVu ? Visibility.Visible : Visibility.Collapsed;
        if (showVu != _lastShowVu)
        {
            _lastShowVu = showVu;
            MainWindow.Instance?.ApplyMiniWindowSize();
        }

        var vuTrackBrush = _theme.IsDarkTheme
            ? (_darkVuTrackBrush ??= new SolidColorBrush(Color.FromArgb(0x28, 0xFF, 0xFF, 0xFF)))
            : (_lightVuTrackBrush ??= new SolidColorBrush(Color.FromArgb(0x1C, 0x00, 0x00, 0x00)));
        var vuFillBrush = _retroVuFillBrush ??= CreateRetroVuBrush();
        LeftVuTrack.Background = vuTrackBrush;
        RightVuTrack.Background = vuTrackBrush;
        LeftVuFill.Background = vuFillBrush;
        RightVuFill.Background = vuFillBrush;
        LeftVuLabel.Foreground = secondary;
        RightVuLabel.Foreground = secondary;
        VuTick0.Foreground = secondary;
        VuTick1.Foreground = secondary;
        VuTick2.Foreground = secondary;
        VuTick3.Foreground = secondary;
        VuTick4.Foreground = secondary;
        VuTick5.Foreground = secondary;
        LayoutVuScaleTicks();

        StationTitle.Text = snapshot.ActiveStation?.Name ?? _localization["Radio.NoStationSelected"];
        StationTitle.Foreground = primary;

        OnAirBadgeVisuals.ApplyStatusBadge(
            StatusBadgeGlow,
            StatusBadge,
            StatusDotHalo,
            StatusDot,
            StatusBadgeText,
            snapshot.State,
            _theme,
            _localization,
            secondary,
            manageGlowVisibility: true);

        if (snapshot.State == RadioPlaybackState.Error && !string.IsNullOrWhiteSpace(snapshot.ErrorMessage))
        {
            NowPlayingText.Text = snapshot.ErrorMessage;
            NowPlayingText.Foreground = _theme.GetCriticalBrush();
        }
        else if (!string.IsNullOrWhiteSpace(snapshot.NowPlaying))
        {
            NowPlayingText.Text = snapshot.NowPlaying;
            NowPlayingText.Foreground = primary;
        }
        else
        {
            NowPlayingText.Text = string.IsNullOrWhiteSpace(snapshot.ActiveStation?.Tagline)
                ? _localization["Radio.SelectStationHint"]
                : snapshot.ActiveStation.Tagline;
            NowPlayingText.Foreground = secondary;
        }

        var isLive = snapshot.State is RadioPlaybackState.Playing or RadioPlaybackState.Buffering;
        OnAirBadgeVisuals.ApplyTransportButtonState(
            PlayPauseGlyph,
            PlayPauseBtn,
            MuteGlyph,
            MuteBtn,
            isLive,
            snapshot.IsMuted,
            _localization);
        _lastRenderedMuted = snapshot.IsMuted;

        ApplyVolumeUi(snapshot.Volume, snapshot.IsMuted, updateSlider: !_isUpdatingSliderFromInput);

        UpdateSleepReadout(_sleepTimer.IsActive ? _sleepTimer.Remaining : null);
        UpdateTrackLookupButton(snapshot);

        _theme.RefreshInteractiveButton(PrevBtn);
        _theme.RefreshInteractiveButton(PlayPauseBtn);
        _theme.RefreshInteractiveButton(NextBtn);
        _theme.RefreshInteractiveButton(MuteBtn);
        _theme.RefreshInteractiveButton(PinBtn);
        _theme.RefreshInteractiveButton(ExpandBtn);
        UpdateGlowPulseState(snapshot);
    }

    private void VuTrack_SizeChanged(object sender, SizeChangedEventArgs e)
        => UpdateVuClips();

    private void UpdateVuClips()
    {
        var width = LeftVuTrack.ActualWidth;
        var leftWidth = width > 0 ? Math.Clamp(width * _smoothedLeft, 0, width) : 0;
        var rightWidth = width > 0 ? Math.Clamp(width * _smoothedRight, 0, width) : 0;
        LeftVuClip.Rect = new Windows.Foundation.Rect(0, 0, leftWidth, 6);
        RightVuClip.Rect = new Windows.Foundation.Rect(0, 0, rightWidth, 6);
    }

    private static LinearGradientBrush CreateRetroVuBrush()
    {
        // Fixed K-12 Broadcast zones on the -48..0 dBFS scale:
        // Green (-48..-12 dBFS), Yellow (-12..-8 dBFS), Red (-8..0 dBFS).
        var greenEnd = AudioMeterService.DbToNormalized(-12f);
        var yellowEnd = AudioMeterService.DbToNormalized(-8f);

        var green = Color.FromArgb(0xFF, 0x22, 0xC5, 0x5E);
        var yellow = Color.FromArgb(0xFF, 0xF5, 0x9E, 0x0B);
        var red = Color.FromArgb(0xFF, 0xEF, 0x44, 0x44);

        var brush = new LinearGradientBrush
        {
            StartPoint = new Windows.Foundation.Point(0, 0.5),
            EndPoint = new Windows.Foundation.Point(1, 0.5)
        };
        brush.GradientStops.Add(new GradientStop { Color = green, Offset = 0.0 });
        brush.GradientStops.Add(new GradientStop { Color = green, Offset = greenEnd });
        brush.GradientStops.Add(new GradientStop { Color = yellow, Offset = greenEnd });
        brush.GradientStops.Add(new GradientStop { Color = yellow, Offset = yellowEnd });
        brush.GradientStops.Add(new GradientStop { Color = red, Offset = yellowEnd });
        brush.GradientStops.Add(new GradientStop { Color = red, Offset = 1.0 });
        return brush;
    }

    private void VuScaleRow_SizeChanged(object sender, SizeChangedEventArgs e)
        => LayoutVuScaleTicks();

    private void LayoutVuScaleTicks()
    {
        var width = VuScaleRow.ActualWidth;
        if (width <= 0)
        {
            return;
        }

        ReadOnlySpan<(TextBlock Label, float Db, int Align)> ticks =
        [
            (VuTick0, -48f, -1),
            (VuTick1, -36f, 0),
            (VuTick2, -24f, 0),
            (VuTick3, -12f, 0),
            (VuTick4, -6f, 0),
            (VuTick5, 0f, 1)
        ];

        foreach (var (label, db, align) in ticks)
        {
            label.Measure(new Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity));
            var labelWidth = label.DesiredSize.Width;
            var anchorX = AudioMeterService.DbToNormalized(db) * width;
            var left = align switch
            {
                -1 => 0,
                1 => width - labelWidth,
                _ => anchorX - (labelWidth / 2.0)
            };

            Canvas.SetLeft(label, Math.Clamp(left, 0, Math.Max(0, width - labelWidth)));
            Canvas.SetTop(label, 0);
        }
    }

    private void UpdateGlowPulseState(RadioStateSnapshot snapshot)
        => _glowPulse.Update(
            isLiveAndVisible: _isSubscribed && snapshot.State == RadioPlaybackState.Playing,
            new (UIElement Glow, UIElement? DotHalo)[] { (StatusBadgeGlow, StatusDotHalo) });

    private void UpdateSleepReadout(TimeSpan? remaining)
    {
        if (remaining.HasValue && remaining.Value > TimeSpan.Zero)
        {
            var accent = _theme.GetAdaptiveAccentBrush();
            SleepIndicator.Visibility = Visibility.Visible;
            SleepIcon.Foreground = accent;
            SleepText.Foreground = accent;
            SleepText.Text = OnAirBadgeVisuals.FormatDuration(remaining.Value);
        }
        else
        {
            SleepIndicator.Visibility = Visibility.Collapsed;
        }
    }

    private async void PrevBtn_Click(object sender, RoutedEventArgs e)
        => await _player.PreviousStationAsync();

    private async void PlayPauseBtn_Click(object sender, RoutedEventArgs e)
    {
        OnAirBadgeVisuals.AnimatePlayPauseClick(PlayPauseBtn, _settings.Current.AnimationsEnabled);
        await _player.TogglePlayPauseAsync();
    }

    private async void NextBtn_Click(object sender, RoutedEventArgs e)
        => await _player.NextStationAsync();

    private void UpdateTrackLookupButton(RadioStateSnapshot snapshot)
        => OnAirBadgeVisuals.UpdateTrackLookupButton(OpenTrackLookupBtn, null, snapshot, _settings, _localization, _theme);

    private void OpenTrackLookupBtn_Click(object sender, RoutedEventArgs e)
        => OnAirBadgeVisuals.TryOpenTrackLookup(_player.Current, _settings);

    private void MuteBtn_Click(object sender, RoutedEventArgs e)
        => _player.ToggleMute();

    private void ApplyVolumeUi(double volume, bool isMuted, bool updateSlider)
    {
        var percent = (int)Math.Round(volume * 100);
        if (updateSlider && Math.Abs(VolumeSlider.Value - percent) >= 0.5)
        {
            _isSyncingVolume = true;
            VolumeSlider.Value = percent;
            _isSyncingVolume = false;
        }

        VolumeValueText.Text = $"{percent}%";
        VolumeValueText.Foreground = isMuted ? _theme.GetTextDisabledBrush() : _theme.GetTextSecondaryBrush();

        if (_lastRenderedMuted != isMuted)
        {
            _lastRenderedMuted = isMuted;
            MuteGlyph.Glyph = isMuted ? "\uE74F" : "\uE767";
            var muteLabel = isMuted ? _localization["Radio.Unmute"] : _localization["Radio.Mute"];
            AutomationProperties.SetName(MuteBtn, muteLabel);
            ToolTipService.SetToolTip(MuteBtn, muteLabel);
            _theme.RefreshInteractiveButton(MuteBtn);
        }
    }

    private void VolumeSlider_ValueChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        if (_isSyncingVolume)
        {
            return;
        }

        _isUpdatingSliderFromInput = true;
        try
        {
            var percent = (int)Math.Round(e.NewValue);
            VolumeValueText.Text = $"{percent}%";
            _player.SetVolume(e.NewValue / 100.0);
        }
        finally
        {
            _isUpdatingSliderFromInput = false;
        }
    }

    private void VolumeSlider_PointerWheelChanged(object sender, PointerRoutedEventArgs e)
        => OnAirBadgeVisuals.HandleVolumeSliderPointerWheel(VolumeSlider, e);

    private void PinBtn_Click(object sender, RoutedEventArgs e)
    {
        var next = !_settings.GetOption(RadioModule.MiniAlwaysOnTopOptionKey, true);
        _settings.SetOption(RadioModule.MiniAlwaysOnTopOptionKey, next);
        MainWindow.Instance?.ApplyMiniAlwaysOnTop();
        _theme.RefreshInteractiveButton(PinBtn);
    }

    private void ExpandBtn_Click(object sender, RoutedEventArgs e)
        => MainWindow.Instance?.ToggleMiniPlayer();
}
