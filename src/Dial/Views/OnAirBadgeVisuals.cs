using System.Diagnostics;
using Chassis.Core.Localization;
using Chassis.Core.Settings;
using Chassis.UI.Theme;
using Dial.Modules.Radio;
using Microsoft.UI;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;
using Windows.UI;

namespace Dial.Views;

internal sealed record OnAirStudioPalette(
    SolidColorBrush TextBrush,
    SolidColorBrush DotCoreBrush,
    SolidColorBrush DotHaloBrush,
    SolidColorBrush BadgeBorderBrush,
    RadialGradientBrush BadgeBgBrush,
    RadialGradientBrush OuterGlowBrush);

internal sealed record BitrateBadgePalette(
    SolidColorBrush TextBrush,
    RadialGradientBrush OuterGlowBrush);

internal static class OnAirBadgeVisuals
{
    internal const double GlowRestOpacity = 0.44;
    internal const double DotHaloRestOpacity = 0.46;
    internal const double GlowRestScale = 0.94;
    internal const double DotHaloRestScale = 0.92;

    private static OnAirStudioPalette? _lightPalette;
    private static OnAirStudioPalette? _darkPalette;
    private static readonly Dictionary<(int Tier, bool IsDark), BitrateBadgePalette> BitratePalettes = [];
    private static readonly FontFamily SegoeFluentIconsFont = new("Segoe Fluent Icons");
    private static readonly FontFamily SegoeUiEmojiFont = new("Segoe UI Emoji");

    /// <summary>
    /// Applies a Fluent icon glyph or standard emoji to a <see cref="FontIcon"/> with the matching font family.
    /// </summary>
    public static void ApplyStationGlyph(FontIcon target, string? glyph)
    {
        var normalized = RadioStationIconCatalog.NormalizeGlyph(glyph);
        target.Glyph = normalized;
        target.FontFamily = RadioStationIconCatalog.IsFluentGlyph(normalized)
            ? SegoeFluentIconsFont
            : SegoeUiEmojiFont;
    }

    /// <summary>
    /// Steps a volume slider by 5% increments (0, 5, 10, ..., 100) on mouse wheel input.
    /// </summary>
    public static void HandleVolumeSliderPointerWheel(Slider slider, PointerRoutedEventArgs e)
    {
        var delta = e.GetCurrentPoint(slider).Properties.MouseWheelDelta;
        if (delta == 0)
        {
            return;
        }

        var next = RadioVolumeHelper.StepVolumePercent(slider.Value, delta);
        if (Math.Abs(slider.Value - next) >= 0.01)
        {
            slider.Value = next;
        }

        e.Handled = true;
    }

