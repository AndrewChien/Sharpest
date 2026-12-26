# 字符串字面量拼接复核

根据设计第 8.2 节，比较 Sharpest 父版、新版和 Rust `concat!` 的静态文本。Rust 是性能、内存和生成代码的主对照。`recheck.py` 入口验证完整内容、实际堆请求与代码生成；独立原生计时见 [timing](timing/README.md)。两条入口均不产生全语言达标结论。

需要 Windows x64、项目固定的 .NET SDK／10.0.10 运行时、Rust MSVC 工具链和 Visual Studio `dumpbin.exe`。先构建两个版本的 CLI，各自保留完整输出目录；父版必须没有字面量拼接折叠。入口显式接受 CLI 路径，普通源码检出无需历史 `benchmarks/results`。

```powershell
py -X utf8 benchmarks/string-literal-concat/recheck.py prepare `
  --before-cli C:/sharpest-before/sharpest.dll `
  --after-cli src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll `
  --dumpbin 'C:/path/to/dumpbin.exe' `
  --directory artifacts/literal-concat

py -X utf8 benchmarks/string-literal-concat/recheck.py verify --directory artifacts/literal-concat
py -X utf8 -O benchmarks/string-literal-concat/recheck.py verify --directory artifacts/literal-concat
```

`prepare` 拒绝覆盖目录，在构建前保存独立预期和资源模型；同次构建 O0／O2 的三方共六份库，保存源码、工具版本、命令退出码、IR、Rust 汇编及实际 DLL 反汇编。每份库执行 214 项：八种静态文本及两个无效 kind 的长度、全部 UTF-8 字节、两个 EOF 位置，五种种子的完整字节哈希，以及六档动态数组长度。字节检查避免只用哈希代替内容核对。

每项另由独立 .NET 宿主加载实际 DLL、预热核值，并先经同一 IAT 做 17 B 分配／释放正校准，再观察任务本身的 HeapAlloc／HeapReAlloc／HeapFree。复用已有堆观察器；宿主固定 10.0.10，校验输出、请求次数／字节、峰值、剩余块及 DLL SHA-256。父版嵌套连接的临时缓冲区按 RFC 0033 保留到完整表达式结束；新版与 Rust 静态文本零请求。动态对照通过 `FromUtf8`／`String::from_utf8` 接管数组，两方非空时各一次原始缓冲区请求，用于确认真实路径继续可见。

`verify` 只读检查严格文件清单和 SHA-256，独立重建全部输入／结果与资源模型。原始产物仅存忽略目录。HeapSize 是 allocator 报告块大小，不能当作工作集或提交页；完整 DLL 还包含两方不同的运行库，文件大小不能直接证明全局体积优劣。
