namespace Vinyl.Core;

public sealed record Notice(string Kind, string Title, string Body, string? ActLabel = null, Action? Act = null, bool Side = false, int Ms = 3200);

public sealed class PlayContext
{
    public required string Name { get; init; }
    public required List<Track> Refs { get; init; }
    public string? Scope { get; init; }
}

public static class Scopes
{
    // key, label, icon, what a click plays
    public static readonly (string Key, string Name, string Icon, string Text)[] All =
    {
        ("song", "Song", "song", "only the song you pick"),
        ("album", "Album", "disc", "the whole album or folder"),
        ("artist", "Artist", "person", "everything by that artist"),
        ("all", "All", "library", "all music, in the Songs order"),
    };
    public static (string Key, string Name, string Icon, string Text) Of(string k) => All.FirstOrDefault(x => x.Key == k) is { Key: not null } v ? v : All[1];
}

/// <summary>Playback and queue rules. Call Tick() a few times a second on the UI thread.</summary>
public sealed class Player
{
    public IPlayerEngine Engine { get; private set; }
    public Library Lib { get; private set; }
    public LibraryData Data { get; private set; }

    public Track? Cur { get; private set; }
    public double Pos { get; private set; }
    public bool Playing { get; private set; }
    public double Heard { get; private set; }
    public bool Counted { get; private set; }
    public PlayContext Ctx { get; private set; } = new() { Name = "", Refs = new() };
    public int Ci { get; private set; }
    public List<int>? Order { get; private set; }
    public bool Shuffle { get; private set; }
    public string Repeat { get; private set; } = "all";
    public string Scope { get; private set; } = "album";
    public List<Track> UserQ { get; } = new();
    public List<(Track T, DateTime At)> Hist { get; } = new();
    public int Volume { get; private set; } = 70;
    public bool Muted { get; private set; }

    /// <summary>Songs in the current Songs-view order; used by the "all" scope.</summary>
    public Func<List<Track>> AllSongs { get; set; }

    public event Action? Changed;          // anything except position
    public event Action? VolumeChanged;    // volume and mute only
    public event Action? TrackChanged;     // a new song started (banner)
    public event Action<Notice>? Notify;

    public bool KeepHistory { get; set; } = true;

    /// <summary>Empties the history and returns what was there, for Undo.</summary>
    public List<(Track T, DateTime At)> ClearHistory() { var was = Hist.ToList(); Hist.Clear(); Fire(); return was; }
    public void RestoreHistory(List<(Track T, DateTime At)> was) { Hist.AddRange(was); Fire(); }
    public void RemoveHistory(int i) { if (i >= 0 && i < Hist.Count) { Hist.RemoveAt(i); Fire(); } }
    public void RestoreUser(List<Track> was) { UserQ.InsertRange(0, was.Where(t => !UserQ.Contains(t))); Fire(); }
    public void SetScope(string key) { for (int i = 0; i < Scopes.All.Length && Scope != key; i++) CycleScope(); }
    public void Play() { if (!Playing) TogglePlay(); }
    public void Pause() { if (Playing) TogglePlay(); }
    public void RestorePlays(Dictionary<string, int> was) { foreach (var (k, n) in was) Data.Plays[k] = Data.Plays.GetValueOrDefault(k) + n; Data.Save(); Fire(); }
    public void ResetPlays() { Data.Plays.Clear(); Data.Save(); Fire(); }

    volatile bool endedFlag;
    double lastPos;
    readonly Random rng = new();

    public Player(IPlayerEngine engine, Library lib, LibraryData data)
    {
        Engine = engine; Lib = lib; Data = data;
        AllSongs = () => Lib.Tracks.ToList();
        engine.Ended += () => endedFlag = true;
        engine.Failed += msg => failMsg = msg;
    }
    string? failMsg;

    void Fire() => Changed?.Invoke();

    // ------------------------------------------------------------ favourites and plays

    public bool IsFav(Track? t) => t != null && Data.Favs.Contains(t.Key);
    public List<Track> Favs() => Data.Favs.Select(Lib.Find).Where(t => t != null).Cast<Track>().ToList();
    public void ToggleFav(Track t)
    {
        if (!Data.Favs.Remove(t.Key)) Data.Favs.Add(t.Key);
        Data.Save(); Fire();
    }
    public int PlaysOf(Track t) => Data.Plays.TryGetValue(t.Key, out var n) ? n : 0;

    // ------------------------------------------------------------ order helpers

