using System;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using UndeFATEable.Engine;
using UndeFATEable.Game;
using UndeFATEable.Ipc;
using UndeFATEable.Models;
using UndeFATEable.Rules;
using UndeFATEable.UI;

namespace UndeFATEable.Windows;

public sealed partial class MainWindow : Window
{
    private const float Side = 138f;

    private static readonly (FontAwesomeIcon Icon, string Name)[] Pages =
    [
        (FontAwesomeIcon.Play, "Run"), (FontAwesomeIcon.Bullseye, "Goal"), (FontAwesomeIcon.Fire, "FATEs"), (FontAwesomeIcon.FistRaised, "Fighting"),
        (FontAwesomeIcon.Gem, "Gemstones"), (FontAwesomeIcon.Tools, "Upkeep"), (FontAwesomeIcon.StopCircle, "When to stop"), (FontAwesomeIcon.Eye, "View"),
        (FontAwesomeIcon.PuzzlePiece, "Plugins"), (FontAwesomeIcon.List, "Log"),
    ];

    private readonly Plugin plugin;
    private int page;
    private DateTime? editedAt;

    private Configuration Config => plugin.Configuration;
    private Runner Runner => plugin.Runner;

    public MainWindow(Plugin plugin) : base("UndeFATEable###UndeFATEableMain")
    {
        this.plugin = plugin;
        Size = new Vector2(780, 640);
        SizeConstraintMin = new Vector2(640, 440);
        SizeConstraintMax = new Vector2(1300, 1400);
    }

    protected override void DrawContents()
    {
        Theme.WindowHeader(FontAwesomeIcon.Fire, "UndeFATEable", "The FATE worth the most, every time");
        using (var side = Theme.Region("side", new Vector2(Side, 0)))
            if (side) DrawSide();
        ImGui.SameLine(0, 14);
        using (var body = Theme.Region("body", Vector2.Zero))
        {
            if (body)
                switch (Pages[page].Name)
                {
                    case "Run": DrawRun(); break;
                    case "Goal": DrawGoal(); break;
                    case "FATEs": DrawFateRules(); break;
                    case "Fighting": DrawFighting(); break;
                    case "Gemstones": DrawGemstones(); break;
                    case "Upkeep": DrawUpkeep(); break;
                    case "When to stop": DrawStops(); break;
                    case "View": DrawView(); break;
                    case "Plugins": DrawPlugins(); break;
                    case "Log": DrawLog(); break;
                }
        }

        // Not at every step of a slider.
        if (editedAt is not { } at || DateTime.UtcNow - at < TimeSpan.FromSeconds(1)) return;
        editedAt = null;
        Config.Sanitize();
        plugin.ConfigService.Save();
    }

    private void Edited() => editedAt = DateTime.UtcNow;
    private void Show(string name) => page = Array.FindIndex(Pages, p => p.Name == name);

    private void DrawSide()
    {
        var draw = ImGui.GetWindowDrawList();
        for (var i = 0; i < Pages.Length; i++)
        {
            var (icon, name) = Pages[i];
            var p = ImGui.GetCursorScreenPos();
            var size = new Vector2(Side - 2f, 32f);
            if (ImGui.InvisibleButton(name, size)) page = i;
            var (chosen, hovered) = (page == i, ImGui.IsItemHovered());
            if (chosen)
            {
                draw.AddRectFilled(p, p + size, Theme.U32(Theme.Gold, 0.15f), Theme.Radius);
                draw.AddRectFilled(p + new Vector2(0, 7), p + new Vector2(2.5f, size.Y - 7), Theme.U32(Theme.Gold), 1.5f);
            }
            else if (hovered) draw.AddRectFilled(p, p + size, Theme.U32(Theme.Crystal, 0.12f), Theme.Radius);
            var color = Theme.U32(chosen ? Theme.GoldBright : hovered ? Theme.Text : Theme.TextMuted);
            ImGui.PushFont(UiBuilder.IconFont);
            var glyph = icon.ToIconString();
            var gs = ImGui.CalcTextSize(glyph);
            draw.AddText(p + new Vector2(20f - gs.X / 2f, (size.Y - gs.Y) / 2f), color, glyph);
            ImGui.PopFont();
            draw.AddText(p + new Vector2(38f, (size.Y - ImGui.GetTextLineHeight()) / 2f), color, name);
        }
    }

