# 有序插入完整任务探针

Rust `Vec::insert` 为主对照。四个导出分别覆盖标量／拥有叶对象，以及预留一槽／精确满容量后增长；每个任务均构造原前缀、插入一项、消费长度和全部有序元素，再清理集合。具名 Sharpest 调用按源码先求值 item、再求值 index。独立 Python oracle 通过列表拼接计算完整有符号 i32 返回值，不依赖进程退出码的低字节。

```powershell
py -B -X utf8 benchmarks/list-insert/probe.py prepare src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll benchmarks/results/list-insert-new
py -B -X utf8 benchmarks/list-insert/probe.py verify benchmarks/results/list-insert-new
Push-Location benchmarks/list-insert
py -B -X utf8 -m unittest test_probe.py
py -B -O -X utf8 -m unittest test_probe.py
Pop-Location
```

prepare 创建新目录，冻结源码、工具／编译器指纹、实际命令、O0/O2 DLL、IR、对象文件和反汇编；verify 先核对清单，再实际加载 DLL 重放所有返回值与 Rust 资源窗口。它依赖相邻 `named-arguments/probe.py` 的通用命令、PE 和清单工具，冻结后保存为 shared.py，独立归档无需查找旧批次。

正常 Rust／Sharpest 机器码和带 allocator 观察的 Rust 构建分开。观察构建使用指针 black_box，保证资源请求可见，按构造后／插入后／最终三个阶段核对成功分配数、重分配数、释放数、初始请求字节、重分配请求字节、存活请求字节和峰值请求字节。Sharpest 原生资源路径由 `ListInsertTests.ResourceTraces` 的手写事件与强制搬迁测试独立覆盖；此探针不声称已在 DLL 上观察 Sharpest 请求。

容量增长差异保留：当前 Sharpest 由 0 起步到4，其后翻倍；Rust 对这些元素采用至少4项的非零容量，因此从精确容量1增长时 Rust 到4、Sharpest 到2。资源 oracle 不强迫二者容量相同。所有数字仅表示请求负载，排除 allocator 元数据、重分配临时双缓冲、栈与进程内存。

本探针不计时，不把指令数、产物大小或资源请求当作吞吐／RSS 达标证明。IR 与实际 PE 反汇编用于检查边界分支、可选增长、后缀搬移、有效长度更新及最终清理；发现与 Rust 的差距应保留并分轮优化。
