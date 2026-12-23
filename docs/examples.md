# Example apps

The example apps moved to their own repository,
[ScratchGround.Apps](https://github.com/hovrawl/ScratchGround.Apps): the Dock, Emoter, Visualiser, the e-book library
(ScratchGround.Library, on Windows and in a browser), the browser demo and its NetWasm build, and the Consumer. That
repository takes this one as a submodule, so each app builds against the library as a project, and its examples page
says which files show which part of the library.

Three small examples stay here as frozen copies under `Fixtures/`, because the library's tests and benchmarks run
against them:

| Fixture | What the tests and benchmarks use it for |
| --- | --- |
| `Fixtures/ScratchGround.Dock` | A realistic window and scene: text editing, presentation and the frame pipeline benchmark |
| `Fixtures/ScratchGround.Consumer` | Layout without a window, a custom aspect renderer, and the Designer's project loading |
| `Fixtures/ScratchGround.Web.Scenes` | The browser demo's scene: size classes and the layout pass's reference checks |

Change a fixture only when a library change needs it; the living apps are in ScratchGround.Apps.
