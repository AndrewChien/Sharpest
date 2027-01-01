# 对象初始化器中的用户 setter

对象初始化器可以按源码顺序混合字段、自动属性和用户 setter，也可使用现有单个 int 下标索引器的 `[index] = value`。示例先补齐 `Box.Storage`，再由用户 setter 接收新拥有值并替换旧值，最后写入自动 init 属性；索引初始化器检查下标与右侧的求值顺序。解释和原生运行均应退出 0。

~~~powershell
dotnet run --project src/Sharpest.Cli -c Release -- interpret examples/property-initializers/Program.sp

dotnet run --project src/Sharpest.Cli -c Release -- run examples/property-initializers/Program.sp --profile release -o artifacts/property-initializers.exe
~~~

第一次用户 setter 调用前，对象必须已具有全部必需拥有字段。可以通过构造函数、声明初值或前面的字段初始化项完成；不能假定任意 setter 会填充尚未初始化的字段。拥有参数只移动一次，setter 结果不在初始化器中继续使用。完整规则见 [RFC 0228](../../docs/rfcs/0228-property-object-initializers.md)。
