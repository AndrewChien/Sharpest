# 连续区间删除的完整任务

Rust `Vec::drain` 为主对照；额外保留相同任务逐次 RemoveAt／Vec::remove 的路径。每个调用构造固定容量集合，消费全部被删元素，删除连续范围，消费结果长度及全部幸存元素，最后释放集合。scalar 为 int／i32，owned 为唯一 Leaf／Box<Leaf>。输出为完整 i32 折叠值，独立 Python 列表模型给出预期；原生值比较与逐元素 C#／HIR 差分相互补充。

```powershell
dotnet build Sharpest.sln -c Release --no-restore -t:Rebuild
py -B -X utf8 benchmarks/list-remove-range/test_probe.py
py -B -O -X utf8 benchmarks/list-remove-range/test_probe.py
py -B -X utf8 benchmarks/list-remove-range/probe.py prepare src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll artifacts/list-remove-range
py -B -X utf8 benchmarks/list-remove-range/probe.py verify artifacts/list-remove-range
py -B -O -X utf8 artifacts/list-remove-range/source/probe.py verify artifacts/list-remove-range
```

width 限0..256，index 限0..width，count 限0..width-index，包含负数、极值、全部／零长／前中后范围及固定随机输入。非法原始 RemoveRange 范围由语言测试独立核对 panic70；这里的限幅只定义基准输入，不改变语言规则。

O0/O2 各构建正常 Sharpest、正常 Rust、独立 Rust 观察版。观察版通过 GlobalAlloc 包装 System，以限定 black_box 保留集合／Box 实际地址，单独记录删除前、删除后和任务结束的分配／重分配／释放次数、累计请求、当前存活与峰值 payload；它不替代正常优化库。Sharpest 实际释放次序由四配置手写资源轨迹检查。备用区不清零，删除不分配或缩容。

保存完整输入、CLI／工具指纹、真实命令及退出状态、实际 DLL／对象／IR／反汇编和 PE 信息。双方固定 Windows x64、x86-64 基线、O0/O2；Rust panic=abort、单 codegen-unit。verify 核对冻结字节并新鲜加载六个真实库、逐次检查所有完整返回值与 Rust 请求阶段；它会执行原生代码，但不采样时间／RSS。历史重放先恢复独立归档并使用冻结校验器，普通构建不依赖历史产物。

单次后缀搬移、请求 payload、机器码长度、实际时间、存活堆和进程内存分别解释；本探针没有吞吐或 RSS 采用门槛，不能用操作结构推断总体 Rust 级性能或快于 GC。
