# RFC 0333：同步UTF-8文件读取器

状态：原型。沿根设计第8.4节提供按行处理文件的原生入口，复用[RFC 0331](0331-synchronous-file-streams.md)的FileStream和[RFC 0031](0031-utf8-strings.md)的有效UTF-8字符串。不要求先读取整个文件，不新增IR指令或独立资源模型。

## 接口与迁移

~~~csharp
namespace System.IO
{
    public class StreamReader : IDisposable
    {
        public StreamReader(in string path);
        public static bool TryOpen(in string path, out StreamReader? reader);
        public string? ReadLine();
        public bool TryReadLine(out string? line);
        public string ReadToEnd();
        public bool TryReadToEnd(out string contents);
        public void Dispose();
    }
}
~~~

这是Sharpest独立原生类型，不继承完整TextReader，也不转发CLR。路径构造、ReadLine、using的调用拼写沿用C#；路径共享借用，不消费原字符串。支持普通／全局导入及类型／命名空间别名。TryOpen／TryReadLine／TryReadToEnd是Sharpest扩展。

内部以FileMode.Open、FileAccess.Read、FileShare.Read打开同步磁盘文件，独占拥有该FileStream，不向外暴露底层对象或句柄。TryOpen失败输出null，普通构造失败panic。其他编码、现有Stream参数、缓冲大小、leaveOpen、Read／Peek、EndOfStream、BaseStream、Close及异步接口当前未开放。对应缓冲文本写入见[RFC 0334](0334-synchronous-stream-writer.md)。

## 行、EOF与错误

CR、LF、CRLF结束一行，分隔符不进入结果。空行是非空状态的空string，没有剩余内容的EOF是null。无终止换行的末行仍正常返回；文件末尾已有分隔符时不凭空增加一行，重复EOF继续返回null。

| TryReadLine返回值 | line | 含义 |
| --- | --- | --- |
| true | 非空状态的string，可为零字节 | 取得一行 |
| true | null | 正常EOF |
| false | null | IO或UTF-8错误 |

TryReadLine每次先完整初始化out，旧拥有值沿普通规则清理。系统短读继续处理，不把短于4096 B当作EOF。CR立即结束当前行，下一次读取时才丢弃可能紧随的LF；CRLF跨窗口也只结束一行。

IO或编码错误后设置失败状态，后续TryReadLine持续返回false／null，ReadLine持续panic，不跳过坏行或尝试恢复位置。失败前取得的行与用户已执行的输出保持；不承诺撤销已消费的文件字节或其他副作用。错误状态仍由调用者拥有读取器，正常退出作用域／Dispose时关闭文件。

ReadLine是TryReadLine的致命失败包装：解释器抛SharpestPanicException，原生进程退出70。Try不提供系统错误码、异常恢复、可恢复OOM或长度溢出处理；分配／容量等既有致命条件仍可panic，不承诺栈展开。

## 读取剩余文本

ReadToEnd()返回当前位置之后直到EOF的独立拥有string，保留CR、LF、CRLF、NUL和内容U+FEFF，不规范化换行。尚未开始读取时沿用文件起点跳过一份BOM的规则；在ReadLine之后调用时，前一行已经消费的CR若紧随LF，先丢弃该LF，包括跨4096 B窗口的情况，其他字节保持。先前返回的行不受影响。

TryReadToEnd(out string contents)成功返回true；正常EOF得到有值的空string，重复调用仍为空。IO或UTF-8错误返回false并将out完整初始化为空string，不发布部分内容；输入位置可能已经前进，不回滚。失败状态与ReadLine共享，任一读取方法失败后，两种Try读取均持续失败。普通ReadToEnd沿既有致命panic，原生退出70；分配和长度上限仍可致命失败。

实现释放不再需要的长行工作区，将各读取窗口批量追加到局部List<byte>，最终通过IntoArray转交或收缩缓冲区，再由string.FromUtf8验证并接管，避免为最终字符串再复制一份完整结果。List增长和必要收缩仍可重分配；空结果不分配文本存储。读取整段的保留量随剩余字节数增长，另有固定读取窗口、对象和调用者保留结果的成本；不承诺固定RSS、零复制或一次本机分配。ReadToEnd不把完整文件留在读取器的长行工作区内。

