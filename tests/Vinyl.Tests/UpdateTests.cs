using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Vinyl.Core;
using Vinyl.UI;
using Xunit;
using static Vinyl.Tests.FlowTests;

namespace Vinyl.Tests;

/// <summary>Finding, downloading and putting in place a new version, and its button. tools/update_test.ps1 does it all with the real program.</summary>
public class UpdateTests
{
    const string Site = "https://github.com/curious-grapes/vinyl/releases/download/";
    static readonly string Sum = new('a', 64);
    static readonly NewVersion New = new(new Version(9, 1, 0), "Vinyl-setup-x64.exe", Site + "v9.1.0/Vinyl-setup-x64.exe", 10, Sum);
    static string Answer(string tag, string? digest, string site = Site, string name = "Vinyl-setup-x64.exe") =>
        $$"""{"tag_name":"{{tag}}","assets":[{"name":"other.zip","size":1,"browser_download_url":"{{site}}other.zip"},{"name":"{{name}}","size":10,"digest":{{(digest == null ? "null" : $"\"{digest}\"")}},"browser_download_url":"{{site}}v9.1.0/{{name}}"}]}""";
    static NewVersion? Read(string json, string mine = "1.5.0") => Updater.Read(json, Version.Parse(mine), "Vinyl-setup-x64.exe", Site);
    static async Task InFolder(Func<string, Task> body) { var d = Directory.CreateTempSubdirectory("vinyl-test-").FullName; try { await body(d); } finally { Directory.Delete(d, true); } }

    [Fact]
    public void OnlyANewerVersionWithTheRightFileCounts()
    {
        Assert.Equal(New, Read(Answer("v9.1.0", "sha256:" + Sum)));
        Assert.NotNull(Read(Answer("v1.10.0", "sha256:" + Sum), "1.9.9")); // numbers, not letters
        Assert.Null(Read(Answer("v1.5.0", "sha256:" + Sum)));
        Assert.Null(Read(Answer("v1.4.9", "sha256:" + Sum)));
        Assert.Null(Read(Answer("nightly", "sha256:" + Sum)));
        Assert.Null(Read(Answer("v9.1.0", null))); // nothing to check the download with
        Assert.Null(Read(Answer("v9.1.0", "sha256:" + Sum, "https://example.com/")));
        Assert.Null(Read(Answer("v9.1.0", "sha256:" + Sum, name: "Vinyl-setup-x86.exe")));
        Assert.Equal("Vinyl-setup-x64.exe", Updater.FileName(true, Architecture.X64));
        Assert.Equal("Vinyl-setup-x86.exe", Updater.FileName(true, Architecture.X86));
        Assert.Equal("Vinyl-setup-arm64.exe", Updater.FileName(true, Architecture.Arm64));
        Assert.Equal("Vinyl-portable-arm64.zip", Updater.FileName(false, Architecture.Arm64));
        Assert.Equal("Vinyl-portable-x64.zip", Updater.FileName(false, Architecture.X64));
        Assert.Equal("Vinyl-portable-x86.zip", Updater.FileName(false, Architecture.X86));
    }

