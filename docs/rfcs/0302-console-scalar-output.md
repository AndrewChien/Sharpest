# RFC 0302：Console标量输出与固定栈格式化

状态：已实现整数、布尔及字符标准输出。扩展[RFC 0301](0301-console-output.md)，复用已有十进制和UTF-8编码原语。

## 接口与转换

System.Console新增以下按值Write与WriteLine重载，每个形参名为value，返回void：

~~~csharp
Console.Write(int value);
Console.Write(uint value);
Console.Write(long value);
Console.Write(ulong value);
Console.Write(bool value);
Console.Write(char value);
// 每个类型另有对应的WriteLine(value)。
~~~

以上是签名示意。调用可使用普通实参、具名value、既有类型别名与静态导入，也可按对应签名取得Action<T>等方法组。实参沿普通方法绑定求值一次，在执行输出前保存传值快照。数值重载不接受显式in／ref／out，不加入隐式装箱、用户ToString、运行时类型分派或文化对象。

sbyte／byte／short／ushort沿既有隐式数值转换选择int重载，nint／nuint分别选择long／ulong重载，保留实际有符号性和完整Windows x64值域。char的精确重载优先于数值转换，不输出其码元十进制数。字符串继续使用RFC0301的in string借用重载，WriteLine()继续只写空行。上述重载也适用于[RFC 0303](0303-console-error-streams.md)的Console.Out／Error输出句柄，两条流沿用相同文本与固定栈格式化契约。

float／double、对象、char[]、枚举、可空值及格式字符串／params重载尚未开放；没有可用普通转换时诊断，不静默转交CLR。

## 文本契约

| 输入 | 输出 |
| --- | --- |
| int／long | 不分组的十进制，负数前置ASCII减号，零为0 |
| uint／ulong | 完整无符号十进制，不将高位当作负号 |
| bool | True或False |
| char | 单个非代理UTF-16码元对应的UTF-8编码，包含NUL |

整数格式化与已有插值一样固定为文化无关规则，不读取宿主当前文化；这与依赖可变文化的BCL格式化存在明确边界。共同C#差分在InvariantCulture下验证。包含自定义负号的宿主文化也不能改变Sharpest输出。

char接受0..0xD7FF和0xE000..0xFFFF。0xD800..0xDFFF为代理码元，独立输出会在写入前致命panic70；参考执行器抛SharpestPanicException，不输出替代字符。连续两次Write(char)不会暂存并组合代理对；要输出补充平面字符，使用合法string。该规则沿用既有严格UTF-8字符插值契约，而不是完整C#文本编码器的跨调用状态。

WriteLine(value)仍先调用Write(value)，再写CRLF；成功时顺序稳定，失败时已写前缀不回滚，不承诺整行原子性。

## 降低、格式化与内存

继续以嵌入Console门面的语法身份绑定HirConsoleWrite，LirConsoleWrite读取实际标量参数槽，不构造HirStringInterpolation或临时拥有string。标量按值传入，字符串沿原借用检查；无需新的HIR／LIR指令或运行时类型标签。

32位整数复用sharpest_decimal_length／sharpest_write_decimal，64位整数复用对应_i64助手。负数先按无符号位模式取得幅度，保留int.MinValue／long.MinValue以及uint.MaxValue／ulong.MaxValue，不使用会在最小值处溢出的宿主绝对值。当前每个内建Write函数在入口放置固定字节缓冲区：

| 类型 | 格式化字节区 |
| --- | --- |
| int／uint | 11字节 |
| long／ulong | 20字节 |
| char | 3字节 |
| bool | 使用现有只读True／False常量，不需要字节区 |

缓冲区位于函数入口，循环重复调用不会在同一函数栈帧里逐次增加动态alloca。字符复用已有UTF-8码元编码，布尔复用已有只读常量，格式化助手的需求收集同时覆盖插值和Console输出，避免缺失或重复定义。生成的字节直接进入RFC0301的同步输出路径，重定向UTF-8、控制台固定2KiB转码区、部分写入与失败契约保持。

这些数字只是显式格式化缓冲区大小，不是完整栈帧、整个程序内存或RSS。直接标量格式化不请求Sharpest堆字符串；输入表达式本身仍可能分配，参考执行器／OS／终端内部成本也不由此消失。独立解释器将标量与插值共用FormatTextScalar，保持文本规则，宿主临时string不计为目标堆分配。

## 验证与边界

短测试核对整数最小／最大值和无符号高位、窄／原生整数普通转换、零、负数、bool、NUL及一／二／三字节字符边界，检查普通调用、value具名参数、单次求值和方法组。参考资源计数验证纯标量输出零Sharpest分配，LIR不通过字符串插值降低。

同一小型程序在dev及release分别构建并运行，比较真实输出与共同C#／独立参考执行器；参数控制的非法高／低代理项路径均验证退出70及无替代字符。相关字符串输出与插值仅跑非原生短回归，不重跑旧矩阵。详细批次写入进度，未新增长输出吞吐、堆拦截、RSS或Rust性能测量，不能据功能测试声称性能或内存总体目标完成。

示例见[console-scalars](../../examples/console-scalars/README.md)。Rust仍为运行性能、内存及生成代码质量主对照，C#差分仅覆盖注明的共同文本语义。
