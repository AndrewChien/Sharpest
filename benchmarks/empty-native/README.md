# 空原生程序：部署闭包、加载依赖和生命周期基线

依据根设计第 2.1 节，实际构建正常空控制台 EXE：Sharpest、Rust std 主对照和 .NET 10.0.10 NativeAOT 补充对照。Main 返回 0，没有用户分配或 I/O；双方均使用 x86-64 基线和速度优化。保留正常启动、运行库、链接默认和安全措施，不以 no_std 或删除运行时替换比较对象。

```powershell
dotnet build Sharpest.sln -c Release --no-restore -t:Rebuild
py -B -X utf8 benchmarks/empty-native/test_study.py
py -B -O -X utf8 benchmarks/empty-native/test_study.py
py -B -X utf8 benchmarks/empty-native/study.py prepare src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll artifacts/empty-native-prepared
py -B -X utf8 benchmarks/empty-native/study.py run artifacts/empty-native-prepared artifacts/empty-native-run
py -B -X utf8 benchmarks/empty-native/study.py verify artifacts/empty-native-run
py -B -O -X utf8 artifacts/empty-native-run/prepared/source/benchmarks/empty-native/study.py verify artifacts/empty-native-run
```

prepare 要求新目录，冻结源码、依赖锁、CLI／Rust／.NET 工具身份和实际构建命令；NativeAOT 固定 10.0.10，依赖审计警告保留。发布所需全部文件计入 deploy，调试符号单独列出，不从总部署中删去运行库或数据文件。PE32+ 逐文件统计头、原始节、可执行／只读数据／可写数据、其他文件字节、SizeOfImage、导入与延迟导入；节属性分类不等于精确机器码、语言元数据或实际触页内存。独立 16 MiB 提交／触页／释放控制验证内存计数器，另一个真实子进程退出 7 验证错误退出被拒绝。

run 只执行一批正式观察：每角色 7 个正常独立子进程，共 21 个；六种角色排列轮转，第七组重复首个排列，全部原始顺序保留。CreateProcessW 使用 CREATE_NO_WINDOW，正常启动不注入观察代码、不加调试器。QPC 包围创建到等待进程结束，包含加载／正常启动／Main／退出／等待及系统调度；不等于 Main 耗时、首指令延迟或冷启动。进程结束后读取 GetProcessMemoryInfo 的生命周期 PeakWorkingSet、PeakPagefileUsage 和页错误，保留 post-exit 当前计数但不当作稳态内存。父宿主内存不计入子进程，也不做空载相减。

准备阶段先以调试事件发现依赖，把 MSVC redistributable 的实际字节复制到部署目录，再验证本地加载；即使初始路径在 System32，也不能把它当作 OS 自带文件。准备阶段每角色初始／打包后各一次，共六次不计时调试运行。

全部正常观察完成后，另运行每角色一次 DEBUG_ONLY_THIS_PROCESS，使用 Windows 调试事件捕获完整生命周期的进程／DLL 文件路径、基址、字节和哈希，不改被测文件。调试运行不进入正常时间／内存汇总。固定的已知 Windows 模块名单及其 SystemDirectory／Windows/WinSxS 路径共同决定 OS 前提，名单随 policy 冻结且逐文件列出；仅路径落在系统目录不足以豁免部署统计。未知已加载模块和未打包 redistributable 都使完整性失败。记录实际执行过的空路径加载图和静态导入，不能推断未执行程序路径或 OS 转发器的完整部署闭包。

报告保存七值及 min／median／max，逐配对给出 Sharpest−Rust／NativeAOT 有符号差额；无置信区间、性能采用门槛、缓存状态控制或因果归因。不能由空程序结果声称已经快于有 GC 的实际分配工作负载，也不构成总体 Rust 性能、稳态 RSS、存活堆、编译速度或完整语言验收。

verify 逐文件核对冻结清单、完整启动身份、正常退出、进程创建时间、QPC、全部依赖与 PE 分项，再只读重算报告；不重采时间／内存。后续源码变化后使用冻结 source 校验器。历史复核先恢复独立归档，普通克隆从当前源码生成新批次；原始产物、日志、PDB 和二进制不进入 Git。
