# 自动属性 setter

示例涵盖 class／struct 的 get/set、private setter、复合赋值、对象初始化器，以及只读数组视图最后使用后的属性替换。

```powershell
dotnet run --project src/Sharpest.Cli -c Release -- build examples/auto-property-setters/Program.sp --profile release -o artifacts/auto-property-setters.exe
./artifacts/auto-property-setters.exe
```

成功退出码为 0。属性以字段表示，覆盖拥有属性时释放旧值；读取拥有属性及其赋值结果仅提供深只读投影，属性不能作为 ref／in／out 位置。init、声明初值、静态／ref 属性与用户 setter 体仍待实现。完整契约见 [RFC 0098](../../docs/rfcs/0098-auto-property-setters.md)。