    /// <summary>
    /// Applies Fluent 2 Layer 2 dialog corner radius and adaptive accent primary button styling.
    /// </summary>
    public static void ApplyFluentDialogChrome(ContentDialog dialog, ThemeManager theme)
    {
        dialog.CornerRadius = new CornerRadius(8);

        var accent = theme.GetAdaptiveAccentBrush();
        var primaryStyle = new Style(typeof(Button));
        primaryStyle.Setters.Add(new Setter(Control.BackgroundProperty, accent));
        primaryStyle.Setters.Add(new Setter(Control.ForegroundProperty, new SolidColorBrush(Colors.White)));
        primaryStyle.Setters.Add(new Setter(Control.BorderBrushProperty, accent));
        primaryStyle.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(1)));
        primaryStyle.Setters.Add(new Setter(Control.CornerRadiusProperty, new CornerRadius(6)));
        primaryStyle.Setters.Add(new Setter(Control.FontWeightProperty, Microsoft.UI.Text.FontWeights.SemiBold));
        dialog.PrimaryButtonStyle = primaryStyle;
    }

    public static OnAirStudioPalette GetPalette(bool isDark)
        => isDark
            ? (_darkPalette ??= CreatePalette(isDark: true))
            : (_lightPalette ??= CreatePalette(isDark: false));

    /// <summary>
    /// Returns a subtle tinted palette for a station bitrate badge (<=128 red, 129-255 green, >=256 gold).
    /// </summary>
    public static BitrateBadgePalette GetBitratePalette(int bitrateKbps, bool isDark)
    {
        var tier = bitrateKbps <= 128 ? 0 : bitrateKbps < 256 ? 1 : 2;
        if (BitratePalettes.TryGetValue((tier, isDark), out var cached))
        {
            return cached;
        }

        var palette = tier switch
        {
            0 => CreateBitratePalette(
                textColor: isDark ? Color.FromArgb(0xFF, 0xF8, 0x83, 0x89) : Color.FromArgb(0xFF, 0xB4, 0x23, 0x2A),
                tintRgb: isDark ? Color.FromArgb(0xFF, 0xFF, 0x32, 0x3C) : Color.FromArgb(0xFF, 0xE6, 0x22, 0x2C),
                isDark: isDark),
            1 => CreateBitratePalette(
                textColor: isDark ? Color.FromArgb(0xFF, 0x6E, 0xE7, 0xA0) : Color.FromArgb(0xFF, 0x15, 0x80, 0x3D),
                tintRgb: isDark ? Color.FromArgb(0xFF, 0x22, 0xC5, 0x5E) : Color.FromArgb(0xFF, 0x16, 0xA3, 0x4A),
                isDark: isDark),
            _ => CreateBitratePalette(
                textColor: isDark ? Color.FromArgb(0xFF, 0xFC, 0xD3, 0x4D) : Color.FromArgb(0xFF, 0xB4, 0x53, 0x09),
                tintRgb: isDark ? Color.FromArgb(0xFF, 0xF5, 0x9E, 0x0B) : Color.FromArgb(0xFF, 0xD9, 0x77, 0x06),
                isDark: isDark)
        };

        BitratePalettes[(tier, isDark)] = palette;
        return palette;
    }

    public static void ApplyBitrateBadge(Border glow, TextBlock text, int bitrateKbps, bool isDark)
    {
        var palette = GetBitratePalette(bitrateKbps, isDark);
        text.Text = $"{bitrateKbps} kbps";
        text.Foreground = palette.TextBrush;
        glow.Background = palette.OuterGlowBrush;
    }

    private static BitrateBadgePalette CreateBitratePalette(Color textColor, Color tintRgb, bool isDark)
    {
        Color WithAlpha(byte a) => Color.FromArgb(a, tintRgb.R, tintRgb.G, tintRgb.B);

        var outerGlow = new RadialGradientBrush
        {
            Center = new Point(0.5, 0.5),
            GradientOrigin = new Point(0.5, 0.5),
            RadiusX = 0.5,
            RadiusY = 0.5
        };
        outerGlow.GradientStops.Add(new GradientStop { Offset = 0.0, Color = WithAlpha(isDark ? (byte)0x42 : (byte)0x30) });
        outerGlow.GradientStops.Add(new GradientStop { Offset = 0.36, Color = WithAlpha(isDark ? (byte)0x22 : (byte)0x18) });
        outerGlow.GradientStops.Add(new GradientStop { Offset = 0.70, Color = WithAlpha(isDark ? (byte)0x0C : (byte)0x08) });
        outerGlow.GradientStops.Add(new GradientStop { Offset = 1.0, Color = WithAlpha(0x00) });

        return new BitrateBadgePalette(
            TextBrush: new SolidColorBrush(textColor),
            OuterGlowBrush: outerGlow);
    }

    public static void ApplyStatusBadge(
        Border glow,
        Border badge,
        Ellipse dotHalo,
        Ellipse dotCore,
        TextBlock badgeText,
        RadioPlaybackState state,
        ThemeManager theme,
        ILocalizationService localization,
        Brush? idleForeground = null,
        bool manageGlowVisibility = false)
    {
        if (state == RadioPlaybackState.Playing)
        {
            var onAir = GetPalette(theme.IsDarkTheme);
            badgeText.Text = localization["Radio.Status.Live"];
            badgeText.CharacterSpacing = 45;
            badgeText.Foreground = onAir.TextBrush;
            dotCore.Fill = onAir.DotCoreBrush;
            dotHalo.Fill = onAir.DotHaloBrush;
            dotHalo.Visibility = Visibility.Visible;
            badge.BorderBrush = onAir.BadgeBorderBrush;
            badge.Background = onAir.BadgeBgBrush;
            glow.Background = onAir.OuterGlowBrush;
            glow.Visibility = Visibility.Visible;
            return;
        }

        var (statusLabel, statusBrush, isOffAir) = state switch
        {
            RadioPlaybackState.Buffering => (localization["Radio.Status.Buffering"], theme.GetCautionBrush(), false),
            RadioPlaybackState.Error => (localization["Radio.Status.Error"], theme.GetCriticalBrush(), false),
            _ => (localization["Radio.Status.Live"], idleForeground ?? theme.GetTextSecondaryBrush(), true)
        };

        badgeText.Text = statusLabel;
        badgeText.CharacterSpacing = isOffAir ? 45 : 0;
        badgeText.Foreground = statusBrush;
        dotCore.Fill = statusBrush;
        if (!manageGlowVisibility)
        {
            dotHalo.Visibility = Visibility.Collapsed;
            glow.Visibility = Visibility.Collapsed;
        }

        badge.BorderBrush = statusBrush;
        badge.Background = theme.GetCardBackgroundBrush();
    }

    /// <summary>
    /// Plays a quick tactile scale pop on the play/pause button when clicked.
    /// </summary>
    public static void AnimatePlayPauseClick(Button button, bool animationsEnabled)
    {
        if (!animationsEnabled)
        {
            return;
        }

        if (button.RenderTransform is not ScaleTransform scale)
        {
            scale = new ScaleTransform { ScaleX = 1.0, ScaleY = 1.0 };
            button.RenderTransformOrigin = new Windows.Foundation.Point(0.5, 0.5);
            button.RenderTransform = scale;
        }

        var sb = new Storyboard();
        foreach (var prop in new[] { "ScaleX", "ScaleY" })
        {
            var anim = new DoubleAnimationUsingKeyFrames();
            anim.KeyFrames.Add(new EasingDoubleKeyFrame { KeyTime = TimeSpan.FromMilliseconds(0), Value = 1.0 });
            anim.KeyFrames.Add(new EasingDoubleKeyFrame { KeyTime = TimeSpan.FromMilliseconds(60), Value = 0.88 });
            anim.KeyFrames.Add(new EasingDoubleKeyFrame { KeyTime = TimeSpan.FromMilliseconds(130), Value = 1.05 });
            anim.KeyFrames.Add(new EasingDoubleKeyFrame { KeyTime = TimeSpan.FromMilliseconds(190), Value = 1.0 });
            Storyboard.SetTarget(anim, scale);
            Storyboard.SetTargetProperty(anim, prop);
            sb.Children.Add(anim);
        }

        sb.Begin();
    }

    private static OnAirStudioPalette CreatePalette(bool isDark)
    {
        var textColor = isDark
            ? Color.FromArgb(0xFF, 0xFF, 0x5C, 0x64)
            : Color.FromArgb(0xFF, 0xCC, 0x14, 0x1D);
        var dotCoreColor = isDark
            ? Color.FromArgb(0xFF, 0xFF, 0x3B, 0x44)
            : Color.FromArgb(0xFF, 0xE6, 0x19, 0x24);
        var dotHaloColor = isDark
            ? Color.FromArgb(0xB8, 0xFF, 0x38, 0x30)
            : Color.FromArgb(0x98, 0xFF, 0x2B, 0x26);
        var badgeBorderColor = isDark
            ? Color.FromArgb(0x68, 0xFF, 0x4D, 0x57)
            : Color.FromArgb(0x45, 0xE0, 0x1E, 0x28);

        var badgeBg = new RadialGradientBrush
        {
            Center = new Point(0.5, 0.5),
            GradientOrigin = new Point(0.5, 0.5),
            RadiusX = 0.65,
            RadiusY = 0.75
        };
        badgeBg.GradientStops.Add(new GradientStop
        {
            Offset = 0.0,
            Color = isDark ? Color.FromArgb(0x36, 0xFF, 0x29, 0x34) : Color.FromArgb(0x26, 0xFF, 0x2A, 0x32)
        });
        badgeBg.GradientStops.Add(new GradientStop
        {
            Offset = 0.7,
            Color = isDark ? Color.FromArgb(0x22, 0xFF, 0x24, 0x2E) : Color.FromArgb(0x16, 0xFF, 0x2A, 0x32)
        });
        badgeBg.GradientStops.Add(new GradientStop
        {
            Offset = 1.0,
            Color = isDark ? Color.FromArgb(0x16, 0xD9, 0x18, 0x22) : Color.FromArgb(0x0E, 0xE6, 0x19, 0x24)
        });

        // Warm incandescent lamp aura: calm ambient glow at GlowRestOpacity (0.44)
        // and rich crimson-red bloom when swelling toward 0.92-1.00.
        var outerGlow = new RadialGradientBrush
        {
            Center = new Point(0.5, 0.5),
            GradientOrigin = new Point(0.5, 0.5),
            RadiusX = 0.5,
            RadiusY = 0.5
        };
        outerGlow.GradientStops.Add(new GradientStop
        {
            Offset = 0.0,
            Color = isDark ? Color.FromArgb(0xA4, 0xFF, 0x3A, 0x2E) : Color.FromArgb(0x88, 0xFF, 0x2C, 0x28)
        });
        outerGlow.GradientStops.Add(new GradientStop
        {
            Offset = 0.36,
            Color = isDark ? Color.FromArgb(0x5E, 0xFF, 0x2A, 0x34) : Color.FromArgb(0x4A, 0xFF, 0x2A, 0x34)
        });
        outerGlow.GradientStops.Add(new GradientStop
        {
            Offset = 0.70,
            Color = isDark ? Color.FromArgb(0x22, 0xFF, 0x33, 0x3B) : Color.FromArgb(0x1A, 0xFF, 0x36, 0x3E)
        });
        outerGlow.GradientStops.Add(new GradientStop
        {
            Offset = 1.0,
            Color = Color.FromArgb(0x00, 0xFF, 0x38, 0x40)
        });

        return new OnAirStudioPalette(
            TextBrush: new SolidColorBrush(textColor),
            DotCoreBrush: new SolidColorBrush(dotCoreColor),
            DotHaloBrush: new SolidColorBrush(dotHaloColor),
            BadgeBorderBrush: new SolidColorBrush(badgeBorderColor),
            BadgeBgBrush: badgeBg,
            OuterGlowBrush: outerGlow);
    }

    public static string FormatDuration(TimeSpan ts)
        => ts.TotalHours >= 1
            ? $"{(int)ts.TotalHours}:{ts.Minutes:00}:{ts.Seconds:00}"
            : $"{ts.Minutes}:{ts.Seconds:00}";

    public static string FormatStationDisplayName(RadioStation station, int index, bool showNumbers)
        => showNumbers ? $"{index + 1:00}. {station.Name}" : station.Name;

    public static void ApplyTransportButtonState(
        FontIcon playPauseGlyph,
        Button playPauseBtn,
        FontIcon muteGlyph,
        Button muteBtn,
        bool isLiveOrBuffering,
        bool isMuted,
        ILocalizationService localization)
    {
        playPauseGlyph.Glyph = isLiveOrBuffering ? "\uE769" : "\uE768";
        var playLabel = isLiveOrBuffering ? localization["Radio.Stop"] : localization["Radio.Play"];
        AutomationProperties.SetName(playPauseBtn, playLabel);
        ToolTipService.SetToolTip(playPauseBtn, playLabel);

        muteGlyph.Glyph = isMuted ? "\uE74F" : "\uE767";
        var muteLabel = isMuted ? localization["Radio.Unmute"] : localization["Radio.Mute"];
        AutomationProperties.SetName(muteBtn, muteLabel);
        ToolTipService.SetToolTip(muteBtn, muteLabel);
    }

    public static void UpdateTrackLookupButton(
        Button lookupBtn,
        TextBlock? lookupLabel,
        RadioStateSnapshot snapshot,
        ISettingsService settings,
        ILocalizationService localization,
        ThemeManager theme)
    {
        var enabled = settings.GetOption(RadioOptions.TrackLookupEnabled, true);
        var hasTrack = snapshot.State != RadioPlaybackState.Error && !string.IsNullOrWhiteSpace(snapshot.NowPlaying);

        if (!enabled || !hasTrack)
        {
            lookupBtn.Visibility = Visibility.Collapsed;
            return;
        }

        var serviceId = settings.GetOption(RadioOptions.TrackLookupService, MusicLookupHelper.SpotifyId);
        var serviceName = MusicLookupHelper.GetDisplayName(serviceId);
        var tooltip = localization.GetString("Radio.TrackLookup.Tooltip", snapshot.NowPlaying!, serviceName);

        if (lookupLabel is not null)
        {
            lookupLabel.Text = serviceName;
        }

        AutomationProperties.SetName(lookupBtn, tooltip);
        ToolTipService.SetToolTip(lookupBtn, tooltip);
        lookupBtn.Visibility = Visibility.Visible;
        theme.RefreshInteractiveButton(lookupBtn);
    }

    public static void TryOpenTrackLookup(RadioStateSnapshot snapshot, ISettingsService settings)
    {
        var serviceId = settings.GetOption(RadioOptions.TrackLookupService, MusicLookupHelper.SpotifyId);
        var url = MusicLookupHelper.BuildSearchUrl(serviceId, snapshot.NowPlaying);
        if (string.IsNullOrEmpty(url))
        {
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch
        {
            // Ignore shell launch errors on systems without an associated browser handler.
        }
    }
}

