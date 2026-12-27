# 拥有元素原地反转对照

Rust 主对照使用 `slice::reverse`，覆盖唯一 `Box<i32>` 句柄和 `repr(C)` 内嵌含 Box 的 Entry。Sharpest 使用唯一 class 及带拥有字段的 struct，通过 List 的有效前缀取得视图。两侧均完整构造 length+2 个元素，只反转中间 length 个元素，禁止内联的 fold 消费两侧哨兵与每个字段，最后释放全部子对象和容器缓冲区。

从根目录执行，需要 Windows x64、MSVC、rustc 和已构建的 Sharpest CLI：

```powershell
py -B -X utf8 benchmarks/owned-span-reverse/study.py prepare src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll artifacts/owned-reverse-new
py -B -X utf8 benchmarks/owned-span-reverse/study.py verify artifacts/owned-reverse-new
py -B -O -X utf8 benchmarks/owned-span-reverse/study.py verify artifacts/owned-reverse-new
```

输出目录必须不存在。脚本保存实际源码、编译器／工具链身份、O0／O2 四库、完整返回、IAT HeapAlloc／HeapFree 观察、IR 和反汇编；verify 独立重建完整输入与 Python oracle，核对记录后重新加载四库调用。

固定布局中，Leaf／Box 句柄步长8 B，含句柄与 int 的 Entry 步长16 B。每个完整任务应有一次精确的 `(length+2)*stride` 缓冲区请求、length+2 次各4 B的子对象请求；累计与峰值请求均为 `(length+2)*(stride+4)`，全部释放，不发生重分配。保留两侧实际的 flags0／8 差异。17 B 正校准用于检查观察链路。

该入口不计时，也不依赖历史结果目录。所观察内存只含目标模块的用户堆请求，不含分配器元数据、线程栈或进程总内存。导出区间可能含跳板／对齐，需要同时检查实际 worker；代码长度不能推导速度。契约见 [RFC 0085](../../docs/rfcs/0085-span-reverse.md)，Copy 反转与历史镜像计时见[原反转入口](../span-reverse/README.md)。
