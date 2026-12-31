# foreach 的 Deconstruct 解构

`Program.sp` 演示 Copy 记录实现接口、泛型 foreach、元组与方法解构混合，以及显式消费拥有 struct。成功退出 0。

在仓库根目录构建编译器后运行：

```powershell
dotnet run --project src/Sharpest.Cli -c Release --no-build -- check examples/deconstruction-foreach/Program.sp
dotnet run --project src/Sharpest.Cli -c Release --no-build -- interpret examples/deconstruction-foreach/Program.sp
dotnet run --project src/Sharpest.Cli -c Release --no-build -- build examples/deconstruction-foreach/Program.sp --profile release -o artifacts/deconstruction-foreach.exe
./artifacts/deconstruction-foreach.exe
```

普通遍历保留来源。示例的 original 是原元组字段的只读借用，fresh 是 Factory 新建并通过 out 交出的拥有值，可以传给 Take 消费；丢弃输出在进入循环体前释放。Factory 的方法声明 ReadOnlyReceiver，因此可通过普通遍历的只读来源调用。

Owner 的解构需要移动拥有 struct，示例用 IntoIter 显式转交元素。全部循环绑定的位置只读；continue、break、return 及正常退出沿用现有资源清理。

await／ref 解构、已有目标头部、自定义枚举器与拥有记录合成解构仍未开放。完整权限及寿命契约见 [RFC 0129](../../docs/rfcs/0129-deconstruct-foreach.md)，元组遍历见[原示例](../tuple-foreach/README.md)，独立语句解构见[Deconstruct 示例](../deconstruction/README.md)。