/// <summary>
/// Schedules subtle, warm studio-lamp glow swells every 2-5 seconds (warm-up, brief linger, slow cool-down)
/// while a view is loaded and playing, and cleans up immediately on unload or stop.
/// </summary>
internal sealed class OnAirGlowPulseController
{
    private static readonly TimeSpan FadeInDuration = TimeSpan.FromMilliseconds(320);
    private static readonly TimeSpan FadeOutDuration = TimeSpan.FromMilliseconds(280);

    private readonly DispatcherQueueTimer _timer;
    private readonly Func<bool> _animationsEnabled;
    private readonly List<(UIElement Glow, UIElement? DotHalo)> _targets = [];

    private Storyboard? _activeStoryboard;
    private bool _isActive;
    private bool _isFadingOut;
    private int _cycleToken;

    public OnAirGlowPulseController(DispatcherQueue dispatcherQueue, Func<bool> animationsEnabled)
    {
        _animationsEnabled = animationsEnabled;
        _timer = dispatcherQueue.CreateTimer();
        _timer.IsRepeating = false;
        _timer.Tick += OnTimerTick;
    }

    public void Update(bool isLiveAndVisible, IEnumerable<(UIElement Glow, UIElement? DotHalo)> targets)
    {
        var nextTargets = targets.ToList();
        if (nextTargets.Count == 0)
        {
            _targets.Clear();
            Stop(collapseTargets: false);
            return;
        }

        if (!isLiveAndVisible)
        {
            FadeOut(nextTargets);
            return;
        }

        if (!_animationsEnabled())
        {
            _isActive = true;
            _isFadingOut = false;
            _cycleToken++;
            _timer.Stop();
            StopActiveStoryboard();
            _targets.Clear();
            _targets.AddRange(nextTargets);
            ApplyRestState(showTargets: true);
            return;
        }

        var wasActive = _isActive;
        var wasFadingOut = _isFadingOut;
        var targetsChanged = _targets.Count != nextTargets.Count ||
                             !_targets.SequenceEqual(nextTargets);

        if (targetsChanged)
        {
            var previousSet = _targets.ToHashSet();
            _targets.Clear();
            _targets.AddRange(nextTargets);

            if (wasActive && !wasFadingOut)
            {
                StopActiveStoryboard();
                foreach (var (glow, dotHalo) in _targets)
                {
                    if (!previousSet.Contains((glow, dotHalo)))
                    {
                        glow.Visibility = Visibility.Visible;
                        glow.Opacity = OnAirBadgeVisuals.GlowRestOpacity;
                        var glowScale = EnsureScaleTransform(glow, OnAirBadgeVisuals.GlowRestScale);
                        glowScale.ScaleX = OnAirBadgeVisuals.GlowRestScale;
                        glowScale.ScaleY = OnAirBadgeVisuals.GlowRestScale;

                        if (dotHalo is not null)
                        {
                            dotHalo.Visibility = Visibility.Visible;
                            dotHalo.Opacity = OnAirBadgeVisuals.DotHaloRestOpacity;
                            var haloScale = EnsureScaleTransform(dotHalo, OnAirBadgeVisuals.DotHaloRestScale);
                            haloScale.ScaleX = OnAirBadgeVisuals.DotHaloRestScale;
                            haloScale.ScaleY = OnAirBadgeVisuals.DotHaloRestScale;
                        }
                    }
                }
            }
        }

        if (!wasActive || wasFadingOut)
        {
            _isActive = true;
            _isFadingOut = false;
            StartFadeIn();
            return;
        }

        if (_activeStoryboard is null && !_timer.IsRunning)
        {
            ScheduleNextPulse();
        }
    }

