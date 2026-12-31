# 元组与声明式解构

`Program.sp` 演示具名／嵌套元组、逐元素转换、Copy 快照、拥有成员转交、泛型元组返回、声明式解构和丢弃，以及数组／可空元组。成功退出 0。

在仓库根目录构建编译器后运行：

```powershell
dotnet run --project src/Sharpest.Cli -c Release --no-build -- check examples/tuples/Program.sp
dotnet run --project src/Sharpest.Cli -c Release --no-build -- interpret examples/tuples/Program.sp
dotnet run --project src/Sharpest.Cli -c Release --no-build -- run examples/tuples/Program.sp --profile release
```

元组使用内嵌 struct 存储。Copy 取决于全部元素，包含 Leaf 等拥有资源时整体移动；元素名称不会引入对象头或堆包装。按值名称／数值转换保存源一次后逐项转换，拥有字段只转交一次。解构丢弃的资源在该声明结束时释放。

当前解构支持新局部声明、嵌套和丢弃。已有目标赋值 `(a,b)=(b,a)` 等见[赋值解构示例](../tuple-assignments/README.md)；foreach 元组声明解构见[遍历示例](../tuple-foreach/README.md)，元组 ==／!= 见[比较示例](../tuple-equality/README.md)，用户／Copy 记录及扩展 Deconstruct 见[解构示例](../deconstruction/README.md)，元组 Equals／GetHashCode 尚未开放；显式 in／ref／out 与容器的直接转换仍要求一致的元组类型及名称描述。完整范围、名称规则与迁移差异见 [RFC 0124](../../docs/rfcs/0124-tuples-and-declaration-deconstruction.md)。
