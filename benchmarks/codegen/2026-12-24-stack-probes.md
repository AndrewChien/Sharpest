# Windows x64 大栈帧探测与 Rust 对照

日期：2026-12-24。主对照：Rust。完整性能、内存和语言验收：未完成。

本轮修复 RFC 0024 已记录的 `__chkstk` 链接缺口。原始 254/255 层 Option 单表达式在父提交 `edc4518eb6a366bd6b95f69191807584b9571b50` 的 O0 下均失败；补齐 EXE/DLL 的 MSVC x64 libcmt.lib 按需链接后，开发态与 O2 发布态均可生成并执行。既有小栈帧编码边界回归继续保留，没有通过降低深度规避问题。

生产改动只涉及工具链辅助库发现、缺失诊断和两个链接入口。保留 `/nodefaultlib`、LLVM 栈探测、原生 EXE 入口与 DLL `/noentry`。具体契约见 `docs/rfcs/0025-windows-stack-probes.md`。

## 实际栈增长

后端压力用例直接输入 LLVM IR，保留 262,144 B、16 B 对齐的栈缓冲区。它在中间和尾部写入整数，将首地址交给 GetSystemTimeAsFileTime，再读取已初始化的值；外部调用使两种优化级别都保留大帧。六个整数参数覆盖寄存器与栈传参，结果使用回绕运算。

独立原生 EXE 先查询距栈顶 131,072 B 的页面，再调用压力函数并重复查询。O0、O2 都实际记录以下变化：

| 观察 | 调用前 | 调用后 |
| --- | ---: | ---: |
| State | 8192（MEM_RESERVE） | 4096（MEM_COMMIT） |
| Protect | 0 | 4（PAGE_READWRITE） |
| 任务结果 | — | 123457072 |

PE 的初始栈提交小于压力帧，探测函数实际读取 StackLimit 并逐页访问。最初观察栈顶区域长度的尝试未能反映深层页面变化，其失败日志、原始 IR 和 EXE 已保留；最终断言直接针对同一个深层页面的状态，不依赖区域合并方式。

这个用例验证当前 Windows 后端，未向 Sharpest 源码开放 stackalloc 或 FFI，未验证自定义栈溢出恢复。

## 直接对照 Rust 实际产物

Sharpest 后端固定 LLVM 20.1.2，Rust 固定 1.98.1（其工具链报告 LLVM 22.1.8）；目标均为 x86_64-pc-windows-msvc、通用 x86-64，分别使用 O0/O2，Rust panic=abort，无 LTO/PGO。Rust 使用相同大小、相同对齐的 MaybeUninit 缓冲区、同一 Windows API 和相同回绕计算。

| 实际 DLL | 任务函数字节 | `sub rsp` 字节 | 探测辅助函数字节 |
| --- | ---: | ---: | ---: |
| Sharpest O0 | 158 | 262216 | 78 |
| Rust O0 | 154 | 262216 | 78 |
| Sharpest O2 | 141 | 262176 | 78 |
| Rust O2 | 136 | 262176 | 78 |

这里的栈减量不含单独保存寄存器等成本。四个实际 call 目标的 78 B 探测函数完全相同，SHA-256 为 `24BA2F8E6F97E3F8DEC9771F775F11294B7DA43BA09EFABBB1BD3C079AC25B6E`。验证器沿 DLL 导出、异常展开表与相对 call 定位函数，不只检查 `__chkstk` 名字。O2 的算术调度与寄存器使用仍有差别，Sharpest 任务函数多 5 B。

两侧各优化级别共 **24 个六参数输出**均由独立整数 oracle 复核，覆盖正负数、int 极值和回绕。当前 Sharpest 十二个 EXE/DLL 测试产物均无 CLR，导入表为空或只含 KERNEL32.dll。Rust cdylib 自带的启动路径和 DLL 依赖不同，整个映像的大小不用于本轮胜出结论。

## 完整回归与依赖影响

- **4,381 项 Release 测试通过，0 失败、0 跳过；21 个原生示例通过。** 本轮新增十四项大栈帧专项，包括原始表达式、DLL 实际导出调用、跨目录确定性构建、两参数工具链兼容，以及无效辅助库路径提前失败。
- 十四套既有代码生成对照重新运行，独立复核 **2,882 个输出**。它们的 Sharpest `.text` 区均与上一提交逐字节相同，导入 DLL 集合也相同；额外提供 libcmt.lib 没有给这些小程序增加未使用辅助代码。
- 其中七项 Option/Result 内核的 490 输出及十四组 Rust 共同布局继续通过。
- 四项独立子进程检查覆盖自定义库路径含空格、有效/无效环境覆盖和 EXE/DLL 两个生产入口；无效路径不会提前创建输出目录。没有修改并行测试宿主的全局环境。
- 修复前的两个 O0 缺符号失败及最初栈顶区域观测失败均单独保留。完整回归使用最终源码与受测程序集，没有跳过失败案例。

本轮没有计时或独立进程内存采样。相同栈减量、相同探测函数、未增加旧内核机器码和正确输出，都不构成完整 Rust 速度、内存或一般代码生成质量达标证明。fields 向量化差距等已知目标继续保留。

## 复现及封存

证据目录：`benchmarks/results/2026-12-24-stack-probes-win-x64/`。保留实际 LLVM IR、优化后 IR、COFF、Sharpest/Rust DLL、原生 EXE、反汇编、PE 元数据、观察输出、工具链指纹及完整/专项日志和 TRX。库文件本体不作为源码依赖提交。

```powershell
# 新建一批证据；目录已存在时拒绝覆盖
.\eng\stack-probe-codegen.ps1

# 复核本次封存的全部文件、源码、回归输出及完整测试记录
py -X utf8 benchmarks/results/2026-12-24-stack-probes-win-x64/verify.py --worktree

# 单独复核页面观察、实际 PE 探测函数和二十四个输出
py -X utf8 eng/verify-stack-probes.py benchmarks/results/2026-12-24-stack-probes-win-x64 --worktree .
```

实际采集时间及 UTC 偏移保留在 JSON；没有把宿主的 `+08:00` 时间改写成其他时区。此前 niche 轮等历史证据均保持原样。
