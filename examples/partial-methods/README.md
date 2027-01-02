# 跨文件 partial 方法

Program.Declarations.sp 定义调用契约与入口，Program.Implementation.sp 提供方法体。两个部分可以使用不同的参数名、方法泛型参数名及文件导入；调用方的具名实参与默认值来自定义声明，实现体中的名称来自实现部分。

~~~powershell
dotnet run --project src/Sharpest.Cli -- check examples/partial-methods/PartialMethods.spproj

dotnet run --project src/Sharpest.Cli -- interpret examples/partial-methods/PartialMethods.spproj
~~~

程序输出7，入口返回0。Read()使用定义中的默认值7；Echo<T>与Echo<U>按位置配对。Trace没有实现，整个调用被省略，因此Change不会执行，untouched保持7。

项目文件将同目录的两个.sp文件纳入同一次编译；直接传入文件时须同时指定两个路径。交换输入顺序不会改变方法配对、默认值或各部分的词法环境。

非void返回、引用返回或out参数须显式声明访问修饰符并提供实现；任何显式访问修饰符（包括private）也要求实现。只有省略访问修饰符、按值void且无out参数的钩子可以没有实现。完整契约与当前边界见[RFC 0319](../../docs/rfcs/0319-partial-methods.md)。
