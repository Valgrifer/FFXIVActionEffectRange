# ActionEffectRange

A FFXIV Dalamud plugin that provides a visual cue on the effect range of the AoE action the player has just used.

May be used as a supplement/replacement to the actions' VFXs in showing effect range related information, 
such as where has the action landed and how large an area it covered.

<!--
> :warning: This plugin is not being actively worked on at the moment.
>
> A latest version compatible with the Dalamud API9 update is currently available as a testing plugin,
> with the minimal goal that "it still shows something at least."
> 
> Any contribution (PRs/issues) is still welcome.
-->


## How to Install

[XIVLauncher](https://github.com/goatcorp/FFXIVQuickLauncher) is required to install and run the plugin.

Add this URL to Dalamud's Custom Plugin Repositories (Dalamud Settings > Experimental):

```
https://raw.githubusercontent.com/Valgrifer/FFXIVActionEffectRange/master/repo.json
```

Once added, look for the plugin "ActionEffectRange" in Plugin Installer's available plugins.

Open the configuration window with `/actioneffectrange` or `/aer`.


## Disclaimer

1. Because the visuals are drawn on an overlay without any current context/knowledge about the in-game geographical features etc.,
   it can sometimes look distorted or "hovered in the air" depending on the terrain and/or camera angle.

2. Please expect errors in calculation. 
   There are minor ones due to network latency that are not possible to fix.
   For other errors, please feel free to open issues to report them.

3. Some data (such as Cone AoE angles) are not found in the client (as far as I know). 
   For these, I have to find out by myself, but I am unable to guarantee when this could be done 
   after each game update when new actions or changes to existing actions are introduced 
   (especially since I do not have much time to work on the plugin or even for the game itself now).
   So any help is welcome and appreciated!


## Pictomancy renderer

The option *Advanced > Rendering > Use Pictomancy library* draws the effect ranges with
[Pictomancy](https://github.com/sourpuh/ffxiv_pictomancy) (by sourpuh) instead of ImGui.
If it fails to start or to draw, the plugin logs the error and falls back to the
default renderer. Rendering modes:

- **Overlay**: DirectX shapes drawn in the 3D world, optionally hidden under the game UI
  and behind characters and scenery.
- **Projected onto the terrain**: fills and outlines follow the ground and scenery and
  are not drawn over characters.
- **Game AoE markers**: the game's own AoE markers (omens), drawn by the game in the 3D
  scene (so also shown correctly by VR plugins). Only some cone angles and donut sizes
  exist: the other shapes use a fallback rendering (overlay or projection) with its own
  fill opacity. *Plain markers* are copies of the omens made from the player's game files
  (no appearing animation, in greys so that they take the plugin's colour); they are
  loaded through a Penumbra temporary mod in the Base collection when Penumbra is
  enabled, or through the plugin's own file loading hook otherwise.

Pictomancy is built from source in [lib/Pictomancy](lib/Pictomancy) (adapted to
KamiToolKit 3, see its README).


## Known Issues

- Dancer's "Curing Waltz" (PvE #16015, PvP #29429): Not showing effect range for additional effect (AoE heal around partner)
- Ninja's "Hollow Nozuchi" (#25776): Not showing effect range on Doton area
- Reaper's "Arcane Crest" (#24404): Not showing effect range when the barrier effect is triggered


## Building

Requires the .NET 10 SDK and a local Dalamud (API15) installation; the project uses
`Dalamud.NET.Sdk`, which locates Dalamud automatically
(`%AppData%\XIVLauncher\addon\Hooks\dev` on Windows, `~/.xlcore/dalamud/Hooks/dev` on Linux,
or the `DALAMUD_HOME` environment variable).

```sh
dotnet build -c Release   # bin/x64/Release/ActionEffectRange/latest.zip
dotnet build -c Debug     # dev build
```

## Releasing

Publishing a GitHub release with a version tag (e.g. `v2.2.0.0`) runs the
[Release workflow](.github/workflows/release.yml): it builds the plugin with that
version, attaches `latest.zip` to the release and updates `repo.json` on the
default branch. A pre-release only updates the testing version.


## License

This project is licensed under the GNU Affero General Public License v3.0 or later
(see [LICENSE](LICENSE)). It uses [Pictomancy](https://github.com/sourpuh/ffxiv_pictomancy),
also licensed under the AGPL-3.0, and [KamiToolKit](https://github.com/MidoriKami/KamiToolKit).
