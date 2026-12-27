# Span 原地反转对照

主对照为 Rust 的 slice::reverse，使用迭代器直接构造 Box 切片；两侧另保留显式首尾交换循环。十二个导出覆盖 int、byte、UTF-16 char、bool、8 B Copy Pair 和 bool?，含两个哨兵的 length+2 个元素均先初始化，只反转中间视图，然后用禁止内联的函数消费全部元素并释放。

从根目录执行，需要 Windows x64、MSVC、rustc 和已构建的 Sharpest CLI：

```powershell
py -B -X utf8 benchmarks/span-reverse/study.py prepare src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll artifacts/span-reverse-new
py -B -X utf8 benchmarks/span-reverse/study.py verify artifacts/span-reverse-new
py -B -O -X utf8 benchmarks/span-reverse/study.py verify artifacts/span-reverse-new
```

输出目录必须不存在。脚本独立构建两种语言的 O0／O2 四库，保留输入、编译器及工具链版本、实际生成代码、完整返回值和 IAT HeapAlloc／HeapFree 观察。340 组长度／seed 输入经 Python oracle 核对全部返回，再重新加载四库调用；还校验 17 B 正校准、每次唯一且精确的请求、累计／峰值请求与全部释放。实际 flags 0／8 差异保留。

这些结果只覆盖目标模块请求的用户缓冲区，不包含分配器元数据或进程总内存。COFF 导出区间可能包含跳板／对齐；实际 worker 代码须一并检查，不能按区间长度推导速度。本入口不计时，不据此宣称达到整体 Rust 性能／内存目标；原始结果只放忽略目录。语言契约见 [RFC 0085](../../docs/rfcs/0085-span-reverse.md)。
