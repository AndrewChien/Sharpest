# 无捕获委托与 Rust 函数指针对照

`Kernels.sp` 由运行时整数选择两个 static 函数之一，再经禁止内联的 Apply 调用该委托。`GenericKernels.sp` 使用用户泛型 Transform<T> 与 Apply<T> 完成相同任务。原创 `rust.rs` 使用 `fn(i32) -> i32` 作为两种 Sharpest 写法的主对照；三者算术均显式采用 i32 回绕。导出只交换两个整数和一个整数结果，不向外暴露回调 ABI。

在仓库根目录运行：

```powershell
./benchmarks/delegates/Compare-Codegen.ps1
```

需要 Sharpest 构建依赖、Rust MSVC 工具链、PowerShell 和 Visual Studio C++ x64 工具。脚本构建 Release CLI、六种 Sharpest 导出库、四种 Rust 优化对象和可调用库；Probe.cs 对普通／泛型／方法组推断及可选参数任务核对 selector 为 0／1／-1、value 为 int.MinValue／-7／0／4／int.MaxValue 的全部 15 组整数结果，借用返回任务核对下文的 40 组结果，不计时。IR、对象、DLL 和 dumpbin 反汇编留在 Git 忽略的 `artifacts/delegates/`，不依赖历史产物。

最初共用代码节的2026-12-31本机对照使用 Sharpest release profile（LLVM 20.1.2，默认 x86-64）与 rustc 1.98.1、opt-level=2、panic=abort、target-cpu=x86-64。该批实际对象文件显示：

| 路径 | Sharpest 与 Rust 的实际结果 |
| --- | --- |
| Plus／Double | 均为 lea 加 ret，两侧分别使用相同指令字节 |
| Apply | 均为 mov rax,rcx；mov ecx,edx；jmp rax，共 8 字节 |
| 运行时选择入口 | 均为 test、两次地址 lea、cmove、尾跳至 Apply，指令编码及相对重定位形状相同 |
| 分配／释放 | 三个对象均没有堆分配、释放、委托包装或闭包环境符号 |

泛型版本具体化为 Transform<int> 和 Apply<int> 后，有效指令与非泛型版本相同，Apply 也保留 8 字节间接尾调用，没有泛型字典、包装或额外分派层。两种 Sharpest 对象的代码节长度均为 0x49，重定位目标的内部函数编号可不同。

当时 Sharpest 将四个函数放在同一代码节并添加函数对齐填充；Rust 使用分别的 COMDAT 节。因此即使各函数的有效指令序列一致，对象节总大小也不同：本例 Sharpest 为 0x49、Rust 为 0x29，差别是间隔填充。DLL 包含各自不同的链接／运行库组成，不能据此比较完整语言体积。当前独立函数分节结果见下文，保留这组原始布局结果供比较。

这里刻意保留真正的间接尾调用以检查委托表示与调用成本。它不是捕获闭包、动态分派或循环吞吐基准，没有运行时间、峰值内存或编译速度结论，也不据此宣布总体 Rust 目标达成。契约见 [RFC 0140](../../docs/rfcs/0140-noncapturing-delegates.md) 与 [RFC 0141](../../docs/rfcs/0141-generic-delegates.md)，失败和修正见[进度](../../docs/进度.md)。

## 目标类型推断的方法组

`InferredKernels.sp` 由运行时selector选择Keep<T>或Zero<T>，两者和Apply<T>均禁止内联，目标Transform<int>使方法组省略类型实参。`inferred.rs` 使用fn(i32)->i32目标从真正的keep<T>／zero<T: Default>函数推断对应类型。selector为零返回输入，否则返回零；两侧分别核对全部15组完整整数结果。

2026-12-31方法组推断初次实现的实际对象显示：两侧Keep为mov eax,ecx；ret，Zero为xor eax,eax；ret，各3字节；Apply均为8字节间接尾调用，选择入口均为test、两次地址lea、cmove、尾跳。没有字典、环境、包装分配或额外分派层，代码中的实际形参／返回类型已在编译时确定。

当时各函数有效指令字节及相对重定位形状一致，代码节总大小仍有差距：Sharpest为0x49即73字节，Rust分离COMDAT合计0x27即39字节，Sharpest函数对齐间隔贡献34字节。该差距未在方法组推断实现中修复；不能把有效指令一致说成整体体积相同。契约见 [RFC 0144](../../docs/rfcs/0144-method-group-inference.md)。

## 当前独立函数分节

按 [RFC 0145](../../docs/rfcs/0145-native-function-sections.md) 将保留函数独立输出COMDAT后，同一天、同一工具链重新构建及完整整数探针均通过。各函数的有效指令保持一致；脚本现在也读取最终PE，并输出以下不同层次：

| 内核 | 对象.text长度合计 | 最终DLL .text VirtualSize | DLL文件字节 | PE SizeOfImage |
| --- | ---: | ---: | ---: | ---: |
| Sharpest普通委托 | 41 | 89 | 2048 | 12288 |
| Sharpest泛型委托 | 41 | 89 | 2048 | 12288 |
| Rust原函数指针 | 41 | 3544 | 9216 | 24576 |
| Sharpest推断方法组 | 39 | 89 | 2048 | 12288 |
| Rust泛型函数指针 | 39 | 3544 | 9216 | 24576 |

