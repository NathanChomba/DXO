using System;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using DXO.UI.Services;

namespace DXO.UI.Controls;

/// The "Live" tag with its hold-Circle ring (see LiveInput).
public sealed partial class LiveCue : UserControl
{
    public LiveCue()
    {
        InitializeComponent();
        LiveInput.Changed += () => DispatcherQueue.TryEnqueue(Show);
        Show();
    }

    private void Show()
    {
        Visibility = LiveInput.IsLive ? Visibility.Visible : Visibility.Collapsed;
        double p = LiveInput.HoldProgress;
        // 26 px ring, 2.5 px stroke: length in stroke widths.
        double len = Math.PI * (26 - 2.5) / 2.5;
        Ring.Visibility = p > 0 ? Visibility.Visible : Visibility.Collapsed;
        Ring.StrokeDashArray = new DoubleCollection { Math.Max(0.01, len * p), len + 1 };
        HoldText.Text = p > 0 ? "Keep holding" : $"Hold {LiveInput.HoldTime.TotalSeconds:0.#} s to leave";
    }

    private void Exit_Click(object sender, RoutedEventArgs e) => LiveInput.Stop();
}
