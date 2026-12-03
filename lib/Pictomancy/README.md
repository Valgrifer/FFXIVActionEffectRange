# Pictomancy (modified copy)

Source of [Pictomancy](https://github.com/sourpuh/ffxiv_pictomancy) 1.0.10 by sourpuh,
commit `70611d1a47af86dd47103aaf4d19fcf23e59d0cd`, licensed under the
GNU AGPL-3.0-or-later (see [LICENSE](LICENSE)).

It is built from source because the NuGet package is compiled against KamiToolKit 1.x,
while ActionEffectRange uses KamiToolKit 3 (a plugin can only load one KamiToolKit).

Changes from upstream (2026-12-03):

- `Pictomancy.csproj`: KamiToolKit 3.0.12; NuGet packing settings removed; upstream
  compiler warnings silenced.
- `PctOverlayNode.cs`, `TextureImageNode.cs`, `PctService.cs`: updated to the KamiToolKit 3
  namespaces and `Dispose(bool isNativeDestructor)`. KamiToolKit is no longer initialized
  or disposed by Pictomancy (`EnableKtkOutput`): the host plugin does it.
- `PctDrawList.cs`: `Rectangle` qualified as `System.Drawing.Rectangle` (ambiguous with
  `Dalamud.Interface.Utility.Rectangle` in Dalamud 15.0.4).
