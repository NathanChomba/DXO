using System;
using System.Collections.Generic;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Navigation;
using DXO.UI.Services;
using DXO.UI.ViewModels;

namespace DXO.UI.Views;

/// Sticks and triggers for the profile the selected controller runs.
/// Every edit applies live; the file is written a moment after the last change.
/// Undo walks back through this visit's edits.
public sealed partial class SticksPage : Page, ILivePage
{
    private ProfileModel? _model;
    private bool _loading = true;
    private readonly Stack<string> _undo = new();
    private string _lastJson = "";
    private readonly DispatcherTimer _saveTimer = new() { Interval = TimeSpan.FromMilliseconds(700) };

    public SticksPage()
    {
        InitializeComponent();
        _saveTimer.Tick += (_, _) => { _saveTimer.Stop(); SaveNow(); };
        LeftStick.Changed += Edited;
        RightStick.Changed += Edited;
        _loading = false;
    }

    public bool AutoLive => false;

    private void GoLive_Click(object sender, RoutedEventArgs e) => LiveInput.Start();

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        LiveInput.Enter(this);
        App.Device.StateUpdated += OnState;
        Load();
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e)
    {
        App.Device.StateUpdated -= OnState;
        LiveInput.Leave(this);
        if (_saveTimer.IsEnabled) { _saveTimer.Stop(); SaveNow(); }
    }

    private void Load()
    {
        _model = ProfileStore.Active();
        bool has = _model is not null;
        LeftStick.IsEnabled = RightStick.IsEnabled = TrigStart.IsEnabled = TrigFull.IsEnabled = has;
        if (_model is null) { SaveStatus.Text = "No controller connected"; return; }
        _loading = true;
        LeftStick.Load(_model.LeftStick);
        RightStick.Load(_model.RightStick);
        TrigStart.Value = Math.Clamp(_model.TriggerDeadzone, 0, 0.3);
        TrigFull.Value = Math.Clamp(_model.TriggerOuter, 0.5, 1);
        _loading = false;
        ShowTrigStart();
        _lastJson = _model.ToJson();
        _undo.Clear();
        UndoButton.IsEnabled = false;
        SaveStatus.Text = $"Editing \"{_model.Name}\"";
    }

    private void TrigStart_Changed(object sender, RangeBaseValueChangedEventArgs e)
    {
        if (TrigStartValue is null || TrigFullValue is null) return;
        ShowTrigStart();
        Edited();
    }

    private void ShowTrigStart()
    {
        TrigStartValue.Text = $"{TrigStart.Value * 100:0}%";
        TrigFullValue.Text = $"{TrigFull.Value * 100:0}%";
    }

    private void Edited()
    {
        if (_loading || _model is null) return;
        LeftStick.Read(_model.LeftStick);
        RightStick.Read(_model.RightStick);
        _model.TriggerDeadzone = (float)Math.Round(TrigStart.Value, 2);
        _model.TriggerOuter = (float)Math.Round(Math.Max(TrigFull.Value, TrigStart.Value + 0.05), 2);
        var json = _model.ToJson();
        if (json == _lastJson) return;
        _undo.Push(_lastJson);
        _lastJson = json;
        UndoButton.IsEnabled = true;
        ApplyLive();
    }

    private void ApplyLive()
    {
        if (_model is null) return;
        SaveStatus.Text = ProfileStore.ApplyActive(_model) ? $"Editing \"{_model.Name}\"" : "The engine didn't accept that change";
        _saveTimer.Stop();
        _saveTimer.Start();
    }

    private void SaveNow()
    {
        if (_model is null) return;
        if (!ProfileStore.Save(_model)) SaveStatus.Text = $"Couldn't save \"{_model.Name}\"";
    }

    private void Undo_Click(object sender, RoutedEventArgs e)
    {
        if (_undo.Count == 0) return;
        var back = ProfileModel.FromJson(_undo.Pop());
        if (back is null) return;
        _model = back;
        _lastJson = back.ToJson();
        _loading = true;
        LeftStick.Load(back.LeftStick);
        RightStick.Load(back.RightStick);
        TrigStart.Value = Math.Clamp(back.TriggerDeadzone, 0, 0.3);
        TrigFull.Value = Math.Clamp(back.TriggerOuter, 0.5, 1);
        _loading = false;
        ShowTrigStart();
        UndoButton.IsEnabled = _undo.Count > 0;
        ApplyLive();
    }

    /// Live view from the throttled UI snapshot (~30 Hz), never the input path.
    private void OnState(Native.DxoState s)
    {
        LeftStick.ShowLive(s.LX, s.LY);
        RightStick.ShowLive(s.RX, s.RY);
        ShowTrigger(s.L2, L2Track, L2Dead, L2Fill, L2Mark, L2Full, L2FullMark, L2Value);
        ShowTrigger(s.R2, R2Track, R2Dead, R2Fill, R2Mark, R2Full, R2FullMark, R2Value);
    }

    private void ShowTrigger(float v, FrameworkElement track, FrameworkElement dead, FrameworkElement fill, FrameworkElement mark,
                             FrameworkElement full, FrameworkElement fullMark, TextBlock value)
    {
        double w = track.ActualWidth;
        if (w <= 0) return;
        double start = TrigStart.Value;
        dead.Width = start * w;
        mark.Margin = new Thickness(start * w - 1, 0, 0, 0);
        double outer = Math.Max(TrigFull.Value, start + 0.01);
        full.Width = (1 - outer) * w;
        fullMark.Margin = new Thickness(outer * w - 1, 0, 0, 0);
        double used = v <= start ? 0 : Math.Min(1, (v - start) / (outer - start));
        fill.Width = Math.Max(0, v * w);
        fill.Opacity = v <= start ? 0.35 : 1;
        value.Text = $"{v * 100:0}% → {used * 100:0}%";
    }
}
