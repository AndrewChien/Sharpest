# RFC 0301：基础控制台输出

状态：已实现 Windows x64 的字符串标准输出。对应根设计第8.4节的基础IO及第15.1节的原生命令行应用能力。

## 接口与名称解析

~~~csharp
using System;
Console.Write("Hello, ");
Console.WriteLine("Sharpest 中😀");
Console.WriteLine();
~~~

按已有源码门面模式提供 System.Console，仅支持 Write(string)、WriteLine(string) 和 WriteLine() 的调用形状。字符串形参实际为 in string value，沿 Sharpest 普通隐式只读借用；具名实参 value、显式 in 及现有类型别名／静态导入／global using 均沿普通方法绑定。不隐式消费拥有字符串，调用后可继续读取、移动或覆盖它。空字符串 Write 不输出，WriteLine 总是追加目标 Windows 的CRLF（\r\n）。

包含Console或ConsoleWriter标识符的源码可触发门面注入；源码已声明System.Console类型或同名命名空间时不注入，其他局部／类型遮蔽仍按普通名称解析。仅嵌入声明的语法节点身份可以绑定输出原语，用户提供相同文件路径或相同方法名称不能取得内建效果。无需完整BCL元数据或CLR。

整数、bool和char重载由[RFC 0302](0302-console-scalar-output.md)扩展；本RFC维护字符串与平台输出契约。浮点、对象、char[]、格式字符串及params等重载尚未开放。已有插值仍可调用，例如 Console.WriteLine($"count={count}")，保留原分配及清理规则。字符串方法组遵循实际in string契约，不承诺BCL的Action<string>适配。

## 输出效果与所有权

门面Write的主体绑定为显式HirConsoleWrite，降低为读取Place的LirConsoleWrite，并参与借用返回遍历、确定赋值与所有权读取检查。WriteLine使用普通源码调用Write(value)与Write("\r\n")；零参数形式只写换行。LLVM看到真实外部IO调用，不能把空语法占位体当作无效果调用消除。

原生输出借用已有UTF-8字节，不构造额外字符串或请求Sharpest堆缓冲区。动态输入及临时插值的拥有者仍按原生命周期清理。系统标准输出句柄由进程／宿主管理，本接口不会关闭它。无Console门面的普通模块不发射输出助手或相关导入；实际运行需求保持Kernel32和既有按需本机辅助库，没有新增GC或CLR依赖。

## Windows原生路径

非空输出通过GetStdHandle(STD_OUTPUT_HANDLE)取得标准输出；空值或INVALID_HANDLE_VALUE致命退出70。GetConsoleMode成功时使用控制台路径，否则使用重定向路径，实际写入错误也致命退出70：

| 目标 | 编码与写入 |
| --- | --- |
| 管道／重定向文件 | WriteFile写已有UTF-8字节，不加BOM，保留NUL；按实际写入字节数继续 |
| Windows控制台 | 按最多1024个UTF-8字节分块，在完整码点边界切开，MultiByteToWideChar严格转成UTF-16后WriteConsoleW写入 |

控制台转码区固定为1024个UTF-16码元，即2KiB栈空间，不随完整文本长度增长；这不表示整个调用栈或进程只占2KiB。原生Unicode显示不依赖当前控制台代码页。文件及控制台写入均处理成功但仅写入部分内容的情况；API失败、成功但零进展、返回计数超过当前请求或转码失败均退出70，避免无进展循环。

输出是同步的，保持当前线程调用顺序。已经写出的前缀不能因后续失败回滚；WriteLine的文本和换行分开写，不承诺整行原子性、并发串行化、异步IO或可恢复错误。这里的Sharpest请求量不计OS内部缓冲区、宿主、模块、终端和实际RSS；没有据此声称达到性能或内存目标。

## 独立解释器与驱动

Compilation的Interpret／InterpretWithResources现有重载新增末尾可选TextWriter? output参数；Interpreter构造新增相同可选参数。无sink时仅捕获输出，有sink时逐次写出并捕获，不修改宿主全局Console.Out：

~~~csharp
using var writer = new StringWriter();
var result = compilation.InterpretWithResources(["hello"], output: writer);
string text = result.StandardOutput;
var interpreter = new Interpreter(compilation.Hir!, output: writer);
int code = interpreter.Run(["hello"]);
string captured = interpreter.StandardOutput;
~~~

InterpretationResult.StandardOutput为新增非位置属性，既有位置参数和无参／步数限制调用保持可用。单个Interpreter实例的输出与既有资源计数一样随重复Run累积。参考输出按字符串的逻辑UTF-8长度解码，不输出容量中的备用字节；sink的IOException转为SharpestPanicException。StandardOutput记录成功完成的Write片段，不能用它重建任意失败sink内部已经写出的部分前缀。宿主捕获器、编码器和TextWriter分配不进入Sharpest目标资源计数。

CLI统一使用无BOM的UTF-8标准输出，ProcessRunner默认按UTF-8捕获stdout／stderr；对其他已知编码的外部程序，可显式传outputEncoding。这样Unicode不在CLI／目标进程之间按本机代码页丢失。interpret先流式输出程序文本，再保留原来的入口结果行，正常驱动退出0；run保留既有构建提示并返回目标退出码。需要纯目标输出时先build再直接执行EXE，避免把驱动构建提示混进业务数据。

## 验证边界与后续

短测试核对字面量、CRLF、空文本、NUL、中文／补充平面字符、别名／静态导入、借用与覆盖、动态容量、临时插值、失败sink、真实EXE重定向的逐字节UTF-8及CLI的源码／项目路径。

控制台路径使用实际Windows转码器及小型原生sink测试桩，覆盖1024字节附近的UTF-8码点边界，并强制每次只接受3个UTF-16码元；重定向路径的对应测试桩强制短字节写入。测试桩没有创建可见窗口，不等同于真实终端显示验收。本轮未做真实终端视觉检查、原生无效句柄／系统错误注入、长输出吞吐、RSS或Rust性能测量，实际批次与失败记录进入进度文档。

Console.Out／Error、可复制的输出句柄及独立标准错误捕获由[RFC 0303](0303-console-error-streams.md)扩展。Console.ReadLine及拥有型行输入由[RFC 0304](0304-console-line-input.md)扩展；后续再实现更多格式化重载、完整输入流、可恢复IO错误与跨平台支持。Rust仍为运行性能、内存和生成代码质量主对照，C#输出差分只验证共同语义。

Windows API参考：[GetStdHandle](https://learn.microsoft.com/en-us/windows/console/getstdhandle)、[GetConsoleMode](https://learn.microsoft.com/en-us/windows/console/getconsolemode)、[WriteFile](https://learn.microsoft.com/en-us/windows/win32/api/fileapi/nf-fileapi-writefile)、[WriteConsole](https://learn.microsoft.com/en-us/windows/console/writeconsole)、[MultiByteToWideChar](https://learn.microsoft.com/en-us/windows/win32/api/stringapiset/nf-stringapiset-multibytetowidechar)。
