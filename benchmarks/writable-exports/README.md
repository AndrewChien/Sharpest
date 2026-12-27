# 外部可写缓冲区与 Rust 对照

本实验直接把宿主分配并初始化的输入、输出区域交给 Sharpest／Rust C ABI，覆盖严格 UTF 转码、容量、失败保持、完整输出、两端及余部哨兵，以及 out int 同址／覆盖视图后的顺序复制。契约见 [RFC 0088](../../docs/rfcs/0088-writable-buffer-exports.md)，实际采用接口为 [Api.sp](../../examples/utf-transcode-buffer/Api.sp)。

没有计时、堆请求观察、栈用量、RSS、GC 或构建速度验收。避免了原 caller-buffer 探针的动态／固定栈数组差别，仍不能仅凭调用边界一致预判运行速度或整体内存达标。Python 只作独立严格编解码 oracle 与原生调用宿主，不进入生产目标。

需要 Windows x64、仓库固定的 .NET／LLVM 与可用的 Rust MSVC 工具链；脚本记录实际版本和参与的编译器指纹，不选择“最新版”。在完整 Release 构建后执行，输出目录必须尚不存在：

```powershell
py -B -X utf8 benchmarks/writable-exports/study.py prepare src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll benchmarks/results/writable-exports-new
py -B -X utf8 benchmarks/writable-exports/study.py verify benchmarks/results/writable-exports-new
py -B -O -X utf8 benchmarks/writable-exports/study.py verify benchmarks/results/writable-exports-new
py -B -X utf8 -m unittest discover -s benchmarks/writable-exports -p test_study.py
```

prepare 保存冻结的 Api.sp／Utf8.sp／UtfTranscoder.sp／Rust 参考／独立脚本，生成 O0/O2 四库、IR／对象等构建产物、工具版本、全部输入及完整返回状态。verify 校验确切库存与每项指纹，独立重新生成严格预期并逐项检查记录，再实际加载四库重新调用。所有判断使用显式检查，`python -O` 不会移除；模型测试覆盖错误偏移、容量优先级、顺序别名、完整状态与首／中／尾字节损坏拒绝。

冻结后可在 Windows x64 上从归档脚本独立复核，无需仓库或重新编译：

```powershell
py -B -X utf8 benchmarks/results/writable-exports-new/source/study.py verify benchmarks/results/writable-exports-new
```

Rust 先验证原始描述符再建立借用，结果复制发生在切片借用结束后。可写区域按字节与只读来源分离；out 标量覆盖在调用结束后才发生。没有隐含的输出栈数组或转换输出 Vec。宿主存储和完整进程成本仍需另测。原始产物仅保存在忽略目录，不进入 Git。
