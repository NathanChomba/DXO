using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Media.Core;
using Windows.Media.Playback;
using DXO.UI.Services;

namespace DXO.UI.Views;

/// One cover, in the row or the grid.
public sealed class LibraryItem : INotifyPropertyChanged
{
    public LibraryGame Game { get; }
    public string Name => Game.Name;
    public string Initials { get; private set; }
    public ImageSource? Cover { get; private set; }
    public Visibility StarVisibility => Game.Favourite ? Visibility.Visible : Visibility.Collapsed;
    /// Added in the last week and not played yet.
    public Visibility NewVisibility =>
        Game.LastPlayed is null && Game.Added is DateTime a && DateTime.Now - a < TimeSpan.FromDays(7) ? Visibility.Visible : Visibility.Collapsed;
    /// The game has a profile of its own.
    public bool Linked { get; }
    public Visibility LinkVisibility => Linked ? Visibility.Visible : Visibility.Collapsed;
    public string ProfileText { get; }

    private bool _highlighted;
    /// The highlighted cover in the grid shows its name.
    public bool Highlighted
    {
        get => _highlighted;
        set
        {
            if (_highlighted == value) return;
            _highlighted = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(NameVisibility)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(RingVisibility)));
        }
    }
    public Visibility NameVisibility => _highlighted ? Visibility.Visible : Visibility.Collapsed;
    /// The white ring on the highlighted cover, whether or not it has keyboard focus.
    public Visibility RingVisibility => _highlighted ? Visibility.Visible : Visibility.Collapsed;

    public event PropertyChangedEventHandler? PropertyChanged;

    public LibraryItem(LibraryGame game, string? profile, bool linked)
    {
        Game = game;
        Linked = linked;
        ProfileText = profile ?? "Uses the active profile";
        Cover = LibraryPage.LoadPicture(game.Artwork, 400);
        Initials = Cover is null ? LibraryPage.InitialsOf(game.Name) : "";
    }

    /// The game got a new cover (or name): redraw just this tile.
    public void Refresh()
    {
        Cover = LibraryPage.LoadPicture(Game.Artwork, 400);
        Initials = Cover is null ? LibraryPage.InitialsOf(Game.Name) : "";
        foreach (string p in new[] { nameof(Cover), nameof(Initials), nameof(Name), nameof(StarVisibility), nameof(NewVisibility) })
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(p));
    }
}

/// The Play page, built for the sofa.
///
/// Four sections across the top, moved between with L1 / R1: Jump back in
/// (the focused game large over its own art, with a row of covers along the
/// bottom where the focused one is much larger), All games, Favourites and
/// With a profile (big covers in a grid). Each game shows the profile and
/// output it will run with. Cross / A (or a click) opens the game's page:
/// Play, its profile for every controller and for each one, what games see
/// from each controller, and "remember" for that. Circle / B goes back.
public sealed partial class LibraryPage : Page, ITabbedPage
{
    private const int Jump = 0, All = 1, Favs = 2, Linked = 3;
    private const int SlideMs = 180, FadeMs = 420;
    /// Cover sizes in the Jump back in row: the focused one is much larger.
    public static double TileScale => Math.Clamp(App.Settings.GameTileScale, 0.75, 1.5);
    private static double SmallW => Math.Round(118 * TileScale);
    private static double SmallH => Math.Round(177 * TileScale);
    private static double BigW => Math.Round(192 * TileScale);
    private static double BigH => Math.Round(288 * TileScale);
    private static readonly TimeSpan SlideshowStep = TimeSpan.FromSeconds(12);

    private List<LibraryGame> _games = new();
    private LibraryGame? _selected;
    private int _section = Jump;
    private string _query = "", _source = "", _sort = "recent";
    private bool _loading, _started, _filling, _fromHover, _fillingDetails;
    private Border _front;
    private string _gifShown = "";
    private string _backdropShown = "\0";
    private MediaPlayer? _player;
    private Microsoft.UI.Dispatching.DispatcherQueueTimer? _statusTimer, _padTimer;
    private int _picture;
    private List<string> _pictures = new();
    private ScrollViewer? _rowScroller;
    private Windows.Foundation.Point? _hoverAt;
    private Windows.Foundation.Point? _lastPointer;
    private MediaPlayer? _bgPlayer;
    private string _bgVideo = "";
    private Microsoft.UI.Dispatching.DispatcherQueueTimer? _videoDelay, _slideshow;
    private int _slideIndex;
    private readonly CancellationTokenSource _leaving = new();
    private HashSet<string> _linked = new(StringComparer.OrdinalIgnoreCase);

    public LibraryPage()
    {
        InitializeComponent();
        _front = BackdropA;
        GameGrid.Height = BigH + 34;
        if (App.Settings.LivingBackdrop) StartLivingBackdrop();
        _videoDelay = DispatcherQueue.CreateTimer();
        _videoDelay.Interval = TimeSpan.FromMilliseconds(450); // don't start a video for every tile passed over
        _videoDelay.IsRepeating = false;
        _videoDelay.Tick += (_, _) => StartBackdropVideo();
        _slideshow = DispatcherQueue.CreateTimer();
        _slideshow.Interval = SlideshowStep;
        _slideshow.Tick += (_, _) => NextSlide();
        if (App.Settings.BackdropMode == "Slideshow") _slideshow.Start();
        _padTimer = DispatcherQueue.CreateTimer();
        _padTimer.Interval = TimeSpan.FromSeconds(15);
        _padTimer.Tick += (_, _) => ShowPad();
        _padTimer.Start();
        ShowPad();
        // An icon tab that isn't selected shows its name while it has focus.
        foreach (int i in new[] { Jump, All, Favs, Linked })
        {
            var b = SectionButton(i);
            int mine = i;
            b.GotFocus += (_, _) => SectionLabel(b).Visibility = Visibility.Visible;
            b.LostFocus += (_, _) => SectionLabel(b).Visibility = mine == _section ? Visibility.Visible : Visibility.Collapsed;
        }
        Loaded += OnLoaded;
        LibraryView.SizeChanged += (_, e) => SizeBackdrop(e.NewSize);
        AddHandler(PointerMovedEvent, new PointerEventHandler((_, e) => _lastPointer = e.GetCurrentPoint(null).Position), handledEventsToo: true);
        GameGrid.Loaded += (_, _) => _rowScroller ??= FindScroller(GameGrid);
        Unloaded += (_, _) =>
        {
            _leaving.Cancel(); // stop looking things up when the page goes away
            StopTrailer();
            _slideshow?.Stop();
            _videoDelay?.Stop();
            _padTimer?.Stop();
            StopBackdropVideo();
        };

        // Moving focus with the pad or the arrow keys picks the game, so the art follows.
        foreach (var grid in new[] { GameGrid, AllGrid })
        {
            var g = grid;
            g.GotFocus += (_, e) =>
            {
                if (e.OriginalSource is GridViewItem c && g.ItemFromContainer(c) is LibraryItem it && !ReferenceEquals(g.SelectedItem, it))
                    g.SelectedItem = it;
            };
        }
        // Row tiles are created as they scroll into view: size them, and let the mouse highlight them.
        GameGrid.ContainerContentChanging += (_, a) =>
        {
            if (a.ItemContainer is not GridViewItem c) return;
            SizeTile(c, ReferenceEquals((a.Item as LibraryItem)?.Game, _selected), animate: false);
            HookHover(GameGrid, c);
        };
        AllGrid.ContainerContentChanging += (_, a) =>
        {
            if (a.ItemContainer is GridViewItem c) HookHover(AllGrid, c);
        };
    }

    private void HookHover(GridView grid, GridViewItem c)
    {
        if (c.Tag as string == "hooked") return; // containers are reused: hook each once
        c.Tag = "hooked";
        c.PointerEntered += (_, e) =>
        {
            if (DetailsView.Visibility == Visibility.Visible) return;
            var at = e.GetCurrentPoint(null).Position;
            if (_hoverAt is { } was && Math.Abs(at.X - was.X) < 3 && Math.Abs(at.Y - was.Y) < 3) return; // mouse didn't move
            _hoverAt = at;
            if (grid.ItemFromContainer(c) is not LibraryItem it || ReferenceEquals(grid.SelectedItem, it)) return;
            _fromHover = true; // the tile is already under the mouse: don't slide the row
            grid.SelectedItem = it;
            _fromHover = false;
        };
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (_started) return;
        _started = true;
        try
        {
            _games = GameLibrary.Load();
            SetSection(Jump, focus: false);
            if (_games.Count == 0) await ScanAsync(); // first visit: look for installed games
            else LearnLaunchInfoAsync();
            await FillMissingAsync();
        }
        catch (Exception ex) { App.LogCrash("LibraryPage", ex); }
    }

