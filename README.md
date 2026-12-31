<p align="center">
  <img src="docs/logo.png" alt="Vinyl logo" width="120">
</p>

<h1 align="center">Vinyl</h1>

<p align="center"><b>A music player for your local music library.</b></p>

<p align="center">
Browse your music by folder, album or song on Windows and Linux. Flip through covers in Cover Flow, fix tags, and let the window take its colours from the album that is playing.
</p>

<div align="center">

[![Build](https://github.com/curious-grapes/vinyl/actions/workflows/build.yml/badge.svg)](https://github.com/curious-grapes/vinyl/actions/workflows/build.yml)
[![.NET 8](https://img.shields.io/badge/.NET-8-512BD4?logo=dotnet&logoColor=white)](https://dotnet.microsoft.com/download/dotnet/8.0)
[![Avalonia](https://img.shields.io/badge/Avalonia-11.3-8B44AC)](https://avaloniaui.net)
[![LibVLC](https://img.shields.io/badge/LibVLC-3.0-FF8800?logo=vlcmediaplayer&logoColor=white)](https://www.videolan.org/vlc/libvlc.html)

</div>

<p align="center">
  <a href="https://vinyl.curious-grapes.one/">Website</a> ·
  <a href="#screenshots">Screenshots</a> ·
  <a href="#install">Install</a> ·
  <a href="#features">Features</a> ·
  <a href="#shortcuts">Shortcuts</a> ·
  <a href="#running-from-source">Running from source</a> ·
  <a href="https://github.com/curious-grapes/vinyl/releases">Releases</a>
</p>

## Screenshots

<p align="center">
  <img src="docs/screenshots/folders.png" alt="Folders: artists, albums and songs side by side" width="49%">
  <img src="docs/screenshots/cover-flow.png" alt="Cover Flow" width="49%">
</p>
<p align="center">
  <img src="docs/screenshots/albums.png" alt="Albums, with one opened" width="49%">
  <img src="docs/screenshots/playlist.png" alt="A folder used as a playlist" width="49%">
</p>
<p align="center">
  <img src="docs/screenshots/tag-editor.png" alt="The tag editor with suggested tags" width="49%">
  <img src="docs/screenshots/equalizer.png" alt="The equalizer" width="49%">
</p>
<p align="center">
  <img src="docs/screenshots/light.png" alt="The light theme" width="49%">
  <img src="docs/screenshots/mini.png" alt="The mini player" width="30%">
</p>

## Install

### Windows

| | Most computers (x64) | ARM (arm64) | 32-bit Windows (x86) |
| --- | --- | --- | --- |
| **Installer** | [Vinyl-setup-x64.exe](https://github.com/curious-grapes/vinyl/releases/latest/download/Vinyl-setup-x64.exe) | [Vinyl-setup-arm64.exe](https://github.com/curious-grapes/vinyl/releases/latest/download/Vinyl-setup-arm64.exe) | [Vinyl-setup-x86.exe](https://github.com/curious-grapes/vinyl/releases/latest/download/Vinyl-setup-x86.exe) |
| **Portable** | [Vinyl-portable-x64.zip](https://github.com/curious-grapes/vinyl/releases/latest/download/Vinyl-portable-x64.zip) | [Vinyl-portable-arm64.zip](https://github.com/curious-grapes/vinyl/releases/latest/download/Vinyl-portable-arm64.zip) | [Vinyl-portable-x86.zip](https://github.com/curious-grapes/vinyl/releases/latest/download/Vinyl-portable-x86.zip) |
| **.NET 8 Runtime** | [Download from Microsoft](https://aka.ms/dotnet/8.0/dotnet-runtime-win-x64.exe) | [Download from Microsoft](https://aka.ms/dotnet/8.0/dotnet-runtime-win-arm64.exe) | [Download from Microsoft](https://aka.ms/dotnet/8.0/dotnet-runtime-win-x86.exe) |

For Windows 10 and 11. Not sure which one? Take the x64 installer. ARM is for computers with a Snapdragon or another ARM processor.

- **Installer:** run it. It needs no administrator rights, adds Vinyl to the Start menu and tells you if the .NET 8 Runtime is missing.
- **Portable:** install the .NET 8 Runtime if you don't have it, unpack the zip anywhere you can write and start `Vinyl.exe`.

Then choose your music folder in **Settings → Library**. Windows may warn about an unknown publisher, because the files aren't signed. **More info → Run anyway** starts them.

**Updates:** when there is a new version, a button with an arrow and a green dot appears next to the settings button. Press it, and Vinyl downloads the new version, closes and opens again. This works for both kinds. You can turn the check off in **Settings → General**.

### Linux

For Debian 12, Ubuntu 22.04, Mint 21 or newer. Download the package, then install it from the folder it is in:

- [Vinyl-linux-x64.deb](https://github.com/curious-grapes/vinyl/releases/latest/download/Vinyl-linux-x64.deb) for most computers
- [Vinyl-linux-arm64.deb](https://github.com/curious-grapes/vinyl/releases/latest/download/Vinyl-linux-arm64.deb) for 64-bit ARM, such as a Raspberry Pi with the 64-bit system

```bash
sudo apt install ./Vinyl-linux-x64.deb
```

**Updates** come together with those of the system: the package adds Vinyl's own apt repository, in `/etc/apt/sources.list.d/vinyl.sources`. `sudo apt purge vinyl` removes Vinyl and that file.

## Features

**Your library**
- Plays FLAC, MP3, M4A, AAC, OGG, OGA, Opus, WAV, WMA, AIFF, APE, WavPack and MKA files.
- Browse folders in columns or as a tree, or see everything as albums, Cover Flow or one list of songs.
- Every folder can be an artist, a playlist or neither. The choice is saved in the folder, so it travels with your files.
- Playlists are folders too. Songs added from elsewhere are linked, not copied, in a normal `.m3u8` file.
- Favourites, play counts and listening history.

**Listening**
- Up Next shows what plays after this song. Drag to change the order.
- A 10-band equalizer that remembers its setting for each output device.
- A mini player, a tray icon with its own small player, and a banner when the song changes.
- Media keys and headphone buttons, and the song in the media controls of Windows or your Linux desktop.

**Tidying up**
- The tag editor suggests titles, artists and albums from file names and from the rest of your library.
- Rename files with your own pattern, such as `%artist% - %title%`, with a preview and Undo.
- Find missing covers online. Vinyl shows what it found and writes it back to file.

**Private by default**
- No account.
- Vinyl goes online for two things: asking GitHub once a day if there is a new version, which you can turn off, and **Find missing covers**, which sends artist, album or song names to Deezer and iTunes.

## Shortcuts

| Keys | What they do |
| --- | --- |
| `Space` | Play or pause |
| `Ctrl` + `←` / `→` | Next, previous song |
| `→` / `←` | Forward, back 5 seconds |
| `Ctrl` + `↑` / `↓` | Volume |
| `S`, `R`, `L` | Shuffle, repeat, favourite |
| `Ctrl` + `F` | Search |
| `Q`, `M` | Up Next, mini player |
| `Ctrl` + `W` | Close the window and keep playing |
| `Ctrl` + `Q` | Quit |

The full list is in **Settings → Shortcuts**.

## Running from source

You need the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0). The tests also need Python 3.9 or newer with Pillow.

```powershell
dotnet run --project src/Vinyl                                  # start it
dotnet run --project src/Vinyl -- --library "D:\Music"          # with another music folder
dotnet build src/Vinyl -c Release -o dist/Vinyl                 # build the program (-r win-x86, win-arm64, linux-x64 or linux-arm64 for others)

python -m pip install pillow
python tools/run_tests.py                                       # all tests
```

`tools/package.ps1` builds the setups and zips into `dist`. It needs [Inno Setup 7](https://jrsoftware.org/isdl.php). `tools/update_test.ps1` updates a real Vinyl from one version to another; how to use it is at its top.

On Linux, `bash tools/package_deb.sh` builds the `.deb` for the processor of that computer (`CPU=arm64` or `CPU=x64` in front of it for another), and `tools/linux_test.sh` installs, starts, updates and removes one.

The tests make their own music library, play it, and delete it afterwards. `--keep` leaves it in `testdata`, which is useful for trying things out:

```powershell
python tools/run_tests.py --keep
dotnet run --project src/Vinyl -- --library testdata/Music --home testdata/home --demo
```

| Option | What it does |
| --- | --- |
| `--library <folder>` | Use this music folder |
| `--home <folder>` | Keep settings here instead of `%APPDATA%\Vinyl` (Linux: `~/.config/Vinyl`) |
| `--mini` | Start in the mini player |
| `--sim` | No sound, only a clock |
| `--demo` | Start with a song and a queue, for screenshots (debug builds only) |

| Folder | What is in it |
| --- | --- |
| `src/Vinyl/Core` | Library, player, sound, tags and settings |
| `src/Vinyl/UI` | Windows, pages, and what belongs to Windows or Linux |
| `docs` | The website, and the pictures of this page |
| `tests` | Tests, and `Shots`, which draws every page to `shots/app` |
| `installer` | The Inno Setup script, and the menu entry and update source for Linux |
| `tools` | Test runner, test music, packing, start and update checks, the apt repository, release text |

`src/Vinyl/LibVlc.props` lists the parts of LibVLC that are included. A new file type may need one more.

**Where your data goes:** settings and history are in `%APPDATA%\Vinyl` (Linux: `~/.config/Vinyl`), for the portable version too, and stay when you uninstall Vinyl. Favourites, play counts and equalizer settings are in `.vinyl` inside your music folder, so they move along when you sync it.

**Making a release:** put a new number in `src/Vinyl/Version.props` and push to `main`. When all tests pass, GitHub makes the release, and every Vinyl offers it as an update. Keep the names of the files: the updates look for them. If there is a `CHANGELOG.md` with a part called `## <number>`, that part becomes the text of the release. The website lists it under Changes by itself.

**The apt repository** is part of every release: `Packages` and `InRelease`, made by `tools/apt_repo.sh`. They are signed with a key made once by `tools/new_apt_key.sh`. Its public half is `installer/vinyl-apt.asc`, the secret half is the Actions secret `APT_KEY`. Without them there is no release.

## Made with

[Avalonia](https://avaloniaui.net), [LibVLC](https://www.videolan.org/vlc/libvlc.html) and [LibVLCSharp](https://code.videolan.org/videolan/LibVLCSharp), [TagLibSharp](https://github.com/mono/taglib-sharp) and [SkiaSharp](https://github.com/mono/SkiaSharp). The full list with licences is in **Settings → About**.
