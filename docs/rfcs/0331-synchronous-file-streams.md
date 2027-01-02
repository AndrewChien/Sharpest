# RFC 0331：同步原生文件流

状态：原型。落实根设计第8.4节的流式文件能力，目标为Windows x64同步磁盘文件。与[RFC 0330](0330-file-bytes.md)的一次性文件读写并存，使用普通Sharpest源码、既有原生导入和[资源消费协议](0237-class-disposal-and-using.md)，不新增HIR／LIR指令。

## 接口与迁移

~~~csharp
namespace System.IO
{
    public enum FileMode { CreateNew = 1, Create = 2, Open = 3, OpenOrCreate = 4, Truncate = 5, Append = 6 }
    public enum FileAccess { Read = 1, Write = 2, ReadWrite = 3 }
    public enum FileShare { None = 0, Read = 1, Write = 2, ReadWrite = 3, Delete = 4, Inheritable = 16 }
    public enum SeekOrigin { Begin = 0, Current = 1, End = 2 }

    public class FileStream : IDisposable
    {
        public FileStream(in string path, FileMode mode);
        public FileStream(in string path, FileMode mode, FileAccess access);
        public FileStream(in string path, FileMode mode, FileAccess access, FileShare share);
        public static bool TryOpen(in string path, FileMode mode, FileAccess access,
            FileShare share, out FileStream? stream);

        public bool CanRead { get; }
        public bool CanWrite { get; }
        public bool CanSeek { get; }
        public long Length { get; }
        public long Position { get; set; }
        public bool TryGetLength(out long length);
        public bool TryGetPosition(out long position);
        public int Read(Span<byte> buffer);
        public bool TryRead(Span<byte> buffer, out int bytesRead);
        public void ReadExactly(Span<byte> buffer);
        public bool TryReadExactly(Span<byte> buffer);
        public void Write(ReadOnlySpan<byte> buffer);
        public bool TryWrite(ReadOnlySpan<byte> buffer);
        public long Seek(long offset, SeekOrigin origin);
        public bool TrySeek(long offset, SeekOrigin origin, out long position);
        public void Dispose();
    }
}
~~~

FileStream是Sharpest独立的原生class，不继承完整System.IO.Stream，也不转发CLR。常见构造、属性、Span读写、Seek及using拼写沿用C#；Try方法是Sharpest扩展，不宣称.NET同名API兼容。路径以in string共享借用，写入以只读byte视图借用输入，不消费来源数组。

两参数构造在Append模式使用Write，其他模式使用ReadWrite；两／三参数构造默认共享值均为FileShare.Read。需要其他共享策略时使用四参数构造或TryOpen。共享是允许其他句柄取得相应访问权限，不是自动授权或锁；是否能并存打开由双方的访问／共享组合共同决定。

| 模式 | 文件行为 | 允许的访问 |
| --- | --- | --- |
| CreateNew | 创建，已存在则失败 | Write／ReadWrite |
| Create | 创建或截断已有文件 | Write／ReadWrite |
| Open | 打开，缺失则失败 | Read／Write／ReadWrite |
| OpenOrCreate | 打开或创建 | Read／Write／ReadWrite |
| Truncate | 截断已有文件，缺失则失败 | Write／ReadWrite |
| Append | 打开或创建，初始位置设为末尾 | 仅Write |

FileShare接受None及Read／Write／Delete的位组合；虽然枚举保留Inheritable名称，当前拒绝该值及其他未知位。非法模式、访问组合或共享值在打开前失败；不增加Flags属性或完整枚举辅助库。

## 读写、EOF与失败

Read／TryRead最多发出一次ReadFile调用，返回实际数量；短读本身不是失败。EOF成功返回0，未读窗口保持原内容。空缓冲区不发出读取调用，但仍要求流可读。TryRead失败返回false，bytesRead为0；不把失败当作EOF。

ReadExactly／TryReadExactly在短读后继续，直到填满窗口；未填满即遇到EOF或系统错误时失败。Try失败保留已写入的缓冲区字节和已经推进的位置，不撤销部分进展。空窗口在可读流上成功。

