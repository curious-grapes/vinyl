#!/bin/bash
# Makes an apt repository of the .deb files in a folder: adds Packages and InRelease next to them. Runs on Linux.
# Every release on GitHub is one: apt looks in releases/latest/download, and so finds the newest version (see package_deb.sh).
# Usage: bash tools/apt_repo.sh FOLDER       The first secret key gpg knows signs it.
set -euo pipefail
cd "$1"
for f in *.deb; do
  dpkg-deb -f "$f"
  printf 'Filename: ./%s\nSize: %s\nSHA256: %s\n\n' "$f" "$(stat -c %s "$f")" "$(sha256sum "$f" | cut -d' ' -f1)"
done > Packages
gpg --batch --yes --digest-algo SHA512 --clearsign --output InRelease <<END
Origin: Vinyl
Label: Vinyl
Suite: stable
Date: $(LC_ALL=C date -u '+%a, %d %b %Y %H:%M:%S UTC')
Architectures: $(sed -n "s/^Architecture: //p" Packages | sort -u | xargs)
Description: Vinyl, https://github.com/curious-grapes/vinyl
SHA256:
 $(sha256sum Packages | cut -d' ' -f1) $(stat -c %s Packages) Packages
END
