# 显式顺序布局结构导出

此例将显式标注StructLayout(LayoutKind.Sequential)的结构通过in/ref/out及Span导出给Rust。Packet含Header、double、long及char字段；Header含byte、ushort底层枚举和uint。对应Rust使用#[repr(C)]，枚举以u16、char以u16码元绑定。

Rust消费者核对字段偏移、总大小与对齐：Header为8 B／align 4，Packet为32 B／align 8，Reading／Stamp／Unit偏移为8／16／24。调用覆盖结构引用替换、数组中间范围复制、只读结构及字段共享、out覆盖ref后的复制顺序，以及2 B／6 B小结构输出。成功打印ok。

在仓库根目录执行，需可用的Windows x64链接工具和rustc：

~~~powershell
dotnet run --project src/Sharpest.Cli -- check examples/native-structs/NativeStructs.spproj

dotnet run --project src/Sharpest.Cli -- build-library examples/native-structs/NativeStructs.spproj --profile release -o artifacts/native-structs/native_structs.dll

rustc --edition=2021 -C opt-level=1 -C panic=abort -L native=artifacts/native-structs examples/native-structs/consumer.rs -o artifacts/native-structs/consumer.exe

artifacts/native-structs/consumer.exe
~~~

DLL、导入库及消费者存于忽略的artifacts目录，运行时DLL与消费者在同一目录。普通Sharpest构建不依赖Rust；测试直接复用本目录的Api.sp和consumer.rs，避免另维护一份功能示例。

in/ref进入时必须已初始化全部字段并保持地址有效，对齐使用实际结构对齐；ref与其他活跃输入范围不能重叠，只读输入可共享。out使用独立槽，正常返回后才顺序复制，可覆盖原本可写的输入。填充字节内容不作保证，消费者只观察真实字段。此例的非法模式参数供短进程测试使用，描述符违规以panic 70结束进程。

完整字段范围、partial规则、同步借用及未开放ABI见[RFC 0325](../../docs/rfcs/0325-sequential-native-struct-exports.md)。结构引用／视图导入另见[native-struct-imports](../native-struct-imports/README.md)；结构按值参数／返回另见[native-struct-values](../native-struct-values/README.md)，Pack／Size／Explicit及隐藏布局尚未开放。本例用于功能验证，不是性能或内存基准。