    // ------------------------------------------------------------------ Rows

    /// <summary>One setting: its name and what it does on the left, its control on the right.</summary>
    private static void Row(string label, string? note, float wide, Action control)
    {
        var p = ImGui.GetCursorScreenPos();
        var width = ImGui.GetContentRegionAvail().X;
        var left = ImGui.GetCursorPosX();
        ImGui.BeginGroup();
        ImGui.AlignTextToFramePadding();
        ImGui.TextColored(Theme.Text, label);
        if (note != null)
        {
            ImGui.PushTextWrapPos(left + width - wide - 24f);
            ImGui.TextColored(Theme.TextFaint, note);
            ImGui.PopTextWrapPos();
        }
        ImGui.EndGroup();
        var bottom = ImGui.GetCursorScreenPos().Y;
        ImGui.SetCursorScreenPos(new Vector2(p.X + width - wide - 4f, p.Y));
        ImGui.PushID(label);
        control();
        ImGui.PopID();
        ImGui.SetCursorScreenPos(new Vector2(p.X, Math.Max(bottom, ImGui.GetCursorScreenPos().Y)));
        Theme.HairLine();
    }

    private void Switch(string label, string? note, bool value, Action<bool> set) => Row(label, note, 38f, () =>
    {
        if (!Theme.Toggle("toggle", ref value)) return;
        set(value);
        Edited();
    });

    private void Slide(string label, string? note, int value, int min, int max, string unit, Action<int> set) => Row(label, note, 200f, () =>
    {
        ImGui.SetNextItemWidth(200f);
        if (!ImGui.SliderInt("##value", ref value, min, max, value == 0 && min == 0 ? "off" : $"%d{unit.Replace("%", "%%")}")) return;
        set(value);
        Edited();
    });

    private void Choose(string label, string? note, int value, string[] options, Action<int> set)
    {
        var wide = options.Sum(o => ImGui.CalcTextSize(o).X + 22f) + 6f;
        Row(label, note, wide, () =>
        {
            if (!Theme.SegmentedControl("choice", ref value, options)) return;
            set(value);
            Edited();
        });
    }

    private static void Icon(uint icon, float size)
    {
        if (icon == 0) ImGui.Dummy(new Vector2(size));
        else ImGui.Image(Plugin.Textures.GetFromGameIcon(new Dalamud.Interface.Textures.GameIconLookup(icon)).GetWrapOrEmpty().Handle, new Vector2(size));
    }

    /// <summary>A check mark for what's already learned. It takes the same room without one, so names stay in line.</summary>
    private static void LearnedMark(uint item)
    {
        const float width = 18f;
        var p = ImGui.GetCursorScreenPos();
        ImGui.Dummy(new Vector2(width, ImGui.GetTextLineHeight()));
        if (!Player.Learned(item)) return;
        if (ImGui.IsItemHovered()) Theme.Tooltip("You've already learned this one.");
        ImGui.PushFont(UiBuilder.IconFont);
        ImGui.GetWindowDrawList().AddText(p, Theme.U32(Theme.Good), FontAwesomeIcon.Check.ToIconString());
        ImGui.PopFont();
    }

    // ------------------------------------------------------------------ Run

