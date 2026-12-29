using System.Collections.Generic;
using Dalamud.Plugin.Ipc;

namespace UndeFATEable.Ipc;

/// <summary>
/// The two plugins that answer the game's windows by themselves. YesAlready waits while we run, so it can't refuse a FATE or send
/// us home. TextAdvance does what it's good at: skipping talk and handing items over, only for us and only during the run.
/// </summary>
public sealed class WindowHelpers
{
    private const string Us = "UndeFATEable", StopRequests = "YesAlready.StopRequests";

    /// <summary>The same names as TextAdvance's own: they travel between plugins as text.</summary>
    private sealed class Wanted
    {
        public bool? EnableTalkSkip = true;
        public bool? EnableRequestFill = true;
        public bool? EnableRequestHandin = true;
        public bool? EnableAutoInteract = false;
    }

    private readonly ICallGateSubscriber<string, Wanted, bool> take = Plugin.PluginInterface.GetIpcSubscriber<string, Wanted, bool>("TextAdvance.EnableExternalControl");
    private readonly ICallGateSubscriber<string, bool> give = Plugin.PluginInterface.GetIpcSubscriber<string, bool>("TextAdvance.DisableExternalControl");

    /// <summary>TextAdvance deals with conversations: ours only steps in when it doesn't.</summary>
    public bool TextAdvanceHelps { get; private set; }

    private bool YesAlreadyWaits { get; set; }

    public void Begin()
    {
        if (Plugin.PluginInterface.TryGetData<HashSet<string>>(StopRequests, out var stops)) YesAlreadyWaits = stops.Add(Us);
        TextAdvanceHelps = Call.Try("TextAdvance", () => take.InvokeFunc(Us, new Wanted()), false);
    }

    public void End()
    {
        if (YesAlreadyWaits && Plugin.PluginInterface.TryGetData<HashSet<string>>(StopRequests, out var stops))
        {
            stops.Remove(Us);
            Plugin.PluginInterface.RelinquishData(StopRequests);
        }
        YesAlreadyWaits = false;
        if (TextAdvanceHelps) Call.Try("TextAdvance", () => give.InvokeFunc(Us), false);
        TextAdvanceHelps = false;
    }
}
