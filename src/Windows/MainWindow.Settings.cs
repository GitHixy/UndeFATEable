using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Keys;
using Dalamud.Interface;
using UndeFATEable.Engine;
using UndeFATEable.Game;
using UndeFATEable.Ipc;
using UndeFATEable.Models;
using UndeFATEable.Rules;
using UndeFATEable.UI;

namespace UndeFATEable.Windows;

public sealed partial class MainWindow
{
    private string search = "";
    private uint shopTab = GemShop.Dawntrail;
    private bool pickingKey;

    // ------------------------------------------------------------------ Goal and zones

    private void DrawGoal()
    {
        var goal = (int)Config.Goal;
        if (Theme.SegmentedControl("goal", ref goal, "Gemstones", "Shared FATE ranks", "Items and relics", "Job levels"))
        {
            Config.Goal = (Goal)goal;
            Edited();
        }
        ImGui.Spacing();
        ImGui.PushTextWrapPos();
        ImGui.TextColored(Theme.TextMuted, Config.Goal switch
        {
            Goal.SharedFates => "Farms the zones you pick until each one is at its highest Shared FATE rank, then stops.",
            Goal.Items => "Goes where the missing items drop, and stops when you have them all.",
            Goal.Levelling => "Levels the jobs you pick, one after the other, in the zones that suit their level.",
            _ => "Farms the zones you pick, in turn: when one has nothing left, the one left the longest ago comes next.",
        });
        ImGui.PopTextWrapPos();
        ImGui.Spacing();
        switch (Config.Goal)
        {
            case Goal.Items: DrawItems(); break;
            case Goal.Levelling: DrawLevelling(); break;
            default: DrawZones(Config.Goal == Goal.SharedFates); break;
        }
    }

    private void DrawZones(bool ranked)
    {
        if (ranked) Runner.Ranks.Ask(Runner.Zones.All.Select(z => z.Id).Where(z => Runner.Ranks.Done(z) == null));
        foreach (var expansion in Runner.Zones.All.Where(z => !ranked || SharedFates.Has(z.Id)).GroupBy(z => z.Expansion))
        {
            Theme.SectionHeader(Zones.Expansions.ElementAtOrDefault((int)expansion.Key) ?? "Newer");
            var all = expansion.All(z => Config.Zones.Contains(z.Id));
            const float gap = 6f;
            var columns = ImGui.GetContentRegionAvail().X > 640f ? 4 : 3;
            var width = (ImGui.GetContentRegionAvail().X - gap * (columns - 1)) / columns;
            var i = 0;
            foreach (var z in expansion)
            {
                if (i++ % columns != 0) ImGui.SameLine(0, gap);
                ZoneTile(z, width, ranked);
            }
            if (i % columns != 0) ImGui.SameLine(0, gap);
            if (Theme.GhostButton($"{(all ? "None" : "All")}##{expansion.Key}", new Vector2(64, 24)))
            {
                foreach (var z in expansion)
                    if (all) Config.Zones.Remove(z.Id);
                    else Config.Zones.Add(z.Id);
                Edited();
            }
        }
    }

    private void ZoneTile(Zone z, float width, bool ranked)
    {
        var size = new Vector2(width, 42f);
        var p = ImGui.GetCursorScreenPos();
        if (ImGui.InvisibleButton($"zone{z.Id}", size))
        {
            if (!Config.Zones.Remove(z.Id)) Config.Zones.Add(z.Id);
            Edited();
        }
        var (on, hovered) = (Config.Zones.Contains(z.Id), ImGui.IsItemHovered());
        var reachable = Player.Me == null || Runner.Zones.Reachable(z.Id);
        var draw = ImGui.GetWindowDrawList();
        var accent = !reachable ? Theme.Warn : Theme.Gold;
        draw.AddRectFilled(p, p + size, Theme.U32(on ? Theme.Mix(Theme.Surface, accent, 0.14f) : hovered ? Theme.SurfaceHover : Theme.Panel, 0.95f), Theme.Radius);
        draw.AddRect(p, p + size, Theme.U32(on ? accent : Theme.Line, on ? 0.6f : 1f), Theme.Radius, ImDrawFlags.None, 1f);
        Theme.ClipText(draw, p + new Vector2(10, 5), width - 18, z.Name, Theme.U32(on ? Theme.Text : Theme.TextMuted));

        var note = "";
        if (!reachable) note = "no aetheryte yet";
        else if (ranked && Runner.Ranks.Done(z.Id) is { } done)
        {
            var (rank, max, sofar, needed) = SharedRank.Of(done, z.Expansion == GemShop.Dawntrail);
            note = needed == 0 ? $"rank {rank}, the highest" : $"rank {rank} of {max}, {sofar}/{needed}";
        }
        else if (ranked) note = "asking the game...";
        else if (LevelZones.All.TryGetValue(z.Id, out var level)) note = level.Low == level.High ? $"level {level.Low}" : $"level {level.Low} to {level.High}";
        ImGui.SetWindowFontScale(0.85f);
        Theme.ClipText(draw, p + new Vector2(10, 23), width - 18, note, Theme.U32(reachable ? Theme.TextFaint : Theme.Warn));
        ImGui.SetWindowFontScale(1f);
        if (hovered && !reachable) Theme.Tooltip("You aren't attuned to its aetheryte: it's left out until you are.");
    }

