using System.Diagnostics;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;

namespace Vinyl.Core;

/// <summary>A newer Vinyl on GitHub, and the file of it that fits this one.</summary>
public sealed record NewVersion(Version Number, string File, string Url, long Size, string Sha256);

/// <summary>Finds a newer release on GitHub, downloads it and puts it in place of this one.
/// An installed Vinyl runs the new setup. A portable one starts the new program from a temporary folder, which swaps the files (see <see cref="Apply"/>).</summary>
public static class Updater
{
    const string Site = "https://github.com/curious-grapes/vinyl/releases/download/";
    /// <summary>For trying an update before it is released: the address of a file like GitHub's answer.</summary>
    static readonly string? Trial = Environment.GetEnvironmentVariable("VINYL_UPDATES") is { Length: > 0 } t ? t : null;
    static string Question => Trial ?? "https://api.github.com/repos/curious-grapes/vinyl/releases/latest";

#if DEBUG
    public static bool Available => Trial != null && OperatingSystem.IsWindows();
#else
    public static bool Available => OperatingSystem.IsWindows();
#endif

    public static Version Mine => Three(typeof(Updater).Assembly.GetName().Version!);
    static Version Three(Version v) => new(v.Major, v.Minor, Math.Max(0, v.Build));
    static string Here => AppContext.BaseDirectory;
    /// <summary>Put there by the setup; the portable folder has no uninstaller.</summary>
    static bool Installed => File.Exists(Path.Combine(Here, "unins000.exe"));
    static string Temp => Path.Combine(Path.GetTempPath(), "Vinyl-update");
    const string NewDir = "update-new", OldDir = "update-old";

