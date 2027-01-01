# Compiling on the iPad: a spike

Research, started 2027-01-02. Not in the solution and not part of any package. It asks whether an iPad can compile and
run ScratchGround apps itself, with no other machine running, while the code is changed elsewhere and pushed to a
branch.

| Folder | What it is |
| --- | --- |
| `Engine` | The compiler, the same on every route: Roslyn, .NET's reference assemblies and source generators, and ScratchGround's build rules, in one process. Reads the simple part of a `.csproj`, follows project references, compiles only what an edit reaches, follows a GitHub branch. |
| `Contract` | `PreviewApp`: the hooks every ScratchGround host has, without a host. |
| `Sample` | A two-project app with a source generator, to compile. |
| `Web` | The browser route: the page shows the app, a Web Worker compiles it. |
| `Ios` | The native route: an iPhone and iPad app with the compiler inside. |
| `Console` | The same measurements as an ordinary program. |
