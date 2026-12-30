#!/bin/bash
# Makes the key that signs the apt repository. Needed once: with another key, installed Vinyls no longer get updates by themselves.
# Runs on Linux, and in the Git Bash of Windows. Usage: bash tools/new_apt_key.sh
# The public half goes into the repository (installer/vinyl-apt.asc), the secret half into a file in your own folder.
set -euo pipefail
public=$(cd "$(dirname "$0")/.." && pwd)/installer/vinyl-apt.asc; secret=$HOME/vinyl-apt-secret.asc
for f in "$public" "$secret"; do if [ -e "$f" ]; then echo "There is a key already: $f"; exit 1; fi; done
export GNUPGHOME; GNUPGHOME=$(mktemp -d); trap 'gpgconf --kill all 2>/dev/null || true; rm -rf "$GNUPGHOME"' EXIT
gpg --batch --quiet --passphrase '' --quick-generate-key 'Vinyl packages' rsa4096 sign never
gpg --armor --export > "$public"
(umask 077; gpg --batch --armor --export-secret-keys > "$secret")
echo "Public key:  $public   (commit this one)"
echo "Secret key:  $secret   (never commit this one)"
echo "On GitHub, open Settings, Secrets and variables, Actions, New repository secret. Name it APT_KEY and paste the whole secret file."
echo "Then keep the secret file somewhere safe: GitHub never shows it again."
