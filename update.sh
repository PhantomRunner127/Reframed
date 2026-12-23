#!/bin/sh
set -e
dir=$(cd "$(dirname "$0")" && pwd)
url=https://github.com/PhantomRunner127/Reframed/releases/latest/download/Reframed-linux-arm64.tar.gz
if [ ! -f "$dir/Reframed" ]; then
    echo "Reframed was not found next to this script, so nothing was changed."
    exit 1
fi
tmp=$(mktemp -d "$dir/.update.XXXXXX")
trap 'rm -rf "$tmp"' EXIT
echo "Downloading the latest version..."
curl -fsSL -o "$tmp/app.tar.gz" "$url"
mkdir "$tmp/new"
tar -xzf "$tmp/app.tar.gz" -C "$tmp/new"
if [ ! -f "$tmp/new/Reframed" ]; then
    echo "The download does not contain Reframed, so nothing was changed."
    exit 1
fi
chmod +x "$tmp/new/Reframed"
echo "Installing..."
for file in add-to-menu.sh uninstall.sh update.sh icon.png Reframed; do
    if [ -f "$tmp/new/$file" ]; then
        mv -f "$tmp/new/$file" "$dir/$file"
    fi
done
if [ ! -f "$dir/settings.json" ] && [ -f "$tmp/new/settings.json" ]; then
    mv "$tmp/new/settings.json" "$dir/settings.json"
fi
if [ -d "$tmp/new/mods" ]; then
    mkdir -p "$dir/mods"
    cp "$tmp/new/mods/." "$dir/mods/" -R
fi
sh "$dir/add-to-menu.sh"
echo "Update finished."
