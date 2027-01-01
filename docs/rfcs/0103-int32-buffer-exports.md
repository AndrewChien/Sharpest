# RFC 0103：同步 Int32 缓冲区的 C ABI 导出

状态：实验，尚未冻结为 1.0 规范。扩展 RFC 0041、0042、0043、0088，对应设计第 14.3 节与 E07。

## 签名与存储

原生导出新增按值 `ReadOnlySpan<int>` 和 `Span<int>` 参数。本 RFC 的基础版本返回值限 `int/void`，标量参数限按值 `int` 与复制输出的 `out int`；后续按值数值标量参数与返回值扩展见 [RFC 0250](0250-numeric-scalar-exports.md)，其余数值复制输出由 [RFC 0252](0252-numeric-copyout-exports.md) 定义。全部数值视图元素与目标对齐的后续扩展见 [RFC 0251](0251-numeric-buffer-exports.md)。Sharpest 源码沿用 C# 视图语法，存储与寿命规则保持现有同步借用契约。

```csharp
public static int Transform(ReadOnlySpan<int> source, Span<int> destination,
    int seed, out int written, out int checksum);
```

Windows x64 C 边界按源码次序展开为：

```c
int32_t transform(const int32_t *source, int32_t source_length,
    int32_t *destination, int32_t destination_length, int32_t seed,
    int32_t *written, int32_t *checksum);
```

整数元素为 4 B 小端二进制补码，长度为有符号 32 位**元素数量**。不传内部 Span 聚合，不隐式分配、复制或固定缓冲区。调用者拥有存储，并保证每个非空完整区域位于同一活跃分配内，已初始化、有效且在同步调用期间地址稳定。可写区域必须可读写，并且没有冲突的并发访问。普通 int 运算保持 Sharpest 既有的模 2^32 语义。

## 描述符与别名

函数体执行、构造内部视图和任何外部存储访问之前，包装器统一检查：

1. 所有视图长度非负；正长度指针非 null。
2. 每个 int 视图指针 4 B 对齐；char 仍要求 2 B 对齐。包括非 null 的零长度指针。null 零长度合法。
3. 每个 out int 指针非 null 且 4 B 对齐。
4. **含 int 视图或可写视图的导出**中，全部视图的半开字节范围 `[address,address+length*elementSize)` 不得无符号 64 位回绕。长度先扩展至 i64，再乘 1/2/4；不能先在 i32 内乘元素大小。
5. 任意两个非空视图，只要至少一个可写，其字节范围不得重叠，包括 int／char／byte 混合。只读视图间允许相同、部分或嵌套重叠。

违规以 panic 70 终止，即使参数未被函数体使用也检查。范围计算使用整数地址；不解引用、不作 inbounds 或 noalias 承诺。检查不证明存储存在或访问权限；调用者仍承担完整区域有效性。相邻非空区域合法；空区域不占范围，可以位于其他视图内或指向对齐的保护页。

本 RFC 扩展的只读 int 接口也检查完整范围回绕。不含 int 且全为只读的既有 byte／char 导出保持原有生成路径及契约，不追溯增加新检查。

out int 继续使用独立的内部槽，正常返回后按源码参数次序复制。外部 out 地址不参与视图重叠限制，可以彼此同址或覆盖输入／目标。后复制的值覆盖前值；调用者必须提供完整可写的 4 B 区域。这些复制非原子。Span 的元素写入直接作用于宿主存储；业务失败不自动回滚，panic 不展开到宿主栈或保证复制输出。

仍不开放 `ref/in/out` 视图句柄、bool／拥有元素／用户 struct 的外部 ABI、拥有句柄或借用返回。此功能不是一般 FFI 或 CLR／BCL 兼容实现。

## 示例与对照

[整数批处理示例](../../examples/int32-buffer/README.md)逐项计算 `source[i]*33+seed+i`，累加 checksum，一次返回完整输出。容量不足时返回 0、written=0、checksum=seed，并保持目标；成功返回 1。容量失败的保持来自算法先检查容量，不是所有导出的通用承诺。out 覆盖视图仍会执行最后的复制。

.NET 宿主必须显式固定数组至返回，或提供寿命足够的已初始化原生／栈存储。Rust 主对照检查相同的原始描述符后才创建切片；空切片不从 null 构造，切片借用结束后再通过原始指针顺序复制 out，允许合法别名。

## 验收范围

O0／O2 覆盖整数极值与回绕、完整输出与哨兵、容量失败、只读共享、可写／只读混合、栈上传参、相邻／空区域、双侧保护页、out 同址与覆盖视图。非法形状、所有相关混合重叠与 64 位回绕使用独立子进程，分别调用实际访问和未使用参数的函数，要求先于外部访问退出 70。旧 byte／char／标量 ABI 进行父版产物回归。

Rust 对照核对完整值、实际生成代码和目标分配入口。功能、零目标分配路径与代码检查不能替代经资格验证的时间、栈、进程内存和编译速度测量，也不证明批量调用一定快于逐次调用或 GC 对照。