    private void DrawItems()
    {
        foreach (var set in ItemSets.All)
        {
            var on = Config.ItemSet == set.Key;
            var have = set.Drops.Count(d => Player.ItemCount(d.Item) >= d.Count);
            Row(set.Name, $"{have} of {set.Drops.Length} complete. {string.Join(", ", set.Drops.Select(d => $"{Player.ItemCount(d.Item)}/{d.Count}"))}", 38f, () =>
            {
                if (!Theme.Toggle("toggle", ref on)) return;
                Config.ItemSet = on ? set.Key : "";
                Edited();
            });
        }
        ImGui.Spacing();
        ImGui.PushTextWrapPos();
        ImGui.TextColored(Theme.Warn, "Relic items drop only while the quest of that step is active: check it before you start.");
        ImGui.PopTextWrapPos();

        Theme.SectionHeader("Another item");
        var own = Config.ItemSet == "" && Config.OwnItem != 0;
        Row(Config.OwnItem == 0 ? "None" : Belongings.Name(Config.OwnItem), "Any item that FATEs give, in the zones below.", 200f, () =>
        {
            ImGui.SetNextItemWidth(200f);
            if (ItemPicker("Choose an item", 0, AllItems) is not { } picked) return;
            (Config.OwnItem, Config.ItemSet) = (picked, "");
            Edited();
        });
        if (!own) return;
        var count = Config.OwnItemCount;
        Row("Until you have", null, 110f, () =>
        {
            ImGui.SetNextItemWidth(110f);
            if (!ImGui.InputInt("##count", ref count, 1, 10)) return;
            Config.OwnItemCount = count;
            Edited();
        });
        DrawZones(false);
    }

    private void DrawLevelling()
    {
        Slide("Up to level", null, Config.LevelTarget, 2, 100, "", v => Config.LevelTarget = v);
        Theme.SectionHeader("Jobs, in the order they're levelled");
        var sets = Belongings.Gearsets();
        var fighters = sets.Where(g => Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.ClassJob>().GetRowOrDefault(g.Job) is { Role: > 0 }).ToList();
        if (fighters.Count == 0) ImGui.TextColored(Theme.TextFaint, "No gearset saved for a combat job.");
        foreach (var set in fighters.OrderBy(g => Config.LevelJobs.IndexOf(g.Job) is >= 0 and var at ? at : 100).ThenByDescending(g => Belongings.LevelOf(g.Job)))
        {
            var place = Config.LevelJobs.IndexOf(set.Job);
            var on = place >= 0;
            Row(on ? $"{place + 1}. {Goals.JobName(set.Job)}" : Goals.JobName(set.Job), $"level {Belongings.LevelOf(set.Job)}, gear of item level {set.ItemLevel}", 70f, () =>
            {
                if (on && place > 0)
                {
                    if (Theme.IconButton("up", FontAwesomeIcon.ArrowUp, "Earlier", size: 24)) Swap(Config.LevelJobs, place, place - 1);
                }
                else ImGui.Dummy(new Vector2(24));
                ImGui.SameLine();
                if (!Theme.Toggle("toggle", ref on)) return;
                if (on) Config.LevelJobs.Add(set.Job);
                else Config.LevelJobs.Remove(set.Job);
                Edited();
            });
        }
        ImGui.TextColored(Theme.TextFaint, "It wears the gearset with the highest item level of each job.");
    }

