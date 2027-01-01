# 用户 init 访问器函数体

属性和现有单个 int 下标索引器支持 `init { ... }` 与 `init => expression;`。示例在构造函数中调用用户 init，再通过对象初始化器覆盖自动 init 属性和 readonly 拥有字段，同时检查 readonly struct 索引初始化的求值顺序。解释和原生运行均应退出 0。

~~~powershell
dotnet run --project src/Sharpest.Cli -c Release -- interpret examples/init-accessor-bodies/Program.sp

dotnet run --project src/Sharpest.Cli -c Release -- run examples/init-accessor-bodies/Program.sp --profile release -o artifacts/init-accessor-bodies.exe
~~~

写权限只在对象初始化器、本类型构造函数或 init 体的直接 this 目标上成立，不传给别名、普通方法或闭包。用户访问器调用前须补齐必需拥有字段；替换旧拥有值仍会释放资源。完整规则见 [RFC 0230](../../docs/rfcs/0230-init-accessor-bodies.md)。
