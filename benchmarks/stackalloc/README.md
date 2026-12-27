# stackalloc 与 Rust 固定栈数组

主对照为 Rust。五条栈路径使用相同容量和元素布局：int／byte／char／Pair 各 259 个元素，大 int 缓冲区 32,769 个元素。两侧先做相同的显式输入检查，完整初始化每个元素、填充内部长度为 0–257 的切片，再由不内联函数消费整个缓冲区并返回完整 int32。显式堆控制采用同容量的 259 个 int；不把 API 增加或代码区间变短视为提速证明。

```powershell
dotnet build Sharpest.sln -c Release --no-restore
py -B -X utf8 benchmarks/stackalloc/study.py prepare src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll artifacts/stackalloc-study
py -B -X utf8 benchmarks/stackalloc/study.py verify artifacts/stackalloc-study
py -B -O -X utf8 benchmarks/stackalloc/study.py verify artifacts/stackalloc-study
```

prepare 必须使用新的输出目录。它保存源码、实际编译器、工具版本、四个 O0／O2 原生库、COFF／反汇编、完整返回值、实际模块堆请求和 17 B IAT 校准。观察器用 .NET 10.0.10 宿主调用同一 C ABI，Rust 才是被比较实现；宿主启动不计入模块堆请求。verify 用独立整数 oracle 检查全部结果，重新调用全部输入并核对冻结指纹与资源计数。运行不依赖历史归档。

基准不测时序、线程栈峰值、进程总内存或分配器元数据。Sharpest 动态栈分配和 Rust 固定数组的能力差异由语言测试覆盖，此处按相同固定容量比较。栈会受线程保留容量约束，循环中的分配不会隐式改用堆。原始输出在忽略目录，Git 只保留输入、可复用脚本和文档。
