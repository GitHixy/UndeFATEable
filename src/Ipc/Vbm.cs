using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using System.Text.Json.Nodes;
using Dalamud.Plugin.Ipc;
using UndeFATEable.Models;

namespace UndeFATEable.Ipc;

/// <summary>
/// VBM fights the FATE: it syncs our level, picks targets (the Forlorn first), moves, dodges, gathers and hands in. All through a
/// preset of ours, on only during a fight. The player's own presets and AI switch are put back at the end of the run.
/// </summary>
public sealed class Vbm
{
    private const string Prefix = "BossMod.", Mine = "UndeFATEable";
    private const string Targets = "BossMod.Autorotation.MiscAI.AutoTarget";
    private const string Movement = "BossMod.Autorotation.MiscAI.NormalMovement";
    private const string FateHelper = "BossMod.Autorotation.MiscAI.FateUtils";
    private const string Range = "BossMod.Autorotation.MiscAI.StayCloseToTarget";

    private readonly ICallGateSubscriber<string, string?> get = Sub<string, string?>("Presets.Get");
    private readonly ICallGateSubscriber<string, bool, bool> create = Plugin.PluginInterface.GetIpcSubscriber<string, bool, bool>(Prefix + "Presets.Create");
    private readonly ICallGateSubscriber<List<string>> active = Plugin.PluginInterface.GetIpcSubscriber<List<string>>(Prefix + "Presets.GetActiveList");
    private readonly ICallGateSubscriber<List<string>, bool> setActive = Sub<List<string>, bool>("Presets.SetActiveList");
    private readonly ICallGateSubscriber<string, string, string, string, bool> hold
        = Plugin.PluginInterface.GetIpcSubscriber<string, string, string, string, bool>(Prefix + "Presets.AddTransientStrategy");
    private readonly ICallGateSubscriber<string, string, string, bool> release
        = Plugin.PluginInterface.GetIpcSubscriber<string, string, string, bool>(Prefix + "Presets.ClearTransientStrategy");
    private readonly ICallGateSubscriber<Vector3, float, bool, bool> drawMap = Plugin.PluginInterface.GetIpcSubscriber<Vector3, float, bool, bool>(Prefix + "ObstacleMap.Generate");
    private readonly ICallGateSubscriber<bool> hasMap = Plugin.PluginInterface.GetIpcSubscriber<bool>(Prefix + "ObstacleMap.HasTempMap");
    private readonly ICallGateSubscriber<bool> clearMap = Plugin.PluginInterface.GetIpcSubscriber<bool>(Prefix + "ObstacleMap.ClearTempMap");
    private readonly ICallGateSubscriber<bool> aiOn = Plugin.PluginInterface.GetIpcSubscriber<bool>(Prefix + "AI.IsEnabled");
    private readonly ICallGateSubscriber<IReadOnlyList<string>, bool, List<string>> config
        = Plugin.PluginInterface.GetIpcSubscriber<IReadOnlyList<string>, bool, List<string>>(Prefix + "Configuration");

    private List<string>? theirs;
    private bool theirAi;
    private bool still;

    private static ICallGateSubscriber<T, TRet> Sub<T, TRet>(string name) => Plugin.PluginInterface.GetIpcSubscriber<T, TRet>(Prefix + name);

    public bool Available => Call.Try("VBM", () => create.HasFunction && setActive.HasFunction && active.InvokeFunc() != null, false);

    /// <summary>Makes the preset for this run. Null when it worked, else what went wrong.</summary>
    public string? Prepare(AttackEngine attacks, int maxPull, bool fightsClose, bool humanize)
    {
        theirs = Call.Try("VBM's presets", () => active.InvokeFunc(), []);
        theirAi = Call.Try("VBM's AI", () => aiOn.InvokeFunc(), false);
        // Its AI brings a preset of its own along, which would go on moving and targeting between our fights.
        if (theirAi) SetAi(false);
        return Build(attacks, maxPull, fightsClose, humanize);
    }

