<p align="center">
  <img src="src/Assets/logo.png" width="360" alt="Reframed">
</p>

<p align="center">A mod browser and installer for Steam Frame.</p>

<p align="center">
  <img src="docs/screenshot.jpg" width="800" alt="Reframed running on a Steam Frame">
</p>

<p align="center">
  <img src="docs/demo.webp" width="800" alt="Installing and removing a mod with Reframed in the headset">
</p>

## Install

On your Steam Frame, switch to Desktop Mode, open a terminal (Konsole) and run:

```sh
mkdir -p ~/Reframed && curl -fL https://github.com/PhantomRunner127/Reframed/releases/latest/download/Reframed-linux-arm64.tar.gz | tar -xz -C ~/Reframed && sh ~/Reframed/add-to-menu.sh
```

Reframed is now in the application menu. To open it from your Steam library too, right-click it there and choose **Add to Steam**.

When a new version is out, an **Update** button appears in Reframed. Press it, then close and reopen the app. Running the install command again also updates it.

## Uninstall

Uninstall any mods you no longer want first, because removing Reframed leaves them installed.

Then press **Settings**, then **Remove Reframed** inside Reframed, or run:

```sh
sh ~/Reframed/uninstall.sh
```

If you added Reframed to Steam, also remove that shortcut from your library.

## Using mods

Each mod shows how many times it has been installed. When you install a mod for the first time, Reframed downloads a tiny file from this repo's `counts` release so GitHub can add one. Nothing about you is sent. Turn it off with **Settings > General > Count my installs**.

Mods with GitHub releases are checked for new versions. When one is out, an **Updates** tab appears where you can update mods one at a time or all at once.

Pick a mod and press **Install** or **Uninstall**. Reframed shows the commands before it runs them. Restart your Steam Frame afterwards, since most mods need it to work.

Mods run commands with full access to your files, so only install ones you trust.

If a mod fails, open **Settings > Logs**, pick the entry and press **Copy log** to share what happened. Reframed also keeps the last mod list it loaded, so it still opens without a connection.

Press **Favorite** on a mod to keep it in its own tab. **Report broken** opens a filled-in GitHub issue for that mod.

To keep your mod list through a reset, use **Settings > General > Save list**, copy `reframed-mods.json` from the headset's home folder somewhere safe, then put it back and press **Restore**.

## Request a mod

Want a mod added that is not yours? Open the [Request a mod form](https://github.com/PhantomRunner127/Reframed/issues/new?template=suggest-mod.yml) and paste its link.

## Request mod removal

Open the [removal form](https://github.com/PhantomRunner127/Reframed/issues/new?template=remove-mod.yml), name the mod and pick a reason.

## Upload a mod

1. Open the [Submit a mod form](https://github.com/PhantomRunner127/Reframed/issues/new?template=submit-mod.yml). You need a GitHub account.
2. Fill in the name, description, install commands and, if you have them, uninstall commands and a cover image (a GIF or animated WebP plays on hover). Tick **Use readme for description** to show your repo's README on the mod page instead.
3. An automatic check comments on your issue if something needs fixing. Edit the issue to run it again.
4. A maintainer reviews the commands. Once approved, your mod appears in Reframed after a **Refresh**.

To update a mod that is already listed, submit it again with the same name and tick the update box.

Link to a specific release of your mod instead of `latest`, so that what was reviewed is what gets installed.

## AI Usage
I believe people should be transparent in their AI usage so, AI WAS used for this, but only for stuff I do not know how to do yet as I am new to coding (For example github api stuff).

## Developing

See [DEVELOPING.md](DEVELOPING.md).

## License

[MIT](LICENSE)
