# RFC 0045：标量 switch 语句

状态：原型。沿用 C# 的 `switch (value) { case constant: ... default: ... }` 语法。

## 范围与执行

选择值支持 `int`、`byte`、`char`、`bool` 和 [RFC 0046](0046-open-domain-enums.md) 的枚举。选择表达式只求值一次，先保存标量结果并结束该完整表达式的临时拥有者，再进入所选分支。空 switch 也必须执行选择表达式及其清理。

支持编译期常量标签、一个分支上的多个标签以及可选的 `default`。常量运算复用标量模式的检查：默认检查常量溢出，显式 `unchecked(...)` 可回绕，标签必须可转换到选择值类型。按转换后的值检查重复标签；`default` 也不得重复。枚举成员可作常量标签，数值别名按转换后的值检查重复。

`default` 的文本位置不改变后备语义。先尝试所有常量标签，没有命中才进入 default；没有 default 且无匹配时，执行 switch 之后的语句。语句不要求穷尽；具备 default，或常量标签覆盖整个标量域时，确定赋值检查不增加不存在的无匹配路径。

```csharp
int result;
switch (state)
{
    default:
        result = -1;
        break;
    case 0:
    case 1:
        result = 7;
        break;
    case 2:
    {
        int next = state + 1;
        result = next;
        break;
    }
}
```

## 控制流、借用与清理

分支不能从可达正常路径直接落到末尾。允许 `break`、`return`、外层循环中的 `continue`、[RFC 0111](0111-goto-case.md) 的 `goto case/default`，以及不能正常结束的循环或条件控制流。可达分支末尾使用专门 LIR 终结符标记，在 CFG 检查中报告 `SHP3026`；不能将其降低为隐式 break 或下一个分支。

`break` 退出最近的循环或 switch。`continue` 跳过 switch 层，继续最近的循环；for 循环仍执行增量表达式，foreach 沿用迭代与释放约定。没有外层循环的 continue 拒绝。解释器和 LIR 分别实现这些控制规则。

进入分支后，局部存储沿用现有块作用域；break、continue、return 均发出退出路径需要的存储结束。已有初始化、移动、借用、最后使用和拥有者释放检查作用于完整 CFG。借用返回分析必须访问选择表达式与所有分支，不能遗漏其中的调用、别名或返回来源。

## 明确的迁移限制

- 当前分支内的局部声明必须放进显式 `{ ... }`。C# 的裸声明可涉及整个 switch 的声明空间，当前未实现这类跨分支局部变量寿命；报告 `SHP3025`，不偷偷改为各分支独立裸作用域。
- 语句的标量模式标签、捕获、when 及守卫 out 局部见 [RFC 0112](0112-switch-label-patterns.md)，字符串内容分类见 [RFC 0109](0109-string-switches.md)。可空与 Option/Result 语句选择分别见 [RFC 0116](0116-nullable-switch-statements.md) 与 [0117](0117-variant-switch-statements.md)；switch 表达式继续按 RFC 0027/0028 工作，各子集按各自契约扩展。
- `SHP3020` 用于无效的选择值或标签常量；`SHP3025` 用于重复或缺失目标标签及未开放的声明作用域；`SHP3026` 用于可达分支末尾。普通 goto 继续通过通用不支持语法诊断拒绝。
- 某些依赖常量传播或来源相关性的合法程序仍可能被确定赋值/所有权检查保守拒绝。当前实现不承诺完整 C# 控制流可接受性。

## 实际迁移输入

[CSV 状态机探针](../../examples/csv-state-machine/README.md)来自固定的 TinyCsvParser `SplitLine` 与 `IsEscapeSequence`。原始源码、上游测试、MIT 许可证和逐文件指纹保存在 [third_party/tinycsvparser](../../third_party/tinycsvparser/upstream.json)。原函数通过原始 C# 模型执行；`.sp` 探针保留原始枚举声明与状态名，显式替换尚未支持的记录构造、错误对象及外层实例依赖，扫描与分支行为保留。

这是推动语言能力的真实叶函数输入，不代表整个 CSV 包已迁移。完整模块仍需继续解决记录/构造、文本与错误契约、泛型映射和 I/O 等缺口。正确性测试与资源轨迹也不替代 Rust 运行性能、内存或编译成本验收。