Write／TryWrite循环处理部分写入，直到整个只读视图写出；成功但零进展也按失败处理。只写入所选窗口，不附加编码、换行或终止符。空窗口在可写流上成功；只读流的空写入、只写流的空读取均失败。写入失败可能已经修改文件，**不承诺回滚或掉电持久化**。

TryOpen失败输出null；TryGetLength／TryGetPosition／TrySeek失败将对应out初始化为0。Try入口返回预期IO错误，不提供系统错误码或可恢复OOM。普通构造、Read、ReadExactly、Write、Seek和属性访问的失败进入现有致命panic：解释器抛SharpestPanicException，原生进程退出70；没有.NET可捕获异常或栈展开。

## 长度、定位与追加

Length和Position使用有符号64位字节数量；Seek支持Begin／Current／End并返回新位置。普通流直接调用SetFilePointerEx进行定位，不为每次Seek额外查询长度和当前位置。负位置、溢出或非法原点失败。定位到EOF之后不立即增长文件，读取返回EOF；以后写入的文件效果由系统决定。单次Span数量仍为32位，流处理不要求一次构造完整文件数组。

Append在打开时记录初始文件末尾，并禁止Seek或Position设置到该边界之前；允许定位到边界及以后。它不保证并发写入下的原子追加，也不在每次Write前强制重新查询末尾，不应当作跨进程日志原子性协议。

CanRead／CanWrite／CanSeek、Length及TryGetLength／TryGetPosition允许只读接收者。Read、Write、Seek及Position属性按当前权限规则要求可写流接收者；需要通过in FileStream查询当前位置时使用TryGetPosition。读写仍遵守Span初始化、只读／独占及同步不逃逸检查。

## 路径、资源与实际成本

路径使用严格UTF-8到UTF-16转换及带终止NUL的临时数组，通过[RFC 0329](0329-native-pointer-buffers.md)的LPArray参数调用CreateFileW。空路径、内嵌NUL及非磁盘句柄拒绝；相对路径和长路径策略交Windows。路径助手返回后释放临时存储，句柄由返回的流独占。

正常离开作用域、using、泛型IDisposable消费或显式Dispose均复用原生drop：先尝试一次CloseHandle，再释放class存储。移动后原位置失效，不重复关闭；显式Dispose本身消费资源，之后访问或再次Dispose是编译错误，不能套用.NET关闭后仍可引用对象的语义。关闭失败进入panic。致命panic／OOM不承诺运行尚未到达的清理代码，进程终止后句柄由OS回收。

每个流仍有一次class分配，路径转换也有临时数组成本。实现没有内部数据缓冲区，读写直接借用调用者Span；示例用4096 B栈窗口复制，不随文件大小保留整份数据。这不意味着OS页缓存、进程RSS或总堆分配固定，也不证明流对象布局或速度已与Rust相同。

内嵌Runtime/FileStream.sp按标识符需要加载。源码同全名System.IO.FileStream类型或命名空间可以整体遮蔽；加载内置流时，源码System.IDisposable类型或命名空间冲突报告SHP3070，防止资源协议被替换后静默遗漏关闭。枚举族的同名源码声明冲突按既有名称诊断处理。只有可信资源的私有Check语法节点取得已有panic效果，伪造源码路径不能取得内置权限。

## 范围与验证

尚不开放Stream继承、Flush、SetLength、ReadByte、Close、字节数组offset／count重载、缓冲大小／FileOptions构造、外部句柄、异步、目录、完整错误分类或其他平台。一次性UTF-8文件文本另见[RFC 0332](0332-utf8-file-text.md)，按行读取另见[RFC 0333](0333-synchronous-stream-reader.md)。File的一次性读写仍直接实现，不为共享路径助手引入额外流对象。

运行入口见[file-stream](../../examples/file-stream/README.md)。短验证覆盖模式、权限、共享默认值、EOF及部分效果、64位定位、追加边界、Span窗口、资源消费与同进程排他重开；Rust消费者核对优化原生复制程序的实际字节和退出码。结果与修正记录在[进度](../进度.md)。这些检查只验证功能，Rust性能、内存和生成代码质量仍需独立验收。
