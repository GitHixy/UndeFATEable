using System;
using System.Collections.Generic;
using Dalamud.Memory;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace UndeFATEable.Game;

/// <summary>Finding the game's windows, pressing their buttons and picking from their lists.</summary>
public static unsafe class Menus
{
    /// <summary>The window, once it's on screen and loaded. Null until then.</summary>
    public static AtkUnitBase* Get(string name)
    {
        var manager = RaptureAtkUnitManager.Instance();
        var addon = manager == null ? null : manager->GetAddonByName(name);
        return addon != null && addon->IsVisible && addon->UldManager.LoadedState == AtkLoadState.Loaded ? addon : null;
    }

    public static bool Open(string name) => Get(name) != null;

    /// <summary>Answers a window with these numbers, as its own buttons do.</summary>
    public static void Answer(string name, bool close, params int[] numbers)
    {
        var addon = Get(name);
        if (addon == null) return;
        var values = stackalloc AtkValue[numbers.Length];
        for (var i = 0; i < numbers.Length; i++) values[i].SetInt(numbers[i]);
        addon->FireCallback((uint)numbers.Length, values, close);
    }

    /// <summary>The same for a list that wants its row as an unsigned number.</summary>
    public static void AnswerRow(string name, int what, uint row)
    {
        var addon = Get(name);
        if (addon == null) return;
        var values = stackalloc AtkValue[2];
        values[0].SetInt(what);
        values[1].SetUInt(row);
        addon->FireCallback(2, values, false);
    }

    public static void Close(string name)
    {
        var addon = Get(name);
        if (addon != null) addon->Close(true);
    }

    /// <summary>Presses a button as the mouse would. Null when it went, else why not.</summary>
    public static string? Press(AtkUnitBase* addon, AtkComponentButton* button)
    {
        if (button == null || button->OwnerNode == null) return "no such button";
        if (!button->IsEnabled) return "the button is greyed out";
        var evt = button->OwnerNode->AtkResNode.AtkEventManager.Event;
        if (evt == null) return "the button does nothing";
        var data = new AtkEventData();
        addon->ReceiveEvent(evt->State.EventType, (int)evt->Param, evt, &data);
        return null;
    }

    /// <summary>The choices an NPC offers, in either of the two windows that list them.</summary>
    public static (string Window, List<string> Choices)? Choices()
    {
        const string icons = "SelectIconString", plain = "SelectString";
        var window = Open(icons) ? icons : Open(plain) ? plain : null;
        if (window == null) return null;
        var addon = Get(window);
        var menu = window == icons ? &((AddonSelectIconString*)addon)->PopupMenu.PopupMenu : &((AddonSelectString*)addon)->PopupMenu.PopupMenu;
        var choices = new List<string>();
        for (var i = 0; i < menu->EntryCount; i++)
        {
            var text = menu->EntryNames[i].Value;
            choices.Add(text == null ? "" : MemoryHelper.ReadSeStringNullTerminated((nint)text).TextValue);
        }
        return (window, choices);
    }
}
