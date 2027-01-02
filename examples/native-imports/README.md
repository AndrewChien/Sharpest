# 标量原生库导入

示例通过DllImport调用Windows kernel32.dll的GetCurrentProcessId，输出当前进程ID并返回0。每次启动的ID可能不同；这里不比较计时或内存性能。

~~~powershell
dotnet run --project src/Sharpest.Cli -- check examples/native-imports/NativeImports.spproj

dotnet run --project src/Sharpest.Cli -- interpret examples/native-imports/NativeImports.spproj

dotnet run --project src/Sharpest.Cli -- run examples/native-imports/NativeImports.spproj --profile release
~~~

导入声明保留C#属性及static extern形式；Sharpest调用点额外要求unsafe范围。按值固定宽度数值或void沿Windows x64 ABI进入DLL，没有托管marshaller；nint／nuint按64位原生整数传递，char须显式CharSet.Unicode并作为16位码元传递。数值in/ref/out扩展见[Rust引用示例](../native-references/README.md)；字符串、引用返回、自动编码和回调尚未开放。

自有C／Rust库同样使用DLL文件名和ASCII入口。例如Rust通过pub extern "C"及no_mangle导出函数，再用EntryPoint写出实际符号。Sharpest构建会由声明生成导入库，普通程序不要求安装Rust或运行Cargo；它不会构建、下载或复制第三方DLL。请把自有DLL及依赖部署到原生程序的正常DLL搜索位置，通常是EXE目录。解释器优先查找声明源码同目录的DLL，之后交给宿主系统加载器；DLL入口和加载初始化仍会执行真实外部代码。

构建导入需要MSVC链接器同目录的lib.exe，生成的.importN.def／.lib是本机过程产物。完整选项、unsafe契约、错误及支持边界见[RFC 0320](../../docs/rfcs/0320-native-scalar-imports.md)。
