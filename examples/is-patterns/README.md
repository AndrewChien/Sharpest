# is 模式判断

`Program.sp` 沿用 C# 的 is 常量／关系／逻辑模式识别命令和数字，成功退出0。字符串匹配只读借用，所以 command 在判断后仍可转交给 selected。

在仓库根目录构建编译器后运行：

```powershell
dotnet run --project src/Sharpest.Cli -c Release --no-build -- check examples/is-patterns/Program.sp
dotnet run --project src/Sharpest.Cli -c Release --no-build -- interpret examples/is-patterns/Program.sp
dotnet run --project src/Sharpest.Cli -c Release --no-build -- run examples/is-patterns/Program.sp --profile release
```

支持 int／byte／char／bool／枚举与非空string的无捕获判断；int／byte／char支持关系模式。传统 `is 类型` 对当前支持的静态类型判断相同与否，不装箱；输入仍求值一次。字符串按UTF-8字节内容比较，不复制文本。Copy标量捕获见[捕获示例](../is-captures/README.md)与 [RFC 0113](../../docs/rfcs/0113-scalar-is-captures.md)。字符串拥有捕获、引用类型测试、枚举关系模式和字符串null模式尚未开放，可空值的负载模式与Copy捕获见 [RFC 0114](../../docs/rfcs/0114-nullable-is-patterns.md)。

详细契约见 [RFC 0110](../../docs/rfcs/0110-is-pattern-tests.md)。
