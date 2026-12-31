# 字符串 switch

`Program.sp` 使用字符串成员常量、合并标签、逻辑模式和守卫解析命令。Decode 只读借用输入，调用后 command 仍可使用；成功返回0。

在仓库根目录构建编译器后运行：

```powershell
dotnet run --project src/Sharpest.Cli -c Release --no-build -- check examples/string-switch/Program.sp
dotnet run --project src/Sharpest.Cli -c Release --no-build -- interpret examples/string-switch/Program.sp
dotnet run --project src/Sharpest.Cli -c Release --no-build -- run examples/string-switch/Program.sp --profile release
```

字符串按完整 UTF-8 字节内容匹配，不做文化比较或规范化。选择值只求值一次，不隐式移动；守卫即使改写源字符串，后续分支仍针对初始内容。表达式支持常量、not／and／or、无捕获兜底及 when，必须穷尽；语句同样支持无捕获逻辑模式与 when，可合并标签并使用可选 default，沿用 break／continue／return 与作用域规则，见 [RFC 0112](../../docs/rfcs/0112-switch-label-patterns.md)。

字符串捕获、关系模式及null标签仍未开放；goto case/default见 [RFC 0111](../../docs/rfcs/0111-goto-case.md)；无捕获is判断见 [RFC 0110](../../docs/rfcs/0110-is-pattern-tests.md)。实现先以只读内容比较分类成整数再复用现有控制流，不复制输入文本或分配模式对象；当前分类使用线性比较链。详细契约见 [RFC 0109](../../docs/rfcs/0109-string-switches.md)。
