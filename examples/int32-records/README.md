# 从 .NET 调用 Sharpest 文件解析模块

这个示例把实际文件读入一个 .NET byte 数组，在同步原生调用期间固定该数组，将同一缓冲区交给 Sharpest 解析。输入不需要按元素跨边界调用或重新打包为整数。

每条记录为 `UTF-8 标签<TAB>十进制 Int32`，使用 LF 或 CRLF 换行，末行可以不带换行。空输入成功；空行、空标签、非法 UTF-8、数字或累计和溢出均失败。失败输出为零，ErrorOffset 指向第一条错误记录的起始字节。详细文法和 ABI 有效期见 [RFC 0041](../../docs/rfcs/0041-readonly-buffer-exports.md)。

从仓库根目录执行：

```powershell
dotnet build Sharpest.sln -c Release --no-restore
dotnet src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll build-library examples/int32-records/Api.sp lib/Sharpest.Text/Int32Records.sp lib/Sharpest.Text/Utf8Parser.sp lib/Sharpest.Text/Utf8.sp --export summarize=Sharpest.Records.Api.Summarize --profile release -o artifacts/records.dll
dotnet run --project examples/int32-records/host -c Release -- artifacts/records.dll examples/int32-records/sample.tsv
```

`sample.tsv` 的结果为 `{"Success":true,"Sum":9,"Count":3,"ErrorOffset":-1}`，宿主以 0 退出。数据失败时输出 JSON 并以 1 退出。文件读取失败沿用 .NET 宿主异常行为。

`Program.sp` 是不依赖宿主文件 IO 的原生示例，纳入 `eng/verify.ps1`。宿主仅负责 File.ReadAllBytes、固定和展示结果，Sharpest DLL 不依赖 CLR 或扫描托管堆。当前适配器为每个结果字段单独调用并重新扫描数据；宿主文件读取、固定句柄及输出分配不属于解析器“无额外堆分配”的范围。
