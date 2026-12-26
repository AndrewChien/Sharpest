# Fastenshtein 初始化的三方原生对照

比较实际父版 Sharpest、候选 Sharpest 与 Rust 的静态 `Distance` 导出，保留已有20组输入和全部空输入。原始模块算法体保持不变；Rust使用UTF-16码元，包含孤立代理项。

先分别构建并完成三份DLL的完整值／保护页／别名／非法描述符与实际堆验证，再运行计时。下面的计时入口不依赖历史结果目录；父版DLL由使用者提供实际版本。

```powershell
rustc benchmarks/fastenshtein/initialization/main.rs --edition=2024 --target x86_64-pc-windows-msvc -C opt-level=2 -C target-cpu=x86-64 -C panic=abort -C debuginfo=1 -o artifacts/fastenshtein-timing-host.exe
py -X utf8 benchmarks/fastenshtein/initialization/measure.py run <parent.dll> <candidate.dll> <rust.dll> artifacts/fastenshtein-timing-host.exe artifacts/fastenshtein-initialization-new
py -X utf8 benchmarks/fastenshtein/initialization/measure.py verify artifacts/fastenshtein-initialization-new
py -X utf8 -O benchmarks/fastenshtein/initialization/measure.py verify artifacts/fastenshtein-initialization-new
```

采样前将实际三份DLL、宿主、完整输入复制到全新目录，固定指纹与计划。七个独立原生进程，每个进程加载三份DLL并按固定伪随机顺序交错调用；六种加载顺序各用一次，第七次使用第一种顺序。每项每实现8个完整批次预热、12批计时；调用次数为既有20案例的8倍。计时包含C ABI调用、完整算法、分配／释放和输出写入，排除启动、加载、输入转换、预热、校验与编码。宿主保存QPC、量化CPU计数、PID／创建时间、DLL路径／基址／导出地址和每次完整输出；记录时确认宿主未加载CLR。

进程内取12个成对批次对数耗时比的中位数，再对七个进程取几何均值。主总体仍为17个非空案例等权；三项空输入单列保留。每个对照的20案例与总体为21项独立家族，精确1716个bootstrap计数向量的权重合计7^7；上下界分别使用单侧alpha=0.05/21，不声称多个对照家族联合95%覆盖。

本实验固定条件为：候选／Rust各案例及总体上界不超过1.10；候选／父版各案例上界不超过1.03，非空总体和`empty-first`上界小于1。`acceptance_failures`完整保留所有失败，命令成功不表示性能验收通过。验证器从压缩记录核对每个输入、计时输出、执行顺序、实际进程与原生地址，并重新计算所有统计。

`check.py <probe-directory>`核对专题归档中的七配置完整值、六配置保护页／别名／非法描述符及校准堆观察。它复用既有独立二维DP oracle，默认要求父版工作行flags8、候选和Rust flags0。此检查适用于完整初始化优化实验，不把其他版本的flags配置强行解释成失败。

所有数据仅适用于静态模块、实际DLL与本机协议，不证明全语言性能、进程内存、GC补充速度或构建成本。过程和二进制结果不进入Git。第171轮记录见[初始化右侧递增证明](../../../docs/2026-12-26-初始化右侧递增证明.md)；历史失败和不确定性保留。
