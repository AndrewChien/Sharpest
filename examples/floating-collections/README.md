# floating-collections

通过浮点视图搜索、序列相等和 List 按值删除，演示默认浮点值相等：NaN 可以匹配 NaN，正负零匹配相等。普通浮点 == 运算符仍遵循其原有语义。

从仓库根目录运行：

~~~powershell
dotnet run --project src/Sharpest.Cli -- interpret examples/floating-collections/Program.sp
dotnet run --project src/Sharpest.Cli -- run examples/floating-collections/Program.sp --profile release
~~~

成功时退出 0。解释命令打印返回值，原生程序通过退出码报告结果。

搜索只访问视图或 List 有效前缀；Remove 只删除首匹配项并保持顺序和容量。查询不增加拥有分配，删除复用已有缓冲区。该示例检查当前 Windows x64 功能，不构成 Rust 性能／内存对照。

接口、权限与边界见 [RFC 0247](../../docs/rfcs/0247-floating-collections.md)，浮点基础见 [RFC 0245](../../docs/rfcs/0245-floating-point.md)。
