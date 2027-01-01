# 泛型无参构造

`where T : new()` 允许工厂在泛型体内使用 `new T()` 或目标类型 `new()`。具体化后沿现有构造路径生成直接原生调用，无须运行时反射或泛型工厂字典。

在仓库根目录运行：

```powershell
dotnet run --project src/Sharpest.Cli -c Release -- interpret examples/generic-construction/Program.sp
dotnet run --project src/Sharpest.Cli -c Release -- run examples/generic-construction/Program.sp --profile release -o artifacts/generic-construction.exe
```

成功时解释结果与原生退出码均为 0。示例组合 class 工厂、泛型 struct 工厂、无捕获方法组，以及带显式无参构造函数的 unmanaged struct。`new T()` 会调用实际构造函数，`default(T)` 保留零值语义；示例中两者分别得到 Value 为 7 和 0 的 Counter。

`new()` 必须是最后一个约束，不能再与 struct／unmanaged 同时声明；这两类约束已提供无参构造入口。class 的显式构造须为 public 且形参数量为零，可选形参或 internal／private 构造不满足要求。实际构造仍检查拥有字段完整初始化和清理；本特性不赋予泛型 T 可复制或合法默认值。规则见 [RFC 0202](../../docs/rfcs/0202-generic-construction.md)。通过接口 set/init 初始化泛型新对象另见 [RFC 0234](../../docs/rfcs/0234-interface-init-initializers.md)和[接口 init 示例](../interface-init/README.md)。