    private void Swap<T>(List<T> list, int a, int b)
    {
        (list[a], list[b]) = (list[b], list[a]);
        Edited();
    }

    // ------------------------------------------------------------------ FATEs and fighting

    private void DrawFateRules()
    {
        Theme.SectionHeader("Kinds to take", FontAwesomeIcon.Filter);
        const float gap = 6f;
        var kinds = Enum.GetValues<FateKind>();
        var width = (ImGui.GetContentRegionAvail().X - gap * 2) / 3f;
        for (var i = 0; i < kinds.Length; i++)
        {
            if (i % 3 != 0) ImGui.SameLine(0, gap);
            KindTile(kinds[i], width);
        }

        Theme.SectionHeader("Timing", FontAwesomeIcon.Hourglass);
        Slide("Leave those further than", "How far others will have brought it by the time we're there.", Config.MaxProgress, 10, 99, "%", v => Config.MaxProgress = v);
        Slide("Time left on arrival, at least", null, Config.MinSecondsLeft, 0, 600, " s", v => Config.MinSecondsLeft = v);
        Slide("Leave an empty zone after", "Four times as long while Twist of Fate is on: leaving the zone loses it.", Config.ZonePatience, 5, 600, " s", v => Config.ZonePatience = v);
        Switch("Other instances first", "Tries the other copies of a zone before another zone. Needs Lifestream.", Config.SwitchInstance, v => Config.SwitchInstance = v);

        Theme.SectionHeader("Always skipped", FontAwesomeIcon.Ban);
        if (Config.SkippedFates.Count == 0) ImGui.TextColored(Theme.TextFaint, "None. Right-click a FATE in Run to add it.");
        foreach (var id in Config.SkippedFates.Order().ToList())
            Row(Fates.Name(id), null, 24f, () =>
            {
                if (!Theme.IconButton("undo", FontAwesomeIcon.Undo, "Allow it again", size: 24)) return;
                Config.SkippedFates.Remove(id);
                Edited();
            });
    }

    private void KindTile(FateKind kind, float width)
    {
        var size = new Vector2(width, 40f);
        var p = ImGui.GetCursorScreenPos();
        if (ImGui.InvisibleButton($"kind{kind}", size))
        {
            if (!Config.SkippedKinds.Remove(kind)) Config.SkippedKinds.Add(kind);
            Edited();
        }
        var on = !Config.SkippedKinds.Contains(kind);
        var draw = ImGui.GetWindowDrawList();
        draw.AddRectFilled(p, p + size, Theme.U32(on ? Theme.Mix(Theme.Surface, Theme.Gold, 0.14f) : ImGui.IsItemHovered() ? Theme.SurfaceHover : Theme.Panel, 0.95f), Theme.Radius);
        draw.AddRect(p, p + size, Theme.U32(on ? Theme.Gold : Theme.Line, on ? 0.6f : 1f), Theme.Radius, ImDrawFlags.None, 1f);
        ImGui.PushFont(UiBuilder.IconFont);
        var glyph = StatusOverlay.Icon(kind).ToIconString();
        var gs = ImGui.CalcTextSize(glyph);
        draw.AddText(p + new Vector2(22f - gs.X / 2f, (size.Y - gs.Y) / 2f), Theme.U32(on ? Theme.GoldBright : Theme.TextFaint), glyph);
        ImGui.PopFont();
        Theme.ClipText(draw, p + new Vector2(42f, (size.Y - ImGui.GetTextLineHeight()) / 2f), width - 48f, kind.Label(), Theme.U32(on ? Theme.Text : Theme.TextFaint));
    }