    public List<int> Ord() => Order ?? Enumerable.Range(0, Ctx.Refs.Count).ToList();

    List<int> Shuf(int n, int first)
    {
        var rest = Enumerable.Range(0, n).Where(i => i != first).ToList();
        for (int i = rest.Count - 1; i > 0; i--) { var j = rng.Next(i + 1); (rest[i], rest[j]) = (rest[j], rest[i]); }
        if (n == 0) return rest;
        rest.Insert(0, first);
        return rest;
    }

    /// <summary>Indices into Ctx.Refs that come after the current song (wrapping when repeat is "all").</summary>
    public List<int> After()
    {
        var ord = Ord(); var k0 = ord.IndexOf(Ci);
        var after = ord.Skip(k0 + 1).ToList();
        if (Repeat == "all") after.AddRange(ord.Take(Math.Max(0, k0)));
        return after;
    }

    public Track? NextUp()
    {
        if (UserQ.Count > 0) return UserQ[0];
        var a = After();
        return a.Count > 0 ? Ctx.Refs[a[0]] : Cur;
    }

    /// <summary>After an album ends: the artist's next album, else the next artist's first album, else nothing.</summary>
    public Album? NextAlbum()
    {
        var r = Ctx.Refs;
        if (Ctx.Scope != null && Ctx.Scope != "album") return null;
        if (r.Count == 0 || r[0].Album == null || r.Any(x => x.Album != r[0].Album)) return null;
        var al = r[0].Album!;
        var ai = Lib.Artists.FindIndex(a => a.Albums.Contains(al));
        if (ai < 0) return null;
        var k = Lib.Artists[ai].Albums.IndexOf(al);
        if (k + 1 < Lib.Artists[ai].Albums.Count) return Lib.Artists[ai].Albums[k + 1];
        return ai + 1 < Lib.Artists.Count ? Lib.Artists[ai + 1].Albums[0] : null;
    }

    // ------------------------------------------------------------ playing

    void Missing(Track t, bool skipped)
        => Notify?.Invoke(new Notice("miss", (skipped ? "Skipped " : "Can't play ") + "“" + t.Title + "”",
            "The file is missing from " + t.FolderPath + ". It may not be synced to this device yet.", "Rescan", null, Side: true, Ms: 9000));

    /// <summary>Makes a song the current one; play=false leaves it waiting at its start, paused.</summary>
    public void SetTrack(Track t, Action? patch = null, bool play = true)
    {
        if (t.Missing) { Missing(t, false); return; }
        if (KeepHistory && Cur != null && Cur != t && (Playing || Pos > 0)) // a song passed while paused was never played
        {
            Hist.Insert(0, (Cur, DateTime.Now));
            if (Hist.Count > 200) Hist.RemoveRange(200, Hist.Count - 200);
        }
        Cur = t; Pos = 0; lastPos = 0; Heard = 0; Counted = false; Playing = play; endedFlag = false;
        patch?.Invoke();
        Engine.Open(t.Path, t.Seconds, play);
        ApplyVolume();
        Fire();
        TrackChanged?.Invoke();
    }

    /// <summary>The next song. While paused it only switches to it, and Play starts it. auto = the song before it has ended.</summary>
    public void Next(bool auto = false)
    {
        var play = auto || Playing;
        if (auto && Repeat == "one") { Engine.Open(Cur!.Path, Cur.Seconds, true); Pos = 0; lastPos = 0; Heard = 0; Counted = false; Fire(); return; }
        if (UserQ.Count > 0) { var t = UserQ[0]; SetTrack(t, () => UserQ.RemoveAt(0), play); return; }
        var ord = Ord(); var k = ord.IndexOf(Ci);
        for (int n = 0; n < ord.Count; n++)
        {
            k++;
            if (k >= ord.Count)
            {
                if (Repeat == "off")
                {
                    var nx = NextAlbum();
                    if (nx != null) { PlayCtx(nx.Name, nx.Tracks.ToList(), 0, play: play); return; }
                    if (auto) { Playing = false; Pos = 0; Engine.Stop(); Fire(); return; }
                }
                k = 0;
            }
            var r = Ctx.Refs[ord[k]];
            if (!r.Missing) { var ci = ord[k]; SetTrack(r, () => Ci = ci, play); return; }
            Missing(r, true);
        }
    }

