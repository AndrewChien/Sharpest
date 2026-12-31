# 锯齿拥有数组

示例从 List 逐项拥有两行，再消费为 int[][]，借用第一行，最后替换第二行并取得旧行。每行可有不同长度，外层保存连续的拥有句柄；所有缓冲区在正常退出时确定性释放。

在仓库根目录运行：

```powershell
dotnet run --project src/Sharpest.Cli -c Release -- run examples/jagged-arrays/Program.sp --profile release
```

成功退出码为0。行视图最后使用后才能修改外层；示例先把读取结果保存为整数，再替换行。数组没有默认 null 行，`new int[2][]` 需要改成完整初始化，或通过 List 逐项添加后调用 IntoArray。

语义、布局和限制见 [RFC 0152](../../docs/rfcs/0152-jagged-owned-arrays.md)。
