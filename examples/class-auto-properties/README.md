# class 的仅 get 自动属性

示例展示普通／泛型 class 的构造赋值、具名参数、拥有数组属性的共享视图，以及最后一次借用读取后的拥有者替换。

```powershell
dotnet run --project src/Sharpest.Cli -c Release -- build examples/class-auto-properties/Program.sp --profile release -o artifacts/class-auto-properties.exe
./artifacts/class-auto-properties.exe
```

成功退出码为 0。自动属性直接占用字段存储，Copy 读取产生快照；拥有属性不能被移出，也不能通过它修改数组或可达对象。显式构造之外不能赋值，包括对象初始化器。当前不支持 set／init、属性声明初值、静态和 ref 自动属性。契约见 [RFC 0097](../../docs/rfcs/0097-class-auto-properties.md)。
