using System;
using System.Collections.Generic;
using System.Linq;
using DXO.UI.Native;
using DXO.UI.ViewModels;

namespace DXO.UI.Services;

/// Which profile and output a game runs with, as the Play page shows and
/// changes it. The same rules as Game profiles: a game is linked to a profile
/// through that profile's `match_process`, and a controller can have its own
/// profile for a game in its settings. What games see is a controller setting;
/// a game can remember one per controller, applied when it starts from DXO.
public static class GameLinks
{
    public const string Native = "none", Xbox = "xbox360", DualShock = "dual_shock4";

    /// The profile every controller uses in this game, or null.
    public static string? GameProfile(string exe)
    {
        if (exe.Length == 0) return null;
        return ProfileStore.All().Select(p => p.Model)
            .FirstOrDefault(m => m.MatchProcess.Any(x => x.Equals(exe, StringComparison.OrdinalIgnoreCase)))?.Name;
    }

    /// Exes that have a profile of their own (for everyone or for one controller).
    public static HashSet<string> LinkedExes()
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (_, m) in ProfileStore.All()) foreach (var x in m.MatchProcess) set.Add(x);
        if (App.Engine is { } eng)
            foreach (var p in eng.ListPads())
                if (ControllerModel.FromJson(eng.ControllerJson(p.Slot)) is { } c)
                    foreach (var x in c.GameProfiles.Keys) set.Add(x);
        return set;
    }

    /// Link `exe` to profile `name` for every controller (null = no profile), taking it out of the others.
    public static bool SetGameProfile(string exe, string? name)
    {
        if (exe.Length == 0) return false;
        var active = ProfileStore.Active();
        bool ok = true;
        foreach (var (path, m) in ProfileStore.All())
        {
            bool had = m.MatchProcess.Any(x => x.Equals(exe, StringComparison.OrdinalIgnoreCase));
            bool want = name is not null && m.Name == name;
            if (had == want) continue;
            m.MatchProcess.RemoveAll(x => x.Equals(exe, StringComparison.OrdinalIgnoreCase));
            if (want) m.MatchProcess.Add(exe);
            if (!ProfileStore.Save(m, path)) { ok = false; continue; }
            // Keep the engine's copy of the active profile in step (see GamesPage.Assign).
            if (active is not null && active.Name == m.Name)
            {
                active.MatchProcess = m.MatchProcess.ToList();
                ProfileStore.ApplyActive(active);
            }
        }
        return ok;
    }

    /// A new profile named after the game, copied from "Default", linked to it. Returns its name.
    public static string? NewProfileFor(string gameName, string exe)
    {
        if (exe.Length == 0 || !SetGameProfile(exe, null)) return null;
        var start = ProfileStore.All().FirstOrDefault(p => p.Model.Name.Equals("Default", StringComparison.OrdinalIgnoreCase)).Model;
        var m = start?.Clone() ?? new ProfileModel();
        m.Name = gameName;
        m.MatchProcess = new List<string> { exe };
        return ProfileTransfer.Add(m);
    }

    public static ControllerModel? Controller(int slot) =>
        App.Engine is { } eng ? ControllerModel.FromJson(eng.ControllerJson(slot)) : null;

    /// This controller's own profile for the game, or null (= same as every controller).
    public static string? PadProfile(int slot, string exe) => exe.Length == 0 ? null : Controller(slot)?.ProfileFor(exe);

    public static bool SetPadProfile(int slot, string exe, string? name)
    {
        if (App.Engine is not { } eng || exe.Length == 0 || Controller(slot) is not { } c) return false;
        c.SetProfileFor(exe, name);
        return eng.SetControllerJson(slot, c.ToJson());
    }

    /// The profile this controller ends up with in the game, or null = whatever is active.
    public static string? EffectiveProfile(int slot, string exe) => PadProfile(slot, exe) ?? GameProfile(exe);

    /// What games see from this controller right now: none / xbox360 / dual_shock4.
    public static string Output(int slot) => Controller(slot)?.Target ?? Xbox;

    /// Change what games see from this controller (it reconnects as the new device).
    public static bool SetOutput(int slot, string target)
    {
        if (App.Engine is not { } eng || Controller(slot) is not { } c) return false;
        if (c.Target == target) return true;
        c.Target = target;
        return eng.SetControllerJson(slot, c.ToJson());
    }

    public static string OutputName(string target) => target switch
    {
        Native => "Native",
        DualShock => "DualShock 4",
        _ => "Xbox 360",
    };

    /// Before a game starts from DXO: put back what it remembers games should see.
    public static void ApplyRemembered(LibraryGame g)
    {
        if (!g.RememberOutput || App.Engine is not { } eng) return;
        foreach (var p in eng.ListPads())
            if (g.Outputs.TryGetValue(p.Id, out var target)) SetOutput(p.Slot, target);
    }
}
