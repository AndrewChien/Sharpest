# 实例泛型方法

`Slot<T>.Replace<U>` 将拥有者参数 T 与方法参数 U 组合使用。`Slot<Item>` 的替换消费新 Item，返回旧 Item；两个值均按正常作用域清理。`Keep<U>` 是只读实例泛型方法，`Reader.First<T>` 展示显式类型实参与只读视图参数。

```powershell
dotnet run --project src/Sharpest.Cli -c Release -- build examples/instance-generic-methods/Program.sp --profile release -o artifacts/instance-generic-methods.exe
& artifacts/instance-generic-methods.exe
```

成功时退出码为0。本例纳入 `eng/verify.ps1`。模板检查、接收者读写效果及当前限制见 [RFC 0076](../../docs/rfcs/0076-instance-generic-methods.md)。
