using System;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using UndeFATEable.Engine;
using UndeFATEable.Game;
using UndeFATEable.Models;
using UndeFATEable.Rules;
using UndeFATEable.UI;

namespace UndeFATEable.Windows;

/// <summary>A small card during a run: the FATE we're on and how it's going, where we go next, what it has paid so far.</summary>
public sealed class StatusOverlay(Plugin plugin)
{
    private const float Width = 340f, Narrowest = 280f, Widest = 700f;

    /// <summary>The card grows at once and shrinks after this, so it doesn't jump with every line that comes and goes.</summary>
    private const double ShrinkAfter = 5;

    private float height = 170f, room, filmHeight = 300f;
    private DateTime? shorterSince;

    private Runner Runner => plugin.Runner;
    private static float W => ImGui.GetContentRegionAvail().X;

    public void Draw()
    {
        var config = plugin.Configuration;
        if (!config.Overlay || !Runner.Running || Plugin.ClientState.IsGPosing) return;
        var flags = ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoNav | ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoCollapse;
        if (config.OverlayLocked) flags |= ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoResize;

        using var theme = Theme.Push();
        var view = ImGui.GetMainViewport();
        ImGui.SetNextWindowPos(new Vector2(view.Pos.X + view.Size.X * 0.5f, view.Pos.Y + 70), ImGuiCond.FirstUseEver, new Vector2(0.5f, 0));
        ImGui.SetNextWindowSize(new Vector2(Width, height), ImGuiCond.FirstUseEver);
        ImGui.SetNextWindowSizeConstraints(new Vector2(Narrowest, height), new Vector2(Widest, height));
        ImGui.SetNextWindowBgAlpha(0.88f);
        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(6, 4));
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(12, 10));
        if (ImGui.Begin("UndeFATEable###UndeFATEableOverlay", flags))
        {
            Body();
            Settle();
            Buttons();
            height = ImGui.GetCursorPosY() + ImGui.GetStyle().WindowPadding.Y;
        }
        ImGui.End();
        ImGui.PopStyleVar(2);
    }

    /// <summary>The same card in the cinematic view: on the left, only to look at, with the latest events.</summary>
    public void DrawBeside()
    {
        using var theme = Theme.Push();
        var view = ImGui.GetMainViewport();
        ImGui.SetNextWindowPos(view.Pos + new Vector2(28, MathF.Max(20f, (view.Size.Y - filmHeight) * 0.5f)));
        ImGui.SetNextWindowSize(new Vector2(Width * 1.2f, filmHeight));
        ImGui.SetNextWindowBgAlpha(0.5f);
        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(6, 4));
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(12, 10));
        if (ImGui.Begin("UndeFATEable film###UndeFATEableFilm", ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoInputs | ImGuiWindowFlags.NoNav
                | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoSavedSettings))
        {
            Body();
            ImGui.Dummy(new Vector2(0, 4));
            foreach (var (at, text) in Runner.Events.TakeLast(5).Reverse())
                Line($"{at:HH:mm}  {text}", Theme.Text with { W = Math.Clamp(1f - (float)(DateTime.Now - at).TotalSeconds / 90f, 0.35f, 1f) });
            filmHeight = ImGui.GetCursorPosY() + ImGui.GetStyle().WindowPadding.Y;
        }
        ImGui.End();
        ImGui.PopStyleVar(2);
    }

    private void Settle()
    {
        var now = ImGui.GetCursorPosY();
        if (now >= room) (room, shorterSince) = (now, null);
        else if (shorterSince == null) shorterSince = DateTime.UtcNow;
        else if ((DateTime.UtcNow - shorterSince.Value).TotalSeconds > ShrinkAfter) (room, shorterSince) = (now, null);
        ImGui.SetCursorPosY(room);
    }

    // ------------------------------------------------------------------ What's on it

    private void Body()
    {
        Head();
        if (Runner.Current is { } f && Runner.Phase is not Phase.Errand) Fate(f);
        else Line(Runner.Step, Theme.Text);

        if (Runner.Next is { } next) Pair("Next", $"{next.Fate.Name}, {next.Travel:F0} s away", Theme.Crystal);
        if (Runner.Session is { } s) Numbers(s);
        GoalLines();
    }

    private void Head()
    {
        var (label, color) = Runner.Phase switch
        {
            Phase.Fighting or Phase.HandingIn or Phase.Starting => ("FATE", Theme.Gold),
            Phase.Travelling or Phase.ChangingZone => (Runner.Struggling ? "Finding a way" : "Travelling", Runner.Struggling ? Theme.Warn : Theme.Crystal),
            Phase.Defending => ("Attacked", Theme.Warn),
            Phase.KnockedOut => ("Knocked out", Theme.Bad),
            Phase.Errand => ("Errand", Theme.CrystalBright),
            _ => ("Waiting", Theme.TextMuted),
        };
        var instance = Player.Instance > 0 ? $" {Player.Instance}" : "";
        var badge = ImGui.CalcTextSize(label).X + 14f;
        var p = ImGui.GetCursorScreenPos();
        var width = W;
        Theme.ClipText(ImGui.GetWindowDrawList(), p + new Vector2(0, 2), width - badge - 8f, Runner.Zones.Name(Player.Zone) + instance, Theme.U32(Theme.GoldBright));
        ImGui.SetCursorScreenPos(new Vector2(p.X + width - badge, p.Y));
        Theme.Badge(label, color);
    }

    private void Fate(FateInfo f)
    {
        var there = Runner.Phase is Phase.Fighting or Phase.HandingIn;
        var clock = f.SecondsLeft is { } left ? TimeSpan.FromSeconds(left).ToString(@"m\:ss") : "";
        var color = f.Bonus ? Theme.GoldBright : there ? Theme.Gold : Theme.Crystal;
        Theme.Gauge(Icon(f.Kind), Shorten(f.Name, W - 110f), there || f.Progress > 0 ? $"{f.Progress}%  {clock}" : clock, f.Progress / 100f, W, color, pulse: f.Bonus);
        if (Runner.Phase is Phase.Fighting) return;
        Line(Runner.Step, Theme.TextMuted);
    }

    private static string Shorten(string text, float width)
    {
        if (ImGui.CalcTextSize(text).X <= width) return text;
        while (text.Length > 1 && ImGui.CalcTextSize(text + "...").X > width) text = text[..^1];
        return text.TrimEnd() + "...";
    }

    public static FontAwesomeIcon Icon(FateKind kind) => kind switch
    {
        FateKind.Boss => FontAwesomeIcon.Skull,
        FateKind.Collect => FontAwesomeIcon.ShoppingBasket,
        FateKind.Defend => FontAwesomeIcon.ShieldAlt,
        FateKind.Escort => FontAwesomeIcon.Walking,
        FateKind.Slay => FontAwesomeIcon.Khanda,
        _ => FontAwesomeIcon.Fire,
    };

    private void Numbers(Session s)
    {
        const float gap = 5f;
        var w = (W - gap * 2) / 3f;
        ImGui.Dummy(new Vector2(0, 1));
        Theme.Tile(FontAwesomeIcon.Gem, $"{Player.Gems}", s.GemsPerHour > 0 ? $"+{s.Gems}, {s.GemsPerHour:F0}/h" : $"+{s.Gems}", Theme.Gold, w,
            meter: Player.Gems / (float)StopRules.GemCap, tip: s.Spent > 0 ? $"Held now. This run: {s.Gems} earned, {s.Spent} spent." : "Held now, and earned in this run.");
        ImGui.SameLine(0, gap);
        Theme.Tile(FontAwesomeIcon.Fire, $"{s.Won}", s.FatesPerHour > 0 ? $"{s.FatesPerHour:F1}/h" : "FATEs", Theme.Crystal, w,
            tip: $"FATEs won in this run, {s.Gold} of them with a gold medal.");
        ImGui.SameLine(0, gap);
        Theme.Tile(FontAwesomeIcon.Clock, s.Length.ToString(@"h\:mm"), s.KnockOuts > 0 ? $"{s.KnockOuts} knock-outs" : "running", Theme.TextMuted, w);
    }

    private void GoalLines()
    {
        if (plugin.Configuration.Goal == Goal.Gems) return;
        var open = Runner.Goals.Progress().Where(l => !l.Complete).ToList();
        foreach (var l in open.Take(2)) Pair(l.Name, $"{l.Done} / {l.Needed}", Theme.Text);
        if (open.Count > 2) Line($"and {open.Count - 2} more", Theme.TextFaint);
    }

    private void Buttons()
    {
        if (Theme.IconButton("stop", FontAwesomeIcon.Stop, "Stop", Theme.Bad, size: 24)) Runner.Stop("you pressed Stop");
        ImGui.SameLine();
        if (Runner.Current != null)
        {
            if (Theme.IconButton("skip", FontAwesomeIcon.Forward, "Leave this FATE and take another", size: 24)) Runner.Skip();
            ImGui.SameLine();
        }
        if (Theme.IconButton("film", FontAwesomeIcon.Film, "Cinematic view", size: 24)) plugin.Cinema.Toggle();
        ImGui.SameLine();
        if (Theme.IconButton("open", FontAwesomeIcon.Cog, "Open UndeFATEable", size: 24)) plugin.MainWindow.IsOpen = true;
    }

    private static void Line(string text, Vector4 color)
    {
        Theme.ClipText(ImGui.GetWindowDrawList(), ImGui.GetCursorScreenPos(), W, text, Theme.U32(color));
        ImGui.Dummy(new Vector2(W, ImGui.GetTextLineHeight()));
    }

    private static void Pair(string caption, string value, Vector4 color)
    {
        var p = ImGui.GetCursorScreenPos();
        var wide = Math.Min(ImGui.CalcTextSize(value).X, W * 0.75f);
        var draw = ImGui.GetWindowDrawList();
        Theme.ClipText(draw, p, W - wide - 8f, caption, Theme.U32(Theme.TextMuted));
        Theme.ClipText(draw, new Vector2(p.X + W - wide, p.Y), wide + 2f, value, Theme.U32(color));
        ImGui.Dummy(new Vector2(W, ImGui.GetTextLineHeight()));
    }
}
