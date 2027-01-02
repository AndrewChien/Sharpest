# RFC 0330：同步文件字节读写

状态：原型。落实根设计第2.3、8.4及9.1节的首批文件能力，服务命令行工具、文件解析和二进制处理。当前目标为Windows x64，使用普通Sharpest源码和已有原生导入实现，不依赖CLR文件流或托管封送。

## 公开接口与迁移

~~~csharp
namespace System.IO
{
    public static class File
    {
        public static byte[] ReadAllBytes(in string path);
        public static void WriteAllBytes(in string path, ReadOnlySpan<byte> bytes);
        public static bool TryReadAllBytes(in string path, out byte[] bytes);
        public static bool TryWriteAllBytes(in string path, ReadOnlySpan<byte> bytes);
    }
}
~~~

常见调用保持`File.ReadAllBytes(path)`及`File.WriteAllBytes(path, bytes)`拼写。路径使用现有in string共享借用；写入接受只读byte视图以及已有数组、Span和切片转换，不消费路径或输入数组。读取返回独立拥有型byte[]，由普通所有权规则释放。支持普通／全局／静态导入、命名空间／类型别名、方法组和具名参数；源码System.IO.File类型或同名命名空间可以遮蔽门面。

两个Try入口是Sharpest明确提供的扩展，不是.NET File已有同名方法的兼容声明。它们承载预期文件错误，不需要异常或Result强制解包。没有单独的拥有数组WriteAllBytes重载，已有隐式只读视图转换保持输入所有权；不伪造完整BCL签名及异常契约。

## 读写行为

只处理同步磁盘文件。ReadAllBytes以只读权限打开现有文件，允许其他读取；查询初始非负长度，最大为2147483647字节，按该长度构造结果，重复ReadFile直到完整读取。提前EOF或系统失败为操作失败，不返回部分成功。零长度文件返回空数组。文件增长时只读取初始长度；不承诺并发修改下的事务快照。

WriteAllBytes以写权限创建或截断文件，允许其他读取；重复WriteFile直到所选视图完整写出。空输入仍创建／截断为零长度。结果字节不附加BOM、换行或终止符，窗口外的输入字节不进入文件。系统报告成功但零进展按失败处理，避免无限循环。

TryReadAllBytes失败返回false，并将out完整初始化为空数组；不会暴露部分读取缓冲区，原out拥有值沿既有规则清理。TryWriteAllBytes失败返回false，不消费或修改输入；**不承诺文件回滚**，已创建、截断或写入的内容可能保留。两个Try方法均可能因OOM等既有致命条件panic，不是可恢复分配接口。当前只返回成功状态，不提供系统错误码／SetLastError捕获。

ReadAllBytes／WriteAllBytes调用相应Try入口，失败进入既有致命panic：解释器抛SharpestPanicException，原生进程退出70。它们不生成.NET可捕获异常。业务需要处理缺失文件、权限或共享失败时应使用Try入口。普通语句的参数仍先按源码顺序求值，Try失败不撤销实参副作用。

## 路径与资源

路径是现有严格UTF-8字符串，内部使用MultiByteToWideChar严格转换为临时UTF-16数组，显式保留结尾NUL，再以[RFC 0329](0329-native-pointer-buffers.md)的只传地址只读Span调用CreateFileW。空路径及内嵌NUL在打开前失败；中文、非BMP和空格不经ANSI转换。相对路径、长路径策略及文件名规则交由Windows处理，不自行规范化或创建父目录。

转换出的路径缓冲区在打开助手返回时释放，不与整个文件结果保持相同存活期。非空读取结果按已查询长度一次构造，不使用List增长或第二份文件副本；写入直接借用调用者范围。路径转换仍有实际堆成本，不能把整项文件操作称为零分配。

有效文件句柄由门面内部独占，任何检查到的正常成功／失败路径均在返回前恰尝试一次CloseHandle；关闭失败也返回false。失败结果缓冲区沿普通作用域清理。句柄不暴露给调用者，不为其新增class包装分配、GC或RC。致命panic不提供栈展开；尤其OOM不承诺执行尚未到达的关闭代码，原生进程终止后的句柄由OS回收。文件关闭不等于持久化事务，不额外调用FlushFileBuffers或承诺掉电落盘。

## 实现与边界

Runtime/File.sp通过普通函数、out、循环、数组和Span实现。只有可信资源中私有Check(bool invalid)的语法节点绑定到已有PanicIfTrue效果；同名源码类型、方法及伪造运行时文件路径不能取得该内置体。没有新增HIR／LIR指令或第二套所有权分析。未知File成员不转发CLR；调用这四个门面方法不要求应用代码声明unsafe。

实际导入为CreateFileW、GetFileType、GetFileSizeEx、ReadFile、WriteFile、CloseHandle及MultiByteToWideChar，沿已有IAT链接。ReadFile／WriteFile和字符转换正好复用默认Span指针／长度ABI；CreateFileW的UTF-16路径显式只传地址。解释器通过同一原生导入调用真实Win32，借用缓冲区的复制／固定成本仍只属于宿主，不以System.IO.File替代目标操作。

流式读写、定位及追加另见[RFC 0331](0331-synchronous-file-streams.md)的独立FileStream。严格UTF-8的ReadAllText／WriteAllText另见[RFC 0332](0332-utf8-file-text.md)。File门面尚未提供其他编码／按行文本、目录、元数据、追加、异步、原子替换、可恢复分配、完整错误分类或Linux后端。非磁盘句柄拒绝；接口不承诺命名管道、设备及通用流语义。当前能力不构成完整标准库或总体性能验收。

## 验证与使用

可运行的复制工具及Rust消费者见[file-bytes](../../examples/file-bytes/README.md)。有限短验证覆盖字节往返、零长度、截断、同路径读后写、Unicode路径、Span窗口、独占重开、无效路径、缺失／目录／设备、共享冲突、Try空输出及资源分配平衡。Rust消费者以std::fs核对优化原生程序的完整结果及正常失败／panic退出码。实际验证范围、失败和耗时见[进度](../进度.md)，不进行吞吐／RSS／部署体积或长性能校准。

官方参考：[File.ReadAllBytes](https://learn.microsoft.com/en-us/dotnet/api/system.io.file.readallbytes?view=net-10.0)、[File.WriteAllBytes](https://learn.microsoft.com/en-us/dotnet/api/system.io.file.writeallbytes?view=net-10.0)、[CreateFileW](https://learn.microsoft.com/en-us/windows/win32/api/fileapi/nf-fileapi-createfilew)、[GetFileSizeEx](https://learn.microsoft.com/en-us/windows/win32/api/fileapi/nf-fileapi-getfilesizeex)、[ReadFile](https://learn.microsoft.com/en-us/windows/win32/api/fileapi/nf-fileapi-readfile)、[WriteFile](https://learn.microsoft.com/en-us/windows/win32/api/fileapi/nf-fileapi-writefile)、[CloseHandle](https://learn.microsoft.com/en-us/windows/win32/api/handleapi/nf-handleapi-closehandle)、[MultiByteToWideChar](https://learn.microsoft.com/en-us/windows/win32/api/stringapiset/nf-stringapiset-multibytetowidechar)。
