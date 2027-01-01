# lambda 泛型推断

Create 从 () => 7 推断 T 为 int；Map 先从普通实参确定输入类型，再从回调结果确定输出类型。Compose 的转换回调写在工厂前面，仍可在工厂提供 T 后完成 U 的推断。Apply 展示显式形参类型，显式 int 返回签名也能补足类型参数。

自然元组可成为 Create 的结果；First 的同一 T 同时接收 byte 和 int 下界，合并为 int，随后 Use 选择 int 重载。用户泛型委托 Make 返回唯一拥有的 Leaf，仍使用函数指针且不产生委托包装分配。

在仓库根目录运行：

```powershell
dotnet run --project src/Sharpest.Cli -c Release -- interpret examples/lambda-generic-inference/Program.sp
dotnet run --project src/Sharpest.Cli -c Release -- run examples/lambda-generic-inference/Program.sp --profile dev -o artifacts/lambda-generic-inference-dev.exe
dotnet run --project src/Sharpest.Cli -c Release -- run examples/lambda-generic-inference/Program.sp --profile release -o artifacts/lambda-generic-inference.exe
```

成功时解释结果与原生退出码均为0。没有类型来源的回调依赖环仍需显式类型；不同输入上下文不反复编译函数体。直接 lambda 与元组元素可贡献新增推断，条件／switch 内部 lambda 的泛型反推、自然函数类型和捕获尚未开放。规则见 [RFC 0192](../../docs/rfcs/0192-lambda-generic-inference.md)。
