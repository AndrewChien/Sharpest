# 跨文件 partial 类型

Packet.Fields.sp 声明泛型字段、文件内别名及 unmanaged 约束，Packet.Methods.sp 为同一类型提供构造和方法。Program.sp 使用完整类型并检查布局，解释结果与原生退出码均应为 0。

~~~powershell
dotnet run --project src/Sharpest.Cli -c Release -- interpret examples/partial-types/Packet.Fields.sp examples/partial-types/Packet.Methods.sp examples/partial-types/Program.sp

dotnet run --project src/Sharpest.Cli -c Release -- run examples/partial-types/Packet.Fields.sp examples/partial-types/Packet.Methods.sp examples/partial-types/Program.sp --profile release -o artifacts/partial-types.exe
~~~

三个 .sp 文件须显式加入同一次编译；编译器不按 partial 名称自动搜寻文件。两个 Packet 部分共享类型参数、字段和约束，Code 别名仅在字段文件中生效。

Packet<int> 是一个 8 B 的 Copy 结构体。partial 本身不增加分配或运行时分派。需要稳定字段布局或初值顺序时，将相关字段保留在同一部分；跨部分顺序遵守当前输入顺序。完整规则及限制见 [RFC 0212](../../docs/rfcs/0212-partial-types.md)。
