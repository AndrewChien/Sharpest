# 固定分块的预分配集合填充协议

这是独立于第236轮长窗口协议的执行方式。旧源码、采样、单项资格失败和结论保持；新协议不使旧批次转为通过。首先固定并提交本文件和工具，随后只执行一批新的A/A；失败不追加采样、不删案例、不放宽门槛。

## 任务与控制变量

继续使用同一份Kernels.sp／main.rs，四个完整构造、填充、折叠读取和释放任务；拥有工厂禁止内联。32项输入、每任务4批、每项总Calls、独立完整i32 oracle、CPU2、7个独立原生进程、8次预热和12个逻辑样本沿用原协议。Rust仍是性能、请求资源和机器码主对照，正常库不安装堆钩子。

每角色的原Calls固定等分为32块，均可整除。每逻辑案例含16对：一组三角色顺序紧接其反序，各自使用下一块互不重叠的输出切片。初始顺序为六排列[(sample+pair+case+process)%6]；每案例十二样本中，六个初始排列各32次。固定LCG继续打乱案例顺序。

宿主仅保留三个max(Calls)的int32输出缓冲区，按(side+sample+case+process)%3轮换；每角色在十二样本中对每个物理缓冲区使用四次。每逻辑组前以~Expected填满全部使用前缀；每块的角色、偏移、次数、物理槽、QPC间隔和服务耗时均记录，全部返回值在整组96块结束后检查，再以无损RLE保存。计时中没有输出比较、RLE或文件写入。

这使角色交错期间不再插入整段验证／序列化，保留所有实际间隔。它是一个新的、较细交错的执行方式，不是旧长窗口的重新采样，也不保证解决地址、调度、频率或同核干扰。三个库仍正常驻留，ASLR和生成代码未改；实际加载路径、基址、导出与调用循环地址均检查。

## 统计与预定门槛

主耗时为每角色32个正QPC服务区间之和，保留计时开销，不做减法。逻辑组三角色总跨度和全部间隔另记；粗粒度thread/process CPU覆盖整组三方，仅作诊断。服务区间和不等于一个连续长窗口，也不表示包含间隔的整组吞吐。

进程内取十二个配对log(服务耗时和之比)的中位数，跨七进程取几何均值；聚合等权所属案例。沿用精确1,716种组成／7^7权重bootstrap；每比较的32项和all／target／control三个聚合形成family35，上下界各取单侧alpha=.05/35，不声称三个比较家族联合覆盖。完整分块与输出全部纳入，不过滤异常值或短块。

A/A内部创建同一父版DLL的两个字节副本，Rust作为第三角色。所有32项及三个聚合的after/before区间必须位于[1/1.03,1.03]，每个逻辑角色服务耗时和至少5ms。短块本身可以小于5ms，全部块必须正时长；此门槛针对原Calls对应的32块合计，不能称为每块≥5ms。任何资格失败阻止候选实施、计时和采用；smoke从不具有资格。

取得资格后才实施和验证候选。预定范围仍为新鲜、预分配、容量与上界同源且不变的单语句Add循环；control保持不证明路径。候选必须通过完整语言门禁、完整值与实际资源核对，所有control实际代码保持；若范围外代码变化则先审查，不能豁免控制失败。随后只执行一批候选：所有after/before案例及聚合上界≤1.03，非空target聚合上界<1；after/Rust的all上界≤1.10，逐项上界>1.25完整报告；每逻辑服务耗时和≥5ms。旧协议与新协议的所有失败均保留。

## 入口与复核

```powershell
py -B -X utf8 -m unittest discover -s benchmarks/list-fill -p 'test_*.py'
py -B -X utf8 -O -m unittest discover -s benchmarks/list-fill -p 'test_*.py'
rustc --edition 2024 -C opt-level=3 -C panic=abort -C codegen-units=1 benchmarks/list-fill/interleaved-host.rs -o artifacts/list-fill-interleaved.exe
py -B -X utf8 benchmarks/list-fill/interleaved.py smoke <baseline.dll> <rust.dll> artifacts/list-fill-interleaved.exe <new-smoke-directory>
py -B -X utf8 benchmarks/list-fill/interleaved.py qualify <baseline.dll> <rust.dll> artifacts/list-fill-interleaved.exe <new-aa-directory>
py -B -X utf8 benchmarks/list-fill/interleaved.py verify <aa-directory>
py -B -X utf8 -O benchmarks/list-fill/interleaved.py verify <aa-directory>
py -B -X utf8 benchmarks/list-fill/interleaved.py run <passing-aa-directory> <candidate.dll> <new-candidate-directory>
```

smoke只运行1进程／1预热／1逻辑样本，完整域和Calls保持，用于发现协议或原生宿主错误；回放明确标记永不具备候选资格。正式qualify为7／8／12，run在创建输出目录前重放并检查A/A资格，复制准确资格记录，固定其before／Rust／host身份和先后顺序。

输出目录必须不存在。工具冻结脚本依赖源码、真实输入指纹、调用与进程信息及完整清单，结束时复核不变；复制的source目录可直接运行其benchmarks/list-fill/interleaved.py回放。verify仅重新核验已有采样，不重测；普通及-O应给出相同报告。正常克隆运行新任务不依赖旧批次；复核历史产物前需恢复独立归档。全部过程、日志和二进制留在Git之外。
