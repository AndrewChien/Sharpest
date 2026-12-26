# 循环展开的受控诊断

这个入口对同一份 Sharpest 源码使用默认配置、强制8次展开、余数循环前置、两者组合，检查字面量拼接基准中与 Rust 的差距。Rust 是运行性能、内存和生成代码的主对照；每个变体还与默认 Sharpest 同批比较。编译器和内核源码保持一致。

`driver` 在独立构建进程中加载调用者指定的完整 CLI，通过实际随附的 LLVM 20.1.2 设置诊断选项，再调用原 CLI 入口。它记录 LLVM 路径、版本、SHA-256 和选项。选项影响该进程中的所有循环，不是只调整目标哈希循环；LLVM 的 `--help-hidden` 将 `--unroll-count` 说明为测试用途。这个驱动不是生产 CLI 的新接口，也不改变默认优化管线。

需要 Windows x64、项目固定的 .NET SDK／10.0.10 运行时、Rust MSVC 工具链及 Visual Studio `dumpbin.exe`。先正常构建项目，保留所需版本的完整 CLI 输出目录，然后运行：

```powershell
dotnet restore benchmarks/loop-unroll/driver/Driver.csproj --locked-mode
dotnet build benchmarks/loop-unroll/driver/Driver.csproj -c Release --no-restore `
  -o artifacts/unroll-driver

py -X utf8 benchmarks/loop-unroll/study.py prepare `
  --cli src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll `
  --driver artifacts/unroll-driver/Driver.dll `
  --dumpbin 'C:/path/to/dumpbin.exe' `
  --directory artifacts/unroll-study

py -X utf8 benchmarks/loop-unroll/study.py verify artifacts/unroll-study
py -X utf8 -O benchmarks/loop-unroll/study.py verify artifacts/unroll-study
```

`prepare` 拒绝覆盖已有目录，在构建前固定四组配置、完整输入、资源预期和原生计时政策，复制实际 CLI／驱动及相关源码。它构建开发态和发布态共十份库，每份检查214个完整结果，并逐项观察真实 HeapAlloc／HeapReAlloc／HeapFree，先通过相同 IAT 做17 B分配释放正校准。共2,140个原生结果和2,140次带正校准的堆观察；包含完整 UTF-8 字节、长度、越界读取返回值、多种种子的哈希，以及六种动态缓冲区长度。所有变体与 Rust 使用相同逻辑资源模型：静态文本零请求，非空动态路径接管原始数组缓冲区。哈希不代替完整字节检查，堆请求不代替进程总内存。

配置固定如下。开发态不运行 LLVM 优化管线，四组 Sharpest `.text` 必须一致；发布态仍需检查实际 IR 和被执行 DLL 的反汇编，确认主循环确实由4次变为8次，以及余数循环的位置。默认选项和 Rust 的产物还应与所研究的原批次核对，避免把重建差异混入解释。

| 名称 | LLVM 诊断选项 | 本研究的作用 |
| --- | --- | --- |
| default | 无 | 默认 Sharpest 控制 |
| eight | `-unroll-count=8` | 强制展开次数 |
| prolog | `-unroll-runtime-epilog=false` | 禁止把运行时余数循环放到主循环之后 |
| eight-prolog | 上述两个选项 | 检查两项同时改变的结果 |

计时复用已有的[字面量拼接原生宿主及测量器](../string-literal-concat/timing/README.md)。三个比较按固定顺序各采一批，每批加载默认 Sharpest、对应变体和同一 Rust；这里 `before` 表示默认配置，`after` 表示诊断变体，并不表示字面量折叠前后。

```powershell
foreach ($arm in @('eight', 'prolog', 'eight-prolog')) {
  py -X utf8 benchmarks/string-literal-concat/timing/measure.py run `
    artifacts/unroll-study/release/default.dll `
    "artifacts/unroll-study/release/$arm.dll" `
    artifacts/unroll-study/release/rust.dll `
    artifacts/unroll-study/host.exe "artifacts/unroll-timing-$arm"
  if ($LASTEXITCODE -ne 0) { throw "计时失败，保留原批次：$arm" }
  py -X utf8 benchmarks/string-literal-concat/timing/measure.py verify `
    "artifacts/unroll-timing-$arm"
  if ($LASTEXITCODE -ne 0) { throw "复核失败，保留原批次：$arm" }
}
```

每批包含全部28项、七个独立原生进程、每进程8批预热和12组交错样本。实际每个返回值保存并逐一复核；记录实际地址、QPC、线程／进程 CPU、迁移、PID／创建时间和无 CLR 状态。统计、原定31项家族校正及门槛完全继承原入口：变体／Rust各项和聚合上界≤1.10；变体／默认上界≤1.03，非空静态聚合另要求上界<1。三个变体分别作预定比较，不声称跨变体／比较的联合覆盖率，不因某项失败重新采到通过。

结果用于区分可继续研究的机制和应拒绝的全局配置。主循环变短、函数变小或单项胜过 Rust，都不能代替其他路径的回退保护、编译成本、完整工程门禁或跨主机证据。本研究不自动选择或采用生产优化；原始 IR、反汇编、二进制、堆观察和采样仅放忽略目录。
