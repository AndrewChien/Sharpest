# Deconstruct 声明与赋值解构

`Program.sp` 演示 Copy 记录的合成解构、用户实例方法、struct 快照、嵌套元组、赋值解构的 Copy 结果、泛型扩展和拥有 out 输出／丢弃。成功退出 0。

在仓库根目录构建编译器后运行：

```powershell
dotnet run --project src/Sharpest.Cli -c Release --no-build -- check examples/deconstruction/Program.sp
dotnet run --project src/Sharpest.Cli -c Release --no-build -- interpret examples/deconstruction/Program.sp
dotnet run --project src/Sharpest.Cli -c Release --no-build -- build examples/deconstruction/Program.sp --profile release -o artifacts/deconstruction.exe
./artifacts/deconstruction.exe
```

struct 实例在值快照上解构，示例中 source.X 仍为 3。Copy 来源复制，拥有 struct 则移动并消费来源；class 方法仍可合法修改原对象。out 输出按原类型复制或转交，丢弃拥有值在解构语句结束时释放。

赋值解构先选定全部左侧位置，再求右侧及调用 Deconstruct，完成转换后依次写入。泛型扩展只从接收者推断类型参数，接口约束调用与接收者效果先检查开放模板。

Deconstruct 的 foreach 及混合输入／输出权限见[遍历示例](../deconstruction-foreach/README.md)。混合已有目标与新声明及for初始化见[混合解构示例](../mixed-deconstruction/README.md)。位置模式、完整重载排序和拥有记录合成解构尚未开放；this ref／out 扩展不参与此模式。完整契约见 [RFC 0128](../../docs/rfcs/0128-deconstruct-patterns.md)，内建元组遍历见[foreach 示例](../tuple-foreach/README.md)。
