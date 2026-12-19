# Frame core move: before and after

Linux cloud machine (4 cores, Intel Xeon 2.3 GHz), .NET 11.0.1, Release, BenchmarkDotNet in process, 2026-12-19.
Full reports: [before](benchmarks-before-frame-core.md) and [after](benchmarks-after-frame-core-raw.md).

## Memory

Every benchmark allocates exactly the same bytes per call before and after (to within a few bytes of
BenchmarkDotNet's measurement), and the GC collection rates are the same. The move adds no allocations: `FrameCore`
is created once per host, and `PointerRelease` is a struct.

| Benchmark | Dock before | Dock after | List400 before | List400 after |
| --- | --- | --- | --- | --- |
| Describe | 26,400 B | 26,400 B | 659,848 B | 659,850 B |
| DescribeAndArrange | 63,512 B | 63,512 B | 1,892,169 B | 1,892,169 B |
| FrameBuild | 63,512 B | 63,512 B | 1,892,169 B | 1,892,168 B |
| DirtyRegion | 0 B | 0 B | 0 B | 0 B |
| HitTestSweep | 0 B | 0 B | 0 B | 0 B |

## Speed

The shared benchmarks run code the move didn't touch, so their differences are the machine's run-to-run noise
(a cloud VM; up to about 10% on the 400-row list). The direct comparison is within one run: the old inline host
logic against the same work through `FrameCore`.

| Same run, after the move | Dock | List400 |
| --- | --- | --- |
| FrameBuild (old inline steps) | 32.0 µs | 1,411 µs |
| CoreFrameBuild (through FrameCore) | 31.3 µs | 1,285 µs |
| ClicksInline (32 clicks, old host logic) | 3.96 µs | 184.4 µs |
| ClicksCore (32 clicks through FrameCore) | 3.85 µs | 183.5 µs |

Three further click runs alternated which was faster, within ±3%. The first version of `FrameCore` measured about
5 ns per click slower on Dock (4%) because the JIT didn't inline `Press` and `Release`; marking `HitTest`, `Press`
and `Release` for aggressive inlining removed the gap.

## Still to measure on Windows

These benchmarks can't see the Win32 side (messages, Direct2D drawing, composition). Run the
[frame log scenario](README.md#fixed-scenario) on `main` and on this branch and compare the summaries.
