# 用户属性的空值合并赋值

具有 getter、setter 的显式 T? 属性和现有 int 下标索引器支持 `??=`。getter 每次调用一次，仅空分支执行右侧和 setter。示例检查重复读取时跳过会触发 panic 的右侧、setter 修改参数后的 Copy 结果快照、下标／右侧顺序，以及拥有值的单次转交。解释和原生运行均应退出 0。

~~~powershell
dotnet run --project src/Sharpest.Cli -c Release -- interpret examples/property-coalescing/Program.sp

dotnet run --project src/Sharpest.Cli -c Release -- run examples/property-coalescing/Program.sp --profile release -o artifacts/property-coalescing.exe
~~~

拥有型属性的 `??=` 结果只能整体丢弃；需要继续使用资源时，通过类型自身提供的字段或方法取出。任意用户 setter 不保证保存传入值，不能借此假定存在 backing field。接收者仍须是稳定可写位置，右侧不能使它失效。完整规则见 [RFC 0229](../../docs/rfcs/0229-property-coalescing-assignment.md)。