成功后ReadLine返回null，TryReadLine为true／null，读取器仍须正常释放以关闭文件。完整读取示例及Rust字节核对见[stream-reader-to-end](../../examples/stream-reader-to-end/README.md)。

## UTF-8与预读

仅读取严格UTF-8。在文件起点跳过一份EF BB BF，后续U+FEFF、NUL和有效标量保留，不自动识别UTF-16／UTF-32，不替换非法序列，不改变Unicode规范化形式。首次读取在需要时补足最多3字节的BOM判断条件；不会因一次成功短读便认定前缀不完整。

每一行或ReadToEnd的完整剩余内容在发布前验证UTF-8，跨窗口的多字节序列先组合后验证。尚未请求的后续坏行不使之前有效行失败；读取器不预先验证整个文件。底层可预读窗口中的后续内容，不提供外部流混用、并发读取、游标同步或位置回退契约。

## 资源与内存成本

每个读取器拥有一个class对象、一个FileStream及其class对象、一个4096 B字节窗口，以及初始无缓冲区的List<byte>长行工作区。路径转换另有临时UTF-16数组成本。窗口内完成的短行直接复制到最终结果数组；空行／EOF不分配结果缓冲区。

跨窗口行将连续片段批量加入可复用List，可能增长／重分配；完整后复制一次到精确长度数组，再由string.FromUtf8验证并接管。List的Count在下一次读取清空，Capacity保留供后续行使用。因此长行仍有工作区和最终结果的并存及复制成本，不宣称每行零复制或只占4096 B。

返回字符串独立拥有存储，不借用读取窗口，后续读取不会改变旧行。仅按行读取且调用者不累积结果时，保留量随窗口与最长跨块行增长，不随文件总长度保存整份内容；每行仍受现有32位长度／容量上限限制。OS页缓存、进程RSS、分配器行为及调用者保留的结果须另行评估。

StreamReader的Dispose钩子为空，编译器在钩子后递归释放拥有字段：FileStream尝试关闭句柄，再释放窗口、工作区和对象存储。自动drop、using、显式／泛型消费复用同一协议，不手动再消费一份字段。Dispose或移动后继续访问为编译错误；致命panic不承诺运行尚未到达的清理代码。

## 实现与身份

Runtime/StreamReader.sp以普通方法、字段、循环、List与Span实现。前端按需加入Text、FileStream、Utf8及StreamReader，验证器与File.ReadAllText／显式FromUtf8并存时不重复加载。仅可信资源的私有Check语法节点绑定既有panic效果，伪造文件路径不能取得权限。

源码同全名System.IO.StreamReader类型或命名空间可以整体遮蔽门面。使用内置读取器时，源码同名FileStream或IDisposable类型／命名空间冲突报告SHP3070，防止替换内部资源依赖后静默丢失关闭协议。验证器继续受已有重复声明检查保护。

## 示例与验证

命令及Rust消费者见[stream-reader](../../examples/stream-reader/README.md)。有限短检查覆盖导入、资源消费、依赖身份、BOM、空／短／Unicode／NUL行、三种换行、重复EOF、错误后的持续失败、正常关闭后同进程排他重开，以及原生跨块CRLF／UTF-8与长行。ReadToEnd另覆盖保留原始换行、按行后剩余文本、跨方法持续失败、旧输出清理、结果缓冲区转交及重复EOF的资源计数；剩余文本示例只构建一个优化原生程序核对完整字节和错误退出。未故障注入底层ReadFile中途错误，不将该分支记为已实测。

Rust消费者按相同的CR／LF／CRLF和一份BOM规则建立期望结果，并核对一个优化原生程序的完整输出与退出码。实际失败、修正和验证范围见[进度](../进度.md)；局部正确性不替代Rust性能、内存、代码质量或完整文本库验收。
