# ScratchGround.Style.Bake

The style bake command. It reads a `.sgstyle.json` style file and the fonts it names, and writes the baked atlas
(`.sgatlas`) the app ships, and optionally a typed C# class with a property per frame and glyph set.

```
sgstyle-bake content/ui/guild.sgstyle.json --code src/Ui/GuildStyle.g.cs --namespace Guild.Ui --class GuildStyle
sgstyle-bake content/ui/guild.sgstyle.json --check   # exit 1 if the atlas is stale or missing
```

It opens no window, so builds and CI can run it. Fonts are found relative to the style file. The atlas records a
hash of the style file, its fonts and the painter's version, which is how `--check` (and `StyleBake.LoadOrBake` at
run time) tells a stale atlas. See [Painted styles](../docs/style.md).
