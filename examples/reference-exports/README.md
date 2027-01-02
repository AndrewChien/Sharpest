# 标量引用导出

Sharpest原生DLL通过in long只读借用输入，通过ref long直接更新累计值，再通过out long复制旧值。Rust消费者使用固定宽度整数及原始指针，另验证两条in可以共享同一个位置。输出为：

~~~text
17 10
34
~~~

在仓库根目录执行，需可用的Windows x64原生链接工具和rustc：

~~~powershell
dotnet run --project src/Sharpest.Cli -- check examples/reference-exports/ReferenceExports.spproj

dotnet run --project src/Sharpest.Cli -- build-library examples/reference-exports/ReferenceExports.spproj --profile release -o artifacts/reference-exports/reference_exports.dll

rustc --edition=2021 -C opt-level=1 -C panic=abort -L native=artifacts/reference-exports examples/reference-exports/consumer.rs -o artifacts/reference-exports/consumer.exe

artifacts/reference-exports/consumer.exe
~~~

DLL、导入库和消费者保存在忽略的artifacts目录，运行时DLL须与消费者在同一目录。普通Sharpest构建不依赖Rust；这里只用Rust验证外部调用。

in/ref须非空、8 B对齐、已初始化且在同步调用期间有效。total的字节范围须与input不重叠，两个只读输入可共享；没有复制输入或ref回写包装。previous使用独立内部槽，函数正常返回后才复制到外部输出；若主动让它覆盖total，最终存储将是旧total，返回值仍是新total。

完整类型范围、字节重叠检查、托管宿主固定责任及未开放形状见[RFC 0324](../../docs/rfcs/0324-native-reference-exports.md)，out协议见[RFC 0252](../../docs/rfcs/0252-numeric-copyout-exports.md)。此例用于接口正确性，不是性能基准。