    public void Stop() => Stop(collapseTargets: false);

    private void Stop(bool collapseTargets)
    {
        _isActive = false;
        _isFadingOut = false;
        _cycleToken++;
        _timer.Stop();
        StopActiveStoryboard();

        if (collapseTargets)
        {
            ApplyHiddenState(_targets);
        }
        else
        {
            ApplyRestState(showTargets: false);
        }
    }

    private void FadeOut(List<(UIElement Glow, UIElement? DotHalo)> nextTargets)
    {
        // Already fading out on the same state — let the transition finish smoothly.
        if (_isFadingOut)
        {
            return;
        }

        var hadActiveGlow = _isActive;
        _isActive = false;
        _timer.Stop();

        var activeTargets = nextTargets
            .Where(t => t.Glow.Visibility == Visibility.Visible && t.Glow.Opacity > 0.001)
            .ToList();

        _targets.Clear();
        _targets.AddRange(nextTargets);

        if (!_animationsEnabled() || activeTargets.Count == 0)
        {
            _isFadingOut = false;
            _cycleToken++;
            StopActiveStoryboard();
            if (hadActiveGlow || activeTargets.Count > 0)
            {
                ApplyHiddenState(_targets);
            }
            return;
        }

        // Capture current opacities before stopping the active storyboard so the fade-out continues seamlessly.
        var snapshots = activeTargets
            .Select(t => (
                t.Glow,
                GlowOpacity: Math.Clamp(t.Glow.Opacity, 0.0, 1.0),
                GlowScale: EnsureScaleTransform(t.Glow, OnAirBadgeVisuals.GlowRestScale).ScaleX,
                t.DotHalo,
                HaloOpacity: t.DotHalo is not null ? Math.Clamp(t.DotHalo.Opacity, 0.0, 1.0) : 0.0,
                HaloScale: t.DotHalo is not null ? EnsureScaleTransform(t.DotHalo, OnAirBadgeVisuals.DotHaloRestScale).ScaleX : OnAirBadgeVisuals.DotHaloRestScale))
            .ToList();

        StopActiveStoryboard();
        _isFadingOut = true;
        var token = ++_cycleToken;

        var sb = new Storyboard();
        foreach (var item in snapshots)
        {
            AddFadeCurve(sb, item.Glow, nameof(UIElement.Opacity), item.GlowOpacity, 0.0, FadeOutDuration);
            var glowScale = EnsureScaleTransform(item.Glow, OnAirBadgeVisuals.GlowRestScale);
            AddFadeCurve(sb, glowScale, nameof(ScaleTransform.ScaleX), item.GlowScale, OnAirBadgeVisuals.GlowRestScale, FadeOutDuration);
            AddFadeCurve(sb, glowScale, nameof(ScaleTransform.ScaleY), item.GlowScale, OnAirBadgeVisuals.GlowRestScale, FadeOutDuration);

            if (item.DotHalo is not null)
            {
                AddFadeCurve(sb, item.DotHalo, nameof(UIElement.Opacity), item.HaloOpacity, 0.0, FadeOutDuration);
                var haloScale = EnsureScaleTransform(item.DotHalo, OnAirBadgeVisuals.DotHaloRestScale);
                AddFadeCurve(sb, haloScale, nameof(ScaleTransform.ScaleX), item.HaloScale, OnAirBadgeVisuals.DotHaloRestScale, FadeOutDuration);
                AddFadeCurve(sb, haloScale, nameof(ScaleTransform.ScaleY), item.HaloScale, OnAirBadgeVisuals.DotHaloRestScale, FadeOutDuration);
            }
        }

        sb.Completed += (_, _) =>
        {
            if (ReferenceEquals(_activeStoryboard, sb))
            {
                _activeStoryboard = null;
            }

            if (token != _cycleToken || _isActive)
            {
                return;
            }

            _isFadingOut = false;
            ApplyHiddenState(activeTargets);
        };

        _activeStoryboard = sb;
        sb.Begin();
    }