    public void Prev()
    {
        if (Pos > 3) { Seek(0); return; }
        var ord = Ord(); var k = ord.IndexOf(Ci) - 1;
        while (k >= 0 && Ctx.Refs[ord[k]].Missing) { Missing(Ctx.Refs[ord[k]], true); k--; }
        if (k >= 0) { var ci = ord[k]; SetTrack(Ctx.Refs[ci], () => Ci = ci, Playing); }
        else Seek(0);
    }

    /// <summary>What plays when a song is clicked: the song, its album (folder), its artist, or all music.</summary>
    public PlayContext ScopeCtx(Track t, string scope)
    {
        if (scope == "song") return new() { Name = t.Title, Refs = new() { t } };
        if (scope == "artist")
        {
            var art = Lib.Artists.FirstOrDefault(a => a.Name == t.Artist);
            var refs = art != null ? art.Albums.SelectMany(a => a.Tracks).ToList() : new List<Track>();
            foreach (var x in Lib.Tracks) if (x.Album == null && x.Artist == t.Artist) refs.Add(x);
            if (!refs.Contains(t)) refs.Insert(0, t);
            return new() { Name = t.Artist, Refs = refs };
        }
        if (scope == "all")
        {
            var refs = AllSongs();
            if (!refs.Contains(t)) refs.Insert(0, t);
            return new() { Name = "All music", Refs = refs };
        }
        if (t.Album != null) return new() { Name = t.Album.Name, Refs = t.Album.Tracks.ToList() };
        return new() { Name = t.Folder.Name, Refs = t.Folder.Sorted != null ? t.Folder.AllList() : t.Folder.Files.ToList() };
    }

    public void PlayScoped(Track t)
    {
        var c = ScopeCtx(t, Scope);
        PlayCtx(c.Name, c.Refs, Math.Max(0, c.Refs.IndexOf(t)), false, Scope);
    }

    public void CycleScope()
    {
        var k = Array.FindIndex(Scopes.All, x => x.Key == Scope);
        Scope = Scopes.All[(k + 1) % Scopes.All.Length].Key;
        if (Cur != null)
        {
            var c = ScopeCtx(Cur, Scope);
            var ci = Math.Max(0, c.Refs.IndexOf(Cur));
            Ctx = new() { Name = c.Name, Refs = c.Refs, Scope = Scope };
            Ci = ci;
            Order = Shuffle ? Shuf(c.Refs.Count, ci) : null;
        }
        Fire();
    }

    public void PlayCtx(string name, List<Track> refs, int i, bool forceShuffle = false, string? scope = null, bool play = true)
    {
        if (refs.Count == 0) return;
        var sh = forceShuffle || Shuffle;
        var start = forceShuffle ? rng.Next(refs.Count) : Math.Clamp(i, 0, refs.Count - 1);
        if (refs[start].Missing)
        {
            if (i == 0 || forceShuffle) { var f = refs.FindIndex(r => !r.Missing); if (f < 0) { Missing(refs[start], false); return; } start = f; }
            else { Missing(refs[start], false); return; }
        }
        var st = start;
        SetTrack(refs[st], () => { Ctx = new() { Name = name, Refs = refs, Scope = scope }; Ci = st; Order = sh ? Shuf(refs.Count, st) : null; Shuffle = sh; }, play);
    }

    public void Enqueue(IEnumerable<Track> refs, bool front, string label)
    {
        var uniq = refs.Distinct().ToList();
        if (front)
        {
            var rest = UserQ.Where(q => !uniq.Contains(q)).ToList();
            UserQ.Clear(); UserQ.AddRange(uniq); UserQ.AddRange(rest);
            Fire();
            Notify?.Invoke(new Notice("info", "Playing next", label));
            return;
        }
        var add = uniq.Where(r => !UserQ.Contains(r)).ToList();
        if (add.Count == 0) { Notify?.Invoke(new Notice("info", "Already in Up Next", label)); return; }
        UserQ.AddRange(add);
        Fire();
        Notify?.Invoke(new Notice("info", "Added to Up Next", add.Count < uniq.Count ? label + " · " + (uniq.Count - add.Count) + " already there" : label));
    }

    public void RemoveUser(int i) { if (i >= 0 && i < UserQ.Count) { UserQ.RemoveAt(i); Fire(); } }
    public void ClearUser() { UserQ.Clear(); Fire(); }
    public void PlayUser(int i) { if (i < 0 || i >= UserQ.Count) return; var t = UserQ[i]; SetTrack(t, () => UserQ.RemoveAt(i)); }
    public void PlayCtxIndex(int ci) { if (ci >= 0 && ci < Ctx.Refs.Count) SetTrack(Ctx.Refs[ci], () => Ci = ci); }

