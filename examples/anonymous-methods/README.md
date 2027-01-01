# 无捕获匿名方法

匿名方法沿用C#的`delegate (...) { ... }`写法，与lambda复用委托绑定、泛型推断和单个函数指针表示。例如`var read = delegate(int item) { return item; };`可以直接推断自然Func类型。

在仓库根目录运行：

```powershell
dotnet run --project src/Sharpest.Cli -c Release -- interpret examples/anonymous-methods/Program.sp
dotnet run --project src/Sharpest.Cli -c Release -- run examples/anonymous-methods/Program.sp --profile release -o artifacts/anonymous-methods.exe
```

成功时解释结果与原生退出码均为0。示例组合泛型Keep、ref输入、out拥有对象初始化、局部const及省略参数列表的static匿名方法。拥有对象传入最后的回调后沿现有规则释放，省略参数名称不取消参数传递和清理。

省略整个参数列表的`delegate { ... }`需要明确委托目标，且目标不能带out参数；显式空列表`delegate() { ... }`只匹配零参数目标。普通变量、参数及this捕获、async、匿名方法可选参数和params仍未开放。规则见 [RFC 0200](../../docs/rfcs/0200-anonymous-methods.md)。