    /// <summary>The preset alone, again after a change of job.</summary>
    public string? Build(AttackEngine attacks, int maxPull, bool fightsClose, bool humanize)
    {
        // Built from VBM's own presets, so its updates to a job reach us too.
        var modules = new JsonObject();
        if (attacks == AttackEngine.Vbm)
            foreach (var source in (string[])["VBM Default", "VBM AI"])
            {
                var raw = Call.Try(source, () => get.InvokeFunc(source), null);
                if (raw == null || JsonNode.Parse(raw)?["Modules"] is not JsonObject found) return $"VBM has no \"{source}\" preset to build from";
                foreach (var (name, tracks) in found)
                    if (!modules.ContainsKey(name)) modules[name] = tracks?.DeepClone();
            }
        // The rotations know their job's range; without them it has to be said.
        else modules[Range] = Tracks(("range", fightsClose ? "2.6" : "20"));

        modules[Targets] = Tracks(("Retarget", "Always"), ("FATE", "Enabled"));
        modules[FateHelper] = Tracks(("Hand-in", "Enabled"), ("Collect", "Enabled"), ("Sync", "Enable"), ("Chocobo", "Disabled"));
        modules[Movement] = humanize
            // Only ordinary steps wait a moment. Dodging never does.
            ? Tracks(("Destination", "Pathfind"), ("ForbiddenZoneCushion", Random.Shared.Next(2) == 0 ? "Small" : "Medium"),
                ("DelayMovement", "Short"), ("SeparateDodgeDelay", "Enabled"), ("DodgeDelayMovement", "None"))
            : Tracks(("Destination", "Pathfind"), ("ForbiddenZoneCushion", "Small"));

        var preset = new JsonObject { ["Name"] = Mine, ["Modules"] = modules }.ToJsonString();
        if (!Call.Try("Our preset", () => create.InvokeFunc(preset, true), false)) return "VBM refused the preset";
        still = false;
        if (maxPull > 0 && !Hold(Targets, "MaxTargets", maxPull.ToString(CultureInfo.InvariantCulture)))
            Plugin.Log.Warning("VBM has no limit on the enemies it pulls: it will take them all");
        return null;
    }

    private static JsonArray Tracks(params (string Track, string Option)[] tracks)
    {
        var list = new JsonArray();
        foreach (var (track, option) in tracks) list.Add(new JsonObject { ["Track"] = track, ["Option"] = option });
        return list;
    }

    public bool Fighting => Call.Try("VBM's presets", () => active.InvokeFunc().Contains(Mine), false);

    public bool Fight(bool on)
    {
        if (!on) Stand(false);
        return Call.Try("Turning our preset on or off", () => setActive.InvokeFunc(on ? [Mine] : []), false);
    }

    /// <summary>Goes on attacking without moving, while something else walks us.</summary>
    public void Stand(bool on)
    {
        if (still == on) return;
        still = on;
        if (on) Hold(Movement, "Destination", "None");
        else Call.Try("VBM's movement", () => release.InvokeFunc(Mine, Movement, "Destination"), false);
    }

    private bool Hold(string module, string track, string value) => Call.Try($"VBM's {track}", () => hold.InvokeFunc(Mine, module, track, value), false);

    /// <summary>Has it ask for a map of what can't be walked on around here. False when it's busy with one.</summary>
    public bool DrawMap(Vector3 center, float radius) => Call.Try("VBM's obstacle map", () => drawMap.InvokeFunc(center, radius, false), false);

    public bool HasMap => Call.Try("VBM's obstacle map", () => hasMap.InvokeFunc(), false);
    public void ClearMap() => Call.Try("VBM's obstacle map", () => clearMap.InvokeFunc(), false);

    /// <summary>Everything as the player had it.</summary>
    public void GiveBack()
    {
        if (theirs == null) return;
        Fight(false);
        var before = theirs;
        theirs = null;
        // Our own can be in there after a crash in the middle of a run.
        before.RemoveAll(n => n is Mine or "VBM Multibox");
        if (before.Count > 0) Call.Try("The player's presets", () => setActive.InvokeFunc(before), false);
        if (theirAi) SetAi(true);
    }

    private void SetAi(bool on) => Call.Try("VBM's AI switch", () => config.InvokeFunc(["AIConfig", "Enabled", on ? "true" : "false"], false), []);
}
