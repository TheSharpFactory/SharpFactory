#!/bin/sh
# Installs sharpfactory, The Sharp Factory's command line, from the newest release on GitHub (Linux and macOS).
#
#   curl -fsSL https://raw.githubusercontent.com/TheSharpFactory/SharpFactory/main/install.sh | sh
#   curl -fsSL https://raw.githubusercontent.com/TheSharpFactory/SharpFactory/main/install.sh | sh -s -- --lightweight
#
#   --lightweight   the light download (about 3 MB instead of about 34 MB): it needs .NET 10 or later installed
#   --dir <folder>  where to install it (default: ~/.sharpfactory); the folder holds sharpfactory and its licenses
#
# The download must match the release's SHA256SUMS.txt, and that file must be signed with The Sharp Factory's key
# (checked with openssl when it is installed). Later, "sharpfactory self-update" installs the next release of the
# same kind: a light copy stays light.
set -eu

releases="https://github.com/TheSharpFactory/SharpFactory/releases"
dir="${HOME}/.sharpfactory"
light=0

fail() {
  echo "sharpfactory install: $*" >&2
  exit 1
}

usage() {
  cat <<'USAGE'
Installs sharpfactory from the newest release of The Sharp Factory on GitHub.
  --lightweight   the light download (about 3 MB instead of about 34 MB): it needs .NET 10 or later installed
  --dir <folder>  where to install it (default: ~/.sharpfactory)
USAGE
}

download() {
  if command -v curl >/dev/null 2>&1; then
    curl -fsSL --retry 3 -o "$2" "$1" || fail "could not download $1"
  elif command -v wget >/dev/null 2>&1; then
    wget -q -O "$2" "$1" || fail "could not download $1"
  else
    fail "needs curl or wget"
  fi
}

# the tag of the newest release: github.com/.../releases/latest redirects to .../releases/tag/<tag>
latest_tag() {
  if command -v curl >/dev/null 2>&1; then
    url=$(curl -fsSLI -o /dev/null -w '%{url_effective}' "$releases/latest") || fail "could not reach GitHub"
  else
    url=$(wget -q -S --spider "$releases/latest" 2>&1 | tr -d '\r' | sed -n 's/^ *[Ll]ocation: //p' | tail -n 1)
  fi
  echo "${url##*/}"
}

sha256() {
  if command -v sha256sum >/dev/null 2>&1; then
    sha256sum "$1" | awk '{ print $1 }'
  elif command -v shasum >/dev/null 2>&1; then
    shasum -a 256 "$1" | awk '{ print $1 }'
  else
    fail "needs sha256sum or shasum to check the download"
  fi
}

while [ $# -gt 0 ]; do
  case "$1" in
    --lightweight) light=1 ;;
    --dir)
      [ $# -ge 2 ] || fail "--dir needs a folder"
      dir="$2"
      shift
      ;;
    -h|--help) usage; exit 0 ;;
    *) fail "unknown option: $1 (--lightweight, --dir <folder>)" ;;
  esac
  shift
done

case "$(uname -s)" in
  Linux) os=linux ;;
  Darwin) os=osx ;;
  *) fail "this script is for Linux and macOS; on Windows run install.ps1" ;;
esac
case "$(uname -m)" in
  x86_64|amd64) arch=x64 ;;
  arm64|aarch64) arch=arm64 ;;
  *) fail "there is no download for $(uname -m) processors" ;;
esac
rid="$os-$arch"
case "$rid" in
  linux-x64|osx-x64|osx-arm64) ;;
  *) fail "there is no download for $rid" ;;
esac

if [ "$light" = 1 ]; then
  name="sharpfactory-cli-light-$rid.tar.gz"
  if ! command -v dotnet >/dev/null 2>&1 || ! dotnet --list-runtimes 2>/dev/null | grep -Eq '^Microsoft\.NETCore\.App (1[0-9]|[2-9][0-9])\.'; then
    echo "sharpfactory install: .NET 10 or later was not found (dotnet --list-runtimes); the light sharpfactory needs it to start" >&2
  fi
else
  name="sharpfactory-cli-$rid.tar.gz"
fi

tag=$(latest_tag)
case "$tag" in
  v[0-9]*) ;;
  *) fail "could not find the newest release on GitHub" ;;
esac

tmp=$(mktemp -d)
trap 'rm -rf "$tmp"' EXIT INT TERM

echo "Downloading $name ($tag)"
base="$releases/download/$tag"
download "$base/SHA256SUMS.txt" "$tmp/SHA256SUMS.txt"
download "$base/SHA256SUMS.txt.sig" "$tmp/SHA256SUMS.txt.sig"
download "$base/$name" "$tmp/$name"

# The Sharp Factory's public key (App/SF.App/Packaging/update-signing-key.pem): the release workflow signs
# SHA256SUMS.txt with its private key
if command -v openssl >/dev/null 2>&1; then
  cat > "$tmp/release-key.pem" <<'KEY'
-----BEGIN PUBLIC KEY-----
MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEM6hrvae5raP9mMxB2pejsiDhW6s3
QvBi+fqosFaaJq/KLLJQTmIeHZLHYWy2g9d1tIiTS8nbWjmjwC9jxyXb9Q==
-----END PUBLIC KEY-----
KEY
  openssl dgst -sha256 -verify "$tmp/release-key.pem" -signature "$tmp/SHA256SUMS.txt.sig" "$tmp/SHA256SUMS.txt" >/dev/null 2>&1 \
    || fail "SHA256SUMS.txt is not signed by The Sharp Factory; nothing was installed"
else
  echo "openssl is not installed: the download is checked against SHA256SUMS.txt, but that file's signature is not" >&2
fi

expected=$(awk -v n="$name" '$2 == n || $2 == "*" n { print $1 }' "$tmp/SHA256SUMS.txt")
[ -n "$expected" ] || fail "the release has no checksum for $name"
[ "$expected" = "$(sha256 "$tmp/$name")" ] || fail "the download of $name is damaged (its SHA-256 does not match the release's); nothing was installed"

mkdir "$tmp/package"
tar -xzf "$tmp/$name" -C "$tmp/package"
[ -f "$tmp/package/sharpfactory" ] || fail "the download has no sharpfactory; nothing was installed"

mkdir -p "$dir"
for entry in "$tmp/package"/* "$tmp/package"/.[!.]*; do
  [ -e "$entry" ] || continue
  rm -rf "$dir/${entry##*/}"
  mv "$entry" "$dir/"
done
chmod +x "$dir/sharpfactory"

echo "Installed sharpfactory ${tag#v} in $dir"
"$dir/sharpfactory" --version >/dev/null 2>&1 || echo "sharpfactory does not start yet: the light download needs .NET 10 or later" >&2
case ":$PATH:" in
  *":$dir:"*) ;;
  *)
    # where the shell picks it up: zsh (macOS's) reads ~/.zprofile at login, bash's terminals read ~/.bashrc
    case "${SHELL:-}" in
      */zsh) profile="~/.zprofile" ;;
      */bash) profile="~/.bashrc" ;;
      *) profile="~/.profile" ;;
    esac
    echo "Add it to your PATH, for example in $profile: export PATH=\"$dir:\$PATH\""
    ;;
esac