    private void StartFadeIn()
    {
        var snapshots = _targets
            .Select(t => (
                t.Glow,
                StartGlowOpacity: t.Glow.Visibility == Visibility.Visible ? Math.Clamp(t.Glow.Opacity, 0.0, 1.0) : 0.0,
                t.DotHalo,
                StartHaloOpacity: t.DotHalo is not null && t.DotHalo.Visibility == Visibility.Visible ? Math.Clamp(t.DotHalo.Opacity, 0.0, 1.0) : 0.0))
            .ToList();

        StopActiveStoryboard();
        _timer.Stop();
        var token = ++_cycleToken;

        var sb = new Storyboard();
        foreach (var item in snapshots)
        {
            item.Glow.Visibility = Visibility.Visible;
            item.Glow.Opacity = item.StartGlowOpacity;
            var glowScale = EnsureScaleTransform(item.Glow, OnAirBadgeVisuals.GlowRestScale);
            glowScale.ScaleX = OnAirBadgeVisuals.GlowRestScale;
            glowScale.ScaleY = OnAirBadgeVisuals.GlowRestScale;

            AddFadeCurve(sb, item.Glow, nameof(UIElement.Opacity),
                item.StartGlowOpacity, OnAirBadgeVisuals.GlowRestOpacity, FadeInDuration);

            if (item.DotHalo is not null)
            {
                item.DotHalo.Visibility = Visibility.Visible;
                item.DotHalo.Opacity = item.StartHaloOpacity;
                var haloScale = EnsureScaleTransform(item.DotHalo, OnAirBadgeVisuals.DotHaloRestScale);
                haloScale.ScaleX = OnAirBadgeVisuals.DotHaloRestScale;
                haloScale.ScaleY = OnAirBadgeVisuals.DotHaloRestScale;

                AddFadeCurve(sb, item.DotHalo, nameof(UIElement.Opacity),
                    item.StartHaloOpacity, OnAirBadgeVisuals.DotHaloRestOpacity, FadeInDuration);
            }
        }

        sb.Completed += (_, _) =>
        {
            if (ReferenceEquals(_activeStoryboard, sb))
            {
                _activeStoryboard = null;
            }

            if (token != _cycleToken || !_isActive)
            {
                return;
            }

            ApplyRestState(showTargets: true);
            ScheduleNextPulse();
        };

        _activeStoryboard = sb;
        sb.Begin();
    }

