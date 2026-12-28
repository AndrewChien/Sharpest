# 构造参数原生探针

比较具名／省略参数的Sharpest、全部显式位置实参的Sharpest与Rust，覆盖求值顺序、泛型default(T)、借用聚合和零参数默认构造。四个导出都采用三个i32输入／一个完整i32输出的Windows x64 C ABI。

```powershell
dotnet build Sharpest.sln -c Release --no-restore
py -B -X utf8 benchmarks/constructor-arguments/probe.py prepare src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll artifacts/constructor-arguments
py -B -X utf8 benchmarks/constructor-arguments/probe.py verify artifacts/constructor-arguments
py -B -O -X utf8 artifacts/constructor-arguments/source/probe.py verify artifacts/constructor-arguments
```

每套O0/O2三库逐项检查5,427组边界／固定种子输入，共130,248次完整32位返回值；Python独立计算unchecked整数结果。检查O2双Sharpest整个.text是否相同，保存实际DLL、IR、优化后IR、对象、反汇编和导出RVA。Rust为主要代码对照，双Sharpest隔离语法形式的成本；不进行计时、进程内存或编译速度测量。

双方固定x86-64／SSE2基线，显式关闭SSE3／SSSE3／SSE4.1／SSE4.2／AVX／AVX2／BMI1／BMI2。准备阶段保存编译器及依赖指纹、真实命令和工具版本；每个Sharpest构建前后检查实际CLI闭包未变化。当前Sharpest与Rust的LLVM版本不同，报告实际值，不由名义优化级别推导等价成本模型。

复用既有named-arguments探针中的PE／命令／清单辅助逻辑，在准备目录内冻结为source/shared.py，入口和全部输入也独立冻结。verify重新实际调用完整六库，普通与-O均执行显式条件校验；不重新构建或替换冻结产物。原始产物仅留忽略目录；逐轮结果统一写入docs。