    static readonly HttpClient http = MakeClient();
    static HttpClient MakeClient()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromMinutes(30) };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("Vinyl/1");
        return c;
    }

    // ------------------------------------------------------------ asking

    /// <summary>Null when this is the newest one. Throws when GitHub can't be asked.</summary>
    public static async Task<NewVersion?> Look()
    {
        using var wait = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        return Read(await http.GetStringAsync(Question, wait.Token), Mine, FileName(Installed, RuntimeInformation.ProcessArchitecture), Trial == null ? Site : "");
    }

    public static string FileName(bool installed, Architecture cpu) => (installed ? "Vinyl-setup-" : "Vinyl-portable-") + (cpu switch { Architecture.X86 => "x86", Architecture.Arm64 => "arm64", _ => "x64" }) + (installed ? ".exe" : ".zip");

    /// <summary>GitHub's answer about the latest release. Null when it isn't newer, or has no such file with a checksum on this site.</summary>
    public static NewVersion? Read(string json, Version mine, string file, string site)
    {
        using var doc = JsonDocument.Parse(json);
        if (!Version.TryParse(doc.RootElement.GetProperty("tag_name").GetString()?.TrimStart('v'), out var v) || Three(v) <= Three(mine)) return null;
        foreach (var a in doc.RootElement.GetProperty("assets").EnumerateArray())
        {
            if (a.GetProperty("name").GetString() != file) continue;
            var url = a.GetProperty("browser_download_url").GetString() ?? "";
            var sum = a.TryGetProperty("digest", out var d) ? d.GetString() ?? "" : "";
            if (!url.StartsWith(site, StringComparison.Ordinal) || !sum.StartsWith("sha256:", StringComparison.Ordinal) || sum.Length != 7 + 64) return null;
            return new NewVersion(Three(v), file, url, a.GetProperty("size").GetInt64(), sum[7..]);
        }
        return null;
    }

    // ------------------------------------------------------------ getting it

    /// <summary>Downloads the new version and starts what replaces this one as soon as this Vinyl has ended. The caller ends it.
    /// "ready" is waited for before that.</summary>
    public static async Task Get(NewVersion v, string[] args, Action<double> progress, Func<Task> ready)
    {
        CheckFolder(Here);
        var dir = Path.Combine(Temp, Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(dir);
        using var busy = new FileStream(Path.Combine(dir, "busy"), FileMode.Create, FileAccess.Write, FileShare.None); // see Clean
        var file = Path.Combine(dir, v.File);
        await Download(v, file, progress);
        if (Installed)
        {
            var again = Path.Combine(dir, "arguments.txt");
            await File.WriteAllTextAsync(again, Line(args), new System.Text.UTF8Encoding(true)); // the setup looks for the mark at the front
            await ready();
            Run(file, "/SILENT", "/SUPPRESSMSGBOXES", "/NORESTART", "/DIR=" + Here.TrimEnd('\\'), "/UPDATEPID=" + Environment.ProcessId, "/UPDATEARGS=" + again);
            return;
        }
        await Task.Run(() => ZipFile.ExtractToDirectory(file, dir));
        File.Delete(file);
        await ready();
        // only when the new one really runs on this computer may the old one go
        using var p = Run(Path.Combine(dir, "Vinyl", "Vinyl.exe"), new[] { "--apply-update", Here, Environment.ProcessId.ToString() }.Concat(args).ToArray());
        for (int i = 0; !File.Exists(Path.Combine(dir, "ready")); i++)
        {
            if (i < 200 && !p.HasExited) { await Task.Delay(100); continue; }
            try { p.Kill(); } catch (InvalidOperationException) { }
            throw new InvalidOperationException("The new version doesn't start");
        }
    }

    /// <summary>Downloads to a file and checks its size and checksum.</summary>
    public static async Task Download(NewVersion v, string file, Action<double> progress)
    {
        using var answer = await http.GetAsync(v.Url, HttpCompletionOption.ResponseHeadersRead);
        answer.EnsureSuccessStatusCode();
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        long got = 0;
        await using (var from = await answer.Content.ReadAsStreamAsync())
        await using (var to = File.Create(file))
        {
            var buf = new byte[128 * 1024];
            while (true)
            {
                using var quiet = new CancellationTokenSource(TimeSpan.FromSeconds(30)); // the connection is gone
                int n = await from.ReadAsync(buf, quiet.Token);
                if (n == 0) break;
                sha.AppendData(buf, 0, n); await to.WriteAsync(buf.AsMemory(0, n));
                if ((got += n) > v.Size) break;
                progress((double)got / v.Size);
            }
        }
        if (got == v.Size && Convert.ToHexString(sha.GetHashAndReset()).Equals(v.Sha256, StringComparison.OrdinalIgnoreCase)) return;
        File.Delete(file);
        throw new InvalidDataException("The download is damaged");
    }

    static void CheckFolder(string dir)
    {
        try { File.Create(Path.Combine(dir, "update-check"), 1, FileOptions.DeleteOnClose).Dispose(); }
        catch (Exception e) when (e is UnauthorizedAccessException or IOException) { throw new IOException("Vinyl can't write to its own folder", e); }
    }

    static Process Run(string exe, params string[] args)
    {
        var p = new ProcessStartInfo(exe) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(exe)! };
        foreach (var a in args) p.ArgumentList.Add(a);
        return Process.Start(p)!;
    }

    /// <summary>Arguments as one line, for the setup, which starts Vinyl again with it.</summary>
    static string Line(string[] args) => string.Join(' ', args.Select(a => a.Length > 0 && a.IndexOfAny(new[] { ' ', '\t', '"' }) < 0 ? a
        : "\"" + System.Text.RegularExpressions.Regex.Replace(a, @"(\\*)($|"")", m => m.Groups[1].Value + m.Groups[1].Value + (m.Groups[2].Length > 0 ? "\\\"" : "")) + "\""));

    // ------------------------------------------------------------ portable: the new program, from its temporary folder

    /// <summary>"--apply-update FOLDER PROCESS [arguments for the new Vinyl]": waits for the old Vinyl to end, swaps the files and starts the new one.</summary>
    public static bool Apply(string[] args)
    {
        if (args.Length < 3 || args[0] != "--apply-update" || !int.TryParse(args[2], out var pid)) return false;
        var target = args[1]; var rest = args[3..];
        Log.Start(Options.Parse(rest).Home ?? Settings.DefaultDir);
        Process? old = null;
        try { old = Process.GetProcessById(pid); } catch (ArgumentException) { } // it has ended already
        File.WriteAllText(Path.Combine(Here, "..", "ready"), "");
        if (old != null && !old.WaitForExit(60_000)) return true; // it is still open: leave it as it is
        var ok = true;
        try { Swap(Here, target); } catch (Exception e) { ok = false; Log.Error("update", e); }
        Run(Path.Combine(target, "Vinyl.exe"), rest.Concat(new[] { "--updated", ok ? "ok" : "failed" }).ToArray());
        return true;
    }

    /// <summary>Puts everything of one folder in the place of the same names in another. Other files there stay. After an error all is as before.</summary>
    public static void Swap(string from, string to)
    {
        string fresh = Path.Combine(to, NewDir), old = Path.Combine(to, OldDir);
        foreach (var d in new[] { fresh, old }) if (Directory.Exists(d)) Directory.Delete(d, true);
        var moved = new List<(string From, string To)>();
        try
        {
            // the slow part first: from then on files only change their folder
            foreach (var f in Directory.GetFiles(from, "*", SearchOption.AllDirectories))
            {
                var t = Path.Combine(fresh, Path.GetRelativePath(from, f));
                Directory.CreateDirectory(Path.GetDirectoryName(t)!); File.Copy(f, t);
            }
            Directory.CreateDirectory(old);
            foreach (var n in Directory.GetFileSystemEntries(fresh))
            {
                var name = Path.GetFileName(n); var now = Path.Combine(to, name);
                if (Path.Exists(now)) Move(now, Path.Combine(old, name));
                Move(n, now);
            }
        }
        catch
        {
            for (int i = moved.Count - 1; i >= 0; i--) MoveNow(moved[i].To, moved[i].From);
            Remove(fresh); Remove(old);
            throw;
        }
        Remove(fresh); Remove(old);

        void Move(string a, string b)
        {
            for (int i = 0; ; i++)
                try { MoveNow(a, b); moved.Add((a, b)); return; }
                catch (Exception e) when (i < 25 && e is IOException or UnauthorizedAccessException) { Thread.Sleep(200); } // a virus scanner may be reading it
        }
    }
    static void MoveNow(string a, string b) { if (Directory.Exists(a)) Directory.Move(a, b); else File.Move(a, b); }

    // ------------------------------------------------------------ afterwards

    /// <summary>Deletes what earlier updates left behind.</summary>
    public static void Clean()
    {
        try
        {
            Remove(Path.Combine(Here, NewDir)); Remove(Path.Combine(Here, OldDir));
            if (!Directory.Exists(Temp)) return;
            foreach (var d in Directory.GetDirectories(Temp))
            {
                try { File.Delete(Path.Combine(d, "busy")); } catch (IOException) { continue; } // another Vinyl is downloading
                Remove(d);
            }
            if (!Directory.EnumerateFileSystemEntries(Temp).Any()) Directory.Delete(Temp);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // next time
    }
    static void Remove(string dir) { try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } }
}
