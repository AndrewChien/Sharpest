# Span 填充与清空对照

Rust 为主参照，Sharpest 的 Fill/Clear 与显式逐元素循环为同一编译器下的控制。十二个导出覆盖 int、byte、UTF-16 char、Copy Pair、int 清零及 bool? 清空。每次分配 length+2 项，完整初始化，写入中间视图，经禁止内联的折叠函数消费全部元素及两个哨兵，最后释放。

从仓库根目录执行，先完成正常编译器构建；Windows x64、MSVC 与 rustc 为额外探针依赖：

```powershell
dotnet build Sharpest.sln -c Release --no-restore
py -B -X utf8 benchmarks/span-fill/study.py prepare src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll artifacts/span-fill-new
py -B -X utf8 benchmarks/span-fill/study.py verify artifacts/span-fill-new
py -B -O -X utf8 benchmarks/span-fill/study.py verify artifacts/span-fill-new
```

输出目录必须不存在。脚本保存 O0/O2 源码、编译器与宿主身份、完整返回值、实际 IAT HeapAlloc/HeapFree 观察、校准、IR和反汇编；普通克隆可从输入重新构建，不需要历史结果。独立 Python oracle 核对全部返回，随后重新加载四库复算。每次只有一个精确大小的缓冲区，检查累计／峰值请求、分配次数与释放平衡；允许实际 flags 0／8 差异，并在结果中保留。

观察范围为目标模块请求的用户缓冲区，不包含分配器元数据或进程总内存。本探针不计时；对象符号区间可能含对齐、跳板，不能由字节长度推导性能。实际结果、环境及未消除成本见[专题](../../docs/2026-12-27-Span填充与清空.md)。所有生成文件留在忽略目录。
