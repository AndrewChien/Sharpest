# 元组相等与不等比较

`Program.sp` 演示按位置忽略名称比较、数值提升、嵌套、先完成两侧求值、Copy 快照、可空元组和拥有字符串借用。成功退出 0。

在根目录构建编译器后运行：

```powershell
dotnet run --project src/Sharpest.Cli -c Release --no-build -- check examples/tuple-equality/Program.sp
dotnet run --project src/Sharpest.Cli -c Release --no-build -- interpret examples/tuple-equality/Program.sp
dotnet run --project src/Sharpest.Cli -c Release --no-build -- build examples/tuple-equality/Program.sp --profile release -o artifacts/tuple-equality.exe
./artifacts/tuple-equality.exe
```

两侧全部操作数先求值，随后才逐项短路比较；第一项不相等也不跳过后面的操作数调用。Copy 输入保存独立值，拥有元组或字面量叶只读借用，比较后仍可使用来源。可空元组仅在均有值时读取负载。

元素须有已经支持的相等运算，一般 struct、唯一 class、集合与不透明泛型参数不自动可比较。元组 Equals／GetHashCode、用户运算符及关系运算尚未开放。完整契约及所有权差异见 [RFC 0127](../../docs/rfcs/0127-tuple-equality.md)。
