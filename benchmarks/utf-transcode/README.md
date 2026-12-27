# 严格 UTF-8／UTF-16 转换与 Rust 对照

从仓库根目录执行，输出目录必须不存在：

```powershell
py -B -X utf8 benchmarks/utf-transcode/study.py prepare src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll artifacts/utf-transcode-study
py -B -X utf8 benchmarks/utf-transcode/study.py verify artifacts/utf-transcode-study
py -B -O -X utf8 benchmarks/utf-transcode/study.py verify artifacts/utf-transcode-study
```

prepare 冻结真实生产 .sp 库、探针、CLI、工具链、输入和全部产物。Rust 主对照使用 `str::from_utf8`／`char::decode_utf16` 验证，计算精确输出长度后建立 Vec，第二遍转换并逐元素比较。两侧完整调用都包含验证、计数、输出分配、第二遍写入、输出比较与释放；输入及预期数组由宿主借用提供，不计入模块内分配。

548项包含空、ASCII、中文、补充平面、NUL／BOM／非字符、各宽度非法边界、每个单字节、代理项错误、长输入与固定种子有效码点。每个 DLL 内核逐字节／逐码元比较完整输出及原始错误偏移；原始输出文件记录每次完整比较的状态码，**没有把转换数组从 DLL 导出保存**，也不把状态码说成原始转换内容。verify 根据 Python 严格编解码重新生成全部输入／预期数组、重放每个调用，并核验保存的状态、指纹和每项堆请求。

verify 另向每个实际DLL传入首／中／末位置被修改的预期输出，要求完整内容比较返回失败；分别验证错误输出长度、成功状态及无效偏移被拒绝。四库合计48项实际原生比较控制，防止仅以全零状态文件或始终返回成功的内核作为证明。

沿用实际 IAT HeapAlloc／HeapFree 观察器，先执行17字节分配／释放校准，再分别观察 Sharpest O0／O2 和 Rust O0／O2。非空成功要求一次精确输出请求、零重分配、调用结束全部释放；非法和空输出要求零模块堆分配。分配 flags 保留真实值，不要求两种运行库清零策略一致。实际请求不包含分配器元数据或进程总内存。

编译器测试另覆盖整个 Unicode scalar 域、全部单码元、切片、独立输出、只读保护页和四种实际资源配置。源码库契约见 [RFC 0086](../../docs/rfcs/0086-strict-utf-transcoding.md)。基准不依赖历史批次，当前不采集时间，不以请求大小或代码长度推断运行速度。原始产物仅保存在忽略目录。
