# RFC 0334：同步UTF-8缓冲文件写入器

状态：原型。沿根设计第8.4节提供可合并短文本写入的原生StreamWriter，复用[RFC 0331](0331-synchronous-file-streams.md)的FileStream和已有有效UTF-8字符串。不新增IR指令、托管编码器或独立资源模型。

## 接口与迁移

~~~csharp
namespace System.IO
{
    public class StreamWriter : IDisposable
    {
        public StreamWriter(in string path);
        public StreamWriter(in string path, bool append);
        public static bool TryOpen(in string path, out StreamWriter? writer);
        public static bool TryOpen(in string path, bool append, out StreamWriter? writer);
        public void Write(in string value);
        public bool TryWrite(in string value);
        public void WriteLine();
        public void WriteLine(in string value);
        public bool TryWriteLine();
        public bool TryWriteLine(in string value);
        public void Flush();
        public bool TryFlush();
        public void Dispose();
    }
}
~~~

这是Sharpest独立原生类型，不继承完整TextWriter，也不转发CLR。构造、Write／WriteLine、Flush与using保持常见C#调用拼写。路径和文本共享借用，调用后仍可使用；文本限非空类型string，空字符串有效。支持已有普通／全局导入、别名及具名参数。Try入口是Sharpest扩展。

单参数构造与无append的TryOpen默认创建或截断文件；append:true打开或创建，并定位到初始末尾。内部以Write访问、FileShare.Read独占拥有一个FileStream，不暴露底层对象或句柄。追加不读取／验证已有文件字节，不自动插入分隔符，不保证跨进程原子追加。

## 编码、缓冲与刷新

Write借用现有有效UTF-8字节，保留NUL、U+FEFF、换行及原有Unicode形式，不规范化或再次解码。不自动添加BOM；字符串本身开头的U+FEFF仍作为内容写出。WriteLine(value)在内容后追加Windows目标的CRLF，无参WriteLine只写CRLF；没有可配置NewLine或其他编码。

每个写入器有4096 B字节窗口。短内容复制进窗口，空间不足时提交已缓冲内容并继续；窗口为空且剩余内容至少4096 B时直接借用原范围写入FileStream，避免为大块内容额外复制。窗口可在UTF-8多字节序列或CRLF中间分块，最终字节顺序保持；单次系统写入不代表完整字符或原子记录。

Write／TryWrite成功只表示内容已被接受到缓冲区或底层文件，不能据此认定已全部提交。空字符串不强制刷新。Flush／TryFlush把当前窗口完整提交给FileStream，空窗口成功且不写入；重复刷新合法。这里的Flush不调用FlushFileBuffers，不承诺掉电持久化或文件事务。

## 错误与资源

TryOpen失败输出null。TryWrite、TryWriteLine或TryFlush遇到IO失败返回false，并进入持续失败状态，后续Try写入／刷新继续false。底层失败可能已写入一部分，窗口不再重试，防止重复写出部分前缀；未提交内容不保证保存，其他已发生效果不回滚。WriteLine的内容和CRLF不是事务。

普通入口在对应Try失败时沿现有panic：解释器抛SharpestPanicException，原生进程退出70。不提供系统错误码或可捕获的.NET异常；Try仍可能遇到OOM等既有致命条件。

正常自动drop／using／显式Dispose先执行StreamWriter钩子：尚未失败时刷新窗口，再由普通字段清理关闭FileStream并释放窗口和对象存储。刷新失败panic，不承诺栈展开；已报告过写入失败的对象在清理时跳过重试，字段仍按普通规则关闭。FileStream自身关闭失败仍是致命错误。

因此，需要处理缓冲IO失败的业务应在决定成功前显式检查TryFlush，不能只检查TryWrite。示例--try模式按此执行。Dispose会消费资源，移动或释放后访问编译失败；不支持重复关闭后继续引用对象的.NET语义。

## 成本、身份与范围

每个写入器有一个class、一个FileStream及其class、一个4096 B数组；路径转换另有临时UTF-16数组。既有字符串直接借用，没有每次Write的拥有文本副本或编码堆缓冲区。窗口固定不代表进程RSS、OS缓存或分配器开销固定，也不构成Rust性能／内存结论。

Runtime/StreamWriter.sp以普通方法、字段、Span.CopyTo及现有文件接口实现。前端按需加载Text、FileStream与StreamWriter；仅使用写入器不加载UTF-8验证器。源码同全名StreamWriter类型／命名空间可整体遮蔽；使用内置写入器时，源码FileStream或IDisposable同名依赖冲突报告SHP3070，防止静默替换资源协议。私有Check仅按可信语法节点绑定，伪造运行时路径不能取得权限。

完整TextWriter、数值／char／可空文本重载、AutoFlush、NewLine、编码／缓冲参数、外部Stream、leaveOpen、Close、持久化刷新和异步仍未开放。需要按行读取时见[RFC 0333](0333-synchronous-stream-reader.md)。

## 使用与验证

运行入口及Rust消费者见[stream-writer](../../examples/stream-writer/README.md)。有限短检查覆盖导入、资源身份、消费／借用、创建／追加、UTF-8／NUL／内容BOM、4095／4096／4097 B边界、大块直写、重复刷新、刷新可见性及释放后同进程排他重开。参考执行器另核对连续小写入的资源计数不随调用次数增长。

Rust消费者核对一个优化原生程序的完整输出与退出码。实际验证未故障注入磁盘满、写入中途失败或CloseHandle失败，不将这些路径记为实测通过；失败状态的代码契约与已执行范围须分开理解。批次与耗时见[进度](../进度.md)，不进行长性能测试或整体语言验收。
