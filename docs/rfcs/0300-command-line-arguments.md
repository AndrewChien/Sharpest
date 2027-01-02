# RFC 0300：程序入口参数与 CLI 透传

状态：已实现 Windows x64 的拥有参数入口。对应根设计第15.1节的原生命令行应用能力。

## 入口形状

没有[RFC 0306](0306-top-level-statements.md)规定的顶层语句时，可执行编译必须有且仅有一个非泛型宿主中的非泛型静态入口，返回值按值，签名为以下之一，访问修饰符和形参名称不影响选择：

~~~csharp
static int Main()
static void Main()
static int Main(string[] args)
static void Main(string[] args)
~~~

一个参数时必须为按值的内建 string[]；in／ref／out、其他元素类型、嵌套数组、额外参数及其他返回类型均不构成入口。使用指向内建 string 或 string[] 的既有类型别名仍表示相同类型。泛型宿主即使已被其他声明具体化，其 Main 也不参与选择。出现多个有效入口仍诊断 SHP1001，不通过重载优先级静默选择。Library 不要求或调用 Main，保留原生导出契约。

参数数组排除可执行文件路径，保持调用时的顺序。没有用户参数时提供长度0的有效空数组；空字符串也是一个参数。无参 Main 忽略传入的进程参数。int 返回进程退出码；void 正常返回退出0，参考执行器继续把 void 归一为0。

## 字符串、所有权与正常清理

args 是普通拥有 string[]，入口按值接管。程序可以读取、移动、覆盖或把整个数组交给普通函数，均接受已有所有权、借用与确定性清理检查。移走数组后继续使用原变量仍诊断 OWN2001；覆盖元素会清理原拥有字符串。此入口没有新的共享引用、GC 或运行时借用表。

Windows 原生命令行先按 CommandLineToArgvW 的规则拆分 UTF-16，再把 argv[1..] 严格转成已有 UTF-8 string。字符串仍用 ByteLength／AsBytes，不能因入口沿用 C# 拼写就假定存在 UTF-16 Length／索引语义。Unicode 补充平面字符会按真实 UTF-8 字节表示。孤立代理项等非法 UTF-16 退出70，沿现有致命 panic 契约，不承诺栈展开清理。

当前选择在进入用户 Main 前建立完整拥有数组。非空数组向 Sharpest 堆请求 count×16字节保存字符串句柄；每个非空参数另请求恰好其UTF-8字节数，容量等于字节数，不附加NUL。所有可观察内容均在发布前写入，复用既有未初始化分配助手。空参数字符串不申请字节缓冲区；没有用户参数时不申请 Sharpest 数组／字符串缓冲区。这里的请求量不包括系统分配器粒度、模块加载、进程开销或系统拆分临时缓冲区，不能当作 RSS 证明。

GetCommandLineW 提供进程命令行，CommandLineToArgvW 返回的整块临时缓冲区在转码完成后用 LocalFree 释放；正常调用中的字符串和数组随后由 Main 的普通清理路径管理。分配、拆分或转码失败致命退出70。只在具有 string[] 参数的可执行入口中发射这些调用并链接与 kernel32.lib 同目录的 Windows SDK x64 shell32.lib。无参可执行入口及 DLL 不增加该拆分／转码引导。

直接运行 EXE 时，原始引号和反斜杠服从 Windows 参数拆分规则，外部 shell 可先进行自己的解析。空字符串、含空格／制表符、引号、连续及尾随反斜杠均通过现有 ProcessStartInfo.ArgumentList 传入实际原生进程验证。该契约不承诺所有手写原始命令行与其他运行库的边缘拆分完全相同。进程参数不能内嵌NUL；本特性不进行环境变量展开、shell脚本执行或通配符展开。

## CLI 参数边界

~~~text
sharpest interpret <file.sp> [more.sp ...] [-- args ...]
sharpest run <file.sp> [more.sp ...] [driver options ...] [-- args ...]
sharpest interpret <project.spproj> [-- args ...]
sharpest run <project.spproj> [driver options ...] [-- args ...]
~~~

第一个独立的 -- 分开驱动输入／选项与目标参数，分隔符本身不进入 args。分隔符后的 --timings、--profile、-o、-- 及.sp／.spproj样式的字符串全是目标内容，不能再由驱动解析；无分隔符时目标参数为空。允许单独以 -- 结束，表示空的目标参数列表。其他命令使用该分隔符报64。

驱动 --timings 的查找、重复检查和路径消费均局限于分隔符之前。要记录编译器诊断，在 -- 之前写 --timings path.json；目标中的同名参数不启用报告，也不构成重复选项。缺少诊断路径不能把 -- 或目标内容当作路径。项目类型、配置覆盖、源码扩展名和库导出检查继续使用既有规则。

interpret 正常时打印入口结果并退出0，run 返回目标进程退出码，保持原行为。两者使用相同参数顺序与 UTF-8 内容。

## 独立参考执行器 API

保留原来的无参／stepLimit重载，新增：

~~~csharp
IReadOnlyList<string> arguments = ["--byte-length", "A中😀"];
int code = compilation.Interpret(arguments, stepLimit: 1_000_000);
InterpretationResult resources = compilation.InterpretWithResources(arguments);
int referenceCode = interpreter.Run(arguments);
InterpretationResult referenceResources = interpreter.RunWithResources(arguments);
~~~

API接收已经拆分的宿主字符串，不再次处理引号或移除第一个元素。调用者只传用户参数。无参 API 给带参数 Main 提供空数组；无参 Main 忽略给定列表。严格UTF-8编码拒绝非法UTF-16，抛 SharpestPanicException；部分参数已分配时，参考执行器也清理尚未转交的临时拥有值。资源报告计入 Sharpest 输入数组／字符串的请求和清理，不计 .NET 宿主临时数组、编码器或 Windows 拆分临时内存。

## 范围与后续

本轮没有 async／Task Main、顶级语句、Environment.GetCommandLineArgs、惰性参数迭代器、参数解析库或输出 API，也没有跨平台原生启动支持。运行性能、内存和生成代码质量仍以 Rust 为主对照；入口功能及资源模型的短验证不能代替端到端性能／RSS测量。实际验证与失败记录进入进度文档。

Windows API契约参考：[CommandLineToArgvW](https://learn.microsoft.com/en-us/windows/win32/api/shellapi/nf-shellapi-commandlinetoargvw)、[GetCommandLineW](https://learn.microsoft.com/en-us/windows/win32/api/processenv/nf-processenv-getcommandlinew)、[WideCharToMultiByte](https://learn.microsoft.com/en-us/windows/win32/api/stringapiset/nf-stringapiset-widechartomultibyte)、[LocalFree](https://learn.microsoft.com/en-us/windows/win32/api/winbase/nf-winbase-localfree)。
