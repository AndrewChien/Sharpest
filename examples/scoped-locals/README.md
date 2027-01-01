# scoped 局部变量

`Program.sp` 展示 scoped 引用局部、for 初始化、泛型只读引用、stackalloc 视图、scoped var 和只读借用聚合。引用绑定原位置，Copy 内容可以按值返回；限定后的借用不能经返回或返回聚合逃逸。

```powershell
dotnet run --project src/Sharpest.Cli -- interpret examples/scoped-locals/Program.sp
```

成功时打印 0，命令退出码为 0。使用 `run examples/scoped-locals/Program.sp --profile release` 可生成并执行原生程序。

scoped 是编译期约束，不增加运行时分配。按值仅支持已有视图和只读借用聚合；ref 重新绑定和完整 C# 引用安全上下文仍未开放。契约见 [RFC 0259](../../docs/rfcs/0259-scoped-locals.md)。
