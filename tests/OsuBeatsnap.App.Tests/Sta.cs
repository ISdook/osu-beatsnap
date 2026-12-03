using System;
using System.Reflection;
using System.Threading;

namespace OsuBeatsnap.App.Tests;

/// <summary>Runs WinForms code on a dedicated STA thread (xUnit runs tests on MTA thread-pool threads).</summary>
internal static class Sta
{
    public static void Run(Action action)
    {
        Exception? error = null;
        var t = new Thread(() =>
        {
            try { action(); }
            catch (Exception ex) { error = ex; }
        });
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
        t.Join();
        if (error != null) throw new InvalidOperationException("STA test body failed: " + error, error);
    }

    public static T Field<T>(object owner, string name)
    {
        var f = owner.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)
                ?? throw new MissingFieldException(owner.GetType().Name, name);
        return (T)f.GetValue(owner)!;
    }
}
