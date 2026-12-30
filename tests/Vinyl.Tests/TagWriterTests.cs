using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Vinyl.Core;
using Vinyl.UI;
using Vinyl.UI.Views;
using Xunit;

namespace Vinyl.Tests;

/// <summary>Tag suggestions and writing. Writing only ever happens on a temp copy of the test library.</summary>
public class TagWriterTests
{
    static void WithCopy(Action<string> body)
    {
        var dir = H.CopyLib();
        try { body(dir); }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    [Fact]
    public void SuggestsFromFileNameAndLibrary()
    {
        var lib = Library.Scan(H.TestLib);
        var mix = lib.Top.First(f => f.Name == "YT Chill Mix");
        var gs = mix.Files.ToDictionary(t => t.FileName, t => TagGuesser.Guess(t, TagWriter.ReadNow(t.Path), lib));

        var glory = gs["Portishead – Glory Box [HD].flac"];
        Assert.Equal("From file name", glory.Status);
        Assert.Equal("Glory Box", glory.Sug[TagFields.Title]);
        Assert.Equal("Portishead", glory.Sug[TagFields.Artist]);
        Assert.Equal("Dummy", glory.Sug[TagFields.Album]); // the tagged copy in Portishead/Dummy
        Assert.True(glory.Confidence >= 85);

        Assert.Equal("No info", gs["track_07.flac"].Status);
        Assert.False(gs["track_07.flac"].Any);
        Assert.Equal("Tagged", gs["Nujabes - Aruarian Dance.flac"].Status);
        Assert.Equal("Teardrop", gs["Massive Attack - Teardrop (Official Video).flac"].Sug[TagFields.Title]);
        Assert.Equal(3, gs.Values.Count(g => g.Status == "Tagged"));
        Assert.Equal(2, gs.Values.Count(g => g.Status == "No info"));
    }

    [Fact]
    public void AlbumFolderGivesArtistAlbumYear()
    {
        Assert.Equal((1997, "Roseland NYC"), TagGuesser.SplitYear("1997 — Roseland NYC"));
        Assert.Equal((1994, "Dummy"), TagGuesser.SplitYear("Dummy (1994)"));
        Assert.Equal((0, "In Rainbows"), TagGuesser.SplitYear("In Rainbows"));
    }

    [Fact]
    public void WritesTagsOnACopy() => WithCopy(dir =>
    {
        var file = Path.Combine(dir, "YT Chill Mix", "Portishead – Glory Box [HD].flac");
        Assert.StartsWith(Path.GetTempPath(), file);
        TagWriter.Write(file, new Dictionary<int, string>
        {
            [TagFields.Title] = "Glory Box", [TagFields.Artist] = "Portishead", [TagFields.Album] = "Dummy", [TagFields.Year] = "1994", [TagFields.Track] = "11",
        });
        Assert.Equal(new[] { "Glory Box", "Portishead", "Dummy", "1994", "11" }, TagWriter.ReadNow(file));
        var lib = Library.Scan(dir);
        var t = lib.Tracks.First(x => x.Path == file);
        Assert.Equal("Tagged", t.TagStatus);
        Assert.True(t.Seconds > 0, "the audio must survive the write");
    });

    [AvaloniaFact]
    public void ApplyWritesAcceptedChanges() => WithCopy(dir =>
    {
        var s = H.State(demo: false, lib: dir);
        s.Immediate = true;
        var mix = s.Lib.Top.First(f => f.Name == "YT Chill Mix");
        s.EditTags(mix.Files, mix.Name);
        var pending = TagEditorView.Pending(s);
        Assert.Contains(pending, p => p.T.FileName.StartsWith("Portishead"));
        Assert.DoesNotContain(pending, p => p.T.FileName == "track_07.flac");
        TagEditorView.Apply(s);
        for (int i = 0; i < 300 && s.Scanning; i++) { Thread.Sleep(20); Avalonia.Threading.Dispatcher.UIThread.RunJobs(); }
        Assert.False(s.Scanning);
        var glory = Path.Combine(dir, "YT Chill Mix", "Portishead – Glory Box [HD].flac");
        Assert.Equal("Glory Box", TagWriter.ReadNow(glory)[TagFields.Title]);
        Assert.Equal("Dummy", TagWriter.ReadNow(glory)[TagFields.Album]);
        Assert.Empty(TagEditorView.Pending(s).Where(p => p.T.FileName.StartsWith("Portishead")));
    });

    /// <summary>Not an assertion: renders the banner (both styles) and the tray strip to PNGs for a visual check.</summary>
    [AvaloniaFact]
    public void RenderBannerAndStrip()
    {
        var s = H.State();
        var dir = Path.Combine(H.Repo, "shots", "app");
        Directory.CreateDirectory(dir);
        void Save(Control c, double w, double h, string name)
        {
            var host = new Border { Background = Avalonia.Media.Brushes.SteelBlue, Child = c, Width = w, Height = h, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top };
            var win = new Window { Width = w, Height = h, Content = host, FontFamily = Ui.Font };
            win.Show(); H.Pump();
            win.CaptureRenderedFrame()?.Save(Path.Combine(dir, name + ".png"));
            win.Close();
        }
        Save(BannerWindow.Build(s, true, 1440, out _, out _), 1440, 160, "banner");
        Save(BannerWindow.Build(s, false, 1440, out _, out _), 1440, 80, "banner-compact");
        Save(TrayFlyout.Build(s, out _, out _), 340, 96, "trayflyout");
    }
}
