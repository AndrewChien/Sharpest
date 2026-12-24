# Option/Result 负载模式与 Rust match 对照

日期：2026-12-24。主对照：Rust。完整语言、性能和内存验收继续进行。

本轮接通 Option/Result 的 switch 状态属性与 Value/Error 直接负载模式。选择值只求一次；先判断活动标签，随后匹配负载和 guard。拥有捕获在 guard 中只读，接受分支后才转移所有权；失败后后续分支继续匹配原快照。支持标量负载的常量/关系/逻辑模式、聚合与整个失败值的同类型捕获、穷尽覆盖和拥有结果。语义及限制见 RFC 0028，源码示例为 `examples/variant-patterns/Program.sp`。

## 正确性与资源

Release 解决方案构建为 0 警告、0 错误，完整 `eng/verify.ps1` **4,894 项测试通过，0 失败、0 跳过**，**23 个原生示例**退出 0。本轮新增 250 项检查：51 个共用程序分别经过实际 C#、独立 HIR、native O0/O2，共 204 项；42 项诊断负例；四项选中/未选中结果的 panic 检查。相关 VariantPattern/SwitchExpression/ArrayResource 定向回归 481 项通过。最终全量回归包含整理后的共享标量 lowering 实现。

用例覆盖单次选择值求值、Copy 快照/guard 修改、失败重试、bool niche、极值/区间/逻辑覆盖、拥有 struct/class/嵌套失败值、数组/List、ref/out、局部作用域与循环重入。负例覆盖不穷尽、不可达、未知/重复/错配属性、类型错误、重复拥有绑定、guard 消费/修改与借用临时来源。C# 适配器只用于共同语义的输出对照，拥有 guard 只读限制由 Sharpest 负例独立验证。

十六条新手写资源轨迹使现有资源观察测试在 O0/O2 × 真实/强制搬迁分配器四种组合下各覆盖 **170 条**。实际堆回调核对对象身份、释放顺序、累计与峰值活跃 payload，备用容量继续填充 0xA5。新增轨迹包含失败 guard、未匹配 guard 不分配、拥有结果、覆盖旧值、数组/List/嵌套 Option、只读观察与循环重入。这里的路径资源核验不代表应用级进程内存验收。

首次定向运行 306 通过/135 失败，原因是新夹具的 Read 辅助方法与现有方法重名，C# 对照也拒绝；重命名为 ReadLeaf 后，第二次为 438 通过/3 失败，暴露编译器内部只读观察槽在循环 StorageLive 被当作拥有槽重置的 OWN2005。修正其只读存储生命周期后定向 445 项通过；补充 ref/out、guard 与 panic 等检查后 481 项通过。失败日志、TRX、当时测试源码和受测程序集保留，不能把这些初次失败描述为测试一直通过。首次完整 4,894 项通过记录与最终回归分别保存。

## 直接对照 Rust

四组同任务：Scalar 匹配 Option<int>；Fields 匹配 Result<Numbers,int> 并读取 Copy 结构体；Guarded 匹配 Result<Owner,int> 并在 guard 观察拥有子对象；Retained 将匹配所得拥有对象放进预设容量的 List/Vec，之后借用读取并统一释放，保留真实集合和对象寿命。Rust 使用 Option/Result、match guard、Box、Vec 与显式整数回绕，Sharpest 原始输入为 `.sp`。

13 个 rounds（含 -1、0、65536）× 15 个 seed（含 int 两端和区间边界）× 四内核 × 两实现，共 **1,560 个实际 DLL 输出**通过 C# 探针和独立 Python 整数 oracle 核对。

Sharpest 为 LLVM 20.1.2、default<O2> / codegen Default (2)；Rust 固定 1.98.1，其 LLVM 为 22.1.8、opt-level=2、panic=abort。双方目标 Windows x64、通用 x86-64、无 LTO/PGO。实际 DLL、同次优化 IR、Rust 汇编、dumpbin 反汇编及 PE 元数据全部保存；RecordedAt 为执行主机带时区时间戳。

| 内核 | Sharpest 热点 B | Rust 热点 B | 实际形态 |
| --- | ---: | ---: | --- |
| scalar | 491 | 492 | 双方向量归约，无中间访存、栈槽或实际调用 |
| fields | 567 | 584 | 双方向量归约，消除变体运输和中间访存 |
| guarded | 635 | 121 | Sharpest 向量归约；Rust 为标量循环，保留一条 allocator shim 调用 |
| retained | 684 | 726 | 双方保留对象/缓冲区分配与释放，Sharpest 无 alloca，Rust 有一个栈槽 |

Rust guarded 的实际 E8 调用目标首字节为 C3（ret），独立核验器从真实 DLL 读取相对位移验证，没有仅凭名字把它认作空调用。两侧都消除了该内核的物理对象分配。Retained 的实际热点分别有八/九条机器 call，辅助函数与失败路径分摊不同，表格只计导出函数范围。无 .pdata 的 Sharpest 叶函数按下一个符号前最后 ret/ud2 确定末尾，排除对齐和链接进来的 shim/CRT。

本批没有完整相同的内核机器码。Sharpest/Rust 的整个 .text 为 2,636/83,304 B，后者包含所用 Rust 链接配置的辅助与启动代码；导入 DLL 列表也分别保留。这些数字不能当作完整部署闭包或运行速度的优越性证明。没有为追求更短热点强行撤销向量化，也没有新增计时、进程内存或通用布局结论。

## 回归与证据

重建 RFC 0027 的四个标量 switch 内核，另有 **1,560 个输出**通过原独立 oracle，ranges 的 115 B 继续与 Rust 逐字节相同；整个 Sharpest `.text` **987 B** 与父提交 57c0342 的冻结产物一致。这验证了提取共享标量模式 lowering 后该批原生代码保持不变。

证据在 `benchmarks/results/2026-12-24-variant-patterns-win-x64/`：最终源码、受测程序集、全量/定向/失败 TRX、23 个原生示例、实际 DLL/IR/汇编/反汇编、输出、工具链配置和 SHA-256。归档清单核对每个文件及可选工作区身份；十项证据破坏检查覆盖错误输出、Expected/Actual 同改、丢失/重复组合、基准/验收字段、二进制/清单、优化 IR 和反汇编，全部应拒绝。

```powershell
./eng/verify.ps1
./eng/variant-pattern-codegen.ps1 -OutputDirectory artifacts/variant-patterns/reproduction
python eng/verify-variant-pattern-codegen.py artifacts/variant-patterns/reproduction --save
python eng/check-variant-pattern-evidence.py artifacts/variant-patterns/reproduction --save
python benchmarks/results/2026-12-24-variant-patterns-win-x64/verify.py --worktree
```

以上 python 须为实际 Python 3 解释器；本机 WindowsApps 的同名应用别名未执行脚本，最终独立核验使用已验证的 Python 3.13.14 完成。复现目录必须不存在，脚本保留原始证据并拒绝覆盖。后续继续建设借用负载 API、错误传播和真实迁移模块，并独立测量性能与存活内存；本轮完成不代表四项总体目标已达成。
