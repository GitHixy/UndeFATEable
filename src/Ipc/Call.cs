using System;
using Dalamud.Plugin.Ipc.Exceptions;

namespace UndeFATEable.Ipc;

/// <summary>Other plugins can be unloaded, reloaded or updated at any moment of a run: a call that fails is an answer, not an error.</summary>
internal static class Call
{
    public static T Try<T>(string what, Func<T> call, T otherwise)
    {
        try
        {
            return call();
        }
        catch (IpcNotReadyError)
        {
            return otherwise;
        }
        catch (Exception ex)
        {
            Plugin.Log.Debug("{What} failed: {Message}", what, ex.GetBaseException().Message);
            return otherwise;
        }
    }

    public static void Try(string what, Action call) => Try(what, () => { call(); return true; }, false);
}
