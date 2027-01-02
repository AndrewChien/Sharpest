# 从Rust导入显式布局结构

Model.sp声明显式Sequential的Header与Packet，并使用DllImport同步导入结构in/ref/out及Span。Packet使用double、long和char，Header包含byte、ushort底层枚举及uint；Rust使用对应固定宽度字段和repr(C)。包含char的导入明确声明CharSet.Unicode，传输原始u16码元。

Scenario.Run检查未命名枚举、NaN载荷、负零、64位整数、引用更新、数组窗口／空视图、栈缓冲区和对象字段。Rust还核对同一结构与其嵌套字段的指针身份，以及重叠只读结构视图的真实偏移。Program.sp打印结果0并退出0。

在仓库根目录执行，需可用的Windows x64链接工具和rustc：

~~~powershell
New-Item -ItemType Directory -Force artifacts/native-struct-imports | Out-Null

rustc --edition=2021 --crate-type=cdylib -C opt-level=1 -C panic=abort examples/native-struct-imports/math.rs -o artifacts/native-struct-imports/struct_math.dll

dotnet run --project src/Sharpest.Cli -- check examples/native-struct-imports/NativeStructImports.spproj

dotnet run --project src/Sharpest.Cli -- build examples/native-struct-imports/NativeStructImports.spproj --profile release -o artifacts/native-struct-imports/program.exe

artifacts/native-struct-imports/program.exe
~~~

原生程序与Rust库部署在同一个忽略的artifacts目录。解释器可在当前PowerShell会话临时增加DLL搜索路径后执行：

~~~powershell
$env:PATH = (Resolve-Path artifacts/native-struct-imports).Path + [IO.Path]::PathSeparator + $env:PATH

dotnet run --project src/Sharpest.Cli -- interpret examples/native-struct-imports/NativeStructImports.spproj
~~~

普通Sharpest构建不要求Rust；此例的第三方库显式构建，不由编译器自动运行Cargo。测试直接复用Model.sp和math.rs，实际验证范围见[进度](../../docs/进度.md)。

原生程序直接传递已有存储，解释器使用临时目标布局缓冲区并在同步调用期间固定；宿主转换成本不进入原生产物。外部函数须遵守只读／独占、范围与不逃逸契约，out须初始化全部真实字段，填充内容不作保证。结构按值参数／返回另见[native-struct-values](../native-struct-values/README.md)，拥有数组形参、Pack／Size／Explicit及隐藏布局尚未开放。完整合同见[RFC 0326](../../docs/rfcs/0326-sequential-native-struct-imports.md)，布局见[RFC 0325](../../docs/rfcs/0325-sequential-native-struct-exports.md)。本例用于功能验证，不是性能基准。