    private void ScheduleNextPulse()
    {
        if (!_isActive)
        {
            return;
        }

        _timer.Stop();
        _timer.Interval = TimeSpan.FromMilliseconds(Random.Shared.Next(2000, 5001));
        _timer.Start();
    }

    private void OnTimerTick(DispatcherQueueTimer sender, object args)
    {
        if (!_isActive || _targets.Count == 0 || !_animationsEnabled())
        {
            Stop();
            return;
        }

        StartLampGlow();
    }

    private void StartLampGlow()
    {
        StopActiveStoryboard();

        var token = ++_cycleToken;
        var peakGlow = 0.88 + (Random.Shared.NextDouble() * 0.12); // 0.88 .. 1.00
        var peakHalo = Math.Min(1.0, peakGlow + 0.04);
        var peakGlowScale = 1.12 + (Random.Shared.NextDouble() * 0.06); // 1.12 .. 1.18
        var peakHaloScale = 1.24 + (Random.Shared.NextDouble() * 0.10); // 1.24 .. 1.34

        var warmUpMs = 380 + Random.Shared.Next(140);      // 380-520ms warm-up
        var lingerMs = 260 + Random.Shared.Next(180);      // 260-440ms warm hold
        var coolDownMs = 950 + Random.Shared.Next(350);    // 950-1300ms gentle fade back
        var tPeak = TimeSpan.FromMilliseconds(warmUpMs);
        var tHold = TimeSpan.FromMilliseconds(warmUpMs + lingerMs);
        var tEnd = TimeSpan.FromMilliseconds(warmUpMs + lingerMs + coolDownMs);

        var sb = new Storyboard();
        foreach (var (glow, dotHalo) in _targets)
        {
            glow.Opacity = OnAirBadgeVisuals.GlowRestOpacity;
            var glowScale = EnsureScaleTransform(glow, OnAirBadgeVisuals.GlowRestScale);

            AddLampCurve(sb, glow, nameof(UIElement.Opacity),
                OnAirBadgeVisuals.GlowRestOpacity, peakGlow, peakGlow * 0.94, tPeak, tHold, tEnd);
            AddLampCurve(sb, glowScale, nameof(ScaleTransform.ScaleX),
                OnAirBadgeVisuals.GlowRestScale, peakGlowScale, peakGlowScale * 0.98, tPeak, tHold, tEnd);
            AddLampCurve(sb, glowScale, nameof(ScaleTransform.ScaleY),
                OnAirBadgeVisuals.GlowRestScale, peakGlowScale, peakGlowScale * 0.98, tPeak, tHold, tEnd);

            if (dotHalo is not null)
            {
                dotHalo.Opacity = OnAirBadgeVisuals.DotHaloRestOpacity;
                var haloScale = EnsureScaleTransform(dotHalo, OnAirBadgeVisuals.DotHaloRestScale);

                AddLampCurve(sb, dotHalo, nameof(UIElement.Opacity),
                    OnAirBadgeVisuals.DotHaloRestOpacity, peakHalo, peakHalo * 0.94, tPeak, tHold, tEnd);
                AddLampCurve(sb, haloScale, nameof(ScaleTransform.ScaleX),
                    OnAirBadgeVisuals.DotHaloRestScale, peakHaloScale, peakHaloScale * 0.98, tPeak, tHold, tEnd);
                AddLampCurve(sb, haloScale, nameof(ScaleTransform.ScaleY),
                    OnAirBadgeVisuals.DotHaloRestScale, peakHaloScale, peakHaloScale * 0.98, tPeak, tHold, tEnd);
            }
        }

        sb.Completed += (_, _) =>
        {
            if (ReferenceEquals(_activeStoryboard, sb))
            {
                _activeStoryboard = null;
            }

            if (token != _cycleToken || !_isActive)
            {
                return;
            }

            ApplyRestState();
            ScheduleNextPulse();
        };

        _activeStoryboard = sb;
        sb.Begin();
    }

