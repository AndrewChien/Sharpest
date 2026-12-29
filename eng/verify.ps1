param([ValidateSet('Debug', 'Release')][string]$Configuration = 'Release')
$ErrorActionPreference = 'Stop'
Push-Location (Split-Path -Parent $PSScriptRoot)
try {
    dotnet restore Sharpest.sln --locked-mode
    if ($LASTEXITCODE -ne 0) { throw '依赖还原失败。' }
    dotnet build Sharpest.sln -c $Configuration --no-restore -t:Rebuild
    if ($LASTEXITCODE -ne 0) { throw '构建失败。' }
    dotnet test Sharpest.sln -c $Configuration --no-build --no-restore --logger 'trx;LogFileName=sharpest.trx'
    if ($LASTEXITCODE -ne 0) { throw '测试失败。' }
    foreach ($exampleName in @('control-flow', 'structs', 'owned-objects', 'borrowed-objects', 'owned-fields', 'owned-structs', 'partial-owned-fields', 'two-phase-borrows', 'field-assignments', 'assignment-expressions', 'ref-locals', 'borrow-returns', 'arrays', 'array-copy', 'spans', 'owned-arrays', 'lists', 'list-capacity', 'list-clear', 'list-remove-at', 'list-remove-range', 'list-insert', 'into-array', 'iteration', 'borrowed-iteration', 'out-parameters', 'output-declarations', 'variants', 'switch-expressions', 'variant-patterns', 'bytes', 'records', 'nullable', 'interpolation', 'properties-options', 'constructors', 'class-constructors', 'class-auto-properties', 'auto-property-setters', 'init-properties', 'member-initializers', 'ref-structs', 'span-ranges', 'span-fill', 'span-reverse', 'owned-span-reverse', 'stackalloc', 'sequence-equal', 'index-of-any', 'index-of', 'generic-methods', 'generic-types', 'generic-records', 'instance-generic-methods', 'named-arguments', 'optional-arguments', 'constructor-arguments', 'interface-borrows')) {
        dotnet run --project src/Sharpest.Cli -c $Configuration --no-build -- build "examples/$exampleName/Program.sp" --profile release -o "artifacts/verify/$exampleName.exe"
        if ($LASTEXITCODE -ne 0) { throw "原生示例编译失败：$exampleName" }
        & (Join-Path (Get-Location) "artifacts/verify/$exampleName.exe")
        if ($LASTEXITCODE -ne 0) { throw "原生示例结果错误：$exampleName，退出码 $LASTEXITCODE" }
    }
    dotnet run --project src/Sharpest.Cli -c $Configuration --no-build -- build examples/strings/Program.sp --profile release -o artifacts/verify/strings.exe
    if ($LASTEXITCODE -ne 0) { throw 'string 示例编译失败。' }
    & (Join-Path (Get-Location) 'artifacts/verify/strings.exe')
    if ($LASTEXITCODE -ne 0) { throw 'string 示例结果错误。' }
    dotnet run --project src/Sharpest.Cli -c $Configuration --no-build -- build examples/utf8/Program.sp lib/Sharpest.Text/Utf8.sp --profile release -o artifacts/verify/utf8.exe
    if ($LASTEXITCODE -ne 0) { throw 'UTF-8 多文件示例编译失败。' }
    & (Join-Path (Get-Location) 'artifacts/verify/utf8.exe')
    if ($LASTEXITCODE -ne 0) { throw 'UTF-8 多文件示例结果错误。' }
    dotnet run --project src/Sharpest.Cli -c $Configuration --no-build -- build examples/utf8-int32/Program.sp lib/Sharpest.Text/Utf8Parser.sp --profile release -o artifacts/verify/utf8-int32.exe
    if ($LASTEXITCODE -ne 0) { throw 'UTF-8 Int32 多文件示例编译失败。' }
    & (Join-Path (Get-Location) 'artifacts/verify/utf8-int32.exe')
    if ($LASTEXITCODE -ne 0) { throw 'UTF-8 Int32 多文件示例结果错误。' }
    dotnet run --project src/Sharpest.Cli -c $Configuration --no-build -- build examples/int32-records/Program.sp lib/Sharpest.Text/Int32Records.sp lib/Sharpest.Text/Utf8Parser.sp lib/Sharpest.Text/Utf8.sp --profile release -o artifacts/verify/int32-records.exe
    if ($LASTEXITCODE -ne 0) { throw 'Int32 记录多文件示例编译失败。' }
    & (Join-Path (Get-Location) 'artifacts/verify/int32-records.exe')
    if ($LASTEXITCODE -ne 0) { throw 'Int32 记录多文件示例结果错误。' }
    dotnet run --project src/Sharpest.Cli -c $Configuration --no-build -- build examples/fastenshtein/Program.sp modules/Fastenshtein/StaticLevenshtein.sp --profile release -o artifacts/verify/fastenshtein.exe
    if ($LASTEXITCODE -ne 0) { throw 'Fastenshtein 迁移示例编译失败。' }
    & (Join-Path (Get-Location) 'artifacts/verify/fastenshtein.exe')
    if ($LASTEXITCODE -ne 0) { throw 'Fastenshtein 迁移示例结果错误。' }
    dotnet run --project src/Sharpest.Cli -c $Configuration --no-build -- build examples/fastenshtein-reusable/Program.sp modules/Fastenshtein/ReusableLevenshtein.sp --profile release -o artifacts/verify/fastenshtein-reusable.exe
    if ($LASTEXITCODE -ne 0) { throw 'Fastenshtein 可复用示例编译失败。' }
    & (Join-Path (Get-Location) 'artifacts/verify/fastenshtein-reusable.exe')
    if ($LASTEXITCODE -ne 0) { throw 'Fastenshtein 可复用示例结果错误。' }
    dotnet run --project src/Sharpest.Cli -c $Configuration --no-build -- build examples/csv-state-machine/Program.sp examples/csv-state-machine/SplitLine.sp --profile release -o artifacts/verify/csv-state-machine.exe
    if ($LASTEXITCODE -ne 0) { throw 'CSV 状态机探针编译失败。' }
    & (Join-Path (Get-Location) 'artifacts/verify/csv-state-machine.exe')
    if ($LASTEXITCODE -ne 0) { throw 'CSV 状态机探针结果错误。' }
    dotnet run --project src/Sharpest.Cli -c $Configuration --no-build -- build examples/csv-owned-errors/Program.sp modules/TinyCsvParser/CsvMappingError.sp modules/TinyCsvParser/CsvFieldRange.sp modules/TinyCsvParser/CsvOptions.sp modules/TinyCsvParser/CsvTokenizer.sp --profile release -o artifacts/verify/csv-owned-errors.exe
    if ($LASTEXITCODE -ne 0) { throw 'CSV 拥有错误示例编译失败。' }
    & (Join-Path (Get-Location) 'artifacts/verify/csv-owned-errors.exe')
    if ($LASTEXITCODE -ne 0) { throw 'CSV 拥有错误示例结果错误。' }
    dotnet run --project src/Sharpest.Cli -c $Configuration --no-build -- build examples/csv-reader/Program.sp modules/TinyCsvParser/CsvMappingError.sp modules/TinyCsvParser/CsvFieldRange.sp modules/TinyCsvParser/CsvOptions.sp modules/TinyCsvParser/CsvTokenizer.sp modules/TinyCsvParser/CsvBufferReader.sp --profile release -o artifacts/verify/csv-reader.exe
    if ($LASTEXITCODE -ne 0) { throw 'CSV 缓冲区读取器示例编译失败。' }
    & (Join-Path (Get-Location) 'artifacts/verify/csv-reader.exe')
    if ($LASTEXITCODE -ne 0) { throw 'CSV 缓冲区读取器示例结果错误。' }
    dotnet run --project src/Sharpest.Cli -c $Configuration --no-build -- build examples/csv-fields/Program.sp modules/TinyCsvParser/CsvMappingError.sp modules/TinyCsvParser/CsvFieldRange.sp modules/TinyCsvParser/CsvOptions.sp modules/TinyCsvParser/CsvTokenizer.sp modules/TinyCsvParser/CsvBufferReader.sp --profile release -o artifacts/verify/csv-fields.exe
    if ($LASTEXITCODE -ne 0) { throw 'CSV 字段取值示例编译失败。' }
    & (Join-Path (Get-Location) 'artifacts/verify/csv-fields.exe')
    if ($LASTEXITCODE -ne 0) { throw 'CSV 字段取值示例结果错误。' }
    dotnet run --project src/Sharpest.Cli -c $Configuration --no-build -- build examples/utf16-string/Program.sp lib/Sharpest.Text/Utf16String.sp modules/TinyCsvParser/CsvMappingError.sp modules/TinyCsvParser/CsvFieldRange.sp modules/TinyCsvParser/CsvOptions.sp modules/TinyCsvParser/CsvTokenizer.sp modules/TinyCsvParser/CsvBufferReader.sp modules/TinyCsvParser/CsvFieldValues.sp --profile release -o artifacts/verify/utf16-string.exe
    if ($LASTEXITCODE -ne 0) { throw 'UTF-16 拥有文本与 CSV 示例编译失败。' }
    & (Join-Path (Get-Location) 'artifacts/verify/utf16-string.exe')
    if ($LASTEXITCODE -ne 0) { throw 'UTF-16 拥有文本与 CSV 示例结果错误。' }
    dotnet run --project src/Sharpest.Cli -c $Configuration --no-build -- build examples/csv-int32/Program.sp lib/Sharpest.Text/Utf16Parser.sp modules/TinyCsvParser/CsvMappingError.sp modules/TinyCsvParser/CsvFieldRange.sp modules/TinyCsvParser/CsvOptions.sp modules/TinyCsvParser/CsvTokenizer.sp modules/TinyCsvParser/CsvBufferReader.sp --profile release -o artifacts/verify/csv-int32.exe
    if ($LASTEXITCODE -ne 0) { throw 'CSV UTF-16 整数示例编译失败。' }
    & (Join-Path (Get-Location) 'artifacts/verify/csv-int32.exe')
    if ($LASTEXITCODE -ne 0) { throw 'CSV UTF-16 整数示例结果错误。' }
    dotnet run --project src/Sharpest.Cli -c $Configuration --no-build -- build examples/csv-row/Program.sp lib/Sharpest.Text/Utf16String.sp modules/TinyCsvParser/CsvRow.sp modules/TinyCsvParser/CsvOptions.sp modules/TinyCsvParser/CsvFieldRange.sp --profile release -o artifacts/verify/csv-row.exe
    if ($LASTEXITCODE -ne 0) { throw 'CSV 行视图与拥有文本示例编译失败。' }
    & (Join-Path (Get-Location) 'artifacts/verify/csv-row.exe')
    if ($LASTEXITCODE -ne 0) { throw 'CSV 行视图与拥有文本示例结果错误。' }
    dotnet run --project src/Sharpest.Cli -c $Configuration --no-build -- build examples/csv-row-reader/Program.sp lib/Sharpest.Text/Utf16String.sp modules/TinyCsvParser/CsvRow.sp modules/TinyCsvParser/CsvBufferReader.sp modules/TinyCsvParser/CsvTokenizer.sp modules/TinyCsvParser/CsvOptions.sp modules/TinyCsvParser/CsvFieldRange.sp modules/TinyCsvParser/CsvMappingError.sp --profile release -o artifacts/verify/csv-row-reader.exe
    if ($LASTEXITCODE -ne 0) { throw 'CSV 行读取与保存示例编译失败。' }
    & (Join-Path (Get-Location) 'artifacts/verify/csv-row-reader.exe')
    if ($LASTEXITCODE -ne 0) { throw 'CSV 行读取与保存示例结果错误。' }
    dotnet run --project src/Sharpest.Cli -c $Configuration --no-build -- build examples/csv-conversions/Program.sp lib/Sharpest.Text/Utf16Parser.sp modules/TinyCsvParser/CsvMappingError.sp modules/TinyCsvParser/CsvFieldRange.sp modules/TinyCsvParser/CsvOptions.sp modules/TinyCsvParser/CsvTokenizer.sp modules/TinyCsvParser/CsvBufferReader.sp --profile release -o artifacts/verify/csv-conversions.exe
    if ($LASTEXITCODE -ne 0) { throw 'CSV 默认字段转换示例编译失败。' }
    & (Join-Path (Get-Location) 'artifacts/verify/csv-conversions.exe')
    if ($LASTEXITCODE -ne 0) { throw 'CSV 默认字段转换示例结果错误。' }
    dotnet run --project src/Sharpest.Cli -c $Configuration --no-build -- build examples/csv-ordinal-tokens/Program.sp lib/Sharpest.Text/Utf16Parser.sp modules/TinyCsvParser/OrdinalBoolConverter.sp modules/TinyCsvParser/CsvMappingError.sp modules/TinyCsvParser/CsvFieldRange.sp modules/TinyCsvParser/CsvOptions.sp modules/TinyCsvParser/CsvTokenizer.sp modules/TinyCsvParser/CsvBufferReader.sp --profile release -o artifacts/verify/csv-ordinal-tokens.exe
    if ($LASTEXITCODE -ne 0) { throw 'CSV ordinal token 示例编译失败。' }
    & (Join-Path (Get-Location) 'artifacts/verify/csv-ordinal-tokens.exe')
    if ($LASTEXITCODE -ne 0) { throw 'CSV ordinal token 示例结果错误。' }
    dotnet run --project src/Sharpest.Cli -c $Configuration --no-build -- build examples/interface-constraints/Program.sp modules/TinyCsvParser/CsvFieldConverters.sp lib/Sharpest.Text/Utf16Parser.sp --profile release -o artifacts/verify/interface-constraints.exe
    if ($LASTEXITCODE -ne 0) { throw '接口约束字段转换示例编译失败。' }
    & (Join-Path (Get-Location) 'artifacts/verify/interface-constraints.exe')
    if ($LASTEXITCODE -ne 0) { throw '接口约束字段转换示例结果错误。' }
    dotnet run --project src/Sharpest.Cli -c $Configuration --no-build -- build examples/zero-sized/Program.sp --profile release -o artifacts/verify/zero-sized.exe
    if ($LASTEXITCODE -ne 0) { throw '零大小值示例编译失败。' }
    & (Join-Path (Get-Location) 'artifacts/verify/zero-sized.exe')
    if ($LASTEXITCODE -ne 0) { throw '零大小值示例结果错误。' }
    dotnet run --project src/Sharpest.Cli -c $Configuration --no-build -- build examples/csv-field-mapping/Program.sp modules/TinyCsvParser/CsvFieldMapping.sp modules/TinyCsvParser/CsvFieldConverters.sp modules/TinyCsvParser/CsvRow.sp modules/TinyCsvParser/CsvOptions.sp modules/TinyCsvParser/CsvFieldRange.sp lib/Sharpest.Text/Utf16Parser.sp lib/Sharpest.Text/Utf16String.sp --profile release -o artifacts/verify/csv-field-mapping.exe
    if ($LASTEXITCODE -ne 0) { throw 'CSV 泛型列映射示例编译失败。' }
    & (Join-Path (Get-Location) 'artifacts/verify/csv-field-mapping.exe')
    if ($LASTEXITCODE -ne 0) { throw 'CSV 泛型列映射示例结果错误。' }
    dotnet run --project src/Sharpest.Cli -c $Configuration --no-build -- build examples/csv-entity-mapping/Program.sp modules/TinyCsvParser/CsvEntityMapping.sp modules/TinyCsvParser/CsvFieldMapping.sp modules/TinyCsvParser/CsvFieldConverters.sp modules/TinyCsvParser/CsvRow.sp modules/TinyCsvParser/CsvOptions.sp modules/TinyCsvParser/CsvFieldRange.sp modules/TinyCsvParser/CsvBufferReader.sp modules/TinyCsvParser/CsvTokenizer.sp modules/TinyCsvParser/CsvMappingError.sp lib/Sharpest.Text/Utf16Parser.sp lib/Sharpest.Text/Utf16String.sp --profile release -o artifacts/verify/csv-entity-mapping.exe
    if ($LASTEXITCODE -ne 0) { throw 'CSV实体映射示例编译失败。' }
    & (Join-Path (Get-Location) 'artifacts/verify/csv-entity-mapping.exe')
    if ($LASTEXITCODE -ne 0) { throw 'CSV实体映射示例结果错误。' }
    dotnet run --project src/Sharpest.Cli -c $Configuration --no-build -- build examples/utf-transcode/Program.sp lib/Sharpest.Text/UtfTranscoder.sp lib/Sharpest.Text/Utf8.sp lib/Sharpest.Text/Utf16String.sp --profile release -o artifacts/verify/utf-transcode.exe
    if ($LASTEXITCODE -ne 0) { throw 'UTF 转码示例编译失败。' }
    & (Join-Path (Get-Location) 'artifacts/verify/utf-transcode.exe')
    if ($LASTEXITCODE -ne 0) { throw 'UTF 转码示例结果错误。' }
    dotnet run --project src/Sharpest.Cli -c $Configuration --no-build -- build examples/utf-transcode-buffer/Program.sp lib/Sharpest.Text/UtfTranscoder.sp lib/Sharpest.Text/Utf8.sp --profile release -o artifacts/verify/utf-transcode-buffer.exe
    if ($LASTEXITCODE -ne 0) { throw '调用者缓冲区转码示例编译失败。' }
    & (Join-Path (Get-Location) 'artifacts/verify/utf-transcode-buffer.exe')
    if ($LASTEXITCODE -ne 0) { throw '调用者缓冲区转码示例结果错误。' }
    dotnet restore examples/utf-transcode-buffer/host/Host.csproj --locked-mode
    if ($LASTEXITCODE -ne 0) { throw '外部缓冲区转码宿主还原失败。' }
    dotnet run --project src/Sharpest.Cli -c $Configuration --no-build -- build-library examples/utf-transcode-buffer/Api.sp lib/Sharpest.Text/UtfTranscoder.sp lib/Sharpest.Text/Utf8.sp --export decode=Sharpest.Text.Native.Api.Decode --export encode=Sharpest.Text.Native.Api.Encode --profile release -o artifacts/verify/utf-transcode-buffer.dll
    if ($LASTEXITCODE -ne 0) { throw '外部缓冲区转码 DLL 编译失败。' }
    dotnet run --project examples/utf-transcode-buffer/host -c $Configuration --no-restore -- artifacts/verify/utf-transcode-buffer.dll
    if ($LASTEXITCODE -ne 0) { throw '外部缓冲区转码宿主结果错误。' }
    dotnet run --project src/Sharpest.Cli -c $Configuration --no-build -- build examples/int32-buffer/Program.sp examples/int32-buffer/Api.sp --profile release -o artifacts/verify/int32-buffer.exe
    if ($LASTEXITCODE -ne 0) { throw 'Int32 缓冲区示例编译失败。' }
    & (Join-Path (Get-Location) 'artifacts/verify/int32-buffer.exe')
    if ($LASTEXITCODE -ne 0) { throw 'Int32 缓冲区示例结果错误。' }
    dotnet restore examples/int32-buffer/host/Host.csproj --locked-mode
    if ($LASTEXITCODE -ne 0) { throw '外部 Int32 缓冲区宿主还原失败。' }
    dotnet run --project src/Sharpest.Cli -c $Configuration --no-build -- build-library examples/int32-buffer/Api.sp --export transform=Sharpest.Numerics.Native.Api.Transform --profile release -o artifacts/verify/int32-buffer.dll
    if ($LASTEXITCODE -ne 0) { throw '外部 Int32 缓冲区 DLL 编译失败。' }
    dotnet run --project examples/int32-buffer/host -c $Configuration --no-restore -- artifacts/verify/int32-buffer.dll
    if ($LASTEXITCODE -ne 0) { throw '外部 Int32 缓冲区宿主结果错误。' }
    Write-Output '验证通过：构建、回归套件与原生示例。'
}
finally { Pop-Location }
