# RFC 0086：严格 UTF-8／UTF-16 转码

状态：原型。关联 RFC 0030、0055；补齐显式编码迁移接口。

## 接口

`lib/Sharpest.Text/UtfTranscoder.sp` 提供源码库 `Sharpest.Text.UtfTranscoder`：

```csharp
bool TryDecodeUtf8(ReadOnlySpan<byte> source, out char[] text, out int errorOffset);
bool TryEncodeUtf8(ReadOnlySpan<char> source, out byte[] bytes, out int errorOffset);
```

显式编译时同时提供 Utf8.sp 和 UtfTranscoder.sp。返回数组唯一拥有；可将 char[] 交给 Utf16String.FromArray，不增加复制。没有隐式改变原生 UTF-8 string 或 Utf16String 的码元存储语义。

## 输入与失败

UTF-8 按 RFC 3629 的 Unicode scalar 编码验证，拒绝过长编码、截断、无效延续字节、代理项及超出 U+10FFFF 的值。失败偏移为无效序列开始处的字节下标，相对传入视图，而不是底层数组。复用 RFC 0030 的 TryDecodeNext。

UTF-16 按 RFC 2781 的代理项配对规则解码；未配对高／低代理项失败，偏移为原视图内首个无效码元下标。失败不做替换、规范化或部分输出。NUL、BOM 字符 U+FEFF、非字符及组合序列保持原码点；不自动添加或删除编码标记。

所有正常路径初始化全部输出。成功 errorOffset=-1；失败数组为空。编码到 UTF-8 时，如果下一码点会使输出长度超过 int.MaxValue，返回 false，并将偏移设为该码点的输入起始码元位置。此限制是输出数组表示能力，不表示输入码点非法。OOM 仍遵守当前原生 panic 终止约定。

## 所有权、资源与实现

接收者只读借用；不转交、修改或保留输入。既有 out 参数规则处理旧输出清理、参数求值和来源保护，返回后输出与输入独立。失败和空成功不申请堆存储；非空成功预先验证并计数，再分配一次精确输出，第二遍写入全部内容，无部分结果数组或临时 UTF 字符串。

UTF-8 到 UTF-16 的码元数不超过输入字节数，因此计数可由输入 int 长度约束。UTF-16 到 UTF-8 在每次累计前检查 `count <= int.MaxValue-width`；宽度为1..4，不发生已检查前的溢出。第一遍不分配输出；第二遍在输入借用仍有效期间重新解码，依赖同一次同步调用内的输入不变性。外部调用者负责既有 C ABI 有效区域和并发访问约定。

这是普通 .sp 源码库实现，复用现有数组、借用、out 和确定性清理。当前先采用标量路径，性能、初始化成本及边界检查由实际 Rust 主对照分析；一次精确分配不等于已证明耗时或进程总内存达到目标。

## 验证

逐字节／逐码元核对成功输出、失败空输出和原始偏移；覆盖整个 Unicode scalar 域、全部单码元、代理项组合边界、每个 UTF-8 字节及各宽度非法边界、切片哨兵、空输入、BOM、NUL、往返与输出独立性。

C# 用严格 UTF8Encoding 作独立 oracle，并运行同一 .sp 源码；HIR 和 native O0／O2 分别验证。既有四种真实资源配置补充成功、失败、空值和旧输出替换轨迹。Rust 采用 from_utf8、decode_utf16 与精确容量输出，核对完整输出、错误偏移、实际模块堆请求及释放。大于 int.MaxValue 的输出不要求在普通测试中申请多 GB 内存；分开记录算术论证与实际执行范围。

保留原始产物与失败，逐轮结果写 docs；不以该功能正确性或布局结论替代全语言运行性能、内存、GC 补充或编译速度验收。
