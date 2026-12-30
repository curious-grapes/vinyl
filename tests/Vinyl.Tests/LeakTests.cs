using Avalonia.Headless.XUnit;
using Avalonia.Controls;
using Vinyl.UI;
using Xunit;
using static Vinyl.Tests.FlowTests;

namespace Vinyl.Tests;

public class LeakTests
{
    /// <summary>The window is rebuilt on every change, so what a rebuild throws away must really be freed.</summary>
    [AvaloniaFact]
    public void OldPagesAreFreed()
    {
        var (s, win) = Open();
        var refs = new List<(string View, WeakReference Ref)>();
        void Round()
        {
            foreach (var v in new[] { "albums", "songs", "folders", "favs", "settings" })
            {
                s.View = v; s.Touch(); H.Pump();
                foreach (var c in All(win).Where(c => c is not TopLevel).Take(400).Skip(20)) refs.Add((v + ":" + c.GetType().Name, new WeakReference(c)));
            }
        }
        Round(); Round(); Round();
        s.View = "folders"; s.Touch(); H.Pump(); s.Touch(); H.Pump();
        for (int i = 0; i < 4; i++) { GC.Collect(); GC.WaitForPendingFinalizers(); H.Pump(); }
        var live = refs.Where(r => r.Ref.IsAlive).ToList();
        Assert.True(live.Count < refs.Count * 0.15, $"{live.Count} of {refs.Count} old parts still in memory, {GC.GetTotalMemory(true) / 1048576} MB: " + string.Join(", ", live.GroupBy(x => x.View).OrderByDescending(g => g.Count()).Take(25).Select(g => g.Key + "×" + g.Count())));
        win.Close();
    }
}
