# 移动后句柄清理与 Rust 对照

探针检查 Copy 元素数组／List 的拥有句柄移出可寻址位置后，是否可以只清空数据指针。**候选未采用**：预定的逐项父版回退保护未全部通过，生产后端已恢复。所有权检查必须继续拒绝恢复前的观察，部分移动的拥有者必须安全释放；拥有元素集合、字符串和其他表示不在候选范围内。

四个相同 C ABI 导出为 `array_swap`、`list_swap`、`array_control`、`list_control`，参数均为 `(int rounds, int seed)`，返回完整折叠结果。swap 经 NoInlining／inline(never) 的泛型拥有者方法交换两个缓冲区；control 读取长度并调用不可内联的标量步骤。任务包含两次分配、初始化、循环、读取全部最终元素和两次释放。数组对照为 Rust Box slice，List 对照为 Vec。Sharpest 两种句柄均为16 B，Rust Box slice／Vec分别为16／24 B，不能把表示差异藏掉。

Windows x64、仓库锁定的 .NET SDK／运行时、Rust MSVC 和 MSVC dumpbin 可用时，从根目录运行：

```powershell
py -X utf8 benchmarks/moved-handle-clearing/prepare.py --parent-cli <明确的父版CLI目录>/sharpest.dll --candidate-cli <独立构建的候选CLI目录>/sharpest.dll --output artifacts/moved-handle-prepared
py -X utf8 benchmarks/moved-handle-clearing/verify.py verify artifacts/moved-handle-prepared
py -O -X utf8 benchmarks/moved-handle-clearing/verify.py verify artifacts/moved-handle-prepared
py -X utf8 benchmarks/moved-handle-clearing/codegen.py artifacts/moved-handle-prepared
```

父版 CLI 必须从需要比较的确切源码独立构建并保存身份，不从历史本机产物推断版本。候选源码见 [candidate.patch](candidate.patch)；在独立 checkout 中检查、应用并构建该补丁，显式传入候选 CLI。当前生产 CLI 仍使用完整清空，不能把它冒充候选。准备入口保存两份 CLI 的完整文件指纹，要求全新目录，保留每条命令、退出码、工具链、O0／O2 的父版／候选／Rust DLL、原始值与正校准堆记录、IR／对象／DLL反汇编。默认通用 x86-64，无 LTO／PGO，不设置诊断优化环境变量。

独立 Python oracle 使用环绕整数运算，覆盖122组边界／随机输入、每组四导出。六库共2,928个返回值与2,934项堆观察（含六项17 B正校准）；每任务应有4 B与12 B各一次请求，累计及峰值16 B、两次释放，无重分配或残留。分配清零flags单独保存，父版与候选必须一致。请求量不是总进程内存。

完整正确性门禁及其他构建结束后，才能采集一次正式时序：

```powershell
py -X utf8 benchmarks/moved-handle-clearing/timing.py run artifacts/moved-handle-prepared/before-o2.dll artifacts/moved-handle-prepared/after-o2.dll artifacts/moved-handle-prepared/rust_o2.dll artifacts/moved-handle-prepared/timing-host.exe artifacts/moved-handle-timing
py -X utf8 benchmarks/moved-handle-clearing/timing.py verify artifacts/moved-handle-timing
py -O -X utf8 benchmarks/moved-handle-clearing/timing.py verify artifacts/moved-handle-timing
```

协议在采样前写入 plan：四导出×七种rounds（0、1、2、17、257、4096、65536）×两种seed（7、Int32.MinValue），共56项；七个独立原生进程、八次预热、十二组配对打乱采样，轮换加载顺序。每个实际计时返回值均保存并重放；核对PID／创建时间、真实模块与导出地址、宿主循环地址、无CLR、QPC、CPU时间及采样顺序。计时包含原生调用、任务和返回值存储，排除启动、加载、预热、校验和文件序列化。

统计按进程计算十二组配对log比中位数，再对七进程取几何均值。精确枚举1,716种多项分布组成（总权重7^7）；每比较家族含56项及target／empty／control三个等权聚合，上下界各用单侧alpha=0.05/59，不声称三个比较的联合覆盖。Rust为主对照，每项与聚合均报告上界是否≤1.10。采用候选还要求相对父版全部上界≤1.03，且非空swap的target聚合上界<1；保留所有失败，只采一批，不重采到通过。

`verify` 成功表示证据完整且可重算，是否达标读取 `acceptance_failures`，不得仅凭退出码判定速度通过。对象区间包含尾部对齐，`codegen.py` 通过实际解码的ret边界单列有效长度；局部代码长度、请求量或单个微基准均不替代完整语言验收。原始证据只存忽略目录，源码及可复用脚本入Git。
