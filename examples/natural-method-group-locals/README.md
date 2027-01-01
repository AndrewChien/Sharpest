# 静态方法组局部变量的自然委托类型

局部var可直接从完整静态方法签名确定现有Func／Action，例如`var read = Seven;`和`var identity = Same<int>;`。支持普通／限定static方法、局部静态函数和已有泛型及static abstract约束路径；委托仍是单个Copy函数指针，拥有结果继续确定性释放。

在仓库根目录运行：

```powershell
dotnet run --project src/Sharpest.Cli -c Release -- interpret examples/natural-method-group-locals/Program.sp
dotnet run --project src/Sharpest.Cli -c Release -- run examples/natural-method-group-locals/Program.sp --profile dev -o artifacts/natural-method-group-locals-dev.exe
dotnet run --project src/Sharpest.Cli -c Release -- run examples/natural-method-group-locals/Program.sp --profile release -o artifacts/natural-method-group-locals.exe
```

成功时解释结果与原生退出码均为0。没有显式类型实参的泛型方法不能凭空确定类型；不一致重载或引用／借用返回仍需显式用户委托；自然可选签名见 [RFC 0199](../../docs/rfcs/0199-natural-optional-delegates.md)；in／ref／out输入的自然合成委托见 [RFC 0198](../../docs/rfcs/0198-natural-reference-delegates.md)。完整规则见 [RFC 0196](../../docs/rfcs/0196-natural-method-group-locals.md)。