    private void DrawRun()
    {
        if (Runner.Running)
        {
            if (Theme.DangerButton("Stop", new Vector2(130, 36))) Runner.Stop("you pressed Stop");
            ImGui.SameLine(0, 12);
            ImGui.SetCursorPosY(ImGui.GetCursorPosY() + 8);
            ImGui.TextColored(Theme.Text, Runner.Step);
        }
        else
        {
            var problem = Runner.CantStart();
            ImGui.BeginDisabled(problem != null);
            if (Theme.PrimaryButton("Start", new Vector2(130, 36))) Runner.Start();
            ImGui.EndDisabled();
            if (problem != null)
            {
                ImGui.SameLine(0, 12);
                ImGui.SetCursorPosY(ImGui.GetCursorPosY() + 8);
                ImGui.PushTextWrapPos();
                ImGui.TextColored(Theme.Warn, problem);
                ImGui.PopTextWrapPos();
                if (problem.StartsWith("In Knightshopper", StringComparison.Ordinal)) ConsentButton();
            }
            if (Runner.Ended is { } ended && Runner.Session != null)
                Theme.Callout(Runner.EndedBadly ? FontAwesomeIcon.TimesCircle : FontAwesomeIcon.CheckCircle, "Last run", ended, Runner.EndedBadly ? Theme.Bad : Theme.Good);
        }
        if (Runner.Deps.Warning is { } warning) ImGui.TextColored(Theme.Warn, warning);

        if (Runner.Session is { } s)
        {
            ImGui.Spacing();
            var width = (ImGui.GetContentRegionAvail().X - 24) / 4;
            Theme.StatCard(FontAwesomeIcon.Gem, "Gemstones", s.Gems.ToString(), Theme.Gold, width, s.GemsPerHour > 0 ? $"{s.GemsPerHour:F0} an hour. You hold {Player.Gems}" : $"You hold {Player.Gems}");
            ImGui.SameLine(0, 8);
            Theme.StatCard(FontAwesomeIcon.Fire, "FATEs", s.Won.ToString(), Theme.Crystal, width, s.FatesPerHour > 0 ? $"{s.FatesPerHour:F1} an hour" : null);
            ImGui.SameLine(0, 8);
            Theme.StatCard(FontAwesomeIcon.Medal, "Gold medals", s.Won == 0 ? "-" : $"{100f * s.Gold / s.Won:F0}%", Theme.GoldBright, width, $"{s.Gold} of {s.Won}. Knocked out {s.KnockOuts} times");
            ImGui.SameLine(0, 8);
            Theme.StatCard(FontAwesomeIcon.Clock, "Time", s.Length.ToString(@"h\:mm\:ss"), Theme.TextMuted, width);
            foreach (var (item, count) in s.Bought) ImGui.TextColored(Theme.TextMuted, $"Bought: {count} {Belongings.Name(item)}");
        }
        DrawProgress();

        Theme.SectionHeader("FATEs here", FontAwesomeIcon.MapMarkerAlt);
        DrawFates();
    }

    private void DrawProgress()
    {
        if (Config.Goal == Goal.Gems) return;
        var lines = Runner.Goals.Progress();
        if (lines.Count == 0) return;
        Theme.SectionHeader("Goal", FontAwesomeIcon.Bullseye);
        var width = ImGui.GetContentRegionAvail().X;
        foreach (var l in lines)
        {
            ImGui.TextColored(l.Complete ? Theme.Good : Theme.Text, l.Name);
            ImGui.SameLine(width * 0.5f);
            Theme.Meter(l.Needed == 0 ? 1f : (float)l.Done / l.Needed, width * 0.5f - 8f, 16f, l.Complete ? Theme.Good : Theme.Crystal, $"{l.Done} / {l.Needed}");
        }
    }

