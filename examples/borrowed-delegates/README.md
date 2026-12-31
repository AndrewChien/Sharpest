# 委托借用返回

示例声明带 BorrowedFrom 来源契约的泛型视图委托和 ref 委托，分别转换泛型 static 方法组及无捕获 lambda，直接返回来源中的视图或地址。

在仓库根目录运行：

```powershell
dotnet run --project src/Sharpest.Cli -c Release -- run examples/borrowed-delegates/Program.sp --profile release
```

成功退出码为 0。委托只保存函数指针，不包装返回数据或分配环境。来源属性使用委托形参名称；编译器推断每个目标的实际来源，并检查其不超出声明。借用结果存活时保护全部声明来源，最后使用后恢复权限。局部／临时存储不能经回调逃逸。

借用结果需要用户委托的明确契约，Func 继续拒绝此类结果。其他属性、捕获、实例方法组及多播仍未开放。完整规则见 [RFC 0149](../../docs/rfcs/0149-delegate-borrowed-results.md)，生成代码与差异见 [Rust 对照](../../benchmarks/delegates/README.md)。