    /// <summary>Drag and drop inside Up Next. sec: "u" = added by you, "c" = from the context (index into After()).</summary>
    public void DropQ(string fromSec, int fromI, string toSec, int toI, bool after)
    {
        var t = toI + (after ? 1 : 0);
        if (fromSec == "u" && toSec == "u")
        {
            if (fromI < 0 || fromI >= UserQ.Count) return;
            var it = UserQ[fromI]; UserQ.RemoveAt(fromI); if (fromI < t) t--; UserQ.Insert(Math.Clamp(t, 0, UserQ.Count), it); Fire(); return;
        }
        var ord = Ord(); var k0 = ord.IndexOf(Ci); var wrap = Repeat == "all";
        var disp = ord.Skip(k0 + 1).ToList(); if (wrap) disp.AddRange(ord.Take(Math.Max(0, k0)));
        if (fromSec == "c" && toSec == "u")
        {
            if (fromI < 0 || fromI >= disp.Count) return;
            var r = Ctx.Refs[disp[fromI]];
            var was = UserQ.IndexOf(r);
            if (was >= 0) { UserQ.RemoveAt(was); if (was < t) t--; }
            UserQ.Insert(Math.Clamp(t, 0, UserQ.Count), r); Fire(); return;
        }
        if (fromSec == "c" && toSec == "c")
        {
            if (fromI < 0 || fromI >= disp.Count) return;
            var it = disp[fromI]; disp.RemoveAt(fromI); if (fromI < t) t--; disp.Insert(Math.Clamp(t, 0, disp.Count), it);
            var head = wrap ? new List<int> { ord[k0] } : ord.Take(k0 + 1).ToList();
            head.AddRange(disp);
            Order = head; Fire();
        }
    }

    // ------------------------------------------------------------ transport

    public void TogglePlay()
    {
        if (Cur == null) { var first = Lib.Tracks.FirstOrDefault(); if (first != null) PlayScoped(first); return; }
        if (Playing) { Engine.Pause(); Playing = false; }
        else
        {
            if (Engine.Position <= 0 && Pos <= 0) { Engine.Open(Cur.Path, Cur.Seconds, true); ApplyVolume(); }
            else { Engine.Play(); ApplyVolume(); }
            Playing = true;
        }
        Fire();
    }

    public void Seek(double s)
    {
        if (Cur == null) return;
        s = Math.Clamp(s, 0, Math.Max(0, Cur.Seconds - 0.5));
        Engine.Seek(s); Pos = s; lastPos = s; Fire();
    }

    public void ToggleShuffle()
    {
        Shuffle = !Shuffle;
        Order = Shuffle ? Shuf(Ctx.Refs.Count, Ci) : null;
        Fire();
    }

    public void CycleRepeat() { Repeat = Repeat == "off" ? "all" : Repeat == "all" ? "one" : "off"; Fire(); }

    /// <summary>notify=false while a slider is being dragged (a redraw would drop the drag); notify on release.</summary>
    public void SetVolume(int v, bool notify = true) { Volume = Math.Clamp(v, 0, 100); Muted = false; ApplyVolume(); if (notify) VolumeChanged?.Invoke(); }
    public void ToggleMute()
    {
        if (!Muted && Volume == 0) Volume = 40; else Muted = !Muted;
        ApplyVolume(); VolumeChanged?.Invoke();
    }
    void ApplyVolume() => Engine.SetVolume(Volume, Muted);

    /// <summary>Reads the engine clock; counts a play once 70% of the song has been heard; moves on at the end.</summary>
    public bool Tick()
    {
        if (failMsg != null) { var m = failMsg; failMsg = null; Notify?.Invoke(new Notice("miss", "Can't play “" + Cur?.Title + "”", m, Side: true, Ms: 9000)); }
        if (Cur == null) return false;
        if (endedFlag)
        {
            endedFlag = false;
            Pos = Cur.Seconds;
            CountIfHeard(Cur.Seconds - lastPos);
            Next(true);
            return true;
        }
        if (!Playing) return false;
        var p = Engine.Position;
        var d = p - lastPos;
        lastPos = p;
        CountIfHeard(d);
        var moved = Math.Abs(p - Pos) > 0.01;
        Pos = p;
        return moved;
    }

