# 内建无符号右移

示例展示 int 的 >>>／>>>=、与算术右移 >> 的差别、低 5 位计数屏蔽、byte／char? 更新、checked 上下文、空左侧仍执行右侧副作用，以及通过接口隐式转换绑定的泛型内建移位。

在仓库根目录运行：

```powershell
dotnet run --project src/Sharpest.Cli -c Release -- run examples/unsigned-right-shift/Program.sp --profile release -o artifacts/unsigned-right-shift.exe
```

成功退出码为0。>>> 高位补零，结果仍为 int；-1 >>> 32 因计数被屏蔽为0，结果仍为-1。byte／char 先提升为 int，复合赋值再写回原类型，因此窄类型也可使用 int 计数变量。空值更新保留 null，但不会跳过 Count 的调用。

详细语义、泛型目标保持及实现边界见 [RFC 0182](../../docs/rfcs/0182-unsigned-right-shift.md)。用户自定义 >>> 继续按自身声明执行，不强制使用内建移位语义。
