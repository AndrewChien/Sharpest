# 拥有数组包装对象：原生计时

本工具计时同目录上一级 `Kernels.sp` 的原始 `BorrowProbe.Owned(length, seed)` 与 Rust `reference.rs::owned`。两方都构造包装对象及字符数组、填充全部 UTF-16 码元，再通过泛型接口／trait 视图逐码元折叠并释放。父版和候选使用相同源码、ABI、输入和优化配置。

先在仓库根目录按[原生探针](../README.md)构建并验证候选 Sharpest 和 Rust O2 DLL。父版由待比较的固定编译器对同一份 `Kernels.sp` 构建，或从具备完整源码和指纹的独立归档恢复；普通克隆不含历史二进制。然后运行：

```powershell
rustc benchmarks/interface-borrows/timing/main.rs --edition=2024 -C opt-level=2 -C panic=abort -C target-cpu=x86-64 --emit=link,obj,llvm-ir,asm -o artifacts/array-wrapper-host.exe
py -X utf8 benchmarks/interface-borrows/timing/measure.py run <parent.dll> <candidate.dll> <rust.dll> artifacts/array-wrapper-host.exe artifacts/array-wrapper-timing-new
py -X utf8 benchmarks/interface-borrows/timing/measure.py verify artifacts/array-wrapper-timing-new
py -O -X utf8 benchmarks/interface-borrows/timing/measure.py verify artifacts/array-wrapper-timing-new
```

输出目录必须不存在；工具在启动前保存固定政策与实际输入 SHA256，完整保留每次进程输出，禁止重采直到通过。`verify` 校验正确性和证据完整性；性能门槛失败列入 `acceptance_failures`，不作为损坏证据抛弃。

固定长度为0、1、2、7、16、31、64、257、4096、65536；每个长度使用普通种子7及交替的 Int32 最小／最大值，共20种输入。每批调用数固定为 `max(512, min(262144, 8388608 / max(1, length)))`，除法向下取整。Python 独立计算32位回绕折叠结果，并生成完整输入文件。

宿主由 Rust 编译，直接调用三个 DLL 的 C ABI；没有 CLR。7个独立进程各加载三方库，轮换加载顺序，先做8批预热，再做12组样本；确定性打乱案例和三方调用顺序。QPC 计时包含完整算法、分配／释放、间接导出调用和每次结果写入。启动、加载、输入解码、预热、结果验证与序列化在计时外。每个被计时的完整返回值均保存到压缩原始记录，重放逐一核验；不是只保存校验和。

记录还包含实际 PID／进程创建时间、模块路径／基址／导出地址、宿主循环入口、时钟频率、线程与进程 CPU 时间、CPU 编号及 CLR 模块句柄。独立复核将实际地址与输入 PE 对照，检查进程唯一、样本顺序、完整记录、输入身份及全部输出。

统计复用 `eng/analyze-fastenshtein-costs.py` 已有的精确7进程 bootstrap 枚举和 PE 读取函数；本工具的矩阵、oracle 和政策独立定义。每个进程先取12组成对耗时对数比的中位数，再跨7进程取几何均值。总体在进程内等权合并18种非空输入。每个比较各自按20项加总体的21项家族校正，分别报告单侧95%上下界；不宣称不同比较间联合覆盖。

首批固定条件：候选／Rust 每项及非空总体上界不超过1.10；候选／父版每项上界不超过1.03，非空总体及两项空输入上界严格小于1。失败和不确定性全部保留。本工具不测进程总内存、GC 对比、编译速度或完整语言验收；实际分配量需结合独立堆观察。
