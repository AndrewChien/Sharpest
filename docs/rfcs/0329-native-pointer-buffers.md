# RFC 0329：仅传地址的原生缓冲区参数

状态：原型。落实根设计第14.1／14.2节，使现有同步Span借用能够绑定不携带相邻长度的C／Win32接口。扩展[RFC 0322](0322-native-buffer-imports.md)，目标仍为Windows x64。

## 声明与ABI

~~~csharp
using System;
using System.Runtime.InteropServices;

static class Native
{
    [DllImport("buffer_math.dll", EntryPoint = "sum")]
    public static extern int Sum(
        [MarshalAs(UnmanagedType.LPArray)] ReadOnlySpan<int> source,
        int count,
        [MarshalAs(UnmanagedType.LPArray)] Span<int> destination);
}
~~~

该声明对应C ABI的`(const int32_t* source, int32_t count, int32_t* destination)`。标注的Span只贡献一个指针；没有标注的Span仍贡献指针和i32元素数量。两种视图、标量、in/ref/out及既有Sequential结构按值参数／返回可以混合，隐藏结果指针和其他参数位置继续按实际展开后的Windows x64 ABI处理。

这是复用C#属性语法的显式Sharpest ABI契约，不是CLR marshaller兼容承诺。只接受唯一的`MarshalAs(UnmanagedType.LPArray)`；支持完整限定名、Attribute后缀、global::及现有命名空间别名。按源码类型身份检查遮蔽，伪造同名属性不取得编译器意义。内建元数据类型别名仍沿原有边界。

属性只允许用于已支持元素的按值Span／ReadOnlySpan：数值、整数底层枚举和显式Sequential原生结构；char仍需DllImport CharSet.Unicode。scoped可选，视图没有默认值。SizeParamIndex、SizeConst、ArraySubType、LPWStr、其他属性、标量／数组／字符串参数及in/ref/out视图句柄均不因此开放；非法声明报告SHP3072。普通Sharpest方法与原生导出不获得该参数属性。

同一原生入口的重复声明必须具有相同的只传地址标记、精确类型及访问模式，不能把指针和指针／长度混为同一签名。标记不构成语言层重载维度，不能仅靠它声明两个相同Sharpest签名的方法。

## 借用与外部责任

调用仍需要unsafe，沿既有实参求值顺序、只读／独占、初始化和同步不逃逸检查。切片偏移和元素对齐保持，标记不提供原始指针值或任意解引用能力，也不允许外部保留、返回、释放或异步访问借用地址。

编译器不自动推断哪个其他参数是长度，不校验外部计数或补充终止符。声明／调用者必须保证外部函数只访问传入视图范围，ReadOnlySpan不可写；若外部接口要求NUL结尾，调用者必须在范围内提供终止符。空视图仍可以携带空指针或已有存储的零长度／末尾地址；外部代码不得解引用空范围。该属性不能把错误的外部ABI或越界访问变成安全操作。

## 编译与解释执行

类型符号的参数保存只传地址标记。普通调用从已有视图提取数据指针，省去长度实参；存在结构按值转换包装时，在实际IAT调用处执行相同投影。普通函数内部的Span表示、LIR、借用分析和导出ABI不变，不为这个投影增加原生堆分配或元素复制。

解释器复用原有固定数值数组／目标布局区域，仍准备完整视图范围，保持同次调用的偏移、共享地址与可写回写，只调整calli实参列表。临时复制、固定及桥接成本属于.NET宿主。不能用首元素的标量in/ref替代整段缓冲区：单个位置的解释桥不承诺提供其后所有元素。

## 验证边界

短检查覆盖属性身份、别名、声明拒绝、入口冲突、unsafe及借用权限。一个小型Rust DLL和一个优化Sharpest程序验证仅地址参数与未标注视图混用、显式计数、切片哨兵、空视图、结构按值／隐藏结果及结构视图；同一输入也经解释器执行。文件路径的真实应用见[文件字节读写](0330-file-bytes.md)。实际计数和失败记录只写入[进度](../进度.md)，不扩大到旧原生矩阵或长性能测量。

参考官方契约：[MarshalAsAttribute](https://learn.microsoft.com/en-us/dotnet/api/system.runtime.interopservices.marshalasattribute?view=net-10.0)、[UnmanagedType.LPArray](https://learn.microsoft.com/en-us/dotnet/api/system.runtime.interopservices.unmanagedtype?view=net-10.0)。只复用本RFC明确支持的拼写和意义，不宣称实现全部封送规则。
