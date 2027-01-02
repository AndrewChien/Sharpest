# 基础项目文件

console/Hello.spproj默认收集目录内的.sp源码，运行时借用数组窗口并调用另一个文件中的求和函数。native/Numbers.spproj显式选择Api.sp和共享的Numbers.sp，将同一算法导出为原生DLL；它不把控制台Main一并编入库。

从仓库根目录执行：

~~~powershell
dotnet run --project src/Sharpest.Cli -c Release --no-build -- check examples/projects/console/Hello.spproj
dotnet run --project src/Sharpest.Cli -c Release --no-build -- interpret examples/projects/console/Hello.spproj
dotnet run --project src/Sharpest.Cli -c Release --no-build -- run examples/projects/console/Hello.spproj

dotnet run --project src/Sharpest.Cli -c Release --no-build -- check examples/projects/native/Numbers.spproj
dotnet run --project src/Sharpest.Cli -c Release --no-build -- build examples/projects/native/Numbers.spproj --profile release
~~~

控制台程序成功时返回0；默认输出为console/bin/dev/Sharpest.Hello.exe。库构建输出native/bin/release/Sharpest.Numbers.dll，C ABI导出sum接受同步只读int缓冲区的指针及int元素数量，返回int总和；存储有效性和调用期间固定责任沿既有数值视图导出契约。

所有项目内的Compile路径相对.spproj所在目录解析，命令行-o路径仍相对调用目录解析。自动发现跳过bin／obj／artifacts等生成目录，构建后再次检查不会把这些产物作为源码。此阶段直接读取固定XML配置，不执行MSBuild任务；完整格式和限制见[RFC 0299](../../docs/rfcs/0299-basic-project-files.md)。
