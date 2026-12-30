<p align="center">
  <img src="docs/logo.png" alt="Vinyl logo" width="120">
</p>

<h1 align="center">Vinyl</h1>

<p align="center"><b>A music player for your local music library.</b></p>

<p align="center">
Browse your music by folder, album or song on Windows. Flip through covers in Cover Flow, fix tags, and let the window take its colours from the album that is playing.
</p>

<div align="center">

[![Build](https://github.com/curious-grapes/vinyl/actions/workflows/build.yml/badge.svg)](https://github.com/curious-grapes/vinyl/actions/workflows/build.yml)
[![.NET 8](https://img.shields.io/badge/.NET-8-512BD4?logo=dotnet&logoColor=white)](https://dotnet.microsoft.com/download/dotnet/8.0)
[![Avalonia](https://img.shields.io/badge/Avalonia-11.3-8B44AC)](https://avaloniaui.net)
[![LibVLC](https://img.shields.io/badge/LibVLC-3.0-FF8800?logo=vlcmediaplayer&logoColor=white)](https://www.videolan.org/vlc/libvlc.html)

</div>

<p align="center">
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

1. Install the [.NET 8 Runtime](https://dotnet.microsoft.com/download/dotnet/8.0) (x64) if you don't have it.
2. Download the zip from the [latest release](https://github.com/curious-grapes/vinyl/releases/latest) and unpack it anywhere.
3. Start `Vinyl.exe` and choose your music folder in **Settings → Library**.

For 64-bit Windows 10 and 11.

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

**Tidying up**
- The tag editor suggests titles, artists and albums from file names and from the rest of your library.
- Rename files with your own pattern, such as `%artist% - %title%`, with a preview and Undo.
- Find missing covers online. Vinyl shows what it found and writes it back to file.

**Private by default**
- No account. Vinyl goes online only when you use **Find missing covers**: it then sends artist, album or song names to Deezer and iTunes.

## Shortcuts

| Keys | What they do |
| --- | --- |
| `Space` | Play or pause |
| `Ctrl` + `→` / `←` | Next, previous song |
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
dotnet build src/Vinyl -c Release -o dist/Vinyl                 # build the program

python -m pip install pillow
python tools/run_tests.py                                       # all tests
```

The tests make their own music library, play it, and delete it afterwards. `--keep` leaves it in `testdata`, which is useful for trying things out:

```powershell
python tools/run_tests.py --keep
dotnet run --project src/Vinyl -- --library testdata/Music --home testdata/home --demo
```

| Option | What it does |
| --- | --- |
| `--library <folder>` | Use this music folder |
| `--home <folder>` | Keep settings here instead of `%APPDATA%\Vinyl` |
| `--mini` | Start in the mini player |
| `--sim` | No sound, only a clock |
| `--demo` | Start with a song and a queue, for screenshots (debug builds only) |

| Folder | What is in it |
| --- | --- |
| `src/Vinyl/Core` | Library, player, sound, tags and settings |
| `src/Vinyl/UI` | Windows, pages and Windows integration |
| `tests` | Tests, and `Shots`, which draws every page to `shots/app` |
| `tools` | Test runner, test music, start check and release text |

`src/Vinyl/LibVlc.props` lists the parts of LibVLC that are included. A new file type may need one more.

**Where your data goes:** settings and history are in `%APPDATA%\Vinyl`. Favourites, play counts and equalizer settings are in `.vinyl` inside your music folder, so they move along when you sync it.

**Making a release:** put a new number in `src/Vinyl/Version.props` and push to `main`. When all tests pass, GitHub makes the release. If there is a `CHANGELOG.md` with a part called `## <number>`, that part becomes the text of the release.

## Made with

[Avalonia](https://avaloniaui.net), [LibVLC](https://www.videolan.org/vlc/libvlc.html) and [LibVLCSharp](https://code.videolan.org/videolan/LibVLCSharp), [TagLibSharp](https://github.com/mono/taglib-sharp) and [SkiaSharp](https://github.com/mono/SkiaSharp). The full list with licences is in **Settings → About**.
