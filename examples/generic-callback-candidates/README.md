# 泛型回调的已知输入过滤

Pick有两个不同lambda输入上下文的泛型重载，普通整数实参先排除bool目标，再绑定一次剩余的int回调并推断U。具名实参保持同样规则。FromTuple从已绑定的整数叶排除bool元组目标，同时保留常量7到byte的合法转换；WithFactory根据Read的已知完整签名排除Func<bool>目标。

最后一个调用推断出唯一拥有的Leaf。候选探测不执行用户转换或重复普通实参，不请求未选方法体，所选lambda继续按所有权规则转交和释放。

在仓库根目录运行：

```powershell
dotnet run --project src/Sharpest.Cli -c Release -- interpret examples/generic-callback-candidates/Program.sp
dotnet run --project src/Sharpest.Cli -c Release -- run examples/generic-callback-candidates/Program.sp --profile dev -o artifacts/generic-callback-candidates-dev.exe
dotnet run --project src/Sharpest.Cli -c Release -- run examples/generic-callback-candidates/Program.sp --profile release -o artifacts/generic-callback-candidates.exe
```

成功时解释结果与原生退出码均为0。过滤只排除已经证明不适用的候选；未知类型和依赖未定参数的接口约束保留到后续检查。多个仍适用的候选若提供不同lambda输入上下文，完整体推断仍未开放。规则见 [RFC 0192](../../docs/rfcs/0192-lambda-generic-inference.md#已知输入过滤)。
