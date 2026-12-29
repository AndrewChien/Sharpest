# 固定映射资格的只读诊断

读取第245轮完整独立归档，检查调用者明确提供的清单SHA-256、所有归档字节、全部原始输入／Calls、实际模块与导出、调度、完整返回值、时钟、卸载和尾标记。重新计算全部300个原资格区间，必须与归档报告完全相同。工具不执行DLL，不新增计时，不写入原归档，也不授予资格或采用结论。

```powershell
py -B -X utf8 benchmarks/fastenshtein/fixed-diagnostics/test_diagnose.py
py -B -O -X utf8 benchmarks/fastenshtein/fixed-diagnostics/test_diagnose.py
py -B -X utf8 benchmarks/fastenshtein/fixed-diagnostics/diagnose.py <restored-245-archive> --manifest-sha256 ec2c3692f9ba2da18e0ed3aa1664f40cb2a20da3d1e4f58e38324f5602161088 > <new-diagnostic.json>
# 再以-O执行，两个结果必须逐字节相同。
```

每个原始窗口保留五角色的完整墙钟服务和，并报告48块的中位数、最大块、最大块占服务和的比例、原始块序号及输出缓冲位置。另列全部46项×7进程×5阶段的原duplicate/before统计，以及每进程／阶段的完整窗口墙钟、线程和进程CPU记账。没有删除长块、改用块中位数验收、剔除阶段、校正墙钟或减去CPU差值。

CPU记账差值保留符号，可能为负。`GetThreadTimes`的线程用户／内核CPU累计与QPC墙钟属于不同口径，不能将单窗口差值直接命名为精确的离核运行时间，也不能据此归因到某个外部进程、频率、allocator或缓存机制。块分布只用于定位。原失败资格及历史Rust保护保持，诊断不替代总吞吐、尾延迟、RSS、GC、部署体积或编译速度验收。

历史复核需先恢复独立归档；普通编译和回归不依赖该归档。输出与原始证据仍放在忽略目录中。
