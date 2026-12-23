#!/bin/sh
set -e
dir=$(cd "$(dirname "$0")" && pwd)
data="${XDG_DATA_HOME:-$HOME/.local/share}"
if [ ! -f "$dir/Reframed" ]; then
    echo "Reframed was not found next to this script, so nothing was removed."
    exit 1
fi
rm -f "$data/applications/reframed.desktop"
rm -rf "$data/Reframed/installed" "$data/Reframed/preview" "$data/Reframed/preferences.json" "$data/Reframed/logs" "$data/Reframed/cache" "$data/Reframed/sounds" "$HOME/.net/Reframed"
rmdir "$data/Reframed" 2>/dev/null || true
rm -f "$dir/Reframed" "$dir/add-to-menu.sh" "$dir/icon.png" "$dir/settings.json" "$dir/mods/"*.json "$dir/mods/covers/"*.png "$dir/uninstall.sh" "$dir/update.sh"
rmdir "$dir/mods/covers" "$dir/mods" "$dir" 2>/dev/null || true
echo "Reframed was removed."