    private static void AddLampCurve(
        Storyboard sb,
        DependencyObject target,
        string propertyPath,
        double restValue,
        double peakValue,
        double lingerValue,
        TimeSpan tPeak,
        TimeSpan tHold,
        TimeSpan tEnd)
    {
        var anim = new DoubleAnimationUsingKeyFrames();
        anim.KeyFrames.Add(new EasingDoubleKeyFrame
        {
            KeyTime = KeyTime.FromTimeSpan(tPeak),
            Value = peakValue,
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        });
        anim.KeyFrames.Add(new EasingDoubleKeyFrame
        {
            KeyTime = KeyTime.FromTimeSpan(tHold),
            Value = lingerValue,
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
        });
        anim.KeyFrames.Add(new EasingDoubleKeyFrame
        {
            KeyTime = KeyTime.FromTimeSpan(tEnd),
            Value = restValue,
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
        });

        Storyboard.SetTarget(anim, target);
        Storyboard.SetTargetProperty(anim, propertyPath);
        sb.Children.Add(anim);
    }

    private static void AddFadeCurve(
        Storyboard sb,
        DependencyObject target,
        string propertyPath,
        double fromValue,
        double toValue,
        TimeSpan duration)
    {
        var anim = new DoubleAnimation
        {
            From = fromValue,
            To = toValue,
            Duration = new Duration(duration),
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };

        Storyboard.SetTarget(anim, target);
        Storyboard.SetTargetProperty(anim, propertyPath);
        sb.Children.Add(anim);
    }