    private void DrawFighting()
    {
        if (Runner.Running) ImGui.TextColored(Theme.TextMuted, "Who attacks, enemies at once and variety change at the next Start.");
        Theme.SectionHeader("Combat", FontAwesomeIcon.FistRaised);
        Choose("Who attacks", "VBM moves, dodges and picks targets either way.", (int)Config.Attacks, ["VBM", "RotationSolver"], v => Config.Attacks = (AttackEngine)v);
        Slide("Enemies at once", "Off takes them all.", Config.MaxPull, 0, 30, "", v => Config.MaxPull = v);
        Slide("Wait for a raise", "Then it goes back to the home point and returns.", Config.RaiseWait, 0, 120, " s", v => Config.RaiseWait = v);
        Switch("Vary spots and pauses", "Another landing spot each time, short pauses, slower ordinary steps. Dodging is never slowed down.", Config.Humanize, v => Config.Humanize = v);

        Theme.SectionHeader("Party", FontAwesomeIcon.Users);
        Choose("Playing", Config.Party switch
        {
            PartyRole.Lead => "You choose the FATEs and wait for the others. Set the others to Follow.",
            PartyRole.Follow => "Goes where the party leader goes, by what the game shows of them. Everyone has to be in the same instance.",
            _ => "On your own, whether or not you're in a party.",
        }, (int)Config.Party, ["Solo", "Lead", "Follow"], v => Config.Party = (PartyRole)v);
        if (Config.Party == PartyRole.Lead) Slide("Wait for the others", null, Config.PartyWait, 0, 120, " s", v => Config.PartyWait = v);
        if (Config.Party != PartyRole.Solo) ImGui.TextColored(Theme.TextFaint, "Each member lands on its own side of the FATE. Nobody changes instance.");
    }

    // ------------------------------------------------------------------ Gemstones

    private void ConsentButton()
    {
        if (!Theme.GhostButton("Copy \"UndeFATEable\" and open Knightshopper")) return;
        ImGui.SetClipboardText(Plugin.InternalName);
        Knightshopper.OpenSettings();
    }

    private void ConsentNotice()
    {
        if (KnightshopperConsent.Missing(Plugin.InternalName) is not { } missing) return;
        Theme.Callout(FontAwesomeIcon.Key, "Knightshopper needs your permission", $"In its settings, {missing}.", Theme.Warn);
        ConsentButton();
        ImGui.Spacing();
    }

