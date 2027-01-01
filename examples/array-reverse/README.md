# 数组原地反转

示例使用 System.Array.Reverse 的完整／范围重载、类型别名、具名参数重排和无约束泛型，反转标量与拥有元素数组。调用只借用数组，返回后仍可继续读取或修改；原位交换不克隆或释放元素，也不分配新缓冲区。

从仓库根目录执行：

```powershell
dotnet run --project src/Sharpest.Cli -- interpret examples/array-reverse/Program.sp
```

成功输出 0。范围数量参数名为 length，支持末端零长窗口；越界沿现有致命 panic。只读来源及活跃重叠借用仍拒绝，即使窗口长度为0。

当前 Array.Reverse 仅开放直接调用，暂不支持方法组转换；详细契约见 [RFC 0274](../../docs/rfcs/0274-array-reverse.md)。
