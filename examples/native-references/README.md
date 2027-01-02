# 原生标量引用参数

Sharpest通过DllImport调用Rust C ABI函数：in读取一个整数，ref更新累加值，out写出旧值。输出依次为17、10，退出0；借用只在同步调用期间有效。

先在仓库根目录显式构建示例Rust库。此示例需要rustc；Sharpest不会自动运行Rust或Cargo。

~~~powershell
New-Item -ItemType Directory -Force examples/native-references/bin/release | Out-Null

rustc --edition=2021 --crate-type=cdylib -C opt-level=1 -C panic=abort examples/native-references/math.rs -o examples/native-references/bin/release/reference_math.dll

dotnet run --project src/Sharpest.Cli -- check examples/native-references/NativeReferences.spproj

dotnet run --project src/Sharpest.Cli -- run examples/native-references/NativeReferences.spproj --profile release
~~~

原生EXE与Rust DLL位于同一release目录，构建产生的全部二进制留在忽略的bin目录。解释器优先查找声明源码同目录的DLL，也可从宿主加载器的搜索路径加载；如需解释运行，在当前PowerShell会话中临时加入这个库目录：

~~~powershell
$env:PATH = (Resolve-Path examples/native-references/bin/release).Path + [IO.Path]::PathSeparator + $env:PATH

dotnet run --project src/Sharpest.Cli -- interpret examples/native-references/NativeReferences.spproj
~~~

调用仍要求unsafe。外部函数不得保留、返回、释放借用地址或越过单个标量访问；in不得写入，out须在正常返回前初始化。可写借用继续接受Sharpest独占检查，scoped不能证明未检查的Rust函数实际遵守契约。支持范围与解释器桥的区别见[RFC 0321](../../docs/rfcs/0321-native-scalar-borrows.md)，导入和部署基础见[RFC 0320](../../docs/rfcs/0320-native-scalar-imports.md)。
