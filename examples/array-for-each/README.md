# 数组按序回调遍历

演示 Array.ForEach 的静态方法组、Copy 参数、只读泛型包装、非空委托元素，以及 action: 在 array: 之前的源码求值顺序。

在仓库根目录运行：

~~~powershell
dotnet run --project src/Sharpest.Cli -- interpret examples/array-for-each/Program.sp
~~~

成功输出0。遍历共享借用来源，按下标递增逐项调用 Action<T>，不消费数组或分配遍历缓冲区；回调自身可以分配资源。元素须为非借用 Copy，不要求默认值。空数组仍执行实参表达式但不回调，正常返回后可修改或移动来源。完整契约见 [RFC 0285](../../docs/rfcs/0285-array-for-each.md)。
