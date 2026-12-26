# 字符串字面量拼接原生计时

同一无 CLR 的 Rust 宿主加载折叠前 Sharpest、折叠后 Sharpest 和 Rust 原生库。主报告为折叠后／Rust，折叠前用于检查优化收益和已有路径回退。输入库来自上级 `recheck.py prepare`；先验证完整内容与实际堆，再进行计时。

```powershell
rustc benchmarks/string-literal-concat/timing/main.rs --edition=2024 `
  -C opt-level=2 -C panic=abort -C target-cpu=x86-64 `
  --emit=link,obj,llvm-ir,asm -o artifacts/literal-host.exe

py -X utf8 benchmarks/string-literal-concat/timing/measure.py run `
  artifacts/literal-concat/release/before.dll `
  artifacts/literal-concat/release/after.dll `
  artifacts/literal-concat/release/rust.dll `
  artifacts/literal-host.exe artifacts/literal-timing

py -X utf8 benchmarks/string-literal-concat/timing/measure.py verify artifacts/literal-timing
py -X utf8 -O benchmarks/string-literal-concat/timing/measure.py verify artifacts/literal-timing
```

`run` 拒绝覆盖目录，复制实际库／宿主，先固定输入、SHA-256和统计政策，再顺序启动七个独立原生进程。每进程覆盖全部28项、每项8次完整批次预热和12个交错样本，模块加载顺序轮换，样本顺序按固定种子打乱。28项包括14种非空静态配置、4种空／无效kind配置、10种动态接管配置；每种形状含7与int.MinValue两个seed。静态每批262,144次调用；动态按固定公式分配批次长度，不采后调节。只采一批，保留未通过项。

计时包括实际C ABI调用、完整字节哈希、必要分配／清理及每个返回值写入预分配缓冲区，排除进程启动、加载、输入读取、预热、结果校验与序列化。每个被计时返回值原样保存并压缩，重放逐一校验；同时记录QPC、线程／进程CPU时间、CPU编号、PID／创建时间、模块基址、两个实际导出地址、宿主循环地址及无CLR状态。完整字节值与堆请求另由上级入口验证，哈希仍有碰撞可能，不代替字节检查。

每案例先取进程内12个配对样本对数比的中位数，再对七个进程计算几何均值；静态、空、动态三个聚合在进程内对各自案例等权。使用既有bootstrap组成枚举器的1,716种七进程多项式组成，权重总计7^7。每个比较分别对28项和3个聚合按31项家族校正单侧下／上界，不声称不同比较间有联合覆盖率。

预定门槛为：折叠后／Rust每项及聚合上界≤1.10；折叠后／折叠前每项及聚合上界≤1.03，非空静态聚合另要求上界<1。所有失败均进入结果，不以聚合掩盖单项。空调用可能主要反映C ABI调用、代码位置和宿主存储成本；默认记录CPU迁移，不将未隔离的时序变化唯一归因于某项机器码差异。

原始证据只放忽略目录。测量器复用 `benchmarks/interface-borrows/timing/measure.py` 的原生PE读取及 `eng/analyze-fastenshtein-costs.py` 的bootstrap组成枚举，均为普通源码依赖，不读取历史结果目录。此入口不包含进程总内存、GC、编译速度或全语言验收。
