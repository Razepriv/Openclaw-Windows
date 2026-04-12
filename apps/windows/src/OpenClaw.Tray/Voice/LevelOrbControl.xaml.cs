using System.Runtime.Versioning;
using System.Windows;
using System.Windows.Controls;

namespace OpenClaw.Tray.Voice;

/// <summary>
/// Animated orb that pulses with the mic RMS level. Used by the
/// <see cref="VoiceWakeOverlayWindow"/> to give the user visual feedback that
/// the app is listening.
/// </summary>
[SupportedOSPlatform("windows")]
public partial class LevelOrbControl : UserControl
{
    public static readonly DependencyProperty LevelProperty = DependencyProperty.Register(
        nameof(Level), typeof(double), typeof(LevelOrbControl),
        new PropertyMetadata(0.0, OnLevelChanged));

    public LevelOrbControl()
    {
        InitializeComponent();
    }

    /// <summary>Normalized RMS level, 0..1. Scales the inner orb and outer glow.</summary>
    public double Level
    {
        get => (double)GetValue(LevelProperty);
        set => SetValue(LevelProperty, value);
    }

    private static void OnLevelChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not LevelOrbControl self) return;
        double level = Math.Clamp((double)e.NewValue, 0.0, 1.0);

        // Inner orb scales from 0.6 → 1.2 of base size
        double scale = 0.6 + (level * 0.6);
        self.InnerOrb.Width = 30 * scale;
        self.InnerOrb.Height = 30 * scale;

        // Outer glow opacity grows with level
        self.OuterGlow.Opacity = 0.2 + (level * 0.5);

        // Level ring stroke thickness tracks level
        self.LevelRing.StrokeThickness = 2 + (level * 4);
    }
}