    void CountIfHeard(double d)
    {
        if (Cur == null) return;
        if (d > 0 && d < 2.5) Heard += d; // seeking forward is not listening
        if (!Counted && Cur.Seconds > 0 && Heard >= Cur.Seconds * 0.7)
        {
            Counted = true;
            Data.Plays[Cur.Key] = PlaysOf(Cur) + 1;
            Data.Save();
            Fire();
        }
    }

    // ------------------------------------------------------------ library swap and persistence

    /// <summary>After a rescan: point everything at the new Track objects (by library key).</summary>
    public void Rebind(Library lib)
    {
        var old = Lib; Lib = lib;
        Track? M(Track? t) => t == null ? null : lib.Find(t.Key);
        var curKey = Cur?.Key;
        Cur = M(Cur) ?? Cur;
        var refs = Ctx.Refs.Select(M).ToList();
        if (refs.All(r => r != null)) Ctx = new() { Name = Ctx.Name, Refs = refs!, Scope = Ctx.Scope };
        else
        {
            var keep = refs.Where(r => r != null).Cast<Track>().ToList();
            Ctx = new() { Name = Ctx.Name, Refs = keep, Scope = Ctx.Scope };
            Ci = Math.Max(0, keep.FindIndex(r => r.Key == curKey));
            Order = Shuffle ? Shuf(keep.Count, Ci) : null;
        }
        var uq = UserQ.Select(M).Where(t => t != null).Cast<Track>().ToList(); UserQ.Clear(); UserQ.AddRange(uq);
        var h = Hist.Select(x => (M(x.T), x.At)).Where(x => x.Item1 != null).Select(x => (x.Item1!, x.At)).ToList(); Hist.Clear(); Hist.AddRange(h);
        Fire();
    }

    public void SetData(LibraryData d) { Data = d; Fire(); }

    public void SaveTo(Settings s)
    {
        s.Volume = Volume; s.Muted = Muted; s.Shuffle = Shuffle; s.Repeat = Repeat; s.Scope = Scope;
        s.CurKey = Cur?.Key; s.CurPos = Pos;
        s.CtxName = Ctx.Name; s.CtxScope = Ctx.Scope; s.CtxKeys = Ctx.Refs.Select(r => r.Key).ToList();
        s.UserQ = UserQ.Select(r => r.Key).ToList();
        s.History = Hist.Take(100).Select(x => new Settings.HistEntry { Key = x.T.Key, At = x.At }).ToList();
    }

    /// <summary>Restores where playback was, paused.</summary>
    public void LoadFrom(Settings s)
    {
        Volume = s.Volume; Muted = s.Muted; Repeat = s.Repeat; Scope = s.Scope;
        foreach (var k in s.UserQ) if (Lib.Find(k) is { } t) UserQ.Add(t);
        foreach (var h in s.History) if (Lib.Find(h.Key) is { } t) Hist.Add((t, h.At));
        var refs = s.CtxKeys.Select(Lib.Find).Where(t => t != null).Cast<Track>().ToList();
        var cur = s.CurKey != null ? Lib.Find(s.CurKey) : null;
        if (cur != null)
        {
            if (refs.Count == 0 || !refs.Contains(cur)) { var c = ScopeCtx(cur, Scope); refs = c.Refs; s.CtxName = c.Name; }
            Ctx = new() { Name = s.CtxName ?? "", Refs = refs, Scope = s.CtxScope };
            Ci = Math.Max(0, refs.IndexOf(cur));
            Shuffle = s.Shuffle;
            Order = Shuffle ? Shuf(refs.Count, Ci) : null;
            Cur = cur; Pos = Math.Clamp(s.CurPos, 0, cur.Seconds); Heard = 0; Counted = false; Playing = false;
            Engine.Open(cur.Path, cur.Seconds, false);
            if (Pos > 0) Engine.Seek(Pos);
            lastPos = Pos;
        }
        ApplyVolume();
        Fire();
    }

    /// <summary>For tests and screenshots: a known state without touching the engine clock.</summary>
    public void Force(Track cur, PlayContext ctx, double pos, bool playing)
    {
        Cur = cur; Ctx = ctx; Ci = Math.Max(0, ctx.Refs.IndexOf(cur)); Order = null; Pos = pos; lastPos = pos; Playing = playing; Heard = pos;
        Engine.Open(cur.Path, cur.Seconds, false);
        Engine.Seek(pos);
        if (playing) Engine.Play();
        Fire();
    }
}
