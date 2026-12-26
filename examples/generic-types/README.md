# 用户泛型类型

`Slot<T>` 的字段直接保存 T。`Slot<int>` 为 Copy 值；`Slot<Item>` 拥有唯一 Item，替换返回旧值，退出时分别清理仍持有的对象。示例同时展示泛型 struct 构造、实例方法与静态泛型方法的组合推断。

```powershell
dotnet run --project src/Sharpest.Cli -c Release -- build examples/generic-types/Program.sp --profile release -o artifacts/generic-types.exe
& artifacts/generic-types.exe
dotnet run --project src/Sharpest.Cli -c Release -- layout examples/generic-types/Program.sp
```

成功返回0。支持边界见 [RFC 0069](../../docs/rfcs/0069-user-generic-types.md)；泛型类型不提供隐式装箱、CLR 泛型元数据或动态接口。
