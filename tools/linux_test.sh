#!/bin/bash
# Installs a .deb of Vinyl with apt, starts it, presses its media buttons, updates it from a trial repository and removes it again.
# Changes the computer it runs on (it is for the ones of GitHub), and needs root or sudo without a password.
# Usage: bash tools/linux_test.sh DEB NEWER_DEB       Needs xvfb, dbus-daemon, gdbus, python3 and gpg.
set -euo pipefail
tools=$(cd "$(dirname "$0")" && pwd); deb=$(realpath "$1"); newer=$(realpath "$2"); src=/etc/apt/sources.list.d/vinyl.sources
root() { if [ "$(id -u)" = 0 ]; then "$@"; else sudo "$@"; fi; }
fail() { echo "FAILED: $*"; cat "$tmp/out.txt" "$tmp/home/errors.log" 2>/dev/null || true; exit 1; }
version() { dpkg-query -W -f '${Version}' vinyl; }
tmp=$(mktemp -d); chmod 755 "$tmp"; export GNUPGHOME=$tmp/key; mkdir -m 700 "$GNUPGHOME"
trap 'gpgconf --kill all || true; rm -rf "$tmp"' EXIT

echo "== install"
root env DEBIAN_FRONTEND=noninteractive apt-get install -y "$deb" > "$tmp/apt.txt" 2>&1 || { cat "$tmp/apt.txt"; fail "install"; }
[ "$(version)" = "$(dpkg-deb -f "$deb" Version)" ] || fail "version $(version)"

echo "== start and media buttons"
mkdir -p "$tmp/Music" "$tmp/home"
python3 -c 'import sys, wave
for n in "one", "two":
    w = wave.open(f"{sys.argv[1]}/{n}.wav", "wb"); w.setnchannels(1); w.setsampwidth(2); w.setframerate(8000); w.writeframes(bytes(8000 * 2 * 60)); w.close()' "$tmp/Music"
cat > "$tmp/start.sh" <<'END'
vinyl --library "$1/Music" --home "$1/home" > "$1/out.txt" 2>&1 & v=$!
call() { gdbus call --session --timeout 10 --dest org.mpris.MediaPlayer2.vinyl --object-path /org/mpris/MediaPlayer2 --method "$@"; }
get() { call org.freedesktop.DBus.Properties.Get org.mpris.MediaPlayer2.Player "$1"; }
for i in $(seq 60); do if get PlaybackStatus > /dev/null 2>&1; then break; fi; kill -0 $v || exit 1; sleep .5; done
set -ex
call org.mpris.MediaPlayer2.Player.PlayPause; sleep 3
get PlaybackStatus | grep Playing; get Metadata | grep one.wav
get Position | grep -vE 'int64 0>'
call org.mpris.MediaPlayer2.Player.Next; sleep 1; get Metadata | grep two.wav
call org.mpris.MediaPlayer2.Player.Pause; get PlaybackStatus | grep Paused
call org.mpris.MediaPlayer2.Quit
for i in $(seq 20); do if ! kill -0 $v 2> /dev/null; then wait $v; exit 0; fi; sleep .5; done
kill $v; exit 1
END
VINYL_AOUT=adummy dbus-run-session -- xvfb-run -a bash "$tmp/start.sh" "$tmp" || fail "start"
[ ! -s "$tmp/home/errors.log" ] || fail "errors"

echo "== update"
gpg --batch --quiet --passphrase '' --quick-generate-key 'Vinyl trial' rsa3072 sign never
mkdir "$tmp/repo"; cp "$newer" "$tmp/repo/"; bash "$tools/apt_repo.sh" "$tmp/repo"
sources() { sed "s|@URL@|file:$tmp/repo|; s|@ARCH@|$(dpkg --print-architecture)|" "$tools/../installer/vinyl.sources" | tr -d '\r'; sed 's/^$/./; s/^/ /' "$1"; }
only=(-o Dir::Etc::SourceList=/dev/null -o Dir::Etc::SourceParts="$tmp/parts"); mkdir "$tmp/parts"
gpg --armor --export > "$tmp/right.asc"
GNUPGHOME=$tmp/other; mkdir -m 700 "$GNUPGHOME"; gpg --batch --quiet --passphrase '' --quick-generate-key 'Someone else' rsa3072 sign never; gpg --armor --export > "$tmp/wrong.asc"
sources "$tmp/wrong.asc" > "$tmp/parts/vinyl.sources"
if root apt-get "${only[@]}" update --error-on=any > "$tmp/apt.txt" 2>&1; then fail "apt took a repository signed by someone else"; fi
sources "$tmp/right.asc" > "$tmp/parts/vinyl.sources"
root apt-get "${only[@]}" update --error-on=any > "$tmp/apt.txt" 2>&1 || { cat "$tmp/apt.txt"; fail "apt update"; }
root env DEBIAN_FRONTEND=noninteractive apt-get "${only[@]}" install -y --only-upgrade vinyl > "$tmp/apt.txt" 2>&1 || { cat "$tmp/apt.txt"; fail "apt upgrade"; }
[ "$(version)" = "$(dpkg-deb -f "$newer" Version)" ] || fail "still version $(version)"

echo "== remove"
if [ -e "$tools/../installer/vinyl-apt.asc" ]; then [ -e $src ] || fail "no $src"; fi
root apt-get purge -y vinyl > "$tmp/apt.txt" 2>&1 || { cat "$tmp/apt.txt"; fail "purge"; }
[ ! -e $src ] && [ ! -e /usr/lib/vinyl ] && [ ! -e /usr/bin/vinyl ] || fail "something was left behind"
echo "all good"
