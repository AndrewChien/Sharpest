# 委托可选参数

示例在泛型 Choose<T> 委托上声明默认值，将没有默认值的泛型 static 方法转换为委托，并通过具名实参跳过 fallback。Window 展示可选参数与借用来源契约组合。

在仓库根目录运行：

```powershell
dotnet run --project src/Sharpest.Cli -c Release -- run examples/delegate-optionals/Program.sp --profile release
```

成功退出码为0。省略实参在调用处展开，使用委托声明的默认值；目标仍须有完整签名。委托保持单个函数指针，不为默认参数分配包装或保存运行时参数表。借用结果继续检查来源和存活期。

完整契约见 [RFC 0150](../../docs/rfcs/0150-delegate-optional-arguments.md)，[Rust 对照](../../benchmarks/delegates/README.md)保留真正的间接调用。
