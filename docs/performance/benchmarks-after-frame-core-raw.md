```

BenchmarkDotNet v0.15.8, Linux Ubuntu 24.04.5 LTS (Noble Numbat)
Intel Xeon Processor 2.30GHz, 1 CPU, 4 logical and 4 physical cores
.NET SDK 11.0.101
  [Host] : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v4

Toolchain=InProcessEmitToolchain  

```
| Method             | Scene   | Mean           | Error        | StdDev       | Gen0   | Gen1   | Allocated |
|------------------- |-------- |---------------:|-------------:|-------------:|-------:|-------:|----------:|
| **Describe**           | **Dock**    |     **6,874.8 ns** |    **135.21 ns** |    **250.63 ns** | **0.0992** |      **-** |   **26400 B** |
| DescribeAndArrange | Dock    |    31,226.0 ns |    302.69 ns |    283.14 ns | 0.1831 |      - |   63512 B |
| FrameBuild         | Dock    |    32,015.9 ns |    355.03 ns |    314.72 ns | 0.1831 |      - |   63512 B |
| CoreFrameBuild     | Dock    |    31,288.9 ns |    241.88 ns |    226.26 ns | 0.1831 |      - |   63512 B |
| ClicksInline       | Dock    |     3,957.9 ns |     22.37 ns |     20.93 ns |      - |      - |         - |
| ClicksCore         | Dock    |     3,854.1 ns |     42.91 ns |     40.14 ns |      - |      - |         - |
| DirtyRegion        | Dock    |       145.2 ns |      1.83 ns |      1.63 ns |      - |      - |         - |
| HitTestSweep       | Dock    |     3,590.6 ns |     48.65 ns |     45.51 ns |      - |      - |         - |
| **Describe**           | **List400** |   **324,174.0 ns** |  **6,247.86 ns** |  **6,685.14 ns** | **2.4414** | **0.9766** |  **659850 B** |
| DescribeAndArrange | List400 | 1,390,734.4 ns | 27,527.61 ns | 53,690.49 ns | 5.8594 | 3.9063 | 1892169 B |
| FrameBuild         | List400 | 1,411,400.3 ns | 10,530.69 ns |  9,335.18 ns | 5.8594 | 3.9063 | 1892168 B |
| CoreFrameBuild     | List400 | 1,285,192.5 ns | 15,888.25 ns | 12,404.50 ns | 5.8594 | 3.9063 | 1892169 B |
| ClicksInline       | List400 |   184,359.1 ns |  2,160.29 ns |  2,020.74 ns |      - |      - |         - |
| ClicksCore         | List400 |   183,463.6 ns |  3,109.53 ns |  2,908.65 ns |      - |      - |         - |
| DirtyRegion        | List400 |    13,549.4 ns |    196.85 ns |    184.13 ns |      - |      - |         - |
| HitTestSweep       | List400 |   184,364.3 ns |  2,536.05 ns |  2,372.22 ns |      - |      - |         - |
