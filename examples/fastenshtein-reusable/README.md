# 可复用编辑距离

从仓库根目录执行：

```powershell
dotnet run --project src/Sharpest.Cli -c Release --no-build -- build examples/fastenshtein-reusable/Program.sp modules/Fastenshtein/ReusableLevenshtein.sp --profile release -o artifacts/fastenshtein-reusable.exe
./artifacts/fastenshtein-reusable.exe
```

成功以 0 退出。示例先创建拥有输入副本和工作行的对象，再修改原输入，连续比较相同、变长和空查询，最后读取存储长度。创建之后的查询复用既有 int[]，不为每次距离计算建立新的工作行。

迁移契约和限制见[模块说明](../../modules/Fastenshtein/README.md)；实例方法及只读协议见 [RFC 0044](../../docs/rfcs/0044-instance-receivers.md)。
