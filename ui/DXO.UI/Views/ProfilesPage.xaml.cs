using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Navigation;
using DXO.UI.Native;
using DXO.UI.Services;
using DXO.UI.ViewModels;
using IOPath = System.IO.Path;

namespace DXO.UI.Views;

/// One row in the profile list.
public sealed class ProfileEntry
{
    public string Path { get; init; } = "";
    public ProfileModel Model { get; set; } = new();
    /// Players running it right now, e.g. [1, 3].
    public List<int> Players { get; init; } = new();
    public bool IsActive => Players.Count > 0;
    public string Badge => Players.Count == 0 ? "" : "Active · " + string.Join(", ", Players.Select(p => "P" + p));
    public Visibility BadgeVisibility => IsActive ? Visibility.Visible : Visibility.Collapsed;
    public string Subtitle
    {
        get
        {
            var parts = new List<string>();
            int remaps = Model.Bindings.Count + Model.Remap.Count(r => r.Count == 2) + Model.Chords.Count;
            if (remaps > 0) parts.Add(remaps == 1 ? "1 remap" : $"{remaps} remaps");
            if (Model.LeftStick.Curve.Type != "linear" || Model.RightStick.Curve.Type != "linear") parts.Add("custom stick curve");
            if (Model.Gyro.ToMouse) parts.Add("gyro aim");
            int games = Model.MatchProcess.Count;
            if (games > 0) parts.Add(games == 1 ? "1 linked game" : $"{games} linked games");
            return parts.Count == 0 ? "No changes" : string.Join(" · ", parts);
        }
    }
    public string Glyph => Model.Gyro.ToMouse || Model.Mouse.Touchpad ? "\uE962" : Model.MatchProcess.Count > 0 ? "\uE7FC" : "\uE81E";
}

/// One connected controller in the "Running on" list.
public sealed class PadUse
{
    public int Slot { get; init; }
    public string Label { get; init; } = "";
    public bool Running { get; init; }
    public string UseText => $"Use on P{Slot + 1}";
    public Visibility RunningVisibility => Running ? Visibility.Visible : Visibility.Collapsed;
    public Visibility UseVisibility => Running ? Visibility.Collapsed : Visibility.Visible;
}

/// My profiles: list on the left with who runs what, the selected profile on
/// the right. Rename and game links save as you make them; Use on Pn applies
/// it to that controller right away.
public sealed partial class ProfilesPage : Page
{
    private readonly List<ProfileEntry> _all = new();
    private readonly ObservableCollection<ProfileEntry> _shown = new();
    private ProfileEntry? _current;
    private bool _loading;

