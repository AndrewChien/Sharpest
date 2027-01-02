# RFC 0332：严格UTF-8文件文本

状态：原型。在[RFC 0330](0330-file-bytes.md)的同步磁盘文件读写上提供文本入口，服务原生文本处理与命令行工具。目标为Windows x64；复用[RFC 0031](0031-utf8-strings.md)的有效UTF-8字符串、现有文件句柄和所有权规则。

## 接口与迁移边界

~~~csharp
namespace System.IO
{
    public static class File
    {
        public static string ReadAllText(in string path);
        public static void WriteAllText(in string path, in string contents);
        public static bool TryReadAllText(in string path, out string contents);
        public static bool TryWriteAllText(in string path, in string contents);
    }
}
~~~

常见调用保持File.ReadAllText(path)与File.WriteAllText(path, contents)拼写；路径和写入内容均共享借用，调用后仍可使用。支持已有普通／全局／静态导入、类型／命名空间别名、方法组及具名参数。源码System.IO.File类型或同名命名空间继续整体遮蔽门面。

这是Sharpest的严格UTF-8文本契约，**不承诺完整.NET编码行为**。读取仅处理有效UTF-8，并跳过文件最开头的一份EF BB BF；不自动识别UTF-16／UTF-32，不替换非法序列，不提供Encoding参数重载。使用其他编码的来源必须先显式转码。没有BOM的字节也只按UTF-8解释，不猜测编码。

TryReadAllText／TryWriteAllText是Sharpest扩展，供预期失败正常返回；不宣称它们是.NET已有同名API。

## 内容与失败

ReadAllText返回独立拥有型string。空文件及仅含一份UTF-8 BOM的文件得到有效空字符串。只跳过开头一份BOM，后续U+FEFF、NUL、CR、LF、组合符号及其他有效Unicode标量保持原始UTF-8字节；不改变换行或进行规范化。

WriteAllText创建或截断目标，借用contents.AsBytes()循环写出全部内容。不自动添加BOM、换行或结束NUL；如果字符串本身以U+FEFF开头，这些内容字节仍会写出。空字符串仍创建／截断为零字节，写入不消费或修改原字符串。

TryReadAllText在IO或编码失败时返回false，out完整初始化为空string，原out拥有值按既有规则清理；不暴露部分字符串或原始文件缓冲区。TryWriteAllText在IO失败时返回false，可能已经创建、截断或部分写出，不承诺回滚。OOM等既有致命条件仍可panic，Try不提供可恢复分配或系统错误码。

普通入口调用相应Try入口，失败进入现有panic：解释器抛SharpestPanicException，原生进程退出70。不生成可捕获的.NET文件或解码异常。文件失败、无效编码和关闭失败当前只有成功状态之分；完整错误分类独立设计。

## 缓冲区与资源成本

读取沿用初始文件长度、最大2147483647字节及重复读取至完整的契约。UTF-8 BOM计入输入长度上限。文本路径对至少3字节的文件先用3 B栈窗口读取前缀；有BOM时扣除该长度，无BOM时把前缀写入最终结果。随后直接读取剩余字节到最终拥有数组，不在完整读取后创建第二份去BOM缓冲区。提前EOF或错误失败，不提供并发修改快照。

正常读取先关闭文件，再用string.FromUtf8消费数组：校验成功直接接管原存储，不再复制完整文本；失败释放已消费数组。非空结果有一个文件内容缓冲区，空内容不分配该缓冲区；路径转换仍有UTF-16临时数组成本。因此不称整项文件操作为零分配，也不把解释器资源事件计数当作原生RSS测量。

写入直接复用已有字节门面和只读视图，不增加拥有内容数组。路径、共享、非磁盘拒绝及成功／失败关闭契约沿RFC0330。正常返回前尝试关闭；致命panic／OOM不承诺栈展开，进程终止后的句柄由OS回收。关闭不等于持久化事务。

## 按需加载与范围

Runtime/File.sp以普通源码实现四个入口，无新增HIR／LIR指令。前端只有在内置File实际加载且源码出现文本读取成员名时才装入可信UTF-8验证器；与显式string.FromUtf8并用不重复加载。仅文件字节或文本写入的程序不因门面存在而加载解码器。未使用的文本入口在资源声明阶段移除；私有Check仍按真实资源语法节点绑定，不能凭伪造文件名取得panic权限。

UTF-8验证器身份继续受现有重复声明检查保护，源码不能替换其验证函数。原生路径使用.sp验证器，独立解释器使用既有Rune解码参考语义；两者均通过本功能的真实文件输入核对。

按行读取另见[RFC 0333](0333-synchronous-stream-reader.md)的StreamReader。缓冲写入及追加另见[RFC 0334](0334-synchronous-stream-writer.md)的StreamWriter。File门面的ReadAllLines／WriteAllLines、追加文本、编码参数、替换解码、异步及其他平台尚未开放。需要固定数据窗口时使用[RFC 0331](0331-synchronous-file-streams.md)的FileStream；本API仍读取完整内容。

## 使用与验证

可运行的文本复制工具及Rust消费者见[file-text](../../examples/file-text/README.md)。有限短检查覆盖BOM／无BOM／双BOM、空内容、1／2／3字节前缀、中文／非BMP／NUL／换行、无效／截断UTF-8、Try空输出、借用、截断、路径／共享错误、缓冲区接管及句柄关闭。Rust使用严格UTF-8验证与显式跳过一份BOM核对一个优化原生程序的字节及退出码。

实际范围和耗时见[进度](../进度.md)。不以此替代Rust性能、内存、代码质量或完整文本标准库验收。
