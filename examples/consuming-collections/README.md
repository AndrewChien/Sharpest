# 集合的显式消费来源

示例通过IntoIter将已有拥有Item元素送入List构造、AddRange、InsertRange及数组集合展开，最终结果为1、7、2、3。依次输出4、1、7、2、3，正常退出0。

从仓库根目录执行（编译器已按[使用指南](../../docs/使用指南.md#环境与构建)构建）：

~~~powershell
dotnet src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll check examples/consuming-collections/ConsumingCollections.spproj

dotnet src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll interpret examples/consuming-collections/ConsumingCollections.spproj

dotnet src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll run examples/consuming-collections/ConsumingCollections.spproj --profile release
~~~

interpret另打印入口结果0。input、source和values分别在显式转交后不可再使用；拥有元素移动到后继集合，来源缓冲区耗尽后释放，最终结果负责释放这些元素。直接传普通数组／List仍采用原连续Copy复制规则。

消费入口读取内建迭代器的精确剩余长度，转交前按原增长策略预留目标容量，避免该来源逐项增长；集合表达式仍保持原精确结果容量及必要缩容。没有公开迭代器Length或隐式克隆。语义、借用与成本见[RFC 0318](../../docs/rfcs/0318-consuming-collection-sources.md)。
