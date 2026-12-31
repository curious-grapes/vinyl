#!/bin/bash
# Packs Vinyl as a .deb for Debian, Ubuntu, Mint and others made from them. Runs on Linux (also in WSL).
# Usage: bash tools/package_deb.sh [OUT] [BUILT]     OUT: where Vinyl-linux-x64.deb or Vinyl-linux-arm64.deb goes (default dist)
#   BUILT: a folder made with "dotnet build src/Vinyl -c Release -r linux-x64 -o BUILT", for a Linux without the .NET SDK. Without it, it is built here.
#   CPU=arm64 or CPU=x64 in front of it makes the one for that processor. Without it, the one for this computer.
#   VERSION=99.0.0 in front of it gives it another version, for trying an update.
set -euo pipefail
repo=$(cd "$(dirname "$0")/.." && pwd)
out=${1:-$repo/dist}; built=${2:-}
cpu=${CPU:-$(dpkg --print-architecture)}
case $cpu in x64 | amd64) cpu=x64; arch=amd64;; arm64) arch=arm64;; *) echo "No Vinyl for $cpu, only for x64 and arm64"; exit 1;; esac
version=${VERSION:-$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' "$repo/src/Vinyl/Version.props")}
tmp=$(mktemp -d); trap 'rm -rf "$tmp"' EXIT
if [ -z "$built" ]; then built=$tmp/built; dotnet build "$repo/src/Vinyl" -c Release -r "linux-$cpu" -o "$built" -p:Version="$version" -v q -nologo; fi

p=$tmp/vinyl
mkdir -p "$p/DEBIAN" "$p/usr/lib" "$p/usr/bin" "$p/usr/share/applications" "$p/usr/share/icons/hicolor/256x256/apps" "$p/usr/share/doc/vinyl"
cp -r "$built" "$p/usr/lib/vinyl"
# only for people who look for faults in .NET itself
rm -f "$p/usr/lib/vinyl/"{createdump,libmscordbi.so,libmscordaccore.so,libcoreclrtraceptprovider.so}
ln -s ../lib/vinyl/Vinyl "$p/usr/bin/vinyl"
tr -d '\r' < "$repo/installer/vinyl.desktop" > "$p/usr/share/applications/vinyl.desktop"
cp "$repo/docs/logo.png" "$p/usr/share/icons/hicolor/256x256/apps/vinyl.png"
echo "Vinyl, https://github.com/curious-grapes/vinyl. The parts it is made with and their licences are listed in Settings, About." > "$p/usr/share/doc/vinyl/copyright"
# where apt finds newer versions (see apt_repo.sh), and the key they are signed with. Without the key it is a package without updates.
key=$repo/installer/vinyl-apt.asc
if [ -e "$key" ]; then
  mkdir -p "$p/etc/apt/sources.list.d"
  { sed "s|@URL@|https://github.com/curious-grapes/vinyl/releases/latest/download|; s|@ARCH@|$arch|" "$repo/installer/vinyl.sources"; sed "s/\r\$//; s/^\$/./; s/^/ /" "$key"; } | tr -d "\r" > "$p/etc/apt/sources.list.d/vinyl.sources"
  echo /etc/apt/sources.list.d/vinyl.sources > "$p/DEBIAN/conffiles"
else echo "No $key: this package gets no updates by itself"; fi
find "$p" -type d -exec chmod 755 {} +; find "$p" -type f -exec chmod 644 {} +; chmod 755 "$p/usr/lib/vinyl/Vinyl"

# libicu has its version in the name: any that .NET 8 can use
cat > "$p/DEBIAN/control" <<END
Package: vinyl
Version: $version
Architecture: $arch
Maintainer: curious-grapes <52500334+curious-grapes@users.noreply.github.com>
Installed-Size: $(du -sk "$p/usr" | cut -f1)
Depends: libc6, libgcc-s1, libstdc++6, zlib1g, libssl3t64 | libssl3, libicu78 | libicu77 | libicu76 | libicu75 | libicu74 | libicu72 | libicu70, libvlc5, vlc-plugin-base, libfontconfig1, libx11-6, libxext6, libxi6, libxrandr2, libxcursor1, libice6, libsm6
Recommends: libgl1, xdg-utils, dbus-bin
Section: sound
Priority: optional
Homepage: https://vinyl.curious-grapes.one
Description: Music player for your local music library
 Folders, albums, playlists and Cover Flow for the music files on your
 computer. With a tag editor, an equalizer and a mini player.
END
mkdir -p "$out"
dpkg-deb --root-owner-group -Zxz --build "$p" "$out/Vinyl-linux-$cpu.deb"
