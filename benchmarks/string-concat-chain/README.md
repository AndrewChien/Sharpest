# 动态字符串连接链

本实验用父版 CLI、候选 CLI 与 Rust，检查稳定只读输入的连接链融合。Rust 主对照用单次多切片 `concat`，保留输入；二元拼接继续按原语义创建独立结果。目标、语义与边界见 [RFC 0033](../../docs/rfcs/0033-string-concatenation.md)。

`Bytes.sp` / `bytes.rs` 检查左结合、右结合、平衡四段及两侧为空的连接。Python 从 Unicode 标量独立编码，核对每个字节、长度和越界哨兵；另外复用 `strings/ConcatKernels.sp` / `strings/concat.rs` 的四个完整哈希任务。所有形状均覆盖空输入、ASCII、多字节 UTF-8 和内嵌 NUL。候选与 Rust 都允许一次分配；父版保留其原有中间缓冲区。

`recheck.py` 固定 x86-64、O0/O2，冻结实际 CLI、输入、IR、DLL、反汇编和原生返回值。实际堆观察复用带 17 B 正校准的 IAT 宿主，每个映像在独立进程中观察；预先保存手写分配模型，检查最终释放、峰值请求和全部返回值。请求量和 allocator 报告的块大小均不等于总进程内存。

```powershell
py -X utf8 benchmarks/string-concat-chain/recheck.py prepare `
  --before C:/frozen-parent/sharpest.dll `
  --after G:/Sharpest/src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll `
  --dumpbin C:/path/to/dumpbin.exe --directory G:/Sharpest/artifacts/chain-study
py -X utf8 benchmarks/string-concat-chain/recheck.py verify artifacts/chain-study
py -O -X utf8 benchmarks/string-concat-chain/recheck.py verify artifacts/chain-study
```

`timing-host.rs` 是纯原生 Windows 宿主，`timing.py` 使用冻结的 release 哈希 DLL，不重新编译任务。计时前应结束编译和回归测试。28 项覆盖 chain / 二元 concat、count=0/1/2/17/257/4096/65536、ASCII / 四字节 UTF-8；包含输入生成与验证、连接、完整结果及原输入哈希、释放和逐调用结果写入。排除启动、加载、预热、校验和序列化。七个独立进程，各进程加载父版、候选和 Rust 并轮换加载顺序；每进程八次预热和十二组交错样本，保存全部实际返回值、实际导出地址、时钟和 CPU 时间。

```powershell
py -X utf8 benchmarks/string-concat-chain/timing.py run `
  artifacts/chain-study/release/before-hash.dll `
  artifacts/chain-study/release/after-hash.dll `
  artifacts/chain-study/release/rust-hash.dll `
  artifacts/chain-study/host.exe artifacts/chain-timing
py -X utf8 benchmarks/string-concat-chain/timing.py verify artifacts/chain-timing
py -O -X utf8 benchmarks/string-concat-chain/timing.py verify artifacts/chain-timing
```

统计按进程取配对样本耗时比的对数中位数，再计算跨进程几何均值。精确 bootstrap 用 1,716 组多项式权重表示 823,543 个有序重采样；28 项和 chain / control / empty 三个聚合各按单侧 alpha=0.05/31 校正，不宣称不同比较之间的联合覆盖。主比较为候选／Rust；候选／父版保护旧路径。所有未通过条件都保留，单批测量不重采到通过。

性能门槛与资源核对分别报告。分配更少、某个聚合更快或单项代码更小，均不能替代整个语言、GC、总进程内存、编译速度或跨主机性能验收。旧冻结归档保留自己的源码与旧资源模型。
