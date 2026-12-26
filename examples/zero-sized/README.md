# 零大小值与集合

空 `struct`、空 `record struct` 和仅含零大小字段的值不占元素字节。示例保留 C# 的 `List` 容量增长、索引和 `foreach` 拼写，用 `IntoArray` 显式转交拥有集合，并检查带空负载的 `Option`／`Result`。

```powershell
dotnet run --project src/Sharpest.Cli -c Release -- build examples/zero-sized/Program.sp --profile release -o artifacts/zero-sized.exe
& artifacts/zero-sized.exe
```

正常退出码为0。布局与限制见 [RFC 0071](../../docs/rfcs/0071-zero-sized-values.md)，Rust 主对照见[零大小集合探针](../../benchmarks/zero-sized/README.md)。