    /// Quietly read the launchers' lists again so games already in the library
    /// (hand-added ones too) learn how their launcher starts them. Adds nothing.
    private async void LearnLaunchInfoAsync()
    {
        try
        {
            var found = await Task.Run(() => GameScanner.Scan());
            if (GameLibrary.LearnLaunchInfo(_games, found)) GameLibrary.Save(_games);
        }
        catch (Exception ex) { App.LogCrash("LibraryPage.LearnLaunchInfo", ex); }
    }

    /// The selected controller and its battery, top right.
    private void ShowPad()
    {
        try
        {
            var pad = App.Engine?.ListPads().OrderByDescending(p => p.Selected).FirstOrDefault();
            PadPill.Visibility = pad is null ? Visibility.Collapsed : Visibility.Visible;
            if (pad is not null)
                PadText.Text = pad.BatteryPercent is > 0 and <= 100 ? $"P{pad.Slot + 1} · {pad.BatteryPercent}%" : $"P{pad.Slot + 1}";
        }
        catch (Exception ex) { App.LogCrash("LibraryPage.Clock", ex); }
    }

    // ================= pictures and animation =================

    public static string InitialsOf(string name)
    {
        var words = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        string s = string.Concat(words.Take(2).Select(w => char.ToUpperInvariant(w[0])));
        return s.Length > 0 ? s : "?";
    }

    /// A picture from DXO's art folder. `decodeWidth` loads it smaller to save
    /// memory (a tiny width also gives a soft, blurred look when stretched).
    public static ImageSource? LoadPicture(string path, int decodeWidth = 0)
    {
        try
        {
            if (path.Length == 0 || !File.Exists(path)) return null;
            var bmp = new BitmapImage();
            if (decodeWidth > 0) bmp.DecodePixelWidth = decodeWidth;
            bmp.UriSource = new Uri(path);
            return bmp;
        }
        catch { return null; /* a broken picture just means no picture */ }
    }

