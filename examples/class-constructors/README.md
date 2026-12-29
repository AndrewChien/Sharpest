# 唯一 class 显式构造

演示可选参数、具名实参、泛型、readonly 拥有字段以及构造完成后由对象初始化器覆盖旧资源。成功退出码为 0。

```powershell
dotnet run --project src/Sharpest.Cli -c Release -- build examples/class-constructors/Program.sp --profile release -o artifacts/class-constructors.exe
./artifacts/class-constructors.exe
```

构造中的必需拥有字段必须在每条正常返回路径初始化；class 的全可选参数构造会在 `new C()` 时执行。详细规则见 [RFC 0096](../../docs/rfcs/0096-class-constructors.md)。