    private void DrawGemstones()
    {
        Switch("Spend them during the run", "Knightshopper goes to the vendor and buys, then the farming goes on.", Config.Spend, v => Config.Spend = v);
        if (!Config.Spend) return;
        ConsentNotice();
        Slide("Go shopping at", "Later when the next item costs more.", Config.SpendAt, 50, StopRules.GemCap - StopRules.GemRoom, " gems", v => Config.SpendAt = v);

        Theme.SectionHeader("What to buy", FontAwesomeIcon.ShoppingBasket);
        var tab = (int)(GemShop.Dawntrail - shopTab);
        if (Theme.SegmentedControl("expansion", ref tab, "Dawntrail", "Endwalker", "Shadowbringers")) shopTab = GemShop.Dawntrail - (uint)tab;
        ImGui.SameLine();
        ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X);
        if (ItemPicker("Add an item", shopTab, () => Runner.Gemstones.All.Where(i => i.Expansion == shopTab).Select(i => (i.Id, i.Name, i.Icon, (string?)$"{i.Price}"))) is { } picked
            && Config.WishesOf(shopTab).All(w => w.Item != picked))
        {
            Config.WishesOf(shopTab).Add(new Wish(picked, 1));
            Edited();
        }
        ImGui.Spacing();
        DrawWishes(Config.WishesOf(shopTab));
        ImGui.Spacing();
        ImGui.PushTextWrapPos();
        ImGui.TextColored(Theme.TextFaint, "Bought from the top down: a dear item is saved for before anything under it. The list of the expansion you're farming comes first, then the others.");
        ImGui.PopTextWrapPos();
    }

    private void DrawWishes(List<Wish> list)
    {
        if (list.Count == 0)
        {
            ImGui.TextColored(Theme.TextFaint, "Nothing on this list yet.");
            return;
        }
        if (!ImGui.BeginTable("wishes", 5, ImGuiTableFlags.RowBg | ImGuiTableFlags.SizingFixedFit)) return;
        ImGui.TableSetupColumn("Item", ImGuiTableColumnFlags.WidthStretch);
        ImGui.TableSetupColumn("Price");
        ImGui.TableSetupColumn("You have");
        ImGui.TableSetupColumn("Until you have", ImGuiTableColumnFlags.WidthFixed, 110f);
        ImGui.TableSetupColumn("", ImGuiTableColumnFlags.WidthFixed, 56f);
        ImGui.TableHeadersRow();
        for (var i = 0; i < list.Count; i++)
        {
            var w = list[i];
            var held = Player.ItemCount(w.Item);
            var complete = Player.Learned(w.Item) || w.Target > 0 && held >= w.Target;
            ImGui.PushID(i);
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            Icon(Belongings.Icon(w.Item), 24f);
            ImGui.SameLine();
            ImGui.AlignTextToFramePadding();
            LearnedMark(w.Item);
            ImGui.SameLine();
            ImGui.AlignTextToFramePadding();
            ImGui.TextColored(complete ? Theme.Good : Theme.Text, Belongings.Name(w.Item));
            ImGui.TableNextColumn();
            ImGui.AlignTextToFramePadding();
            ImGui.TextColored(Theme.Gold, $"{Runner.Gemstones.Price(w.Item)}");
            ImGui.TableNextColumn();
            ImGui.AlignTextToFramePadding();
            ImGui.TextColored(Theme.TextMuted, $"{held}");
            ImGui.TableNextColumn();
            var target = w.Target;
            ImGui.SetNextItemWidth(106f);
            if (ImGui.InputInt("##target", ref target, 1, 10))
            {
                list[i] = w with { Target = Math.Max(0, target) };
                Edited();
            }
            if (ImGui.IsItemHovered()) Theme.Tooltip("0 keeps buying it for as long as the run goes on. What you've already learned is never bought.");
            ImGui.TableNextColumn();
            if (i == 0) ImGui.Dummy(new Vector2(24));
            else if (Theme.IconButton("up", FontAwesomeIcon.ArrowUp, "Before the one above", size: 24)) Swap(list, i, i - 1);
            ImGui.SameLine(0, 4);
            if (Theme.IconButton("remove", FontAwesomeIcon.Trash, "Take it off the list", Theme.Bad, size: 24))
            {
                list.RemoveAt(i--);
                Edited();
            }
            ImGui.PopID();
        }
        ImGui.EndTable();
    }

    private static List<(uint, string, uint, string?)>? everything;

    private static IEnumerable<(uint Id, string Name, uint Icon, string? Note)> AllItems()
        => everything ??= Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.Item>().Where(i => i.RowId > 100 && i.Name.ByteLength > 0)
            .Select(i => (i.RowId, i.Name.ExtractText(), (uint)i.Icon, (string?)null)).ToList();

    /// <summary>A list to search in. The item picked, null while none is.</summary>
    private uint? ItemPicker(string hint, uint id, Func<IEnumerable<(uint Id, string Name, uint Icon, string? Note)>> items)
    {
        // Enough for all an expansion sells: what is still missing has to show without a search.
        const int most = 250;
        if (!ImGui.BeginCombo($"##pick{id}", hint, ImGuiComboFlags.HeightLarge)) return null;
        if (ImGui.IsWindowAppearing())
        {
            search = "";
            ImGui.SetKeyboardFocusHere();
        }
        ImGui.SetNextItemWidth(-1);
        ImGui.InputTextWithHint("##search", "Search", ref search, 60);
        uint? picked = null;
        foreach (var (item, name, icon, note) in items().Where(i => i.Name.Contains(search, StringComparison.OrdinalIgnoreCase)).Take(most))
        {
            ImGui.PushID((int)item);
            Icon(icon, 22f);
            ImGui.SameLine();
            LearnedMark(item);
            ImGui.SameLine();
            if (ImGui.Selectable(note == null ? name : $"{name}  ({note})")) picked = item;
            ImGui.PopID();
        }
        ImGui.EndCombo();
        return picked;
    }

    // ------------------------------------------------------------------ Upkeep

    private void DrawUpkeep()
    {
        ImGui.TextColored(Theme.TextMuted, "Seen to between one FATE and the next.");
        if (Config.KeepsDarkMatter || Config.KeepsGreens) ConsentNotice();
        Theme.SectionHeader("Gear", FontAwesomeIcon.Tools);
        Choose("Repairs", Config.Repair == RepairWay.Self ? "With your own dark matter, for the crafts you have the level for. At a mender when that can't be done." : null, (int)Config.Repair, ["Off", "Myself", "Mender"], v => Config.Repair = (RepairWay)v);
        if (Config.Repair != RepairWay.Off) Slide("When the worst piece is under", $"Now at {Belongings.Condition:F0}%.", Config.RepairBelow, 1, 99, "%", v => Config.RepairBelow = v);
        if (Config.Repair == RepairWay.Self)
        {
            Switch("Buy dark matter", $"Grade 8, for gil through Knightshopper, when you have fewer than {Belongings.FullRepair}. You have {Player.ItemCount(Belongings.DarkMatter)}.", Config.BuyDarkMatter, v => Config.BuyDarkMatter = v);
            if (Config.BuyDarkMatter) Slide("Dark matter to hold", null, Config.DarkMatterStock, 20, 999, "", v => Config.DarkMatterStock = v);
        }
        Switch("Extract materia", "From the pieces you wear, as soon as they're ready.", Config.ExtractMateria, v => Config.ExtractMateria = v);

        Theme.SectionHeader("Food", FontAwesomeIcon.Utensils);
        Switch("Eat", "More experience, and the stats of the meal.", Config.Eat, v => Config.Eat = v);
        if (Config.Eat)
            Row("Meal", null, 260f, () =>
            {
                ImGui.SetNextItemWidth(260f);
                if (!ImGui.BeginCombo("##food", Config.Food == 0 ? "The best in your bags" : Belongings.Name(Config.Food))) return;
                foreach (var (id, name) in Belongings.Meals().Prepend((0u, "The best in your bags")))
                    if (ImGui.Selectable($"{name}##{id}", Config.Food == id))
                    {
                        Config.Food = id;
                        Edited();
                    }
                ImGui.EndCombo();
            });

        Theme.SectionHeader("Chocobo", FontAwesomeIcon.Feather);
        Switch("Keep it with you", $"One Gysahl Greens each half hour. You have {Player.ItemCount(Belongings.GysahlGreens)}.", Config.Chocobo, v => Config.Chocobo = v);
        if (Config.Chocobo)
        {
            Choose("Stance", null, (int)Config.ChocoboStance - 4, ["Free", "Defender", "Attacker", "Healer"], v => Config.ChocoboStance = (Stance)(v + 4));
            Switch("Buy Gysahl Greens", "For gil through Knightshopper, when you're down to the last one.", Config.BuyGreens, v => Config.BuyGreens = v);
            if (Config.BuyGreens) Slide("Greens to hold", null, Config.GreensStock, 5, 999, "", v => Config.GreensStock = v);
        }

        Theme.SectionHeader("Retainers", FontAwesomeIcon.Bell);
        Switch("Send them off again", "When their ventures are done, goes to a summoning bell and lets AutoRetainer see to them.", Config.Retainers, v => Config.Retainers = v);
    }

    // ------------------------------------------------------------------ Stops and view

    private void DrawStops()
    {
        Switch("Before gemstones are lost at the cap", $"At {StopRules.GemCap - StopRules.GemRoom} of {StopRules.GemCap}, unless there's still something to buy.", Config.StopAtGemCap, v => Config.StopAtGemCap = v);
        Slide("After this long", null, Config.StopAfterMinutes, 0, 720, " min", v => Config.StopAfterMinutes = v);
        Slide("After this many FATEs", null, Config.StopAfterFates, 0, 500, "", v => Config.StopAfterFates = v);
        ImGui.Spacing();
        ImGui.TextColored(Theme.TextFaint, "It always finishes the FATE it's on and collects its reward first.");
    }

    private void DrawView()
    {
        Theme.SectionHeader("Overlay", FontAwesomeIcon.WindowRestore);
        Switch("Show it during a run", null, Config.Overlay, v => Config.Overlay = v);
        Switch("Keep it in place", "It can't be moved or resized.", Config.OverlayLocked, v => Config.OverlayLocked = v);

        Theme.SectionHeader("Cinematic view", FontAwesomeIcon.Film);
        ImGui.PushTextWrapPos();
        ImGui.TextColored(Theme.TextMuted, "Hides the game's interface and films the run from changing angles. The farming goes on as before.");
        ImGui.PopTextWrapPos();
        Row("Key", "Works during a run.", 200f, () =>
        {
            if (pickingKey && Cinema.Cinema.Held() is > 0 and var key)
            {
                Config.CinemaKey = key;
                pickingKey = false;
                Edited();
            }
            var name = Config.CinemaKey == 0 ? "None" : ((VirtualKey)Config.CinemaKey).GetFancyName();
            if (Theme.GhostButton(pickingKey ? "Press a key..." : name, new Vector2(140, 0))) pickingKey = !pickingKey;
            ImGui.SameLine();
            if (!Theme.IconButton("nokey", FontAwesomeIcon.Times, "No key", size: 24)) return;
            Config.CinemaKey = 0;
            pickingKey = false;
            Edited();
        });
    }
}