    private static void Animate(DependencyObject target, string property, double to, int ms)
    {
        var anim = new DoubleAnimation
        {
            To = to,
            Duration = TimeSpan.FromMilliseconds(ms),
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut },
        };
        Storyboard.SetTarget(anim, target);
        Storyboard.SetTargetProperty(anim, property);
        var sb = new Storyboard();
        sb.Children.Add(anim);
        sb.Begin();
    }

    // ================= backdrop: living, animated, several =================

    /// The slow zoom and drift that makes the artwork feel alive: zoom in a
    /// little while sliding sideways, then back, over about half a minute.
    private void StartLivingBackdrop()
    {
        var sb = new Storyboard { RepeatBehavior = RepeatBehavior.Forever, AutoReverse = true };
        void Add(string property, double from, double to)
        {
            var a = new DoubleAnimation
            {
                From = from,
                To = to,
                Duration = TimeSpan.FromSeconds(26),
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut },
            };
            Storyboard.SetTarget(a, BackdropMotion);
            Storyboard.SetTargetProperty(a, property);
            sb.Children.Add(a);
        }
        Add("ScaleX", 1.02, 1.10);
        Add("ScaleY", 1.02, 1.10);
        Add("TranslateX", -24, 24);
        Add("TranslateY", 8, -8);
        sb.Begin();
    }

    /// Show the highlighted game's backdrop: its animated background if it has
    /// one (and Settings allows), else one of its pictures (the chosen one, or
    /// the next in the slideshow), else its cover enlarged and dimmed.
    private void ShowGameBackdrop(bool resetSlideshow)
    {
        if (resetSlideshow)
        {
            _slideIndex = 0;
            _slideshow?.Stop();
            if (App.Settings.BackdropMode == "Slideshow") _slideshow?.Start(); // a full step on each new game
        }
        _videoDelay?.Stop();
        var g = _selected;
        string anim = g is not null && App.Settings.AnimatedBackdrops && g.AnimatedBackground.Length > 0 && File.Exists(g.AnimatedBackground)
            ? g.AnimatedBackground : "";
        if (anim.Length == 0 || !GameLibrary.IsVideo(anim)) StopBackdropVideo();
        ShowGif(anim.Length > 0 && !GameLibrary.IsVideo(anim) ? anim : "");

        if (g is null) { ShowBackdrop("", 0); return; }
        if (anim.Length > 0 && !GameLibrary.IsVideo(anim)) return; // the GIF is showing, over the picture

        var pictures = GameLibrary.AllBackdrops(g);
        if (pictures.Count > 0)
        {
            string pick = App.Settings.BackdropMode == "Slideshow" ? pictures[_slideIndex % pictures.Count] : pictures[0];
            ShowBackdrop(pick, 0.9);
        }
        else if (g.Artwork.Length > 0 && File.Exists(g.Artwork)) ShowBackdrop(g.Artwork, 0.35); // the cover, enlarged and dimmed
        else ShowBackdrop("", 0);

        // A video starts once the highlight has settled, over the still picture.
        if (anim.Length > 0 && anim != _bgVideo) _videoDelay?.Start();
    }

    /// Show a GIF over the backdrop pictures, or hide it ("").
    private void ShowGif(string path)
    {
        if (path == _gifShown) return;
        _gifShown = path;
        if (path.Length == 0)
        {
            Animate(BackdropGif, "Opacity", 0, FadeMs);
            BackdropGif.Source = null;
            return;
        }
        BackdropGif.Source = LoadPicture(path); // full size: a GIF won't animate if decoded smaller
        Animate(BackdropGif, "Opacity", 0.9, FadeMs);
    }

    /// The animated layers are given the page's size here, so they fill it
    /// without ever asking for more room. The page also clips them at its edges.
    private void SizeBackdrop(Windows.Foundation.Size size)
    {
        BackdropHost.Width = size.Width;
        BackdropHost.Height = size.Height;
        BackdropGif.Width = BackdropVideo.Width = size.Width;
        BackdropGif.Height = BackdropVideo.Height = size.Height;
        LibraryView.Clip = new RectangleGeometry { Rect = new Windows.Foundation.Rect(0, 0, size.Width, size.Height) };
    }

    private void NextSlide()
    {
        if (_selected is null || DetailsView.Visibility == Visibility.Visible || _bgVideo.Length > 0) return;
        if (GameLibrary.AllBackdrops(_selected).Count < 2) return;
        _slideIndex++;
        ShowGameBackdrop(resetSlideshow: false);
    }

    private void StartBackdropVideo()
    {
        var g = _selected;
        if (g is null || !App.Settings.AnimatedBackdrops) return;
        string path = g.AnimatedBackground;
        if (path.Length == 0 || !File.Exists(path) || !GameLibrary.IsVideo(path) || path == _bgVideo) return;
        try
        {
            if (_bgPlayer is null)
            {
                // One player for the page's life, never thrown away while shown (that crashes WinUI).
                _bgPlayer = new MediaPlayer { IsMuted = true, IsLoopingEnabled = true, AutoPlay = true };
                _bgPlayer.MediaFailed += (_, _) => DispatcherQueue.TryEnqueue(StopBackdropVideo);
                BackdropVideo.SetMediaPlayer(_bgPlayer);
            }
            _bgVideo = path;
            _bgPlayer.Source = MediaSource.CreateFromUri(new Uri(path));
            Animate(BackdropVideo, "Opacity", 0.9, FadeMs);
        }
        catch (Exception ex)
        {
            App.LogCrash("LibraryPage.BackdropVideo", ex);
            StopBackdropVideo();
        }
    }

    private void StopBackdropVideo()
    {
        if (_bgVideo.Length == 0) return;
        _bgVideo = "";
        BackdropVideo.Opacity = 0;
        try
        {
            _bgPlayer?.Pause();
            if (_bgPlayer is not null) _bgPlayer.Source = null;
        }
        catch (Exception ex) { App.LogCrash("LibraryPage.StopBackdropVideo", ex); }
    }

    /// Fade the page's backdrop over to a new picture.
    private void ShowBackdrop(string path, double opacity)
    {
        string key = path + "|" + opacity;
        if (key == _backdropShown) return;
        _backdropShown = key;
        var next = ReferenceEquals(_front, BackdropA) ? BackdropB : BackdropA;
        var brush = ReferenceEquals(next, BackdropA) ? BackdropABrush : BackdropBBrush;
        brush.ImageSource = LoadPicture(path, 1920);
        // No reordering: one picture fading in while the other fades out looks the same
        // either way round, and raising a layer here once covered the whole page.
        Animate(next, "Opacity", brush.ImageSource is null ? 0 : opacity, FadeMs);
        Animate(_front, "Opacity", 0, FadeMs);
        _front = next;
    }

    // ================= sections =================

    private Button SectionButton(int s) => s switch { All => SectionAll, Favs => SectionFav, Linked => SectionLinked, _ => SectionJump };

    private static TextBlock SectionLabel(Button b) => (TextBlock)((StackPanel)b.Content).Children[1];

    private void Section_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string t } && int.TryParse(t, out int s)) SetSection(s, focus: true);
    }

    /// L1 / R1 on the pad.
    public void CycleSection(int step)
    {
        if (DetailsView.Visibility == Visibility.Visible) return;
        SetSection(((_section + step) % 4 + 4) % 4, focus: true);
    }

    /// Back from a cover: focus the section words first, then (next Back) the sidebar.
    public bool FocusTabs()
    {
        var b = SectionButton(_section);
        if (FocusManager.GetFocusedElement(XamlRoot) is DependencyObject d && IsInside(d, SectionBar)) return false;
        b.Focus(FocusState.Keyboard);
        return true;
    }

    private static bool IsInside(DependencyObject d, DependencyObject parent)
    {
        for (var x = d; x is not null; x = VisualTreeHelper.GetParent(x))
            if (ReferenceEquals(x, parent)) return true;
        return false;
    }

    private void SetSection(int s, bool focus)
    {
        _section = s;
        foreach (int i in new[] { Jump, All, Favs, Linked })
        {
            // The selected tab is a white pill with its name; the others are round icons.
            var b = SectionButton(i);
            bool on = i == s;
            b.Background = (Brush)Application.Current.Resources[on ? "DxoAccent" : "DxoPillFill"];
            b.Foreground = (Brush)Application.Current.Resources[on ? "DxoObsidian" : "DxoTextSecondary"];
            SectionLabel(b).Visibility = on || b.FocusState != FocusState.Unfocused ? Visibility.Visible : Visibility.Collapsed;
        }
        bool jump = s == Jump;
        JumpView.Visibility = jump ? Visibility.Visible : Visibility.Collapsed;
        GridSection.Visibility = jump ? Visibility.Collapsed : Visibility.Visible;
        Animate(GridDim, "Opacity", jump ? 0 : 1, 260);
        ShowGames();
        if (focus) FocusSelected();
    }

    /// Keyboard focus on the highlighted cover, so the pad carries on from there.
    private void FocusSelected()
    {
        var grid = _section == Jump ? GameGrid : AllGrid;
        DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
        {
            if (grid.SelectedItem is not null && grid.ContainerFromItem(grid.SelectedItem) is Control tile) tile.Focus(FocusState.Keyboard);
            else SectionButton(_section).Focus(FocusState.Keyboard);
        });
    }

    // ================= the covers =================

    /// Draw a row cover large or small. Its neighbours move along with it: the
    /// focused one really is bigger, not just zoomed over the others.
    private static void SizeTile(GridViewItem tile, bool big, bool animate)
    {
        if (tile.ContentTemplateRoot is not FrameworkElement root) return;
        Canvas.SetZIndex(tile, big ? 1 : 0);
        double w = big ? BigW : SmallW, h = big ? BigH : SmallH;
        // A new tile has no size yet (Auto): give it one, so the animation has a start.
        if (double.IsNaN(root.Width)) root.Width = SmallW;
        if (double.IsNaN(root.Height)) root.Height = SmallH;
        // Always through an animation (1 ms when not animating): a finished animation
        // holds its value, so a plain assignment afterwards would be ignored.
        int ms = animate ? SlideMs : 1;
        var sb = new Storyboard();
        foreach (var (prop, to) in new[] { ("Width", w), ("Height", h) })
        {
            var a = new DoubleAnimation
            {
                To = to,
                Duration = TimeSpan.FromMilliseconds(ms),
                EnableDependentAnimation = true,
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut },
            };
            Storyboard.SetTarget(a, root);
            Storyboard.SetTargetProperty(a, prop);
            sb.Children.Add(a);
        }
        sb.Begin();
        tile.Opacity = big ? 1 : 0.78;
    }

    private IEnumerable<LibraryGame> Sorted(IEnumerable<LibraryGame> games) => _sort switch
    {
        "name" => games.OrderBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase),
        "played" => games.OrderByDescending(g => g.PlayedMinutes).ThenBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase),
        // Most recently played first; then the newest additions; then A to Z.
        _ => games.OrderByDescending(g => g.LastPlayed ?? DateTime.MinValue)
                  .ThenByDescending(g => g.Added ?? DateTime.MinValue)
                  .ThenBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase),
    };

    private static string SourceName(string source) => source == "Manual" ? "Added by you" : source;
    /// Where a game comes from, as shown: a game added by hand that Steam knows is a Steam game.
    private static string DisplaySource(LibraryGame g) => g.Source == "Manual" && g.SteamAppId != 0 ? "Steam" : SourceName(g.Source);

    private void ShowGames()
    {
        try { _linked = GameLinks.LinkedExes(); }
        catch (Exception ex) { App.LogCrash("LibraryPage.Linked", ex); }
        bool IsLinked(LibraryGame g) => g.Exe.Length > 0 && _linked.Contains(g.Exe);

        var visible = _games.Where(g => !g.Hidden).ToList();
        var pool = visible.Where(g => _query.Length == 0 || g.Name.Contains(_query, StringComparison.CurrentCultureIgnoreCase));
        if (_section != Jump && _source.Length > 0) pool = pool.Where(g => g.Source == _source);
        if (_section == Favs) pool = pool.Where(g => g.Favourite);
        if (_section == Linked) pool = pool.Where(IsLinked);
        var order = _section == Jump ? pool.OrderByDescending(g => g.LastPlayed ?? DateTime.MinValue)
                                           .ThenByDescending(g => g.Added ?? DateTime.MinValue)
                                           .ThenBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase)
                                     : Sorted(pool);
        var shown = order.Select(g => new LibraryItem(g, ProfileLabel(g), IsLinked(g))).ToList();

        var grid = _section == Jump ? GameGrid : AllGrid;
        var pick = shown.FirstOrDefault(i => ReferenceEquals(i.Game, _selected)) ?? shown.FirstOrDefault();
        _selected = pick?.Game;
        _loading = true;
        grid.ItemsSource = shown;
        grid.SelectedItem = pick;
        _loading = false;
        Highlight(animate: false);

        SearchLabel.Text = _query.Length > 0 ? $"“{_query}”" : "Search";
        bool none = shown.Count == 0;
        bool emptyLibrary = visible.Count == 0;
        if (_section == Jump)
        {
            bool played = visible.Any(g => g.LastPlayed is not null);
            ShelfTitle.Text = _query.Length > 0 ? "SEARCH" : played ? "RECENTLY PLAYED" : "YOUR GAMES";
            HeroPanel.Visibility = none ? Visibility.Collapsed : Visibility.Visible;
            ShelfTitle.Visibility = GameGrid.Visibility = none ? Visibility.Collapsed : Visibility.Visible;
            EmptyState.Visibility = none ? Visibility.Visible : Visibility.Collapsed;
            if (none && !ScanRing.IsActive)
            {
                EmptyTitle.Text = emptyLibrary ? "Find the games on this PC" : "Nothing matches";
                EmptyText.Text = emptyLibrary
                    ? "DXO reads the install lists of Steam, Epic and GOG on this computer, then fills in covers and descriptions."
                    : "Try another name, or clear the search.";
            }
        }
        else
        {
            GridEmpty.Visibility = none ? Visibility.Visible : Visibility.Collapsed;
            GridEmpty.Text = emptyLibrary ? "No games yet. Scan this PC or add one."
                : _section == Favs && _query.Length == 0 && _source.Length == 0 ? "No favourites yet. Open a game and choose Favourite."
                : _section == Linked && _query.Length == 0 && _source.Length == 0 ? "No game has its own profile yet. Open a game to give it one."
                : "Nothing matches.";
            SourceLabel.Text = "Source: " + (_source.Length == 0 ? "All" : SourceName(_source));
            SortLabel.Text = "Sort: " + (_sort switch { "name" => "Name", "played" => "Most played", _ => "Recently played" });
        }
    }

    /// The profile a game runs with on the selected controller, or null = the active one.
    private static string? ProfileLabel(LibraryGame g)
    {
        if (g.Exe.Length == 0) return null;
        try
        {
            var pad = App.Engine?.ListPads().OrderByDescending(p => p.Selected).FirstOrDefault();
            return pad is null ? GameLinks.GameProfile(g.Exe) : GameLinks.EffectiveProfile(pad.Slot, g.Exe);
        }
        catch { return null; }
    }

    /// Show which game is highlighted: the cover large, the row slid so it is
    /// in view, its words in the hero, and its art behind the page.
    private void Highlight(bool animate)
    {
        var grid = _section == Jump ? GameGrid : AllGrid;
        foreach (object o in grid.Items)
        {
            if (o is not LibraryItem it) continue;
            bool on = ReferenceEquals(it.Game, _selected);
            it.Highlighted = on;
            if (grid.ContainerFromItem(o) is not GridViewItem c) continue;
            if (grid == GameGrid) SizeTile(c, on, animate);
            if (on && animate && !_fromHover)
                c.StartBringIntoView(new BringIntoViewOptions { AnimationDesired = true, HorizontalAlignmentRatio = 0.1, VerticalAlignmentRatio = 0.3 });
        }
        ShowHero();
        ShowGameBackdrop(resetSlideshow: true);
    }

    private static ScrollViewer? FindScroller(DependencyObject root)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is ScrollViewer sv) return sv;
            if (FindScroller(child) is { } found) return found;
        }
        return null;
    }

    private static List<string> Genres(LibraryGame g) =>
        g.Genre.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Take(3).ToList();

    private static string Year(LibraryGame g)
    {
        var year = Regex.Match(g.ReleaseDate, @"\b(19|20)\d{2}\b");
        return year.Success ? year.Value : "";
    }

    /// The hero: name, who made it, genres, a few lines about it, and what it runs with.
    private void ShowHero()
    {
        if (_selected is not { } g) return;
        HeroTitle.Text = g.Name;
        var meta = new List<string> { g.Developer.Length > 0 ? g.Developer : DisplaySource(g) };
        if (Year(g) is { Length: > 0 } y) meta.Add(y);
        HeroMetaText.Text = string.Join("  •  ", meta);
        HeroPlayed.Text = g.PlayedMinutes > 0 ? $"•  {PlayTime.Format(g.PlayedMinutes)} played"
                        : g.LastPlayed is null ? "•  Not played yet" : "";
        HeroGenres.ItemsSource = Genres(g);
        HeroDescription.Text = g.Description;
        HeroDescription.Visibility = g.Description.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        string? profile = ProfileLabel(g);
        HeroProfile.Text = profile is null ? "Uses the active profile" : $"Profile: {profile}";
        HeroOutput.Text = OutputLabel(g);
        ShowEsrb(g, HeroEsrb, HeroEsrbCode, HeroEsrbName);
    }

    /// The ESRB badge, or nothing when the rating isn't known.
    private static void ShowEsrb(LibraryGame g, Border badge, TextBlock code, TextBlock name)
    {
        string label = GameMetadata.EsrbName(g.Esrb);
        badge.Visibility = label.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        code.Text = g.Esrb;
        name.Text = label;
        ToolTipService.SetToolTip(badge, label.Length > 0 ? $"ESRB: {label}" : null);
    }

    /// "Games see Xbox 360" for the selected controller (what the game remembers, if it does).
    private static string OutputLabel(LibraryGame g)
    {
        try
        {
            var pad = App.Engine?.ListPads().OrderByDescending(p => p.Selected).FirstOrDefault();
            if (pad is null) return "No controller connected";
            string target = g.RememberOutput && g.Outputs.TryGetValue(pad.Id, out var t) ? t : GameLinks.Output(pad.Slot);
            return "Games see " + GameLinks.OutputName(target);
        }
        catch { return ""; }
    }

    /// A message for a few seconds ("Starting...", "3 new games added").
    private void SetStatus(string message)
    {
        HeroStatus.Text = GridStatus.Text = DetailStatus.Text = message;
        HeroStatus.Visibility = DetailStatus.Visibility = message.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        _statusTimer ??= CreateStatusTimer();
        _statusTimer.Stop();
        if (message.Length > 0) _statusTimer.Start();
    }

    private Microsoft.UI.Dispatching.DispatcherQueueTimer CreateStatusTimer()
    {
        var t = DispatcherQueue.CreateTimer();
        t.Interval = TimeSpan.FromSeconds(5);
        t.IsRepeating = false;
        t.Tick += (_, _) => SetStatus("");
        return t;
    }

    private void Game_Selected(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || _section != Jump) return;
        _selected = (GameGrid.SelectedItem as LibraryItem)?.Game;
        Highlight(animate: true);
    }

    private void AllGrid_Selected(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || _section == Jump) return;
        _selected = (AllGrid.SelectedItem as LibraryItem)?.Game;
        Highlight(animate: true);
    }

    /// One click on a cover opens that game's page.
    private void Game_Click(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is not LibraryItem it || sender is not GridView grid) return;
        if (!ReferenceEquals(grid.SelectedItem, it)) grid.SelectedItem = it;
        OpenDetails();
    }

    private void Game_RightTapped(object sender, RightTappedRoutedEventArgs e)
    {
        if (e.OriginalSource is FrameworkElement { DataContext: LibraryItem it } && sender is GridView grid)
        {
            grid.SelectedItem = it;
            OpenDetails();
        }
    }

    /// Cross / A on a cover opens its page. False means "not mine, carry on as usual".
    public bool ActivateFocused(FrameworkElement focused)
    {
        if (DetailsView.Visibility == Visibility.Visible) return false;
        foreach (var grid in new[] { GameGrid, AllGrid })
            if (focused is GridViewItem c && grid.ItemFromContainer(c) is LibraryItem it)
            {
                grid.SelectedItem = it;
                OpenDetails();
                return true;
            }
        return false;
    }

    private void PlayWith_Click(object sender, RoutedEventArgs e) => OpenPlayWith();

    /// The Play with… panel slides in from the right over the art.
    private void OpenPlayWith()
    {
        if (DetailsView.Visibility != Visibility.Visible) OpenDetails();
        if (PlayWithPanel.Visibility == Visibility.Visible) return;
        PlayWithPanel.Visibility = Visibility.Visible;
        Animate(PlayWithSlide, "X", 0, 220);
        DetailScroll.ChangeView(null, 0, null, true);
        GameProfileRow.Focus(FocusState.Keyboard);
        if (!GameProfileRow.IsEnabled) PadRows.Children.OfType<Button>().FirstOrDefault()?.Focus(FocusState.Keyboard);
    }

    private bool ClosePlayWith()
    {
        if (PlayWithPanel.Visibility != Visibility.Visible) return false;
        PlayWithSlide.X = PlayWithPanel.Width;
        PlayWithPanel.Visibility = Visibility.Collapsed;
        PlayWithButton.Focus(FocusState.Keyboard);
        return true;
    }

    private void DescMore_Click(object sender, RoutedEventArgs e)
    {
        bool open = DetailDescription.MaxLines == 0;
        DetailDescription.MaxLines = open ? 2 : 0;
        DescMore.Content = open ? "More" : "Less";
    }

    // ---- the pictures behind the game's page ----

    private void ShowPicture()
    {
        string art = _pictures.Count > 0 ? _pictures[_picture % _pictures.Count] : _selected?.Artwork ?? "";
        DetailBlurBrush.ImageSource = LoadPicture(art, 1920);
        DetailBlur.Opacity = _pictures.Count > 0 ? 1 : 0.35; // a cover stretched that far is only a hint
        PictureBar.Visibility = _pictures.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
        UsePictureItem.Visibility = _pictures.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
        PictureDots.Children.Clear();
        for (int i = 0; i < _pictures.Count; i++)
        {
            bool on = i == _picture % Math.Max(1, _pictures.Count);
            PictureDots.Children.Add(new Border
            {
                Width = on ? 22 : 6,
                Height = 6,
                CornerRadius = new CornerRadius(3),
                Background = (Brush)Application.Current.Resources[on ? "DxoText" : "DxoTextMuted"],
            });
        }
    }

    private void NextPicture_Click(object sender, RoutedEventArgs e)
    {
        if (_pictures.Count < 2) return;
        _picture = (_picture + 1) % _pictures.Count;
        ShowPicture();
    }

    private void UsePicture_Click(object sender, RoutedEventArgs e)
    {
        if (_selected is not { } g || _pictures.Count == 0) return;
        g.Background = _pictures[_picture % _pictures.Count];
        GameLibrary.Save(_games);
        ShowGameBackdrop(resetSlideshow: false);
        SetStatus("That picture is now this game's backdrop.");
    }

    // ================= search, source, sort =================

    private void Search_TextChanged(object sender, TextChangedEventArgs e)
    {
        _query = SearchBox.Text.Trim();
        ShowGames();
    }

    private void Source_Click(object sender, RoutedEventArgs e)
    {
        var sources = _games.Where(g => !g.Hidden).GroupBy(g => g.Source).OrderBy(x => x.Key == "Manual").ThenBy(x => x.Key);
        var menu = new MenuFlyout();
        void Add(string label, string value)
        {
            var item = new ToggleMenuFlyoutItem { Text = label, IsChecked = _source == value };
            item.Click += (_, _) => { _source = value; ShowGames(); };
            menu.Items.Add(item);
        }
        Add("All", "");
        foreach (var s in sources) Add($"{SourceName(s.Key)}  ({s.Count()})", s.Key);
        menu.ShowAt(SourceButton);
    }

    private void Sort_Click(object sender, RoutedEventArgs e)
    {
        var menu = new MenuFlyout();
        foreach (var (label, value) in new[] { ("Recently played", "recent"), ("Name", "name"), ("Most played", "played") })
        {
            var item = new ToggleMenuFlyoutItem { Text = label, IsChecked = _sort == value };
            item.Click += (_, _) => { _sort = value; ShowGames(); };
            menu.Items.Add(item);
        }
        menu.ShowAt(SortButton);
    }

    // ================= the game's page =================

    /// Options / Menu on the pad: open the highlighted game's page, or close it.
    public void ToggleDetails()
    {
        if (!CloseDetails()) OpenDetails();
    }

    private void OpenDetails()
    {
        if (_selected is null) return;
        _picture = 0;
        DescMore.Content = "More";
        DetailDescription.MaxLines = 2;
        FillDetails();
        LibraryView.IsHitTestVisible = false;
        LibraryContent.Visibility = Visibility.Collapsed; // nothing of the library shows through
        DetailsView.Visibility = Visibility.Visible;
        Animate(DetailsView, "Opacity", 1, 220);
        PlayButton.Focus(FocusState.Keyboard);
        MeasureSizeIfNeeded(_selected);
    }

    /// Returns true if the page was open (Circle / B uses this to go back one step).
    public bool CloseDetails()
    {
        if (DetailsView.Visibility != Visibility.Visible) return false;
        // One step at a time: the trailer, then the Play with… panel, then the page.
        if (TrailerHost.Visibility == Visibility.Visible) { StopTrailer(); PlayButton.Focus(FocusState.Keyboard); return true; }
        if (ClosePlayWith()) return true;
        DetailsView.Opacity = 0;
        DetailsView.Visibility = Visibility.Collapsed;
        _hoverAt = _lastPointer; // wherever the mouse rests now is not a hover
        LibraryView.IsHitTestVisible = true;
        LibraryContent.Visibility = Visibility.Visible;
        ShowGames(); // profile badges and the hero may have changed
        FocusSelected();
        return true;
    }

    private void Back_Click(object sender, RoutedEventArgs e) => CloseDetails();

    private void FillDetails()
    {
        if (_selected is not { } g) return;
        _fillingDetails = true;
        try
        {
            StopTrailer();
            _pictures = GameLibrary.AllBackdrops(g);
            ShowPicture();
            PlayWithGame.Text = g.Name;
            string? profile = ProfileLabel(g);
            DetailProfile.Text = profile is null ? "Uses the active profile" : $"Profile: {profile}";
            DetailOutput.Text = OutputLabel(g);
            ShowEsrb(g, DetailEsrb, DetailEsrbCode, DetailEsrbName);
            DescMore.Visibility = g.Description.Length > 160 ? Visibility.Visible : Visibility.Collapsed;
            DetailName.Text = g.Name;
            DetailMeta.Text = MetaLine(g).ToUpperInvariant();
            DetailDescription.Text = g.Description;
            DetailDescription.Visibility = g.Description.Length > 0 ? Visibility.Visible : Visibility.Collapsed;

            FactLastPlayed.Text = g.LastPlayed is DateTime t ? WhenText(t) : "Not yet";
            FactTimePlayed.Text = PlayTime.Format(g.PlayedMinutes);
            FactSize.Text = g.SizeBytes > 0 ? $"{g.SizeBytes / 1e9:0.0} GB" : "—";

            bool hasExe = g.Exe.Length > 0;
            GameProfileRow.IsEnabled = hasExe;
            ExeNote.Visibility = hasExe ? Visibility.Collapsed : Visibility.Visible;
            GameProfileValue.Text = hasExe ? GameLinks.GameProfile(g.Exe) ?? "None" : "—";
            FillPadRows(g);
            RememberSwitch.IsOn = g.RememberOutput;
            SteamNote.Visibility = g.Source == "Steam" || g.SteamAppId != 0 ? Visibility.Visible : Visibility.Collapsed;

            RawgCredit.Visibility = g.DetailsFrom == "RAWG" ? Visibility.Visible : Visibility.Collapsed; // RAWG asks for a link back
            TrailerButton.Visibility = g.TrailerUrl.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            ToolTipService.SetToolTip(FavouriteButton, g.Favourite ? "Remove from favourites" : "Add to favourites");
            FavouriteIcon.Glyph = g.Favourite ? "" : "";
            string? launcher = LauncherName(g);
            LauncherItem.Visibility = launcher is null ? Visibility.Collapsed : Visibility.Visible;
            LauncherItem.Text = launcher is null ? "" : $"Open in {launcher}";
            AchievementsItem.Visibility = g.SteamAppId != 0 ? Visibility.Visible : Visibility.Collapsed;
            FolderItem.IsEnabled = GameLibrary.InstallFolder(g).Length > 0;
        }
        finally { _fillingDetails = false; }
    }

    /// One big row: icon, label, value, chevron.
    private static Button MakeRow(string glyph, string label, string value)
    {
        var grid = new Grid { ColumnSpacing = 14 };
        foreach (var w in new[] { GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto, GridLength.Auto })
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = w });
        var icon = new FontIcon { Glyph = glyph, FontSize = 18 };
        var name = new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center };
        var val = new TextBlock
        {
            Text = value,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            VerticalAlignment = VerticalAlignment.Center,
            MaxWidth = 240,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        var chev = new FontIcon { Glyph = "", FontSize = 12, Foreground = (Brush)Application.Current.Resources["DxoTextMuted"] };
        Grid.SetColumn(name, 1);
        Grid.SetColumn(val, 2);
        Grid.SetColumn(chev, 3);
        grid.Children.Add(icon);
        grid.Children.Add(name);
        grid.Children.Add(val);
        grid.Children.Add(chev);
        return new Button { Content = grid };
    }

    /// Each connected controller: its own profile for this game, and what games see from it.
    private void FillPadRows(LibraryGame g)
    {
        PadRows.Children.Clear();
        var pads = App.Engine?.ListPads() ?? new List<DXO.UI.Native.PadInfo>();
        if (pads.Count == 0)
        {
            PadRows.Children.Add(new TextBlock
            {
                Text = "No controller connected. Plug one in over USB or pair it over Bluetooth to choose its profile and what games see.",
                TextWrapping = TextWrapping.Wrap,
                FontSize = 13,
                Margin = new Thickness(4, 10, 0, 0),
                Foreground = (Brush)Application.Current.Resources["DxoTextSecondary"],
            });
            return;
        }
        var rowStyle = (Style)Resources["RowButton"];
        var captionStyle = (Style)Resources["RowCaption"];
        foreach (var p in pads)
        {
            var pad = p;
            PadRows.Children.Add(new TextBlock { Text = $"P{pad.Slot + 1}  ·  {pad.Name}".ToUpperInvariant(), Style = captionStyle });

            string? own = g.Exe.Length > 0 ? GameLinks.PadProfile(pad.Slot, g.Exe) : null;
            var profileRow = MakeRow("", "Profile", own ?? "Same as all controllers");
            profileRow.Style = rowStyle;
            profileRow.IsEnabled = g.Exe.Length > 0;
            profileRow.Click += (_, _) =>
            {
                var menu = new MenuFlyout();
                void Add(string label, string? name)
                {
                    var item = new ToggleMenuFlyoutItem { Text = label, IsChecked = own == name };
                    item.Click += (_, _) =>
                    {
                        if (GameLinks.SetPadProfile(pad.Slot, g.Exe, name))
                            SetStatus(name is null ? $"{pad.Name} uses the same profile as everyone in {g.Name}." : $"{pad.Name} uses “{name}” in {g.Name}.");
                        FillDetails();
                    };
                    menu.Items.Add(item);
                }
                Add("Same as all controllers", null);
                menu.Items.Add(new MenuFlyoutSeparator());
                foreach (var (_, m) in ProfileStore.All()) Add(m.Name, m.Name);
                menu.ShowAt(profileRow);
            };
            PadRows.Children.Add(profileRow);

            string target = g.RememberOutput && g.Outputs.TryGetValue(pad.Id, out var t) ? t : GameLinks.Output(pad.Slot);
            var outputRow = MakeRow("", "Games see", GameLinks.OutputName(target));
            outputRow.Style = rowStyle;
            outputRow.Click += (_, _) =>
            {
                var menu = new MenuFlyout();
                foreach (var (label, value) in new[] { ("Native (your real controller)", GameLinks.Native), ("Xbox 360", GameLinks.Xbox), ("DualShock 4", GameLinks.DualShock) })
                {
                    var item = new ToggleMenuFlyoutItem { Text = label, IsChecked = target == value };
                    item.Click += (_, _) =>
                    {
                        if (g.RememberOutput)
                        {
                            g.Outputs[pad.Id] = value;
                            GameLibrary.Save(_games);
                        }
                        GameLinks.SetOutput(pad.Slot, value); // that controller reconnects as the new device
                        FillDetails();
                    };
                    menu.Items.Add(item);
                }
                menu.ShowAt(outputRow);
            };
            PadRows.Children.Add(outputRow);
        }
    }

    private void GameProfile_Click(object sender, RoutedEventArgs e)
    {
        if (_selected is not { Exe.Length: > 0 } g) return;
        string? current = GameLinks.GameProfile(g.Exe);
        var menu = new MenuFlyout();
        void Add(string label, string? name)
        {
            var item = new ToggleMenuFlyoutItem { Text = label, IsChecked = current == name };
            item.Click += (_, _) =>
            {
                if (GameLinks.SetGameProfile(g.Exe, name))
                    SetStatus(name is null ? $"{g.Name} no longer has its own profile." : $"{g.Name} uses “{name}”. DXO switches to it when the game is in front.");
                FillDetails();
            };
            menu.Items.Add(item);
        }
        Add("None (use the active profile)", null);
        menu.Items.Add(new MenuFlyoutSeparator());
        foreach (var (_, m) in ProfileStore.All()) Add(m.Name, m.Name);
        menu.Items.Add(new MenuFlyoutSeparator());
        var create = new MenuFlyoutItem { Text = "New profile for this game", Icon = new FontIcon { Glyph = "" } };
        create.Click += (_, _) =>
        {
            string? name = GameLinks.NewProfileFor(g.Name, g.Exe);
            SetStatus(name is null ? "Couldn't create a profile for this game." : $"Created “{name}” for {g.Name}. Edit it under Profiles.");
            FillDetails();
        };
        menu.Items.Add(create);
        menu.ShowAt(GameProfileRow);
    }

    private void Remember_Toggled(object sender, RoutedEventArgs e)
    {
        if (_fillingDetails || _selected is not { } g) return;
        g.RememberOutput = RememberSwitch.IsOn;
        if (g.RememberOutput && App.Engine is { } eng)
            foreach (var p in eng.ListPads()) g.Outputs[p.Id] = GameLinks.Output(p.Slot); // remember what's set now
        GameLibrary.Save(_games);
        FillDetails();
    }

    /// "Steam  ·  Developer  ·  2020", leaving out what isn't known.
    private static string MetaLine(LibraryGame g)
    {
        var parts = new List<string> { DisplaySource(g) };
        if (g.Developer.Length > 0) parts.Add(g.Developer);
        if (Year(g) is { Length: > 0 } y) parts.Add(y);
        return string.Join("  ·  ", parts);
    }

    private static string WhenText(DateTime when)
    {
        var ago = DateTime.Now - when;
        if (ago < TimeSpan.FromMinutes(90)) return "Just now";
        if (when.Date == DateTime.Now.Date) return $"{(int)ago.TotalHours} h ago";
        int days = (DateTime.Now.Date - when.Date).Days;
        return days == 1 ? "Yesterday" : days < 14 ? $"{days} days ago" : when.ToString("d MMM yyyy");
    }

    /// Size on disk, measured in the background and remembered for a week.
    private async void MeasureSizeIfNeeded(LibraryGame g)
    {
        try
        {
            if (g.SizeBytes > 0 && g.SizeMeasured is DateTime when && DateTime.Now - when < TimeSpan.FromDays(7)) return;
            string folder = GameLibrary.InstallFolder(g);
            if (folder.Length == 0) return;
            long size = await Task.Run(() => GameLibrary.FolderSize(folder));
            if (size <= 0) return;
            g.SizeBytes = size;
            g.SizeMeasured = DateTime.Now;
            GameLibrary.Save(_games);
            if (ReferenceEquals(g, _selected) && DetailsView.Visibility == Visibility.Visible) FactSize.Text = $"{g.SizeBytes / 1e9:0.0} GB";
        }
        catch (Exception ex) { App.LogCrash("LibraryPage.Size", ex); }
    }

    private static string? LauncherName(LibraryGame g) =>
        g.SteamAppId != 0 || g.Source == "Steam" ? "Steam" : g.Source == "Epic" ? "Epic Games" : null;

    /// Open a steam:// or web address the way a double-click would (as you, not as administrator).
    private void OpenAddress(string address)
    {
        try { Process.Start(new ProcessStartInfo("explorer.exe", $"\"{address}\"") { UseShellExecute = false }); }
        catch (Exception ex)
        {
            App.LogCrash("LibraryPage.Open", ex);
            SetStatus($"Couldn't open {address}: {ex.Message}");
        }
    }

    private void Achievements_Click(object sender, RoutedEventArgs e)
    {
        if (_selected is { SteamAppId: > 0 } g)
            OpenAddress($"steam://openurl/https://steamcommunity.com/stats/{g.SteamAppId}/achievements");
    }

    private void Launcher_Click(object sender, RoutedEventArgs e)
    {
        if (_selected is not { } g) return;
        if (g.SteamAppId != 0) OpenAddress($"steam://nav/games/details/{g.SteamAppId}");
        else if (g.Source == "Steam") OpenAddress("steam://open/games");
        else if (g.Source == "Epic") OpenAddress("com.epicgames.launcher://store");
    }

    private void Folder_Click(object sender, RoutedEventArgs e)
    {
        if (_selected is null) return;
        string folder = GameLibrary.InstallFolder(_selected);
        if (folder.Length > 0) OpenAddress(folder);
    }

    // ---- trailer ----

    private void Trailer_Click(object sender, RoutedEventArgs e)
    {
        if (_selected is not { TrailerUrl.Length: > 0 } g) return;
        try
        {
            // The panel owns its player. DXO only pauses it and clears what it plays:
            // discarding a player the panel still uses crashes the app.
            Trailer.AutoPlay = true;
            Trailer.Source = MediaSource.CreateFromUri(new Uri(g.TrailerUrl));
            var player = Trailer.MediaPlayer;
            if (player is not null && !ReferenceEquals(player, _player))
            {
                _player = player;
                player.MediaFailed += (_, _) => DispatcherQueue.TryEnqueue(() =>
                {
                    StopTrailer();
                    SetStatus("The trailer couldn't be played.");
                    TrailerButton.Visibility = Visibility.Collapsed;
                });
            }
            TrailerHost.Visibility = Visibility.Visible;
            Trailer.Visibility = Visibility.Visible;
            TrailerButton.Visibility = Visibility.Collapsed;
        }
        catch (Exception ex)
        {
            App.LogCrash("LibraryPage.Trailer", ex);
            StopTrailer();
        }
    }

    private void StopTrailer()
    {
        try
        {
            Trailer.MediaPlayer?.Pause();
            Trailer.Source = null;
        }
        catch (Exception ex) { App.LogCrash("LibraryPage.StopTrailer", ex); }
        Trailer.Visibility = Visibility.Collapsed;
        TrailerHost.Visibility = Visibility.Collapsed;
        TrailerButton.Visibility = _selected is { TrailerUrl.Length: > 0 } ? Visibility.Visible : Visibility.Collapsed;
    }

    // ---- play, favourite, remove ----

    private void Play_Click(object sender, RoutedEventArgs e)
    {
        if (_selected is not null) Play(_selected);
    }

    private void Play(LibraryGame g)
    {
        try { GameLinks.ApplyRemembered(g); } // what games see, as this game remembers it
        catch (Exception ex) { App.LogCrash("LibraryPage.ApplyRemembered", ex); }
        // Through the game's own launcher when it has one: a Steam game run straight
        // from its .exe often can't reach the Steam client ("can not access Steam client").
        string launcher = g.LaunchUri.Length > 0 ? g.LaunchUri : g.SteamAppId != 0 ? $"steam://rungameid/{g.SteamAppId}" : "";
        if (launcher.Length > 0)
        {
            OpenAddress(launcher);
            Started(g);
            return;
        }
        string? exe = GameLibrary.ResolveExe(g);
        if (exe is null)
        {
            CloseDetails();
            SetStatus($"DXO doesn't know where {g.Name} is installed. Open it, choose More, then Edit, and pick its .exe file.");
            return;
        }
        try
        {
            // DXO runs as administrator; Explorer starts the game as you, like a double-click would.
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{exe}\"") { UseShellExecute = false });
            Started(g);
        }
        catch (Exception ex)
        {
            App.LogCrash("LibraryPage.Play", ex);
            SetStatus($"Couldn't start {g.Name}: {ex.Message}");
        }
    }

    private void Started(LibraryGame g)
    {
        g.LastPlayed = DateTime.Now;
        GameLibrary.Save(_games);
        CloseDetails();
        ShowGames(); // it moves to the front of the row
        SetStatus($"Starting {g.Name}...");
    }

    private void Favourite_Click(object sender, RoutedEventArgs e)
    {
        if (_selected is null) return;
        _selected.Favourite = !_selected.Favourite;
        Changed();
    }

    private void Profiles_Click(object sender, RoutedEventArgs e)
    {
        if (((App)Application.Current).MainWindowRef is MainWindow w) w.ShowGameProfiles();
    }

    private async void Remove_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (_selected is not { } g) return;
            var dlg = new ContentDialog
            {
                XamlRoot = XamlRoot,
                Title = $"Remove {g.Name} from the library?",
                Content = "The game itself is not uninstalled, and its profiles are kept.",
                PrimaryButtonText = "Remove",
                CloseButtonText = "Cancel",
                DefaultButton = ContentDialogButton.Close,
            };
            if (await dlg.ShowAsync() != ContentDialogResult.Primary) return;
            // A scanned game is hidden, not deleted, so the next scan doesn't bring it back.
            if (g.Source == "Manual") _games.Remove(g);
            else g.Hidden = true;
            _selected = null;
            CloseDetails();
            Changed();
        }
        catch (Exception ex) { App.LogCrash("LibraryPage.Remove", ex); }
    }

    // ================= scan, add, edit =================

    private async void Scan_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            await ScanAsync();
            await FillMissingAsync();
        }
        catch (Exception ex) { App.LogCrash("LibraryPage.Scan", ex); }
    }

    private async Task ScanAsync()
    {
        ScanRing.IsActive = true;
        EmptyTitle.Text = "Looking for games...";
        EmptyText.Text = "Reading the Steam, Epic and GOG install lists on this PC.";
        SetStatus("Looking for installed games...");
        var found = await Task.Run(() => GameScanner.Scan());
        ScanRing.IsActive = false;
        int added = GameLibrary.Merge(_games, found);
        Changed();
        SetStatus(added == 0 ? "No new games found." : added == 1 ? "1 new game added." : $"{added} new games added.");
    }

    private async void Add_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var g = new LibraryGame { Added = DateTime.Now };
            if (!await EditAsync(g, isNew: true)) return;
            _games.Add(g);
            _selected = g;
            Changed();
        }
        catch (Exception ex) { App.LogCrash("LibraryPage.Add", ex); }
    }

    private async void Edit_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (_selected is { } g && await EditAsync(g, isNew: false)) Changed();
        }
        catch (Exception ex) { App.LogCrash("LibraryPage.Edit", ex); }
    }

    /// Save, refresh the page, and tell the engine which exes are games.
    private void Changed()
    {
        GameLibrary.Save(_games);
        ShowGames();
        if (DetailsView.Visibility == Visibility.Visible)
        {
            if (_selected is null) CloseDetails();
            else FillDetails();
        }
        App.Engine?.SetKnownGames(_games.Where(g => g.Exe.Length > 0).Select(g => g.Exe));
    }

    /// A game's pictures or details changed in the background: update its cover,
    /// and if it is the highlighted one, the hero, art and page. The row itself
    /// is left alone, so it doesn't jump while downloads finish.
    private void RefreshGame(LibraryGame g)
    {
        foreach (var grid in new[] { GameGrid, AllGrid })
            foreach (object o in grid.Items)
                if (o is LibraryItem it && ReferenceEquals(it.Game, g)) it.Refresh();
        if (!ReferenceEquals(g, _selected)) return;
        ShowHero();
        ShowGameBackdrop(resetSlideshow: false); // fades only if the picture actually changed
        if (DetailsView.Visibility == Visibility.Visible && Trailer.Source is null) FillDetails();
    }

    /// Games missing details or pictures: look them up online, a few at a
    /// time, quietly. Each game is asked about once.
    private async Task FillMissingAsync()
    {
        if (_filling || !GameMetadata.Enabled) return;
        _filling = true;
        try
        {
            var todo = _games.Where(g => !g.Hidden && GameMetadata.NeedsLookup(g)).Take(30).ToList();
            foreach (var g in todo)
            {
                if (_leaving.IsCancellationRequested) break;
                bool changed = await GameMetadata.FillMissingAsync(g, _leaving.Token);
                GameLibrary.Save(_games);
                if (changed) RefreshGame(g);
                await Task.Delay(1200, _leaving.Token); // stay well inside the sources' limits
            }
        }
        catch (OperationCanceledException) { /* the page was left */ }
        catch (Exception ex) { App.LogCrash("LibraryPage.Fill", ex); }
        finally { _filling = false; }
    }

    /// The add / edit dialog. Typing a name suggests matching games; picking
    /// one fills the details in and fetches its pictures on Save. Ignoring the
    /// suggestions leaves everything to the player. Returns true if saved.
    private async Task<bool> EditAsync(LibraryGame g, bool isNew)
    {
        var name = new TextBox { Header = "Name", Text = g.Name, PlaceholderText = "Start typing the game's name" };
        var suggestions = new ListView
        {
            SelectionMode = ListViewSelectionMode.None,
            IsItemClickEnabled = true,
            MaxHeight = 170,
            Visibility = Visibility.Collapsed,
        };
        var hint = new TextBlock
        {
            Text = GameMetadata.Enabled ? "Pick a match to fill in its details and pictures, or carry on and enter your own." : "",
            TextWrapping = TextWrapping.Wrap,
            Opacity = 0.7,
            FontSize = 12,
        };
        var genre = new TextBox { Header = "Genre", Text = g.Genre, PlaceholderText = "Racing, RPG, Shooter..." };
        var description = new TextBox
        {
            Header = "Description",
            Text = g.Description,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            Height = 96,
        };

        // ---- online suggestions ----
        GameDetails? picked = null;
        bool fillingIn = false;
        CancellationTokenSource? typing = null;
        name.TextChanged += async (_, _) =>
        {
            if (fillingIn || !GameMetadata.Enabled) return;
            typing?.Cancel();
            var mine = typing = new CancellationTokenSource();
            try
            {
                await Task.Delay(450, mine.Token); // wait for a pause in the typing
                var found = await GameMetadata.SuggestAsync(name.Text, mine.Token);
                if (mine.IsCancellationRequested) return;
                suggestions.ItemsSource = found;
                suggestions.Visibility = found.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            }
            catch (OperationCanceledException) { /* another letter was typed */ }
            catch (Exception ex) { App.LogCrash("LibraryPage.Suggest", ex); }
        };
        suggestions.ItemClick += async (_, e) =>
        {
            if (e.ClickedItem is not GameSuggestion s) return;
            try
            {
                typing?.Cancel();
                hint.Text = "Getting the details...";
                var d = await GameMetadata.DetailsAsync(s, _leaving.Token);
                if (d is null)
                {
                    hint.Text = "Couldn't get the details just now. You can still fill them in yourself.";
                    return;
                }
                fillingIn = true;
                name.Text = d.Name;
                if (d.Genre.Length > 0) genre.Text = d.Genre;
                if (d.Description.Length > 0) description.Text = d.Description;
                fillingIn = false;
                picked = d;
                suggestions.Visibility = Visibility.Collapsed;
                hint.Text = $"Filled in from {d.Source}. Its pictures are downloaded when you save.";
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                fillingIn = false;
                App.LogCrash("LibraryPage.Details", ex);
            }
        };

        // ---- the game's program ----
        var path = new TextBox
        {
            Header = "Game program (.exe)",
            Text = g.Path.Length > 0 ? g.Path : g.Exe,
            PlaceholderText = @"C:\Games\MyGame\game.exe",
        };
        var browse = new Button { Content = "Browse...", VerticalAlignment = VerticalAlignment.Bottom };
        browse.Click += (_, _) =>
        {
            string? file = FileDialogs.Open("Pick the game's program", ("Programs", "*.exe"), ("All files", "*.*"));
            if (file is null) return;
            path.Text = file;
            if (name.Text.Trim().Length == 0) name.Text = System.IO.Path.GetFileNameWithoutExtension(file);
        };
        var pathRow = new Grid { ColumnSpacing = 8 };
        pathRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        pathRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(browse, 1);
        pathRow.Children.Add(path);
        pathRow.Children.Add(browse);

        // ---- pictures chosen by hand (these win over downloaded ones) ----
        string? newCover = null, newWide = null;
        StackPanel PictureRow(string button, string current, Action<string> chosen)
        {
            var label = new TextBlock { Text = current, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
            var pick = new Button { Content = button };
            pick.Click += (_, _) =>
            {
                string? file = FileDialogs.Open("Pick a picture", ("Pictures", "*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.webp"), ("All files", "*.*"));
                if (file is null) return;
                chosen(file);
                label.Text = System.IO.Path.GetFileName(file);
            };
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
            row.Children.Add(pick);
            row.Children.Add(label);
            return row;
        }

        var form = new StackPanel { Spacing = 10, Width = 460 };
        form.Children.Add(name);
        form.Children.Add(suggestions);
        form.Children.Add(hint);
        form.Children.Add(genre);
        form.Children.Add(description);
        form.Children.Add(pathRow);
        form.Children.Add(PictureRow("Cover picture...", g.Artwork.Length > 0 ? "A cover is set." : "No cover yet (upright, like a game box, fits best).", f => newCover = f));
        // Animated background: a GIF or a short video; Remove clears one already set.
        string? newAnim = null;
        bool clearAnim = false;
        var animLabel = new TextBlock
        {
            Text = g.AnimatedBackground.Length > 0 ? System.IO.Path.GetFileName(g.AnimatedBackground) : "None (optional: GIF, MP4, WebM or MOV)",
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            MaxWidth = 230,
        };
        var animPick = new Button { Content = "Animated background..." };
        animPick.Click += (_, _) =>
        {
            string? file = FileDialogs.Open("Pick a GIF or a short video", ("GIFs and videos", "*.gif;*.mp4;*.webm;*.mov;*.m4v"), ("All files", "*.*"));
            if (file is null) return;
            newAnim = file;
            clearAnim = false;
            animLabel.Text = System.IO.Path.GetFileName(file);
        };
        var animClear = new Button { Content = "Remove" };
        animClear.Click += (_, _) =>
        {
            newAnim = null;
            clearAnim = true;
            animLabel.Text = "None";
        };
        var animRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        animRow.Children.Add(animPick);
        animRow.Children.Add(animClear);
        animRow.Children.Add(animLabel);

        form.Children.Add(PictureRow("Background picture...", g.Background.Length > 0 ? "A background is set." : "No background yet (wide, like a screenshot).", f => newWide = f));
        form.Children.Add(animRow);

        var dlg = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = isNew ? "Add a game" : "Edit game",
            Content = new ScrollViewer { Content = form },
            PrimaryButtonText = "Save",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
        };
        var result = await dlg.ShowAsync();
        typing?.Cancel();
        if (result != ContentDialogResult.Primary) return false;

        string typedPath = path.Text.Trim().Trim('"');
        string typedName = name.Text.Trim();
        if (typedName.Length == 0) typedName = System.IO.Path.GetFileNameWithoutExtension(typedPath);
        if (typedName.Length == 0)
        {
            SetStatus("A game needs a name. Nothing was saved.");
            return false;
        }
        g.Name = typedName;
        g.Genre = genre.Text.Trim();
        g.Description = description.Text.Trim();
        if (typedPath.Length > 0)
        {
            // A full path can be launched; a bare "game.exe" is still enough for profiles.
            bool full = typedPath.Contains('\\') || typedPath.Contains('/');
            g.Path = full ? typedPath : "";
            g.Exe = System.IO.Path.GetFileName(typedPath);
        }

        if (newCover is not null && !GameLibrary.ImportArt(g, newCover))
            SetStatus("That cover couldn't be used (png, jpg, bmp, gif or webp only).");
        if (clearAnim) GameLibrary.ClearAnimated(g);
        if (newAnim is not null && !GameLibrary.ImportAnimated(g, newAnim))
            SetStatus("That animated background couldn't be used (GIF, MP4, WebM or MOV, under 500 MB).");
        if (newWide is not null && !GameLibrary.ImportArt(g, newWide, backdrop: true))
            SetStatus("That background couldn't be used (png, jpg, bmp, gif or webp only).");

        if (picked is not null)
        {
            g.SteamAppId = picked.SteamAppId;
            g.Developer = picked.Developer;
            g.ReleaseDate = picked.ReleaseDate;
            g.TrailerUrl = picked.TrailerUrl;
            if (picked.Esrb.Length > 0) g.Esrb = picked.Esrb;
            g.DetailsFrom = picked.Source;
            SetStatus($"Downloading pictures for {g.Name}...");
            try
            {
                bool got = await GameMetadata.ApplyArtAsync(g, picked, cover: newCover is null, backdrop: newWide is null, _leaving.Token);
                SetStatus(got ? $"{g.Name} saved with its pictures." : $"{g.Name} saved. No pictures could be downloaded.");
            }
            catch (OperationCanceledException) { }
            g.BackdropTried = true;
            g.DetailsTried = true;
        }
        return true;
    }
}
