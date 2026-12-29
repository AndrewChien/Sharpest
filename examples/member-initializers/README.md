# 实例成员声明初值

`Program.sp` 演示 class 自动属性、拥有数组与嵌套对象的声明初值，以及 readonly struct 的显式无参构造。对象初始化器可以覆盖可写属性；struct 的 default 保持零值，不运行声明初值。

```powershell
dotnet run --project src/Sharpest.Cli -c Release -- build examples/member-initializers/Program.sp --profile release -o artifacts/member-initializers.exe
./artifacts/member-initializers.exe
```

成功时退出码为 0。语义与范围见 [RFC 0100](../../docs/rfcs/0100-member-initializers.md)。
