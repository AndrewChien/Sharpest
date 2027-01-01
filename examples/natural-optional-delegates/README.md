# 自然委托的可选参数

局部var可直接接收带默认参数的无捕获lambda或静态方法组，例如`var read = (int item = 7) => item;`，随后使用`read()`省略该实参。泛型自然函数实参也支持；同签名且具有相同默认值的lambda／方法组共享合成类型，默认值不同则不能直接赋值。

在仓库根目录运行：

```powershell
dotnet run --project src/Sharpest.Cli -c Release -- interpret examples/natural-optional-delegates/Program.sp
dotnet run --project src/Sharpest.Cli -c Release -- run examples/natural-optional-delegates/Program.sp --profile release -o artifacts/natural-optional-delegates.exe
```

成功时解释结果与原生退出码均为0。示例覆盖ref必需参数与可选参数组合、具名调用、泛型default(T)方法组及out拥有对象初始化。省略值在调用处展开，仍使用单个Copy函数指针，不产生默认参数包装对象。匿名Invoke的单个形参名为arg，多个依次arg1／arg2等。

显式委托目标使用目标自己的默认值；Func／Action本身没有可选参数。params、自然引用／借用返回及捕获仍未开放。规则见 [RFC 0199](../../docs/rfcs/0199-natural-optional-delegates.md)。
