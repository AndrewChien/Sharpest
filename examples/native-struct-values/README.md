# 结构体按值参数与返回

此库展示Windows x64上通过DllImport导入结构按值参数／返回，并将同样的Sharpest接口导出给Rust。Api.sp包含4 B的单float字段Tiny、自然填充的Header及32 B的嵌套Packet。Rust使用repr(C)与匹配固定宽度字段，char使用u16。

Tiny按整数载体传递／返回；Packet按调用方独立副本传递，并使用隐藏结果指针返回。Mix同时覆盖整数、浮点、结构、Span、ref及out；Snapshot检查按值快照与可写引用共用原始来源时的行为。浮点测试使用NaN载荷及负零，消费者只观察真实字段。

在仓库根执行，需可用的Windows x64链接工具和rustc：

~~~powershell
New-Item -ItemType Directory -Force artifacts/native-struct-values | Out-Null

rustc --edition=2021 --crate-type=cdylib -C opt-level=1 -C panic=abort examples/native-struct-values/math.rs -o artifacts/native-struct-values/value_math.dll

dotnet run --project src/Sharpest.Cli -- check examples/native-struct-values/NativeStructValues.spproj

dotnet run --project src/Sharpest.Cli -- build-library examples/native-struct-values/NativeStructValues.spproj --profile release -o artifacts/native-struct-values/values.dll

rustc --edition=2021 -C opt-level=1 -C panic=abort -L native=artifacts/native-struct-values examples/native-struct-values/consumer.rs -o artifacts/native-struct-values/consumer.exe

artifacts/native-struct-values/consumer.exe
~~~

消费者预期输出ok并退出0。测试直接复用这三份输入，再附加全部数值／枚举载体及多种大小的ABI探针；实际执行范围见[进度](../../docs/进度.md)，此处命令不表示每轮另跑完整示例。

普通Sharpest构建不要求Rust；此例的Rust DLL显式构建，不由编译器运行Cargo。值复制使用原生栈临时存储，解释器另用宿主临时布局转换和固定句柄；宿主转换成本不计作原生产物成本。外部实现须匹配真实ABI，不得保留临时地址，填充字节内容不作保证。声明／返回含char的导入须显式CharSet.Unicode。完整契约见[RFC 0327](../../docs/rfcs/0327-native-struct-values.md)。