    [Fact]
    public Task ADamagedDownloadIsThrownAway() => InFolder(async dir =>
    {
        var data = new byte[300_000]; new Random(1).NextBytes(data);
        using var server = new HttpListener(); int port;
        using (var l = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0)) { l.Start(); port = ((IPEndPoint)l.LocalEndpoint).Port; }
        server.Prefixes.Add($"http://127.0.0.1:{port}/"); server.Start();
        _ = Task.Run(async () => { while (true) { var c = await server.GetContextAsync(); await c.Response.OutputStream.WriteAsync(data); c.Response.Close(); } });
        var v = New with { Url = $"http://127.0.0.1:{port}/x", Size = data.Length, Sha256 = Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant() };
        var file = Path.Combine(dir, "x");
        double last = 0;
        await Updater.Download(v, file, p => { Assert.InRange(p, last, 1); last = p; });
        Assert.Equal(1, last); Assert.Equal(data, File.ReadAllBytes(file));
        foreach (var bad in new[] { v with { Sha256 = Sum }, v with { Size = data.Length - 1 }, v with { Size = data.Length + 1 } })
        {
            await Assert.ThrowsAsync<InvalidDataException>(() => Updater.Download(bad, file, _ => { }));
            Assert.False(File.Exists(file));
        }
    });

    [Fact]
    public Task FilesAreSwappedOrAllStaysAsItWas() => InFolder(dir =>
    {
        string from = Path.Combine(dir, "new"), to = Path.Combine(dir, "app");
        void Put(string root, string name, string text) { var f = Path.Combine(root, name); Directory.CreateDirectory(Path.GetDirectoryName(f)!); File.WriteAllText(f, text); }
        string Look() => string.Join("|", Directory.GetFiles(to, "*", SearchOption.AllDirectories).OrderBy(f => f, StringComparer.Ordinal).Select(f => Path.GetRelativePath(to, f) + "=" + File.ReadAllText(f)));
        Put(to, "Vinyl.exe", "1"); Put(to, @"libvlc\gone.dll", "1"); Put(to, "my.txt", "me"); Put(to, "z.dll", "1");
        Put(from, "Vinyl.exe", "2"); Put(from, @"libvlc\a.dll", "2"); Put(from, "added.dll", "2"); Put(from, "z.dll", "2");
        var before = Look();
        // z.dll can't be moved, after the others were
        using (new FileStream(Path.Combine(to, "z.dll"), FileMode.Open, FileAccess.Read, FileShare.Read)) Assert.ThrowsAny<IOException>(() => Updater.Swap(from, to));
        Assert.Equal(before, Look());
        Updater.Swap(from, to);
        Assert.Equal(@"Vinyl.exe=2|added.dll=2|libvlc\a.dll=2|my.txt=me|z.dll=2", Look());
        Assert.False(Directory.Exists(Path.Combine(to, "update-old")) || Directory.Exists(Path.Combine(to, "update-new")));
        return Task.CompletedTask;
    });

    [AvaloniaFact]
    public async Task TheButtonStandsLeftOfSettingsWithADotOnItsIcon()
    {
        var s = H.State(); s.Immediate = true; var closed = 0; NewVersion? there = New; int asked = 0;
        var u = new UpdateService(s, () => closed++) { Look = () => { asked++; return Task.FromResult<NewVersion?>(there); } };
        var win = H.Window(s, 1440, 900);
        Control? Btn() => win.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => NameOf(b) == "Update Vinyl");
        Assert.Null(Btn());
        s.S.CheckUpdates = false; await u.Check(); Assert.Equal(0, asked); // asks nobody when it is off
        s.S.CheckUpdates = true; there = null; await u.Check(); H.Pump(); Assert.Null(Btn());
        there = New; await u.Check(); H.Pump();

        var b = Btn()!; var gear = Named(win, "Settings");
        Rect At(Visual v) => new(v.TranslatePoint(default, win)!.Value, v.Bounds.Size);
        Assert.InRange(At(gear).X - At(b).Right, 0, 8);
        var icon = b.GetVisualDescendants().OfType<UpdateIcon>().Single();
        var dot = At(icon.Dot); var box = At(icon);
        Assert.True(icon.Dot.IsVisible); Assert.Equal(C.Green, "#8AD6A4");
        Assert.InRange(dot.Right - box.Right, -1, 2); Assert.InRange(dot.Bottom - box.Bottom, -1, 2); // at the corner of the icon,
        Assert.True(At(b).Right - dot.Right > 5 && At(b).Bottom - dot.Bottom > 5);                   // not of the button

        // the switch in the settings hides it
        s.ToggleSettings(); H.Pump(); Click(win, "Check for updates"); Assert.False(s.S.CheckUpdates); Assert.Null(Btn());
        Click(win, "Check for updates"); H.Pump(); Assert.NotNull(Btn());

        // one press: download, then close
        var end = new TaskCompletionSource(); int begun = 0; Action<double>? tell = null;
        u.Get = (v, p, ready) => { Assert.Equal(New, v); begun++; tell = p; return end.Task; };
        Click(win, "Update Vinyl"); Assert.Equal(1, begun); Assert.Equal(0, u.Progress);
        tell!(0.4); H.Pump(); Assert.Equal(0.4, u.Progress);
        Assert.Equal(144, win.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Arc>().Single().SweepAngle, 3);
        Click(win, "Update Vinyl"); Assert.Equal(1, begun); // once is enough
        end.SetResult(); H.Pump(); Assert.Equal(1, closed);
        win.Close();
    }

    [AvaloniaFact]
    public void AFailedUpdateSaysSoAndCanBeTriedAgain()
    {
        var s = H.State(); s.Immediate = true; var closed = 0; var tries = 0;
        var u = new UpdateService(s, () => closed++) { Look = () => Task.FromResult<NewVersion?>(New), Get = (_, _, _) => { tries++; return Task.FromException(new HttpRequestException("x")); } };
        var win = H.Window(s, 1440, 900); _ = u.Check(); H.Pump();
        Click(win, "Update Vinyl");
        Assert.Equal("Couldn't update Vinyl", s.Toast?.Title); Assert.Null(u.Progress); Assert.Equal(0, closed);
        s.Toast!.Act!(); H.Pump(); Assert.Equal(2, tries);
        win.Close();
    }
}
