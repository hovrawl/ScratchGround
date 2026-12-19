```

BenchmarkDotNet v0.15.8, Linux Ubuntu 24.04.5 LTS (Noble Numbat)
Intel Xeon Processor 2.30GHz, 1 CPU, 4 logical and 4 physical cores
.NET SDK 11.0.101
  [Host] : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v4

Toolchain=InProcessEmitToolchain  

```
| Method             | Scene   | Mean           | Error        | StdDev       | Gen0   | Gen1   | Allocated |
|------------------- |-------- |---------------:|-------------:|-------------:|-------:|-------:|----------:|
| **Describe**           | **Dock**    |     **6,901.6 ns** |     **41.00 ns** |     **38.35 ns** | **0.0992** |      **-** |   **26400 B** |
| DescribeAndArrange | Dock    |    30,439.0 ns |    578.28 ns |    567.95 ns | 0.1831 |      - |   63512 B |
| FrameBuild         | Dock    |    31,021.8 ns |    612.47 ns |    680.76 ns | 0.2136 |      - |   63512 B |
| DirtyRegion        | Dock    |       141.9 ns |      1.04 ns |      0.92 ns |      - |      - |         - |
| HitTestSweep       | Dock    |     3,669.0 ns |     10.27 ns |      9.61 ns |      - |      - |         - |
| **Describe**           | **List400** |   **308,887.5 ns** |  **4,813.62 ns** |  **4,502.67 ns** | **2.4414** | **0.9766** |  **659848 B** |
| DescribeAndArrange | List400 | 1,215,270.7 ns | 20,237.97 ns | 16,899.62 ns | 5.8594 | 3.9063 | 1892169 B |
| FrameBuild         | List400 | 1,269,326.3 ns | 19,038.69 ns | 17,808.80 ns | 5.8594 | 3.9063 | 1892169 B |
| DirtyRegion        | List400 |    12,874.2 ns |    184.82 ns |    163.84 ns |      - |      - |         - |
| HitTestSweep       | List400 |   183,856.5 ns |  3,495.38 ns |  3,589.50 ns |      - |      - |         - |
