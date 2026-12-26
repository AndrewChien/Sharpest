# CSV 实体映射的 Rust 主对照

将两列UTF-16字段映射到同一Int32／bool实体，比较泛型阶段组合与直接解析路径的完整实体／错误输出、布局、实际Windows堆请求和生成代码。Sharpest接口静态分派对照Rust泛型trait；C#编译同一份.sp模块作为补充值语义参考，ResultReference.cs只提供值适配。

```powershell
pwsh -File eng/check-csv-entity-mapping.ps1 -OutputDirectory artifacts/csv-entity-mapping-new
py -X utf8 benchmarks/csv-entity-mapping/verify.py artifacts/csv-entity-mapping-new
py -X utf8 -O benchmarks/csv-entity-mapping/verify.py artifacts/csv-entity-mapping-new
```

输出目录必须全新。脚本锁定还原宿主并构建Sharpest O0／O2及Rust opt-level0／2。Rust使用edition2024、panic=abort、单codegen-unit、target-cpu=x86-64，无LTO／PGO；保存实际工具链版本。Sharpest使用固定LLVM，工具链版本差异需保留。宿主固定.NET10.0.10。

每种实现保存265,978条JSONL完整记录：全部65,536单UTF-16码元分别放入整数列／布尔列、两种映射顺序、边界与符号／空白／NUL／代理项、引号／反转义组合及长输入。每条含映射和直接路径的两个完整结果，每结果为六个int：状态、整数、布尔值、错误记录索引／行号／列号。成功的错误位置统一-1，失败的实体字段统一0；这只是外部比较格式，低层TryMap的部分初始化实体另由模块测试验证。

独立Python重新生成完整输入矩阵，以十进制文法／范围、ASCII布尔token及独立反转义核验C#记录，再检查全部原生记录逐字节一致、实际加载DLL指纹及堆矩阵。gzip只作保存压缩；不能只看摘要而跳过语义核验。

四个DLL各32条HeapAlloc／HeapReAlloc／HeapFree观察，覆盖buffer／direct_buffer、八种数字长度及两种映射顺序。每次构造同一输入、两项范围和scratch；即使数字长度为0，也有4字符True，因此仍有三个非空缓冲区。计入请求和HeapSize／峰值／释放，初始化flags单列比较。此处比较Copy实体，没有人为加入实体堆对象或阻止合法消除；拥有实体的资源轨迹由测试覆盖，不能据本探针推导其Rust总体成本。

Rust的完整Row保留input／ranges／options／record／line，repr(C)的选项、范围及实体与Sharpest核对大小／对齐／偏移。两种视图的长度ABI仍分别为Rust usize与Sharpest i32，Option标签和padding也不是跨语言ABI承诺。配置和结果均为内部值；不将其当成可直接互传的C结构体。

保存实际DLL、对象、生成前后IR及Rust汇编。反汇编必须读取同批实际DLL，Rust始终是主对照；导出可能只是包装器，代码字节数不表示完整任务速度。本入口没有正式计时、进程总内存、GC速度或编译提速结论；非法指针、负列号、坏范围和不足scratch由另外的模块／语言测试处理。逐轮结果见[验证专题](../../docs/2026-12-26-CSV实体映射.md)。

当前编译器可对输入缓冲区的完整标量写入证明消除重复清零：Sharpest输入使用flags0，范围和scratch仍为flags8；实际次数与请求字节继续严格核对。历史产物须使用其对应版本校验器。[独立进程计时](../csv-entity-mapping-timing/README.md)补充父版／候选／Rust交错采样、完整计时输出及逐项回退检查。

[三方原生复核](native-timing/README.md)另提供无CLR宿主、两个实际导出地址、完整计时输出重放及修改前／后／Rust比较，不依赖历史结果目录。旧计时宿主与冻结记录保持原样。
