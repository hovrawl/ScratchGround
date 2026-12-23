# Performance checks

How to measure ScratchGround's speed and memory, so a change to the hosts can be compared with the build before
it. Two kinds of measurement, because one part runs anywhere and the other needs a real window.

| What | Where it runs | What it covers |
| --- | --- | --- |
| Benchmarks (`ScratchGround.Benchmarks`) | Any machine with the .NET 11 SDK | The platform-neutral frame work: describe, layout, present, dirty area, hit testing. Time and bytes allocated per call. |
| Frame log (`SCRATCHGROUND_FRAME_STATS`) | Windows, inside a real app | Each real frame (describe, layout, draw) and each input message: time, bytes allocated, garbage collections, working set |

## Benchmarks

```sh
dotnet run -c Release --project ScratchGround.Benchmarks -- --filter '*'
```

On Linux, add `-p:EnableWindowsTargeting=true`. Results go to `BenchmarkDotNet.Artifacts/results/`. They run
in process, against exactly what the solution built.

Scenes:

- **Dock:** the Dock example's scene with six tiles, 1120 × 720 DIPs at 144 DPI.
- **List400:** a generated scrolling list of 400 rows, each with two text items and an interactive background.

Text is measured by a fixed-width stand-in (7 DIPs per character), so results don't depend on installed fonts.
Compare runs from the same machine only. Recorded runs:

- [Before the frame core move](benchmarks-before-frame-core.md) (Linux cloud machine, 2026-12-19)
- [After the frame core move, with a comparison](frame-core-comparison.md) (same machine, same day)

## Frame log on Windows

Set the variable to a file path before starting an app, use the app, then close it normally:

```powershell
$env:SCRATCHGROUND_FRAME_STATS = "$PWD\dock-before.csv"
dotnet run -c Release --project Fixtures\ScratchGround.Dock
```

When the window closes, the host writes:

- `dock-before.csv`: one row per frame (`describe_ms`, `layout_ms`, `draw_ms`, `total_ms`, `bytes`, and whether the
  redraw was partial, full or skipped) and one row per input message (`total_ms`, `bytes`, the message number).
- `dock-before.csv.summary.txt`: p50, p95, p99, max and mean for each step, bytes allocated per frame and per input,
  garbage collections, and working set.

When the variable isn't set, the host does nothing extra apart from one null check per frame and per input message.
It keeps up to 50,000 frames and 50,000 inputs (about 3 MB, allocated once at start).

### Fixed scenario

Run the same scenario on the build before a change and the build after it, on the same machine, with Release
builds. Close other heavy apps, and run each twice and keep the second run.

**Dock** (`Fixtures\ScratchGround.Dock`):

1. Start it and wait for the window.
2. Click Add six times, then Remove twice, then Add twice.
3. Click into the single-line editor, type `The quick brown fox jumps over the lazy dog` and press Backspace ten times.
4. Click the first tile's text, type a line and press Escape.
5. Move the pointer in circles over the tiles for ten seconds.
6. Press the hotkey to hide the Dock and again to show it, three times.
7. Click Close.

**Passenger Scratch** (in passenger-scratch, with ScratchGround's submodule at the build being tested):

1. Open the passenger-scratch folder itself.
2. Open `src/Passenger.Scratch/EditorWindow.cs`, scroll to the bottom and back with the wheel.
3. Type a line, select it with Shift+Up, delete it.
4. Press Ctrl+Shift+F, search for `Describe`, and move down the results with the arrow keys.
5. Close the app.

Compare the two summaries. A change passes when:

- p50 and p95 frame total and input times are within normal run-to-run noise (rerun both if they differ by more
  than 5%);
- mean bytes allocated per frame and per input are not higher;
- gen0, gen1 and gen2 collection counts are not higher;
- peak working set is not meaningfully higher.

## Behaviour checklist on Windows

The same run, watched by eye. Each item should look and behave the same as before the change:

- Hover colours follow the pointer; a click on a button activates it only when press and release land on it.
- Dragging off a button and releasing does nothing; capture is released.
- The caret blinks only in a focused editor and stops when the window loses focus.
- Ctrl shortcuts don't type control characters; AltGr text types.
- Wheel scrolling, the window's show and hide animation, and the hotkey work.
- Moving the window to a monitor with different scaling redraws sharply.
- Sleep and wake, or a graphics driver reset, still redraws (device loss recovery).
