# Reframed

A mod browser and installer for Steam Frame. It also runs on Windows for testing.

## Run on Windows

    dotnet run --project src

## Build for both

    .\publish.ps1

## Release a new version

1. Raise `<Version>` in `src/Reframed.csproj`.
2. Run `.\publish.ps1 -Targets linux-arm64`.
3. Make a GitHub release tagged `v` plus that version, such as `v0.2.0`, and attach `dist\Reframed-linux-arm64.tar.gz`.

Installed copies compare the tag of the latest release with their own version.

## Put it on the Steam Frame

1. Copy `dist\Reframed-linux-arm64.tar.gz` to the headset.
2. Switch to Desktop Mode, extract it into a folder, then in a terminal in that folder:

       chmod +x Reframed
       ./Reframed

3. To launch it from the headset's library: in Steam, "Add a Non-Steam Game" and pick `Reframed`.
   Do not force a Proton/compatibility tool; it is a native ARM64 Linux app.

## Icon

Windows shows the icon on the `.exe` automatically. On the Frame, run this once in the extracted folder:

    sh add-to-menu.sh

That adds a menu entry with the icon in Desktop Mode. You can right-click it there and choose
"Add to Steam". If the Steam library shows no icon, pick `icon.png` in the shortcut's properties.

## Add a mod

Put a `.json` file in `mods/`:

```json
{
  "id": "my-mod",
  "name": "My Mod",
  "author": "Me",
  "version": "1.0.0",
  "category": "Utilities",
  "summary": "One line about the mod.",
  "description": "Longer text for the mod page.",
  "homepage": "https://example.com",
  "cover": "covers/my-mod.png",
  "gradient": ["#0F9B8E", "#0B1026"],
  "check": "~/.local/share/my-mod",
  "after": "Restart SteamVR.",
  "install": [
    "cd ~",
    "curl -fLO https://example.com/install.sh",
    "bash install.sh"
  ],
  "uninstall": "bash ~/install.sh uninstall"
}
```

`id`, `name` and `install` are required.

- `install` and `uninstall` are bash commands: one string, or an array of lines. They start in the
  home folder and stop at the first command that fails. Without `uninstall` there is no Uninstall button.
- `readme` set to `true` shows the README of the `homepage` GitHub repo on the mod page. The
  description is shown if it cannot be loaded.
- `check` is a file or folder that exists when the mod is installed, so installs done by hand are noticed.
- `cover` is the cover image (3:4, such as 600x800), as an `https://` link or a path relative to the
  mods folder. It is cropped to a wide banner on the mod page.
- `gradient` is two or more colors, used when there is no `cover` or it fails to load. Without either,
  the app picks colors itself.
- `brokenOn` is a list of SteamOS versions the mod is known not to work on, such as `["3.8"]`, and
  `brokenNote` says why. Headsets on those versions see a warning. `"3.8"` also covers `3.8.1`.
- Changing `version` makes installed copies show "Update available". Update runs `install` again.

Turn a one-line command into lines like this: put each `&&` step on its own line, and replace a
trailing `; rm file` cleanup with `trap 'rm -f file' EXIT` before the step that uses the file.
Otherwise the cleanup's success would hide a failed install.

The published apps read their own copy of `mods/`, made at build time. To edit a running copy,
change the `mods` folder next to the executable and press Refresh.

## Switch to GitHub

The app reads the mod list from `PhantomRunner127/Reframed`, as set in `settings.json`. Set `"source": "folder"`
to read the local `mods` folder instead. New mods are submitted through the issue form in this repository.

## Running scripts

Mod scripts run with your user account's full access, so the app shows them before running. Only add
catalogs you trust, especially once the list comes from GitHub.

A console shows the output, with a box and Yes/No buttons for scripts that ask questions.

**On Windows nothing is executed.** Install and uninstall only print the commands and pretend they
worked, so you can test the interface.
