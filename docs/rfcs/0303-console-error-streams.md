# RFC 0303：Console标准流与可复制输出句柄

状态：已实现Windows x64的Console.Out／Console.Error及独立标准错误输出。扩展[RFC 0301](0301-console-output.md)和[RFC 0302](0302-console-scalar-output.md)，复用原有UTF-8写入、栈格式化及所有权检查。

## 接口与迁移边界

~~~csharp
using System;

Console.Out.WriteLine("result");
Console.Error.WriteLine("诊断中😀");
var diagnostics = Console.Error;
diagnostics.Write("code=");
diagnostics.WriteLine(7);
var writer = useError ? Console.Error : Console.Out;
writer.WriteLine(true);
~~~

Console.Out与Console.Error是只读静态属性，返回Sharpest.IO.ConsoleWriter。它是只有一个private readonly bool字段的readonly Copy struct，Windows x64布局为1字节；false选择stdout，true选择stderr。属性取值、局部保存和复制不创建拥有对象，不分配Sharpest堆内存，也不拥有或关闭系统句柄。可存入已有结构体字段、按值传递或通过in只读借用使用。default(ConsoleWriter)选择stdout；构造器为internal，内部bool选择器不作为稳定公共接口。

两个属性沿普通getter、接收者和方法绑定，不是静态嵌套类型的特殊语法。ConsoleWriter可通过using Sharpest.IO导入；仅出现ConsoleWriter标识符也会触发门面注入。原有源码System.Console遮蔽与嵌入语法节点身份检查继续生效，用户同名声明或伪造运行时文件路径不能取得输出原语。

ConsoleWriter提供与当前System.Console一致的Write／WriteLine字符串及标量重载和WriteLine()。字符串实际形参为in string value；int、uint、long、ulong、bool、char按值传入，窄整数和nint／nuint使用既有隐式转换。具名实参、临时属性接收者及普通泛型传值遵循已有规则。Console.Write／WriteLine继续选择stdout。

.NET BCL的Console.Out／Error返回System.IO.TextWriter；Sharpest当前返回自身的Copy值类型。使用var及上述调用形状可迁移，显式TextWriter声明、基类／虚方法协议和完整BCL适配尚未实现。没有SetOut／SetError、Close／Dispose、Encoding、Flush、输入流、异步方法、格式字符串或新增浮点／对象重载；不将系统流句柄伪装成需释放的资源。

## 输出效果与原生路径

实例Write仍按嵌入声明的语法节点身份绑定HirConsoleWrite，额外携带接收者isError字段读取；静态Console.Write使用默认stdout。LirConsoleWrite保留原字符串／标量来源Place，附带可选bool Operand并参与现有输入读取检查。借用返回遍历同时访问内容及流选择，不放宽确定赋值、拥有值移动或只读借用约束。

LLVM共用sharpest_console_write(data, length, is_error)，根据bool选择GetStdHandle的STD_OUTPUT_HANDLE（-11）或STD_ERROR_HANDLE（-12）。同一助手处理两条流，不复制一套转码与部分写入实现。每次非空写入取得当前系统句柄，句柄不缓存在ConsoleWriter中。

两条流都保持原有规则：重定向时写无BOM UTF-8并保留NUL；Windows控制台使用固定2KiB栈转码区及WriteConsoleW；部分写入继续完成，失败、无进展或无效句柄致命退出70。整数最多使用20字节格式化区，bool使用只读常量，char使用3字节区并在孤立代理项时panic70。已有字符串仅借用其UTF-8字节，不额外构造拥有副本。

同步调用保持当前线程对同一条流的写入顺序；两条流可能由不同的系统／宿主缓冲区和读者观察，不承诺跨stdout与stderr的全局观察顺序。WriteLine仍分开写文本和CRLF，不承诺整行原子性、并发串行化或失败回滚。空Write不取得句柄，不调用宿主sink；其接收者与实参仍按普通调用规则先求值。

1字节仅描述句柄布局，格式化／转码数字仅描述显式字节区；不代表整个栈帧、程序内存、OS缓冲或RSS。Rust仍是性能、内存及代码质量的主对照，本功能没有给出吞吐或RSS达标结论。

## 独立解释器与CLI

Compilation.Interpret／InterpretWithResources现有重载和Interpreter构造新增末尾可选TextWriter? error参数，保留output参数及原有调用形式。两条流独立捕获并可分别流式写出：

~~~csharp
using var output = new StringWriter();
using var error = new StringWriter();
var result = compilation.InterpretWithResources(output: output, error: error);
string business = result.StandardOutput;
string diagnostics = result.StandardError;
~~~

InterpretationResult.StandardError是非位置属性；Interpreter也提供StandardError，和StandardOutput一样随同一实例的重复Run累积。无sink时仍捕获相应流，不替换宿主全局Console.Out／Error。只有成功完成的非空Write片段进入对应捕获器，IOException转为带流名称的SharpestPanicException；不尝试向另一条流自动补发。失败sink已接受的部分前缀不能从捕获结果重建。宿主捕获器及格式化分配不进入Sharpest目标资源计数。

CLI interpret把目标stdout送到Console.Out、stderr送到Console.Error，正常解释完成后仍向stdout打印既有入口结果行，驱动退出0。原生run沿既有进程转发两条流、保留stdout构建提示并返回目标退出码。需要纯业务stdout时先build再直接执行EXE。CLI和ProcessRunner的UTF-8文本边界继续适用。

## 验证范围与后续

短测试核对动态选择两条流、临时属性接收者、具名参数、句柄复制／字段／in借用／默认值／泛型传递、所有权和不支持接口诊断、用户声明隔离、独立sink与资源捕获。共同C#差分只比较两条流各自的共同文本语义；dev／release原生程序及CLI检查真实stdout／stderr分流。

控制台固定窗口和短写路径沿用RFC0301的小型测试桩；没有新做真实终端视觉检查、原生无效句柄／写入失败注入、长输出吞吐、RSS或Rust性能测量。按行输入由[RFC 0304](0304-console-line-input.md)扩展；完整TextWriter、重定向设置、其他输入、可恢复IO及跨平台能力后续独立设计。实际批次、失败和范围限制记入进度，不以局部测试替代完整语言验收。

示例见[console-streams](../../examples/console-streams/README.md)。
