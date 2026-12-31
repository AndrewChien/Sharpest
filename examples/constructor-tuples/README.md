# 构造函数的元组字面量实参

Pair 根据元组元素的 int／bool 类型选择构造，Mark 记录元素从左到右各求值一次。Mapped 由第二个元素排除不匹配构造，再将 lambda 绑定为回调，通过具名元素调用。Owned 展示嵌套元组中的上下文 new 和拥有字段移动。

在仓库根目录运行：

```powershell
dotnet run --project src/Sharpest.Cli -c Release -- run examples/constructor-tuples/Program.sp --profile release
```

成功退出码为 0。元组本身以内嵌聚合表示；Owned 的 Leaf 是示例的一个拥有对象。不能复用已经移出的拥有叶。

不同目标之间的一般 lambda 返回体、方法组、集合及上下文 new 推断仍有边界；无法唯一确定构造时报 SHP3060。规则见 [RFC 0156](../../docs/rfcs/0156-constructor-tuple-arguments.md)，既有转换及泛型选择保持见 [RFC 0155](../../docs/rfcs/0155-constructor-overload-conversions.md)。
