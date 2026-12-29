# Win64 任务内执行观察控制（247）

本工具先验证下一版Fastenshtein载体所需的执行设置守卫与原始观察量。第245轮原失败和第246轮只读诊断保持；工具不载入Sharpest／Rust算法DLL、不重采旧资格、不授予编译器资格，也不实施或采用生产优化。Rust仍是性能、内存与生成代码的主对照。

协议和控制在运行前提交；prepare要求本目录Git干净。prepare／run只接受全新目录，重放要求调用者明确提供独立记录的清单SHA-256。完整冻结源码、构建命令、实际rustc身份、原生EXE、逐进程命令／PID／退出码／原始stdout和stderr。run固定运行全部42进程，失败不重试；非零退出和正控制失败保留，结构损坏直接拒绝。verify仅读文件，普通Python和-O遵循相同显式检查，不执行二进制。

## 固定协议

- 仅支持单处理器组的Windows x64。先验证CPU2允许、原始线程组为0，再变更；多组系统直接拒绝，避免把主组快照误当跨组亲和性可完整恢复。
- 两个前瞻profile：normal使用NORMAL_PRIORITY_CLASS（0x20）及相对线程优先级0；guarded使用ABOVE_NORMAL_PRIORITY_CLASS（0x8000）及THREAD_PRIORITY_HIGHEST（2）。两者都仅把当前线程固定到group0／mask4，并禁用当前线程动态优先级提升。normal是描述性控制，不能按结果选取获胜profile。后续载体是否使用guarded仍须新协议和独立资格。
- 守卫只变更自己的进程类和线程配置。读回实际优先级类、配置相对优先级、boost禁用位、组亲和性、进程／系统掩码及当前CPU；记录原始／applied／start／end／restored五个快照。成功输出前实际恢复并读回比较全部原配置，不要求恢复瞬时CPU编号。普通返回错误也尽力恢复；异常终止不会生成成功记录，修改作用随专用子进程消失。
- 每个快照以两个QPC读数包围API读取，保存实际PID／TID、线程与进程的creation／exit／kernel／user原始FILETIME和QueryThreadCycleTime原始周期数。快照不是原子采样；GetThreadPriority是配置相对优先级，不是实时动态调度优先级；周期数不能直接换算成时间。
- 七轮独立重复，每轮两个profile各三控制，共42个顺序独立进程。profile顺序按轮奇偶交换，模式按(index+turn)%3循环；没有根据结果排序或剔除。完整schedule由policy保存并重放。
- busy：执行有独立校验和的u64忙循环至完整300ms墙钟deadline。sleep：同样deadline，先Sleep(200)，再执行相同忙循环。休眠计入完整窗口。competition：同进程等配置、等优先级、同核工作线程先报告ready，再在主窗口开始后握手启动；主窗口结束后stop／join，工作线程完成自己的恢复，然后主线程恢复进程类。
- 所有进程均要求设置与请求一致、完整300ms主窗口、正工作步数与准确完整工作校验和、同线程原始计数单调、真实创建时间属于启动窗口、恢复配置相等。competition还要求不同TID、实际窗口重叠、启动／stop／join与恢复次序正确。
- 正控制固定门槛：sleep完整主窗口的有符号wall−threadCPU至少100ms；competition两线程各至少50ms已记账CPU。任一失败保留并令controls_passed=false，不重采、不调门槛。busy不加“墙钟等于CPU”的假定；所有负差值原样保留。这些门槛只验证已知控制可见，不是噪声上界或线程切换归因。

所有输出均为execution-observation-controls-only、eligible=false、adopted=false、compiler_sampling=false。不得根据cycles／CPU记账差纠正墙钟、删除长块、改变完整任务Calls或替代原七进程统计；本工具通过也不证明新的A/A一定通过。完整语言、Rust性能／总内存、GC补充、部署体积和编译速度仍需各自验收。

## 命令

```powershell
py -B -X utf8 benchmarks/fastenshtein/execution-observer/test_observe.py
py -B -O -X utf8 benchmarks/fastenshtein/execution-observer/test_observe.py
# 先提交此目录全部协议源码；运行下列命令前工作树本目录须干净。
py -B -X utf8 benchmarks/fastenshtein/execution-observer/observe.py prepare <new-prepared>
py -B -X utf8 benchmarks/fastenshtein/execution-observer/observe.py run <prepared> <new-batch> --manifest-sha256 <prepared-manifest-sha256>
py -B -X utf8 benchmarks/fastenshtein/execution-observer/observe.py verify <batch> --manifest-sha256 <batch-manifest-sha256>
py -B -O -X utf8 benchmarks/fastenshtein/execution-observer/observe.py verify <batch> --manifest-sha256 <batch-manifest-sha256>
```

原始产物仅放本机忽略目录benchmarks/results或artifacts。历史重放先恢复独立归档，使用其中准确的source和独立记录的manifest指纹；不覆盖原始记录。普通编译／语言回归不依赖这些归档。

API语义以Windows SDK声明及Microsoft Learn的GetThreadPriority、GetThreadPriorityBoost、GetThreadGroupAffinity、SetThreadGroupAffinity、GetThreadTimes、QueryThreadCycleTime文档为依据。尤其不使用周期计数推导耗时，也不将配置优先级解释为实际调度事件记录。

## 247 读回语义修订

原42控制进程与其冻结输入保持。Win32对尚未退出的线程／进程不规定ExitTime内容；修订读回器保存全部原始u64字段，不再要求该字段为零，也不用它推导存活或耗时。增加非零／全u64范围回归，不改变主机、schedule、两profile、工作校验和或任何正控制门槛，没有重新运行控制进程。

只读verify通过明确独立清单核对当时冻结的源码、主机和记录；当前读回器不被冒称为历史构建输入。prepare／run继续要求准确当前源码，旧prepared不能用修订后的工具直接重采。读回器版本与实际控制输入分开保留，归档可用原读回器和修订读回器复核本批相同原记录。

官方API参考（lpExitTime参数；本工具不复制文档内容）：

```text
https://learn.microsoft.com/en-us/windows/win32/api/processthreadsapi/nf-processthreadsapi-getthreadtimes
https://learn.microsoft.com/en-us/windows/win32/api/processthreadsapi/nf-processthreadsapi-getprocesstimes
```