    private void DrawFates()
    {
        if (Runner.Ranked.Count == 0)
        {
            ImGui.TextColored(Theme.TextFaint, "None on the map.");
            return;
        }
        if (!ImGui.BeginTable("fates", 5, ImGuiTableFlags.RowBg | ImGuiTableFlags.SizingStretchProp)) return;
        ImGui.TableSetupColumn("FATE", ImGuiTableColumnFlags.None, 3);
        ImGui.TableSetupColumn("Kind", ImGuiTableColumnFlags.None, 1.1f);
        ImGui.TableSetupColumn("Done", ImGuiTableColumnFlags.None, 0.7f);
        ImGui.TableSetupColumn("Trip", ImGuiTableColumnFlags.None, 0.7f);
        ImGui.TableSetupColumn("Worth", ImGuiTableColumnFlags.None, 2.2f);
        ImGui.TableHeadersRow();
        foreach (var c in Runner.Ranked)
        {
            var color = c.Fate.Id == Runner.Current?.Id ? Theme.GoldBright : c.Ok ? Theme.Text : Theme.TextFaint;
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            ImGui.TextColored(color, c.Fate.Bonus ? $"{c.Fate.Name} (bonus)" : c.Fate.Name);
            if (ImGui.IsItemClicked(ImGuiMouseButton.Right)) ImGui.OpenPopup($"fate{c.Fate.Id}");
            if (ImGui.IsItemHovered()) Theme.Tooltip("Right-click to skip this FATE or allow it again.");
            if (ImGui.BeginPopup($"fate{c.Fate.Id}"))
            {
                if (ImGui.Selectable(Config.SkippedFates.Contains(c.Fate.Id) ? "Allow it again" : "Always skip it"))
                {
                    if (!Config.SkippedFates.Remove(c.Fate.Id)) Config.SkippedFates.Add(c.Fate.Id);
                    Edited();
                }
                ImGui.EndPopup();
            }
            ImGui.TableNextColumn();
            ImGui.TextColored(color, c.Fate.Kind.Label());
            ImGui.TableNextColumn();
            ImGui.TextColored(color, $"{c.Fate.Progress}%");
            ImGui.TableNextColumn();
            ImGui.TextColored(color, $"{c.Travel:F0} s");
            ImGui.TableNextColumn();
            ImGui.TextColored(color, c.Rejected ?? (c.Gems > 0 ? $"{c.Score:F1} gems a minute" : "no gemstones here"));
        }
        ImGui.EndTable();
    }

    // ------------------------------------------------------------------ Plugins and log

    private void DrawPlugins()
    {
        Runner.Deps.Refresh();
        ImGui.TextColored(Theme.TextMuted, "UndeFATEable tells these what to do. The first two are always needed.");
        ImGui.Spacing();
        foreach (var d in Runner.Deps.All)
        {
            var needed = d.Required(Config);
            var (label, color) = d.State switch
            {
                DependencyState.Ready => ("Ready", Theme.Good),
                DependencyState.Silent => ("Not answering", needed ? Theme.Bad : Theme.TextMuted),
                _ => needed ? ("Missing", Theme.Bad) : ("Optional", Theme.TextMuted),
            };
            Row(d.Version == null ? d.Name : $"{d.Name}  {d.Version}", d.Why, 230f, () =>
            {
                Theme.Badge(label, color, minWidth: 100);
                if (d.State != DependencyState.Missing) return;
                ImGui.SameLine();
                if (Theme.IconButton("find", FontAwesomeIcon.Search, "Find it in the plugin installer", size: 24)) Dependencies.OpenInstaller(d.Name);
                if (d.Repo == null) return;
                ImGui.SameLine();
                if (Theme.IconButton("copy", FontAwesomeIcon.Copy, $"Copy its repository, for the custom repositories in /xlsettings\n{d.Repo}", size: 24)) ImGui.SetClipboardText(d.Repo);
            });
        }
        ImGui.Spacing();
        ImGui.PushTextWrapPos();
        ImGui.TextColored(Theme.TextFaint, "YesAlready waits during a run and comes back at the end.");
        ImGui.PopTextWrapPos();
    }

    private void DrawLog()
    {
        if (Theme.GhostButton("Copy the full log")) ImGui.SetClipboardText(string.Join('\n', Plugin.Log.Snapshot().Select(e => e.Format())));
        if (!Runner.RewardsKnown) ImGui.TextColored(Theme.Warn, "Rewards can't be read on this version of the game: medals and gemstones stay unknown.");
        ImGui.Spacing();
        if (Runner.Events.Count == 0) ImGui.TextColored(Theme.TextFaint, "Nothing yet.");
        for (var i = Runner.Events.Count - 1; i >= 0; i--)
        {
            ImGui.TextColored(Theme.TextFaint, Runner.Events[i].At.ToString("HH:mm:ss"));
            ImGui.SameLine();
            ImGui.TextWrapped(Runner.Events[i].Text);
        }
    }
}
