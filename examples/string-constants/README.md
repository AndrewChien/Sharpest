# 编译期字符串常量

`Program.sp` 在编译期拼接和插值字符串常量，将它作为参数默认值，并验证从常量建立的普通字符串可以独立追加。成功返回0。读取常量复用既有只读 UTF-8 字面量；动态追加按已有 string 规则申请和释放缓冲区。

在仓库根目录构建编译器后运行：

```powershell
dotnet run --project src/Sharpest.Cli -c Release --no-build -- check examples/string-constants/Program.sp
dotnet run --project src/Sharpest.Cli -c Release --no-build -- interpret examples/string-constants/Program.sp
dotnet run --project src/Sharpest.Cli -c Release --no-build -- run examples/string-constants/Program.sp --profile release
```

支持局部／成员 const string、字符串常量引用、拼接、条件表达式和仅含字符串常量孔的插值，可用于已有普通方法／构造／记录参数默认值。空字符串有效，null／default 常量、非法 UTF-16 代理项、标量格式化孔和调用／普通变量初值会报错。常量不是可借用位置；普通 string 变量仍遵守移动规则。完整契约见 [RFC 0108](../../docs/rfcs/0108-string-constants.md)。
