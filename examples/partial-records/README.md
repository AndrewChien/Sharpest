# 跨文件 partial 只读位置记录

Packet.Data.sp 提供文件内 Code 别名、位置参数和 unmanaged 约束；Packet.Methods.sp 在另一部分声明 readonly，并提供读取及 Copy 更新。合并后的 Packet<int> 为一个 8 B 只读记录，解释结果与原生退出码均应为 0。

~~~powershell
dotnet run --project src/Sharpest.Cli -c Release -- interpret examples/partial-records/Packet.Data.sp examples/partial-records/Packet.Methods.sp examples/partial-records/Program.sp

dotnet run --project src/Sharpest.Cli -c Release -- run examples/partial-records/Packet.Data.sp examples/partial-records/Packet.Methods.sp examples/partial-records/Program.sp --profile release -o artifacts/partial-records.exe
~~~

三个 .sp 文件须显式加入同一次编译，也可交换输入顺序。一个完整记录最多有一个位置参数列表；属性次序由该列表决定，Code 别名仅在数据文件生效。位置属性保持原有记录语义，WithKind 创建更新后的 Copy 值，原值不变。

partial 本身不增加分配或运行时分派。泛型、接口、默认值、所有权及拒绝边界见 [RFC 0213](../../docs/rfcs/0213-partial-records.md)。
