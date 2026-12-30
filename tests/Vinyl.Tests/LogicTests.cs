using Vinyl.Core;
using Xunit;

namespace Vinyl.Tests;

public class LibraryTests
{
    static readonly Library Lib = Library.Scan(H.TestLib);

    [Fact]
    public void ScansEveryFile()
    {
        var files = Directory.GetFiles(H.TestLib, "*.flac", SearchOption.AllDirectories).Length;
        Assert.Equal(files, Lib.Tracks.Count);
        Assert.True(Lib.Tracks.All(t => t.Seconds > 0), "every generated FLAC should have a duration");
    }

    [Fact]
    public void FolderTypes()
    {
        Assert.Equal(FolderType.Artist, Lib.Top.First(f => f.Name == "Radiohead").Type);
        Assert.Equal(FolderType.Playlist, Lib.Top.First(f => f.Name == "YT Chill Mix").Type);
        Assert.Equal(FolderType.Other, Lib.Top.First(f => f.Name == "Live recordings").Type);
    }

    [Fact]
    public void AlbumsInOrder()
    {
        var ir = Lib.Albums.First(a => a.Name == "In Rainbows");
        Assert.Equal("Radiohead", ir.Artist);
        Assert.Equal(2007, ir.Year);
        Assert.Equal(10, ir.Tracks.Count);
        Assert.Equal("Weird Fishes/Arpeggi", ir.Tracks[3].Title);
        var rh = Lib.Artists.First(a => a.Name == "Radiohead");
        Assert.Equal(new[] { "OK Computer", "In Rainbows" }, rh.Albums.Select(a => a.Name));
    }

    [Fact]
    public void PlaylistKeepsSavedOrder()
    {
        var mix = Lib.Top.First(f => f.Name == "YT Chill Mix");
        Assert.StartsWith("Massive Attack - Teardrop", mix.Files[0].FileName);
        Assert.Equal("Emancipator - Soon It Will Be Cold Enough.flac", mix.Files[^1].FileName);
    }

    [Fact]
    public void NestedOtherFolders()
    {
        var live = Lib.Top.First(f => f.Name == "Live recordings");
        var rh = live.Kids.First(k => k.Name == "Radiohead");
        var vp = rh.Kids.First(k => k.Name.StartsWith("2008"));
        Assert.Equal(new[] { "CD1", "CD2" }, vp.Kids.Select(k => k.Name));
        Assert.Equal(live, vp.Kids[1].Top);
        Assert.Same(vp.Kids[1], live.At(vp.Kids[1].IndexPath));
    }

    [Theory]
    [InlineData("Massive Attack - Teardrop (Official Video).m4a", "Massive Attack", "Teardrop")]
    [InlineData("Portishead – Glory Box [HD].m4a", "Portishead", "Glory Box")]
    [InlineData("Air - La Femme d'Argent (Live).m4a", "Air", "La Femme d'Argent (Live)")]
    [InlineData("track_07.m4a", null, null)]
    [InlineData("01 Humming.flac", null, "Humming")]
    public void ParsesFileNames(string file, string? artist, string? title)
    {
        var (a, t, _) = Library.ParseName(file);
        Assert.Equal(artist, a);
        Assert.Equal(title, t);
    }
}

public class PlayerTests
{
    static (Player p, SimEngine e, Library lib) Make()
    {
        var lib = Library.Scan(H.TestLib);
        var e = new SimEngine { RealTime = false };
        var p = new Player(e, lib, new LibraryData());
        return (p, e, lib);
    }

    [Fact]
    public void AlbumScopePlaysTheAlbum()
    {
        var (p, _, lib) = Make();
        var ir = lib.Albums.First(a => a.Name == "In Rainbows");
        p.PlayScoped(ir.Tracks[3]);
        Assert.Equal("In Rainbows", p.Ctx.Name);
        p.Next();
        Assert.Same(ir.Tracks[4], p.Cur);
        p.Prev();
        Assert.Same(ir.Tracks[3], p.Cur);
    }

    [Fact]
    public void UpNextComesFirstAndHasNoDuplicates()
    {
        var (p, _, lib) = Make();
        var ir = lib.Albums.First(a => a.Name == "In Rainbows");
        var mez = lib.Albums.First(a => a.Name == "Mezzanine");
        p.PlayScoped(ir.Tracks[0]);
        p.Enqueue(new[] { mez.Tracks[2] }, false, "x");
        p.Enqueue(new[] { mez.Tracks[2] }, false, "x");
        Assert.Single(p.UserQ);
        p.Next();
        Assert.Same(mez.Tracks[2], p.Cur);
        Assert.Empty(p.UserQ);
    }

    [Fact]
    public void CountsAPlayAt70Percent()
    {
        var (p, e, lib) = Make();
        var t = lib.Albums.First(a => a.Name == "In Rainbows").Tracks[0];
        p.PlayScoped(t);
        for (int i = 0; i < (int)(t.Seconds * 0.69); i++) { e.Advance(1); p.Tick(); }
        Assert.Equal(0, p.PlaysOf(t));
        for (int i = 0; i < 3; i++) { e.Advance(1); p.Tick(); }
        Assert.Equal(1, p.PlaysOf(t));
    }

    [Fact]
    public void SeekingIsNotListening()
    {
        var (p, e, lib) = Make();
        var t = lib.Albums.First(a => a.Name == "In Rainbows").Tracks[0];
        p.PlayScoped(t);
        p.Seek(t.Seconds * 0.9);
        e.Advance(1); p.Tick();
        Assert.Equal(0, p.PlaysOf(t));
    }

    [Fact]
    public void AlbumEndContinuesWithNextAlbumWhenRepeatIsOff()
    {
        var (p, _, lib) = Make();
        var rh = lib.Artists.First(a => a.Name == "Radiohead");
        p.CycleRepeat(); p.CycleRepeat(); // all -> one -> off
        Assert.Equal("off", p.Repeat);
        var ok = rh.Albums[0];
        p.PlayCtx(ok.Name, ok.Tracks.ToList(), ok.Tracks.Count - 1, false, "album");
        Assert.Same(rh.Albums[1], p.NextAlbum());
        p.Next(true);
        Assert.Same(rh.Albums[1].Tracks[0], p.Cur);
    }

    [Fact]
    public void ScopeCycles()
    {
        var (p, _, lib) = Make();
        var t = lib.Albums.First(a => a.Name == "In Rainbows").Tracks[3];
        p.PlayScoped(t);
        p.CycleScope(); Assert.Equal("artist", p.Scope); Assert.Equal("Radiohead", p.Ctx.Name);
        p.CycleScope(); Assert.Equal("all", p.Scope); Assert.Equal(lib.Tracks.Count, p.Ctx.Refs.Count);
        p.CycleScope(); Assert.Equal("song", p.Scope); Assert.Single(p.Ctx.Refs);
        p.CycleScope(); Assert.Equal("album", p.Scope);
    }

    [Fact]
    public void DragFromContextIntoUpNext()
    {
        var (p, _, lib) = Make();
        var ir = lib.Albums.First(a => a.Name == "In Rainbows");
        p.PlayScoped(ir.Tracks[0]);
        p.DropQ("c", 2, "u", 0, false);
        Assert.Same(ir.Tracks[3], p.UserQ[0]);
    }
}
