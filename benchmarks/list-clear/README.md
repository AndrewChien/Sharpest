# 清空后复用的完整批处理

Sharpest List.Clear 与 Rust Vec.clear 为主比较。四个相同三 i32 参数 C ABI 导出覆盖 scalar_reuse／scalar_rebuild／owned_reuse／owned_rebuild；拥有值分别为唯一 class 和 Box<Leaf>，负载均为一个 i32。每批填入、遍历完整有效前缀并累计完整32位校验值，再清空或退出局部集合，最终释放全部存储。

```powershell
dotnet build Sharpest.sln -c Release --no-restore
py -B -X utf8 benchmarks/list-clear/test_probe.py
py -B -O -X utf8 benchmarks/list-clear/test_probe.py
py -B -X utf8 benchmarks/list-clear/probe.py prepare src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll artifacts/list-clear
py -B -X utf8 benchmarks/list-clear/probe.py verify artifacts/list-clear
py -B -O -X utf8 artifacts/list-clear/source/probe.py verify artifacts/list-clear
```

需要项目固定的 Windows x64 .NET／LLVM、Rust MSVC 和 Visual Studio C++ 工具。prepare 必须使用新目录，保存源文件、helper 快照、真实命令、编译器／工具指纹、原始及代码生成IR、对象、DLL、反汇编、PE 导出／展开表。构建前后核对实际CLI闭包，普通克隆可独立准备，不依赖历史结果。

width 限制0..256、rounds限制0..16，负数视为0；13×8×7边界组合和256固定种子输入，共984组。O0/O2各构建正常Sharpest、正常Rust、独立Rust allocator观察版，四个导出共23,616次完整返回值检查；另做72个真实Rust资源窗口，共23,688次任务调用。Python公式独立生成每批元素和完整带符号i32结果，普通和-O均使用显式条件验证。

观察版Rust以GlobalAlloc包装System，只在明确窗口内记录分配／重分配／释放次数、初次／重分配请求字节、结束存活payload及请求后峰值。观察版使用black_box保留集合和Box地址，避免把空负载分配消除；计数器与地址保留不进入正常库。Rust观察模型固定于所录工具链和任务域，普通库允许自身优化，不把观察版请求数冒充普通库或时间测量。Sharpest另有独立HIR模型及O0/O2×真实／必定搬迁两种分配器的实际资源断言。

两侧固定x86-64／SSE2基线，关闭SSE3／SSSE3／SSE4.1／SSE4.2／AVX／AVX2／BMI1／BMI2，保留LLVM版本、Rust预编译标准库和链接闭包差异。机器码核对正常库的实际完整函数，包含首个ret之后分支；函数本体大小不包含外置allocator／增长／drop闭包，不推导完整成本。

verify校验完整清单，并重新实际调用六库和全部72个资源窗口，不重建／替换冻结产物。不做正式计时、allocator内部峰值、进程RSS或编译速度基准。累计请求下降和容量复用不保证存储峰值下降；结果和失败统一记录于docs，原始过程与二进制只保留忽略目录。
