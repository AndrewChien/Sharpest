# CSV 实体映射的三方原生计时

本工具直接计时原始 `EntityProbe.Buffer`／`DirectBuffer` 与 Rust `buffer`／`direct_buffer`，每次调用均构造输入、字段范围和 scratch，执行两列解析／映射并释放。算法与上一级 `Kernels.sp`／`reference.rs` 保持一致。

先用[正确性及实际堆探针](../README.md)生成并独立验证 O0／O2 库。需要比较的旧编译器须对同一份源码生成库，或从包含完整源码、实际编译器和指纹的独立归档恢复；普通克隆不包含历史二进制。采样前固定实际 DLL 身份，建议先比较机器码以区分真正的生成代码变化和计时波动。然后从仓库根目录运行：

```powershell
rustc benchmarks/csv-entity-mapping/native-timing/main.rs --edition=2024 -C opt-level=2 -C panic=abort -C target-cpu=x86-64 --emit=link,obj,llvm-ir,asm -o artifacts/csv-entity-native-host.exe
py -X utf8 benchmarks/csv-entity-mapping/native-timing/measure.py run <before.dll> <after.dll> <rust.dll> artifacts/csv-entity-native-host.exe artifacts/csv-entity-native-new
py -X utf8 benchmarks/csv-entity-mapping/native-timing/measure.py verify artifacts/csv-entity-native-new
py -O -X utf8 benchmarks/csv-entity-mapping/native-timing/measure.py verify artifacts/csv-entity-native-new
```

目录必须不存在。工具记录中 `parent`／`candidate` 分别表示 before／after，实际版本须结合外部源码及编译器指纹说明。它们可以是生成相同机器码的控制副本；此时不能把位置／模块加载等波动说成编译器提速。Rust 始终是主对照。

固定32种组合：两种导出、数字长度0／1／7／9／10／17／257／4096、两种列顺序。输入为 count 个字符7和 True；Python 依据十进制长度及 Int32 范围独立计算完整返回值。每批调用数在采样前固定为 `max(1024, min(65536, 4194304 // (count + 4)))`，保留空数字及超范围失败路径。

由 Rust 编译的宿主不加载 CLR，每个进程同时加载三份 DLL，轮换加载顺序；7个独立进程各做8批预热及12组确定性随机交错样本。QPC 计时包含 C ABI、完整任务、分配／释放和每次结果写入；启动、加载、预热、验证、序列化和压缩在计时外。所有计时返回值完整保存在压缩原始记录，复核逐一核对，不能用单个摘要代替。

元数据包括 PID／创建时间、两个实际导出地址、模块路径／基址、宿主循环入口、线程和进程 CPU 时间、CPU 编号、QPC 频率及 CLR 模块句柄。复核将地址与实际输入 PE 对照，检查全部输入身份、进程唯一、样本顺序、完整记录和完整结果。`verify` 成功代表证据可核验；性能失败另列于 `acceptance_failures`，必须保留，不重采直到通过。

每个进程先取12组成对样本对数比的中位数，再跨7进程取几何均值。每种导出各自等权合并16种长度／顺序组合（含空数字），不与其他导出混合。每种导出／比较各自构成16单项加总体的17项家族，使用精确1,716个多项式计数向量枚举7进程 bootstrap，分别报告单侧95%上下界；不宣称六个家族联合覆盖。PE 读取及权重枚举复用 `eng/analyze-fastenshtein-costs.py`，本工具的输入、oracle、统计门槛独立定义。

首批固定条件：after／before每项与总体上界不超过1.03；after／Rust每项与总体不超过1.10；只有上界小于1才能报告对应项的耗时收益。全部失败单列。本工具不测拥有实体、进程总内存、GC或编译速度，也不代表完整语言验收；实际分配量另由堆观察确认。