    private static ScaleTransform EnsureScaleTransform(UIElement element, double restScale)
    {
        element.RenderTransformOrigin = new Point(0.5, 0.5);
        if (element.RenderTransform is ScaleTransform existing)
        {
            return existing;
        }

        var created = new ScaleTransform { ScaleX = restScale, ScaleY = restScale };
        element.RenderTransform = created;
        return created;
    }

    private void StopActiveStoryboard()
    {
        if (_activeStoryboard is not null)
        {
            _activeStoryboard.Stop();
            _activeStoryboard = null;
        }
    }

    private void ApplyRestState(bool showTargets = false)
    {
        foreach (var (glow, dotHalo) in _targets)
        {
            if (showTargets)
            {
                glow.Visibility = Visibility.Visible;
            }

            glow.Opacity = OnAirBadgeVisuals.GlowRestOpacity;
            var glowScale = EnsureScaleTransform(glow, OnAirBadgeVisuals.GlowRestScale);
            glowScale.ScaleX = OnAirBadgeVisuals.GlowRestScale;
            glowScale.ScaleY = OnAirBadgeVisuals.GlowRestScale;

            if (dotHalo is not null)
            {
                if (showTargets)
                {
                    dotHalo.Visibility = Visibility.Visible;
                }

                dotHalo.Opacity = OnAirBadgeVisuals.DotHaloRestOpacity;
                var haloScale = EnsureScaleTransform(dotHalo, OnAirBadgeVisuals.DotHaloRestScale);
                haloScale.ScaleX = OnAirBadgeVisuals.DotHaloRestScale;
                haloScale.ScaleY = OnAirBadgeVisuals.DotHaloRestScale;
            }
        }
    }

    private static void ApplyHiddenState(IEnumerable<(UIElement Glow, UIElement? DotHalo)> targets)
    {
        foreach (var (glow, dotHalo) in targets)
        {
            glow.Opacity = 0.0;
            glow.Visibility = Visibility.Collapsed;
            var glowScale = EnsureScaleTransform(glow, OnAirBadgeVisuals.GlowRestScale);
            glowScale.ScaleX = OnAirBadgeVisuals.GlowRestScale;
            glowScale.ScaleY = OnAirBadgeVisuals.GlowRestScale;

            if (dotHalo is not null)
            {
                dotHalo.Opacity = 0.0;
                dotHalo.Visibility = Visibility.Collapsed;
                var haloScale = EnsureScaleTransform(dotHalo, OnAirBadgeVisuals.DotHaloRestScale);
                haloScale.ScaleX = OnAirBadgeVisuals.DotHaloRestScale;
                haloScale.ScaleY = OnAirBadgeVisuals.DotHaloRestScale;
            }
        }
    }
}
