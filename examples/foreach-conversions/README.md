# foreach值转换示例

同一个int数组按long、byte和用户定义Meters三种类型遍历，依次输出515、3、515。普通foreach的显式变量类型不再要求与元素完全相同：每轮先按真实元素类型读取，再按已有显式转换规则初始化用户变量。byte转换放在unchecked块中，257和258分别转为1和2；Meters复用普通用户转换调用。

从仓库根目录执行（编译器已按[使用指南](../../docs/使用指南.md#环境与构建)构建）：

~~~powershell
dotnet src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll check examples/foreach-conversions/ForEachConversions.spproj
dotnet src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll interpret examples/foreach-conversions/ForEachConversions.spproj
dotnet src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll run examples/foreach-conversions/ForEachConversions.spproj --profile release
~~~

程序正常退出0；interpret另打印入口结果0。var继续保留原元素类型，ref／ref readonly头部仍须精确匹配。转换不会修改原数组，转换后的迭代绑定本身仍不可赋值；拥有元素不能因用户转换而被隐式复制或从借用来源消费。checked失败及可空解包失败沿既有panic契约处理。

契约、泛型选择保持及借用结果寿命见[RFC 0313](../../docs/rfcs/0313-foreach-value-conversions.md)。本例没有运行性能、RSS或相对GC速度达标声明。
