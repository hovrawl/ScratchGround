# Scratch.Library.Core

The library app's shared part, used by the Windows app ([Scratch.Library](../Scratch.Library/)) and the browser app
([Scratch.Library.Web](../Scratch.Library.Web/)). Platform-neutral, on `ScratchGround.Ui.Core`.

| File | What it holds |
| --- | --- |
| `LibraryScene.cs` | State, what each action does, and the work (load, import, download, look up, group, unlock) on `Task.Run` |
| `LibraryScene.Layout.cs` | The two layouts: a sidebar and a card grid when wide; chips and one or two columns when upright or under 720 wide |
| `LibraryScene.Interaction.cs` | Hover and press layers, the three scroll areas, the window drag, notices, the dialogs' typing, painting icons |
| `LibraryScene.Overlays.cs` | Notices at the top right, the loader, the group and passphrase dialogs |
| `ILibraryPlatform.cs` | What each host supplies: pickers, saving, image decoding, storage, opening links, the window |
| `LibraryTheme.cs`, `LibraryIcons.cs` | Colours, type and vector icons, matched to the Designer's |
| `SampleBooks.cs` | Made-up books for trying the layouts without a license |
| `Models/`, `Services/` | Licenses and books; importing, downloading, metadata lookups, grouping, EPUB metadata, LCP unlocking |
| `Services/LcpCrypto.cs` | AES and the MD5 family: the platform's own on Windows, BouncyCastle in a browser, where .NET has neither |
