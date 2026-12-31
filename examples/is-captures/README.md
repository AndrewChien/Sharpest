# 标量 is 捕获

`Program.sp` 演示 Copy 标量捕获、否定模式的失败边赋值、短路循环条件、条件 ref 和构造函数表达式体。两个临时字符串条件分别进入成功与失败出口，沿完整表达式清理；示例成功退出 0。

在仓库根目录构建编译器后运行：

```powershell
dotnet run --project src/Sharpest.Cli -c Release --no-build -- check examples/is-captures/Program.sp
dotnet run --project src/Sharpest.Cli -c Release --no-build -- interpret examples/is-captures/Program.sp
dotnet run --project src/Sharpest.Cli -c Release --no-build -- run examples/is-captures/Program.sp --profile release
```

捕获读取一次输入的快照。可能失败的模式仅在对应成功路径上初始化变量；否定交换条件边，短路表达式只执行实际选中的部分。把结果存入 bool 后再判断，不会自动恢复捕获的确定赋值证明。

字符串与其他拥有类型、可空负载及完整嵌套逻辑捕获仍未开放。详细范围与资源／借用约束见 [RFC 0113](../../docs/rfcs/0113-scalar-is-captures.md)。
