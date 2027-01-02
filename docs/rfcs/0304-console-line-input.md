# RFC 0304：Console.ReadLine与拥有型标准输入

状态：已实现Windows x64同步按行输入。对应根设计第8.4及15.1节，扩展[RFC 0301](0301-console-output.md)及[RFC 0303](0303-console-error-streams.md)的命令行IO能力。

## 接口、行与EOF

~~~csharp
using System;

string? maybe = Console.ReadLine();
if (maybe is null) return 0;
string line = maybe ?? "";
Console.WriteLine(line);
~~~

实际签名为public static string? ReadLine()，不接受实参。返回既有可空拥有型字符串：空行是非空状态的空string；没有任何剩余内容的EOF是null。CR、LF、CRLF均结束一行，分隔符不进入返回内容；最后一行没有换行仍正常返回，再读才得到null。连续空行不会与EOF混淆，连续EOF读取仍返回null。

名称解析、using／别名／静态导入和无参方法组沿已有普通绑定，不增加仅适用于特定调用拼写的语法。仅嵌入声明的语法节点身份可绑定读取效果，用户同名方法或伪造运行时文件路径不能取得输入原语。输入声明只在源码出现ReadLine标识符时加入Console门面；没有该标识符的普通输出程序不引入输入缓冲区或ReadFile／ReadConsoleW助手。

返回值使用既有移动、借用、可空消费提取和确定性释放规则，可以移交、覆盖、借用输出或追加。不能隐式复制拥有文本，消费后继续读取仍诊断；不新增GC、引用计数或CLR依赖。Console.In、Read、ReadKey、ReadToEnd、SetIn、完整TextReader及异步接口尚未开放。

## 编码与Windows路径

重定向文件／管道按严格UTF-8读取。保留NUL、U+FEFF和普通控制字符，不做BOM探测、代码页猜测、替换解码或Unicode规范化。U+001A在重定向输入中是普通字符。完整行在发布为string之前验证UTF-8；孤立续字节、过长编码、截断序列、代理码点及超过U+10FFFF的编码均致命panic70。

使用GetStdHandle(STD_INPUT_HANDLE)及GetConsoleMode选择输入路径：

| 来源 | 读取方式 |
| --- | --- |
| 重定向文件／管道 | ReadFile最多读取4096字节，按实际返回长度消费；成功读取0字节、ERROR_BROKEN_PIPE或ERROR_HANDLE_EOF作为EOF |
| Windows控制台 | ReadConsoleW每次最多读取1024个UTF-16码元，严格转成UTF-8后进入同一行扫描器 |

控制台分块末尾的高代理项暂存一个码元，下次补入后再转换；孤立低代理、错误代理组合或EOF遗留高代理项panic70。控制台读取块首的Ctrl+Z作为EOF；不修改控制台输入模式或代码页。交互控制台通常由系统行输入模式决定何时返回，这里不提供按键级输入或保证所有控制台宿主的视觉行为。

无效／缺失输入句柄、系统读取失败、超出请求范围的计数、非法编码、行长度溢出或分配失败均按现有致命panic退出70，不承诺栈展开清理或可恢复错误。正常成功的短读继续处理，不将短于4096字节误作EOF。已经消费的输入和已经写出的输出不回滚。

## 缓冲、内存与顺序

每个使用输入的原生模块维护一个固定4096字节UTF-8窗口及少量位置／EOF／换行状态；未消费字节留给后续ReadLine。控制台补充读取使用固定1025个UTF-16码元、即2050字节栈区，额外一个位置用于跨块代理项。它们不随行长度增加；这不是整个调用栈或进程内存大小。

扫描器按块查找CR／LF，复用已有sharpest_append_string向当前行追加连续片段，避免逐字节系统调用和重复复制整个前缀。返回字符串按原有容量协议记录真实字节长度与容量：非空首次容量至少8字节，后续按需求与倍增规则增长，增长上限Int32.MaxValue。空行与立即EOF不分配行缓冲区；非空返回值接管当前行缓冲区，不再复制到第二份精确长度字符串。输入窗口是模块静态存储，不是额外的拥有对象或每行分配。

CR立即结束当前行，下一次读取时才丢弃可能紧随的LF，因此不会仅为探测CRLF在当前调用额外等待一个输入字节。该接口可预读当前系统块中的后续行。状态属于单个模块，当前接口按单线程、非重入使用；没有跨模块共享stdin游标的协调、并发串行化或多读取器协议，不应与外部读取者混用同一流后假定没有预读。

这些是实现和请求模型，不是吞吐、完整栈帧或RSS验收结果。Rust继续是运行性能、内存及代码质量的主对照；本轮没有性能采样，也没有据功能测试声称达标。

## HIR、LIR与参考执行器

嵌入ReadLine的占位主体绑定为返回HirConsoleReadLine，降低为具有拥有目标槽的LirConsoleReadLine。读取不能按纯空函数消除；目标沿通用确定赋值、拥有值初始化、移动和清理路径管理。LLVM助手内部用负长度表示EOF，随后构造普通string?的空／有值分支，该内部标记不作为合法string发布。

Compilation.Interpret／InterpretWithResources现有四个重载以及Interpreter构造新增末尾可选TextReader? input参数，旧调用保持可用：

~~~csharp
using var input = new StringReader("first\r\n中😀\n");
var result = compilation.InterpretWithResources(input: input);
~~~

省略input时采用空输入，立即EOF，不隐式阻塞或读取宿主全局Console.In。传入的reader由调用者管理，不被解释器关闭；同一实例重复Run继续使用其当前位置。参考执行器读取宿主逻辑行，再严格编码为UTF-8；IOException或解码异常转为SharpestPanicException，宿主非法UTF-16也panic。

参考资源模型按规范化4096字节片段模拟相同的最小容量和倍增策略，记录最终拥有值及增长／清理；备用字节不进入文本内容。TextReader没有暴露实际OS短读或控制台分块，因此其具体容量与realloc轨迹不能当作某次原生IO的逐请求实测；宿主reader／编码器／暂存数组也不计为Sharpest目标分配。测试单独注明采用这一模型，不用它替代原生内存测量。

CLI interpret以严格UTF-8处理重定向标准输入，传入Console.In；run让目标原生进程继承标准输入。interpret仍打印既有入口结果行，run仍保留stdout构建提示。两条输出流及驱动退出规则保持各自契约；交互或管道读取会同步等待输入，测试用例显式关闭输入端并设置进程时限。

## 验证边界

短测试比较共同C#逻辑行语义，覆盖空行／EOF、CR／LF／CRLF、末行、Unicode／NUL／BOM、拥有移动／覆盖／清理、返回方法组、失败reader及非法UTF-16；检查规范化长行容量增长及不暴露备用字节。dev／release真实EXE核对重定向输入、跨4096字节的CRLF和多字节字符、非法UTF-8及退出70。

小型原生输入桩强制每次只返回1或1024个UTF-16码元，使用真实Windows转码器，覆盖代理对和CRLF跨块，不创建可见窗口。CLI覆盖源码／项目interpret与release run。没有真实交互终端视觉验收、原生无效句柄／系统错误注入、长吞吐或RSS测量，完整历史回放和全仓回归均未运行。实际批次、失败候选和范围限制记入进度。

示例见[console-input](../../examples/console-input/README.md)。
