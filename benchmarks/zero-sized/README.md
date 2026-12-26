# 零大小值的 Rust 主对照

```powershell
& eng/check-zero-sized.ps1 -OutputDirectory artifacts/zero-sized-new
```

使用仓库要求的 Windows x64、.NET SDK 10.0.302／运行时10.0.10和本机 Rust 工具链。输出目录必须不存在；入口构建当前 CLI、锁文件还原观察宿主，保存 Sharpest／Rust O0、O2 四个实际 DLL、IR、Rust 汇编、工具链版本和双方布局。

`run(count,seed)` 构造零大小数组和预留容量的 List／Vec，工厂与消费遍历分别更新32位回绕校验值。`grow` 从零容量开始，转为精确长度数组／boxed slice，再遍历；它检查扩容和缩容不再请求元素存储。双方仍有不同的可观察容量策略，探针不声称该策略或机器码相同。`buffer` 用非零 byte 元素和不内联求和，作为真实分配／释放的正控制。

宿主逐项检查独立校验值和 Windows DLL 的 HeapAlloc／HeapReAlloc／HeapFree，沿用[既有 IAT 观察器](../retained-objects/host/HeapObservation.cs)。每份 DLL 保存96个记录：三个导出、八个长度（0／1／2／3／7／17／257／4096）、四个 seed（0／7／int最小／int最大）。`run`／`grow` 需要零次实际堆调用；非空 `buffer` 需要一次 count B 请求和一次释放。导出预热、加载和宿主自身内存不在观察范围内，不能据此推导进程工作集或 allocator 元数据成本。

Rust 使用 edition2024、panic=abort、单 codegen-unit、target-cpu=x86-64，无 LTO／PGO；Sharpest 使用当前 dev／release。`Mixed` 等字段对照使用 Rust `repr(C)` 固定声明顺序；Option／Result 采用实际 rustc 布局。这些测量是固定工具链的主对照，不是跨语言 ABI 保证。入口没有采集正式计时、进程总内存或构建提速结论。

原生反汇编必须来自实际生成的 Sharpest／Rust DLL，可按导出 RVA 和 `.pdata` 核对函数范围；整 DLL 的 `.text` 包含不同运行时／依赖策略，不可直接当作语言运行速度或部署体积比较。产物保存于忽略目录，契约见 [RFC 0071](../../docs/rfcs/0071-zero-sized-values.md)。