原共用节Sharpest三个对象的.text长度均为73字节，最终DLL代码区也为73字节；独立节消除了对象中的跨函数填充，但链接器按各节对齐重新插入间隔，使本例最终代码区增加16字节。DLL文件大小和映像范围在前后保持不变，没有测量吞吐、实际工作集或峰值内存，不声称本例最终程序缩小或运行加速。

Sharpest现有32字节分支设置及函数对齐保持；Rust两个cdylib的最终PE还包含其链接／运行库内容。上表报告实际产物组成，不据此宣称完整语言内存或部署体积已经优于Rust。真正未引用函数的裁剪效果由RFC中的Dev／Release EXE／DLL专项验证，批次与旧／新比较保留在[进度](../../docs/进度.md)。

## 带来源契约的借用返回

BorrowedKernels.sp 与原创 borrowed.rs 从静态整数视图中选择 First 或 Tail，Apply 通过函数指针借用返回切片。三个辅助函数均禁止内联，避免常量折叠掩盖间接调用和结果表示。Sharpest 用户委托声明 BorrowedFrom(input)，Rust 使用 fn(&[i32])->&[i32]；两侧索引非法均返回-1，辅助切片保留各自安全边界检查。

同一Compare-Codegen.ps1新增sharpest-borrowed与rust-borrowed构建。Probe.cs分别核对selector为int.MinValue／-1／0／1／int.MaxValue、index为int.MinValue／-1／0／1／2／3／4／int.MaxValue的40组完整结果，不计时。实际对象生成代码如下：

| 函数 | Sharpest字节 | Rust字节 | 所见差异 |
| --- | ---: | ---: | --- |
| First | 33 | 46 | i32／usize长度检查、寄存器次序及失败处理不同 |
| Tail | 34 | 48 | 相同指针前移，长度位宽和失败路径不同 |
| Apply | 18 | 18 | 有效字节一致，加载相同表与长度后间接尾跳 |
| 导出选择入口 | 64 | 62 | Sharpest合并符号／长度条件，Rust先检查负数再作无符号比较 |
| 对象.text合计 | 149 | 174 | 不含链接进来的标准库代码，不代表实际吞吐 |

双方Apply均以jmp rax保留真正间接调用，借用结果使用指针／长度寄存器返回，不需要环境或委托包装。Sharpest长度为i32，Rust为usize；失败路径分别使用ExitProcess(70)与Rust slice_index_fail，不把较少失败代码等同于正常路径更快。完整产物与运行库组成不同；本次最终DLL代码区分别224／81208字节，文件3072／114176字节，PE SizeOfImage16384／126976。这些不是等运行库配置下的体积或进程内存比较。

2026-12-31本机使用LLVM20.1.2与rustc1.98.1，Sharpest release profile，Rust opt-level=2／panic=abort，双方目标x86-64。原有普通／泛型／方法组推断内核仍各通过15组结果，代码节合计保持41／39字节。原始产物只留在忽略的artifacts/delegates。没有运行时间、峰值内存、GC或编译速度校准；契约见 [RFC 0149](../../docs/rfcs/0149-delegate-borrowed-results.md)，失败及实际验证边界见[进度](../../docs/进度.md)。

## 委托可选参数

OptionalKernels.sp 的 Transform(value, amount=3) 声明默认值，Plus／Double 目标保留完整双参数签名，Apply 禁止内联并省略 amount。脚本同时生成显式传入3的对应源码；原创 optional.rs 使用 fn(i32,i32)->i32 并显式传入3作为主对照。三库都按原有15组输入核对完整int32结果；显式／省略版本的LLVM IR须相同，不计时。

2026-12-31、上述工具链和优化配置下，三者实际对象中的 Plus／Double 各4字节、Apply 13字节、导出选择入口25字节，.text合计46字节。对应函数重定位前字节一致，入口三个REL32均指向对应目标。Apply以mov edx,3装入默认值并jmp rax真正间接尾调用，没有默认值表、适配器或委托包装。Rust辅助函数节的排列次序不同，不能说整个对象文件相同。

显式／省略Sharpest版本的LLVM IR SHA-256均为7D035DED7A43C2B69BB2AC7751B393966C41AF76F473D9ADDAD8E68CD204D397，最终DLL的89字节.text也完全一致。两种Sharpest DLL各2048字节、PE SizeOfImage12288；Rust DLL为9216字节、SizeOfImage24576，代码区包含其链接／运行库组成，仍不作等运行库体积、进程内存或实际吞吐结论。

契约见 [RFC 0150](../../docs/rfcs/0150-delegate-optional-arguments.md)，[示例](../../examples/delegate-optionals/README.md)组合泛型默认值和借用返回。实际验证范围及失败修正写入[进度](../../docs/进度.md)。
