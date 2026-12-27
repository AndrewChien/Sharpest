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

## 镜像计时与 A/A 资格

`timing.py` 计量完整任务，使用独立Rust原生宿主；需要先通过同一协议的相同DLL A/A。以两个实际CLI分别运行上面的prepare，得到父版、候选及Rust库；先完成全部值／资源验证，并在首样本前冻结采用政策和保护范围。

```powershell
rustc benchmarks/span-reverse/timing-host.rs --edition=2024 -C opt-level=3 -C panic=abort -C target-cpu=x86-64 -o artifacts/reverse-host.exe
py -B -X utf8 benchmarks/span-reverse/timing.py calibrate artifacts/reverse-before/sharpest-o2.dll artifacts/reverse-before/rust_o2.dll artifacts/reverse-host.exe artifacts/reverse-aa-new
py -B -X utf8 benchmarks/span-reverse/timing.py verify-calibration artifacts/reverse-aa-new
py -B -O -X utf8 benchmarks/span-reverse/timing.py verify-calibration artifacts/reverse-aa-new
# 仅在calibrated=true且所有额外保护条件通过时：
py -B -X utf8 benchmarks/span-reverse/timing.py run artifacts/reverse-before/sharpest-o2.dll artifacts/reverse-after/sharpest-o2.dll artifacts/reverse-before/rust_o2.dll artifacts/reverse-host.exe artifacts/reverse-aa-new artifacts/reverse-timing-new
py -B -X utf8 benchmarks/span-reverse/timing.py verify artifacts/reverse-timing-new
py -B -O -X utf8 benchmarks/span-reverse/timing.py verify artifacts/reverse-timing-new
```

所有输出目录必须不存在。`verify-calibration`成功退出表示证据完整，是否满足统计门槛须读取`calibrated`与全部`calibration_failures`；`verify`同样返回完整报告，须检查`acceptance_failures`。run会拒绝失败校准及不同的父版／Rust／host字节；优化目录保留校准副本，verify另核对校准完成早于候选采样。工具不替代完整语言门禁或额外保护范围的检查。

84项覆盖十二导出及七种长度，六种Reverse API为target、显式循环为control。七独立进程、八预热、十六样本、CPU2／mask4；每case八组相邻镜像三方顺序，RLE无损记录每次返回。统计、87项家族及不可事后放宽的门槛见`policy()`；不删样本或重采以求通过。A/A必须全部区间位于[1/1.03,1.03]且宽度比≤1.03。采样期间应停止并行构建／测试／资源观察。

本协议是单独的Reverse实验，不改写历史Fill／CSV的政策和失败。首次实测的A/A仍未全部通过，生产优化已回退，详见[保护页与镜像校准记录](../../docs/2026-12-27-Span反转镜像校准.md)。[两半helper候选](disjoint-halves.candidate.patch)只作可复核的最小文本保存，不属于生产后端。测量不含启动／加载／预热／校验／序列化，不证明进程总内存、GC竞争、编译速度或整个语言达到Rust目标。

新的[固定小批次镜像协议](interleaved.md)保留同一完整任务、统计门槛与独立A/A资格，记录每个小区间及全部返回。它是单独的执行方式，原协议、失败批次和解释范围保持。
