# Phantasmagoria

Phantasmagoria is a Final Fantasy XIV plugin that turns a house into a venue. A host dresses the house and runs a show, and every guest who agrees to it sees the same thing, live.

- Change the weather, time, sky and lighting of a house or yard, and place lights, furnishings, scenery, effects, pictures, models and signs.
- Build it all in the Studio, with undo, autosave and snapshots.
- Run a show with cues, a tempo and shows that play by themselves.
- Share only at registered houses, and only with guests who said yes. Each guest chooses what kinds of things they see.
- Everything is drawn on each player's own game. Nothing is sent to the game's servers and nothing changes a character.

## Support

Use the Discord button in the plugin's settings, or open an issue here.

## Requirements

- [XIVLauncher](https://goatcorp.github.io/) and Dalamud.
- [Penumbra](https://github.com/xivdev/Penumbra), for pictures, uploaded models and recoloured effects.
- To share with others, an account on the Phantasmagoria service. You get one by being in its Discord server. Everything else works alone, without an account.

## Installing

1. Open Dalamud's settings with `/xlsettings` and go to the **Experimental** tab.
2. Paste the address below into **Custom Plugin Repositories** and press **+**.
3. Save and close.
4. Open the plugin installer with `/xlplugins`, find Phantasmagoria and install it.

- `https://raw.githubusercontent.com/phantasmagoria-xiv/Phantasmagoria/main/repo.json`

## Building

Needs the .NET 10 SDK and XIVLauncher, and [Usher](https://github.com/phantasmagoria-xiv/Usher), my tutorial library, cloned into a folder named `usher` beside this one. Run `dotnet build`, then add `Phantasmagoria/bin/Debug` as a dev plugin location in Dalamud.

## Source

This repository is the plugin only. The backend services are closed source: the server behind accounts, venues and live sharing, and its website, are not published and are run by me. The plugin's source is here to be read. It has no licence: all rights reserved.

## The icon

The plugin's icon was made with an AI image generator. If you are an artist in the FFXIV community and would like to make a human-made one, get in touch: I am willing to commission it.
