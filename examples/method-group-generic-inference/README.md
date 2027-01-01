# 方法组泛型输出推断

Create(Seven)从Seven的返回类型推断T；Map(Identity, 7)先确定输入为int，再从Identity<int>的投影结果确定输出类型。Compose展示方法组与lambda组成依赖链，回调可以写在提供输入类型的工厂前面。

Read同时有返回bool的非泛型重载和泛型恒等重载。Map(Read, 7)先按已知int输入选择非泛型Read，推断结果为bool，再选择Use(bool)。拥有返回的Create(Make)仍只转交唯一Leaf，函数指针不产生委托包装分配。

在仓库根目录运行：

```powershell
dotnet run --project src/Sharpest.Cli -c Release -- interpret examples/method-group-generic-inference/Program.sp
dotnet run --project src/Sharpest.Cli -c Release -- run examples/method-group-generic-inference/Program.sp --profile dev -o artifacts/method-group-generic-inference-dev.exe
dotnet run --project src/Sharpest.Cli -c Release -- run examples/method-group-generic-inference/Program.sp --profile release -o artifacts/method-group-generic-inference.exe
```

成功时解释结果与原生退出码均为0。方法组自己的类型参数仍从目标输入或显式实参推断，最终委托转换仍检查精确签名及返回模式。输入未知、没有唯一匹配或只有方法返回位置提供自身泛型依据时，仍须补充类型信息。规则见 [RFC 0193](../../docs/rfcs/0193-method-group-output-inference.md)。
