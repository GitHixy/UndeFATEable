using System;
using System.Collections.Generic;
using System.Linq;
using UndeFATEable.Models;

namespace UndeFATEable.Ipc;

public enum DependencyState
{
    Missing,

    /// <summary>On, but not answering: still starting, or too old.</summary>
    Silent,
    Ready,
}

public sealed class Dependency(string name, string internalName, string why, string? repo, Func<bool> answers, Func<Configuration, bool> required)
{
    public string Name { get; } = name;
    public string InternalName { get; } = internalName;
    public string Why { get; } = why;

    /// <summary>The custom repository it's in, null for Dalamud's own.</summary>
    public string? Repo { get; } = repo;
    public Func<Configuration, bool> Required { get; } = required;
    public DependencyState State { get; private set; }
    public string? Version { get; private set; }

    internal void Refresh(IReadOnlyDictionary<string, string> loaded)
    {
        Version = loaded.GetValueOrDefault(InternalName);
        State = Version == null ? DependencyState.Missing : answers() ? DependencyState.Ready : DependencyState.Silent;
    }
}

/// <summary>The plugins a run needs or uses, and the ones that would fight it for the character.</summary>
public sealed class Dependencies
{
    private static readonly TimeSpan Fresh = TimeSpan.FromSeconds(3);

    private const string Nightmare = "https://github.com/NightmareXIV/MyDalamudPlugins/raw/main/pluginmaster.json";

    private readonly Configuration config;
    private readonly AutoRetainer retainers;
    private Dictionary<string, string> loaded = [];
    private DateTime checkedAt;

    public IReadOnlyList<Dependency> All { get; }

    public Dependencies(Configuration config, Vbm vbm, Realm realm, Rsr rsr, Knightshopper shop, Lifestream lifestream, AutoRetainer retainers)
    {
        this.config = config;
        this.retainers = retainers;
        All =
        [
            new("BossMod (VBM)", "BossMod", "Fights, dodges, gathers and hands in.", "https://puni.sh/api/repository/veyn", () => vbm.Available, _ => true),
            new("Mapping the Realm", "MappingTheRealm", "Flies, walks and teleports. Version 2.0 or later.", "https://love.puni.sh/ment.json", () => realm.Available, _ => true),
            new("RotationSolver Reborn", "RotationSolver", "Attacks in VBM's place, when you choose it in the settings.", "https://raw.githubusercontent.com/FFXIV-CombatReborn/CombatRebornRepo/main/pluginmaster.json", () => rsr.Available, c => c.Attacks == AttackEngine.Rsr),
            new("Knightshopper", "Knightshopper", "Spends the gemstones and buys dark matter and Gysahl Greens, when you turn that on.", "https://puni.sh/api/repository/knightmore", () => shop.Available, c => c.UsesShop),
            new("Lifestream", "Lifestream", "Changes instance when a zone has run dry.", Nightmare, () => lifestream.Available, _ => false),
            new("AutoRetainer", "AutoRetainer", "Sees to your retainers between FATEs, when you turn that on.", "https://love.puni.sh/ment.json", () => retainers.Available, c => c.Retainers),
            new("FateLimit", "FateLimit", "Shows the edge of the FATE you're in.", null, () => true, _ => false),
            new("TextAdvance", "TextAdvance", "Hands items over in collect FATEs. Without it we do it ourselves.", Nightmare, () => true, _ => false),
        ];
    }

    public void Refresh(bool force = false)
    {
        if (!force && DateTime.UtcNow - checkedAt < Fresh) return;
        checkedAt = DateTime.UtcNow;
        loaded = Plugin.PluginInterface.InstalledPlugins.Where(p => p.IsLoaded)
            .GroupBy(p => p.InternalName, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First().Version.ToString(), StringComparer.OrdinalIgnoreCase);
        foreach (var d in All) d.Refresh(loaded);
    }

    /// <summary>Why a run can't start or go on, null when it can.</summary>
    public string? Problem
    {
        get
        {
            Refresh();
            foreach (var d in All.Where(d => d.Required(config)))
                switch (d.State)
                {
                    case DependencyState.Missing: return $"{d.Name} is missing or turned off";
                    case DependencyState.Silent: return $"{d.Name} is on but doesn't answer: update it, or turn it off and on again";
                }
            if (loaded.ContainsKey("BossModReborn")) return "BossModReborn is on and takes over VBM's calls: turn it off";
            if (loaded.ContainsKey("AutoRetainer") && retainers.Multi) return "AutoRetainer's multi mode is on and would change character: turn it off";
            if (config.Attacks == AttackEngine.Vbm && loaded.ContainsKey("WrathCombo") && Asks("WrathCombo.GetAutoRotationState"))
                return "Wrath Combo's Auto-Rotation is on and would attack on top of VBM: turn it off";
            return null;
        }
    }

    /// <summary>Not a reason to refuse: it doesn't say whether it's running.</summary>
    public string? Warning => loaded.ContainsKey("AutoFateGrind") ? "AutoFateGrind is on too: don't run both at once" : null;

    private static bool Asks(string question) => Call.Try(question, () => Plugin.PluginInterface.GetIpcSubscriber<bool>(question).InvokeFunc(), false);

    public static void OpenInstaller(string search)
        => Call.Try("The plugin installer", () => Plugin.PluginInterface.OpenPluginInstallerTo(Dalamud.Interface.PluginInstallerOpenKind.AllPlugins, search));
}
