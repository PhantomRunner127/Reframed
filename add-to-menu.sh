#!/bin/sh
dir=$(cd "$(dirname "$0")" && pwd)
apps="$HOME/.local/share/applications"
mkdir -p "$apps"
chmod +x "$dir/Reframed"
cat > "$apps/reframed.desktop" <<ENTRY
[Desktop Entry]
Type=Application
Name=Reframed
Exec="$dir/Reframed"
Icon=$dir/icon.png
Categories=Utility;
Terminal=false
ENTRY
echo "Added Reframed to the application menu."
