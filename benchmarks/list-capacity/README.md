# 集合后续批次的容量预留

Sharpest 与 Rust 都从容量1的 int 集合开始，先构造已有前缀，再获知后续批次大小；预留版本调用 EnsureCapacity／Vec.reserve，另一版本直接逐项追加。双方计算相同元素并遍历完整有效前缀，按相同 unchecked i32 规则返回完整校验值，随后释放集合。Rust 为主比较，增长版本只用于分离预留行为。

```powershell
dotnet build Sharpest.sln -c Release --no-restore
py -B -X utf8 benchmarks/list-capacity/test_probe.py
py -B -O -X utf8 benchmarks/list-capacity/test_probe.py
py -B -X utf8 benchmarks/list-capacity/probe.py prepare src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll artifacts/list-capacity
py -B -X utf8 benchmarks/list-capacity/probe.py verify artifacts/list-capacity
py -B -O -X utf8 artifacts/list-capacity/source/probe.py verify artifacts/list-capacity
```

需要项目固定的 Windows x64 .NET／LLVM、Rust MSVC 和 Visual Studio C++ 工具。prepare 使用全新目录，保存所有源码、辅助函数、真实命令、编译器／工具身份、IR、对象、DLL、反汇编和导出／展开表；每次 Sharpest 构建前后核对实际CLI闭包。普通克隆可重新准备，不依赖历史产物。

前缀／后缀分别限制在0..4096，负数视为0，保留明确任务域。17×17×7边界组合加512固定种子输入，共2,535组。O0/O2各构建正常Sharpest、正常Rust、独立Rust allocator观察库，六库的reserve/grow完整返回值逐项对照Python公式；另执行32个实际allocator观察窗口，共30,452个任务调用。普通与-O均使用显式条件校验。

观察Rust库以GlobalAlloc包装System，只在明确开始／结束之间记录分配、重分配、释放、初次请求字节、重分配请求字节、结束存活payload和请求后峰值。观察构建显式保留初始存储地址，以免空负载分配被消除；计数器和该保留均不进入正常Rust库。固定模型仅描述本批i32 Vec及记录的工具链，Rust容量策略变化会使复核明确失败，不悄悄改成Sharpest策略。Sharpest在语言测试中另有独立HIR计数及O0/O2、真实／必定搬迁两类实际资源轨迹检查。

两侧固定x86-64／SSE2基线，显式关闭SSE3、SSSE3、SSE4.1、SSE4.2、AVX、AVX2、BMI1、BMI2；不同LLVM版本及Rust预编译标准库仍须披露。实际机器码比较正常库的导出和对应完整函数范围，不拿整个Rust CRT代码当单一内核大小。观察产物不作为性能产物。

verify核对完整清单，重新调用全部六库并重做32个实际观察；不重建或替换冻结产物。不执行计时、进程RSS、分配器内部峰值或编译速度基准；请求payload与容量差额不能替代整体Rust内存验收。逐轮结果统一写入docs，原始产物仅保存在忽略目录。
