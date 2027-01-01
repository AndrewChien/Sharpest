# 标量 List 搜索

List<int>、List<byte>、List<char>和List<bool>支持IndexOf(item)及Contains(item)，只查询Count内的有效元素。IndexOf返回最早匹配下标，无匹配或空集合返回-1；Contains返回bool。两者都支持item:具名参数。

在仓库根目录运行：

```powershell
dotnet run --project src/Sharpest.Cli -c Release -- interpret examples/list-search/Program.sp
dotnet run --project src/Sharpest.Cli -c Release -- run examples/list-search/Program.sp --profile release -o artifacts/list-search.exe
```

成功时解释结果与原生退出码均为0。示例覆盖四种元素、向量与尾部长度，以及删除、清空并重用容量后的查询；char比较包括完整16位值和代理码元。

搜索使用临时只读借用，不消费或复制List，不分配查询存储；in接收者可以查询。item求值期间不能修改、移动或释放同一集合。范围重载、用户相等实现及其他元素类型仍未开放。完整规则见[RFC 0204](../../docs/rfcs/0204-list-scalar-search.md)。