    public ProfilesPage()
    {
        _loading = true;
        InitializeComponent();
        _loading = false;
        List.ItemsSource = _shown;
    }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        App.Device.PadsChanged += OnPadsChanged;
        LoadList(selectName: null);
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e) => App.Device.PadsChanged -= OnPadsChanged;

    private void OnPadsChanged() => LoadList(_current?.Model.Name);

    // ================= list =================

    private void LoadList(string? selectName)
    {
        _all.Clear();
        var pads = App.Device.Pads.ToList();
        foreach (var (path, model) in ProfileStore.All())
            _all.Add(new ProfileEntry
            {
                Path = path, Model = model,
                Players = pads.Where(p => p.Profile == model.Name).Select(p => p.Slot + 1).ToList(),
            });
        var sel = pads.FirstOrDefault(p => p.IsSelected) ?? pads.FirstOrDefault();
        ApplyFilter(selectName ?? sel?.Profile ?? ProfileStore.Active()?.Name);
    }

    private void ApplyFilter(string? selectName)
    {
        string q = SearchBox.Text.Trim();
        bool linked = FilterLinked.IsChecked == true;
        _loading = true;
        _shown.Clear();
        foreach (var e in _all
                     .Where(x => q.Length == 0 || x.Model.Name.Contains(q, StringComparison.OrdinalIgnoreCase))
                     .Where(x => !linked || x.Model.MatchProcess.Count > 0)
                     .OrderByDescending(x => x.IsActive).ThenBy(x => x.Model.Name, StringComparer.OrdinalIgnoreCase))
            _shown.Add(e);
        var pick = _shown.FirstOrDefault(x => x.Model.Name == selectName) ?? _shown.FirstOrDefault();
        List.SelectedItem = pick;
        _loading = false;
        ShowDetail(pick);
    }

    private void Search_Changed(object sender, TextChangedEventArgs e) => ApplyFilter(_current?.Model.Name);

    private void Filter_Click(object sender, RoutedEventArgs e)
    {
        bool linked = ReferenceEquals(sender, FilterLinked);
        FilterLinked.IsChecked = linked;
        FilterAll.IsChecked = !linked;
        ApplyFilter(_current?.Model.Name);
    }

    private void List_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        ShowDetail(List.SelectedItem as ProfileEntry);
    }

    // ================= detail =================

    private void ShowDetail(ProfileEntry? entry)
    {
        _current = entry;
        Detail.Visibility = entry is null ? Visibility.Collapsed : Visibility.Visible;
        EmptyText.Visibility = entry is null ? Visibility.Visible : Visibility.Collapsed;
        if (entry is null) return;
        var m = entry.Model;
        _loading = true;
        NameBox.Text = m.Name;
        GamesBox.Text = string.Join(", ", m.MatchProcess);
        _loading = false;

        var pads = App.Device.Pads.ToList();
        PadRows.ItemsSource = pads.Select(p => new PadUse { Slot = p.Slot, Label = $"P{p.Number} · {p.Name}", Running = p.Profile == m.Name }).ToList();
        NoPads.Visibility = pads.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

        int remaps = m.Bindings.Count + m.Remap.Count(r => r.Count == 2) + m.Chords.Count;
        SumButtons.Text = remaps == 0 ? "None" : remaps.ToString();
        SumSticks.Text = StickSummary(m);
        SumTriggers.Text = $"from {m.TriggerDeadzone * 100:0}%";
        SumMotion.Text = m.Gyro.ToMouse ? "Gyro aim" : m.Gyro.CemuhookServer ? "Cemuhook" : "Off";
        DeleteButton.IsEnabled = !entry.IsActive;
        ToolTipService.SetToolTip(DeleteButton, entry.IsActive ? "Switch its controllers to another profile first" : "Delete this profile");
    }

    private static string StickSummary(ProfileModel m)
    {
        static string One(StickModel s) => s.Curve.Type switch { "linear" => "", "smooth" => "smooth", "power" => (s.Curve.Exponent ?? 1) >= 1 ? "precise" : "fast", _ => "custom" };
        string l = One(m.LeftStick), r = One(m.RightStick);
        if (l.Length == 0 && r.Length == 0) return "Linear";
        if (l == r) return $"Both {l}";
        return string.Join(", ", new[] { l.Length > 0 ? $"L {l}" : "", r.Length > 0 ? $"R {r}" : "" }.Where(x => x.Length > 0));
    }

    // ---- rename and games: saved as you go ----

    private void NameBox_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key != Windows.System.VirtualKey.Enter) return;
        Rename();
        e.Handled = true;
    }

    private void NameBox_LostFocus(object sender, RoutedEventArgs e) => Rename();

    private void Rename()
    {
        if (_loading || _current is null) return;
        string name = NameBox.Text.Trim();
        string old = _current.Model.Name;
        if (name.Length == 0 || name == old) { NameBox.Text = old; return; }
        string newPath = FileFor(name);
        if (!string.Equals(newPath, _current.Path, StringComparison.OrdinalIgnoreCase) && File.Exists(newPath))
        {
            StatusText.Text = $"Another profile is already called \"{name}\".";
            NameBox.Text = old;
            return;
        }
        var m = _current.Model.Clone();
        m.Name = name;
        if (!DxoEngine.ProfileJsonToFile(m.ToJson(), newPath)) { StatusText.Text = "Couldn't rename: the engine rejected this profile."; return; }
        if (!string.Equals(newPath, _current.Path, StringComparison.OrdinalIgnoreCase) && File.Exists(_current.Path)) File.Delete(_current.Path);
        App.Engine?.ReloadProfiles();
        // Controllers running it keep running it, under the new name.
        ReapplyOnPads(old, m);
        StatusText.Text = $"Renamed to \"{name}\".";
        LoadList(name);
    }

    private void GamesBox_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key != Windows.System.VirtualKey.Enter) return;
        SaveGames();
        e.Handled = true;
    }

    private void GamesBox_LostFocus(object sender, RoutedEventArgs e) => SaveGames();

    private void SaveGames()
    {
        if (_loading || _current is null) return;
        var list = GamesBox.Text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(x => x.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? x : x + ".exe").Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (list.SequenceEqual(_current.Model.MatchProcess)) return;
        var m = _current.Model.Clone();
        m.MatchProcess = list;
        if (!DxoEngine.ProfileJsonToFile(m.ToJson(), _current.Path)) { StatusText.Text = "Couldn't save the game list."; return; }
        App.Engine?.ReloadProfiles(); // per-game switching sees it now
        ReapplyOnPads(m.Name, m);
        StatusText.Text = list.Count == 0 ? "Switches by hand only." : $"Switches when {string.Join(", ", list)} starts.";
        LoadList(m.Name);
    }

    /// Re-send a changed profile to every controller running it, then put the selection back.
    private static void ReapplyOnPads(string runningName, ProfileModel m)
    {
        var pads = App.Device.Pads.Where(p => p.Profile == runningName).ToList();
        if (pads.Count == 0 || App.Engine is not { } eng) return;
        int sel = eng.SelectedPad;
        foreach (var p in pads)
        {
            App.Device.SelectPad(p.Slot);
            if (eng.SetActiveProfileJson(m.ToJson())) p.Profile = m.Name;
        }
        App.Device.SelectPad(sel);
    }

    // ---- use, edit ----

    private void UseOn_Click(object sender, RoutedEventArgs e)
    {
        if (_current is null || (sender as FrameworkElement)?.Tag is not int slot) return;
        App.Device.SelectPad(slot);
        if (App.Engine?.SetActiveProfileJson(_current.Model.ToJson()) != true) { StatusText.Text = "Couldn't switch that controller."; return; }
        if (App.Device.Pads.FirstOrDefault(p => p.Slot == slot) is { } pad) pad.Profile = _current.Model.Name;
        App.Device.ProfileName = _current.Model.Name;
        StatusText.Text = $"P{slot + 1} now runs \"{_current.Model.Name}\".";
        LoadList(_current.Model.Name);
    }

    /// The editor tabs work on the selected controller's profile: run this one there first.
    private void Edit_Click(object sender, RoutedEventArgs e)
    {
        if (_current is null) return;
        var sel = App.Device.Pads.FirstOrDefault(p => p.IsSelected) ?? App.Device.Pads.FirstOrDefault();
        if (sel is not null && sel.Profile != _current.Model.Name)
        {
            App.Device.SelectPad(sel.Slot);
            if (App.Engine?.SetActiveProfileJson(_current.Model.ToJson()) != true) { StatusText.Text = "Couldn't activate this profile."; return; }
            sel.Profile = _current.Model.Name;
            App.Device.ProfileName = _current.Model.Name;
        }
        MainWindow.NavigateTo("mappings");
    }

    private void Shortcuts_Click(object sender, RoutedEventArgs e) => MainWindow.NavigateTo("chords");

    // ================= actions =================

    private static string FileFor(string name)
    {
        var safe = new string(name.Select(ch => IOPath.GetInvalidFileNameChars().Contains(ch) ? '_' : ch).ToArray()).Trim();
        return IOPath.Combine(App.ProfilesDir, (safe.Length == 0 ? "profile" : safe) + ".toml");
    }

    private void New_Click(object sender, RoutedEventArgs e) => CreateFrom(new ProfileModel(), "New profile");

    private void Duplicate_Click(object sender, RoutedEventArgs e)
    {
        if (_current is null) return;
        var copy = _current.Model.Clone();
        copy.MatchProcess.Clear(); // two profiles claiming the same game would fight
        CreateFrom(copy, _current.Model.Name + " copy");
    }

    private void CreateFrom(ProfileModel m, string baseName)
    {
        string name = baseName; int n = 2;
        while (File.Exists(FileFor(name))) name = $"{baseName} {n++}";
        m.Name = name;
        if (!DxoEngine.ProfileJsonToFile(m.ToJson(), FileFor(name))) { StatusText.Text = "Couldn't create the profile."; return; }
        App.Engine?.ReloadProfiles();
        LoadList(name);
        NameBox.Focus(FocusState.Programmatic);
        NameBox.SelectAll();
    }

    private async void Delete_Click(object sender, RoutedEventArgs e)
    {
        if (_current is null) return;
        if (_current.IsActive) { StatusText.Text = "Switch its controllers to another profile before deleting it."; return; }
        var d = new ContentDialog
        {
            XamlRoot = XamlRoot, Title = $"Delete \"{_current.Model.Name}\"?", Content = "This can't be undone.",
            PrimaryButtonText = "Delete", CloseButtonText = "Cancel", DefaultButton = ContentDialogButton.Close,
        };
        if (await d.ShowAsync() != ContentDialogResult.Primary) return;
        File.Delete(_current.Path);
        App.Engine?.ReloadProfiles();
        LoadList(null);
    }

    private void OpenFolder_Click(object sender, RoutedEventArgs e) =>
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{App.ProfilesDir}\"") { UseShellExecute = true });

    // ================= import / export / backup / hub =================

    private async System.Threading.Tasks.Task<ContentDialogResult> Ask(string title, string text, string primary, string? secondary = null, string close = "Cancel")
    {
        var d = new ContentDialog
        {
            XamlRoot = XamlRoot, Title = title,
            Content = new ScrollViewer { MaxHeight = 320, Content = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap } },
            PrimaryButtonText = primary, SecondaryButtonText = secondary ?? "", CloseButtonText = close,
            DefaultButton = ContentDialogButton.Primary,
        };
        return await d.ShowAsync();
    }

    /// A profile from outside may carry "open an app" actions. Show exactly
    /// what they'd run and let the user drop them (the default). False = cancelled.
    private async System.Threading.Tasks.Task<bool> ConfirmLaunches(System.Collections.Generic.IReadOnlyList<string> targets, Action strip)
    {
        if (targets.Count == 0) return true;
        var r = await Ask("This profile can open programs",
            "Some of its buttons are set to open these:\n\n  " + string.Join("\n  ", targets) +
            "\n\nOnly keep them if you trust where the profile came from: pressing the button runs them on your PC.",
            "Import without them", "Keep them");
        if (r == ContentDialogResult.None) return false;
        if (r == ContentDialogResult.Primary) strip();
        return true;
    }

    private async void Import_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var path = FileDialogs.Open("Import a DXO profile", ("DXO profile", "*.toml"), ("All files", "*.*"));
            if (path is null) return;
            if (ProfileTransfer.Read(path) is not ProfileModel m) { StatusText.Text = "That file isn't a DXO profile."; return; }
            if (!await ConfirmLaunches(ProfileTransfer.LaunchTargets(m), () => ProfileTransfer.StripLaunches(m))) return;
            string? name = ProfileTransfer.Add(m);
            if (name is null) { StatusText.Text = "Couldn't import that profile."; return; }
            LoadList(name);
            StatusText.Text = $"Imported as \"{name}\".";
        }
        catch (Exception ex) { App.LogCrash("Profiles.Import", ex); StatusText.Text = $"Import failed: {ex.Message}"; }
    }

    private void Export_Click(object sender, RoutedEventArgs e)
    {
        if (_current is null) return;
        try
        {
            var dest = FileDialogs.Save("Export profile", IOPath.GetFileName(_current.Path), "toml", ("DXO profile", "*.toml"));
            if (dest is null) return;
            File.Copy(_current.Path, dest, overwrite: true);
            StatusText.Text = $"Exported to {dest}";
        }
        catch (Exception ex) { App.LogCrash("Profiles.Export", ex); StatusText.Text = $"Export failed: {ex.Message}"; }
    }

    private void Backup_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var dest = FileDialogs.Save("Back up DXO profiles and settings", $"dxo-backup-{DateTime.Now:yyyy-MM-dd}.zip", "zip", ("Zip file", "*.zip"));
            if (dest is null) return;
            int n = ProfileTransfer.Backup(dest);
            StatusText.Text = $"Backed up {n} profile{(n == 1 ? "" : "s")} and your controller settings to {dest}";
        }
        catch (Exception ex) { App.LogCrash("Profiles.Backup", ex); StatusText.Text = $"Backup failed: {ex.Message}"; }
    }

    private async void Restore_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var path = FileDialogs.Open("Restore a DXO backup", ("DXO backup", "*.zip"));
            if (path is null) return;
            var backup = ProfileTransfer.OpenBackup(path);
            if (backup is null || (backup.Profiles.Count == 0 && !backup.HasControllers)) { StatusText.Text = "That zip isn't a DXO backup."; return; }

            string names = string.Join(", ", backup.Profiles.Select(p => p.Model.Name));
            var r = await Ask("Restore this backup?",
                $"{backup.Profiles.Count} profile{(backup.Profiles.Count == 1 ? "" : "s")}: {names}\n\n" +
                "A profile with the same file name as one you have now replaces it." +
                (backup.HasControllers ? "\n\nThe backup also holds controller settings (names, emulation, per-game rules). Restoring those replaces the current ones and needs DXO to be restarted." : ""),
                "Restore profiles", backup.HasControllers ? "Profiles and controller settings" : null);
            if (r == ContentDialogResult.None) return;
            bool controllers = r == ContentDialogResult.Secondary;

            bool strip = false;
            var targets = backup.Profiles.SelectMany(p => ProfileTransfer.LaunchTargets(p.Model)).Distinct().ToList();
            if (!await ConfirmLaunches(targets, () => strip = true)) return;

            int n = ProfileTransfer.Restore(backup, strip, controllers);
            LoadList(null);
            StatusText.Text = $"Restored {n} profile{(n == 1 ? "" : "s")}.";
            if (controllers &&
                await Ask("Restart DXO", "Controller settings were restored. DXO reads them when it starts: close it now and open it again.", "Close DXO", null, "Later") == ContentDialogResult.Primary)
                (((App)Application.Current).MainWindowRef as MainWindow)?.ExitApp();
        }
        catch (Exception ex) { App.LogCrash("Profiles.Restore", ex); StatusText.Text = $"Restore failed: {ex.Message}"; }
    }

    /// Community profiles have their own page now.
    private void Hub_Click(object sender, RoutedEventArgs e) => MainWindow.NavigateTo("community");
}
