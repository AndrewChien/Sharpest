# 条件访问

`Program.sp` 演示空分支跳过实参、嵌套 `?.`、`?[]` 从末尾索引、可写视图链、Copy struct 快照以及方法返回独立拥有值。成功退出 0。

在仓库根目录构建编译器后运行：

```powershell
dotnet run --project src/Sharpest.Cli -c Release --no-build -- check examples/conditional-access/Program.sp
dotnet run --project src/Sharpest.Cli -c Release --no-build -- interpret examples/conditional-access/Program.sp
dotnet run --project src/Sharpest.Cli -c Release --no-build -- run examples/conditional-access/Program.sp --profile release
```

Copy 可空负载先复制快照，例中的 Bump 不修改原 Counter?。拥有负载则借用原位置，所以 Add 会更新 Node；拥有 struct? 的可写方法同样修改原负载，与 C# 的值复制行为存在差异。in、只读属性和只读元素继续限制修改。

方法返回的新拥有值可以形成独立可空结果。已有拥有字段／元素不能隐式复制或移出，条件访问也不能直接返回可空借用视图。结果类型、作用域与尚未开放的条件赋值见 [RFC 0121](../../docs/rfcs/0121-conditional-access.md)。
