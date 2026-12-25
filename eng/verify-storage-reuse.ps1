param([string]$OutputDirectory="artifacts/storage-reuse-validation-$(Get-Date -Format 'yyyy-MM-dd-HHmmss')")
$ErrorActionPreference='Stop'
Push-Location (Split-Path -Parent $PSScriptRoot)
try {
    if(Test-Path -LiteralPath $OutputDirectory) { throw "验证目录已存在：$OutputDirectory" }
    New-Item -ItemType Directory -Path $OutputDirectory | Out-Null
    dotnet restore Sharpest.sln --locked-mode
    if($LASTEXITCODE -ne 0) { throw '锁定还原失败。' }
    dotnet build Sharpest.sln -c Release --no-restore
    if($LASTEXITCODE -ne 0) { throw 'Release 构建失败。' }
    $root=(Get-Location).Path
    $files=@(Get-ChildItem src,tests,lib -Recurse -File | Where-Object {
        $_.FullName -notmatch '[\\/](bin|obj)[\\/]' -and ($_.Extension -in @('.cs','.sp','.csproj') -or $_.Name -eq 'packages.lock.json')
    }) + @(Get-Item Directory.Build.props,global.json,Sharpest.sln,eng/verify.ps1) +
        @(Get-ChildItem src/*/bin/Release/net10.0/Sharpest*.dll,tests/*/bin/Release/net10.0/Sharpest*.dll)
    $hashes=[ordered]@{}
    foreach($file in $files | Sort-Object FullName -Unique) {
        $hashes[[IO.Path]::GetRelativePath($root,$file.FullName).Replace('\','/')]=(Get-FileHash $file.FullName -Algorithm SHA256).Hash
    }
    [ordered]@{RecordedAt=[DateTimeOffset]::UtcNow.ToString('o');SHA256=$hashes} |
        ConvertTo-Json -Depth 5 | Set-Content "$OutputDirectory/tested-inputs.json" -Encoding utf8
    & "$PSScriptRoot/verify.ps1" -Configuration Release *> "$OutputDirectory/verify-final.log"
    foreach($entry in $hashes.GetEnumerator()) {
        if((Get-FileHash -LiteralPath $entry.Key -Algorithm SHA256).Hash -ne $entry.Value) { throw "验证期间输入变化：$($entry.Key)" }
    }
    Get-Content "$OutputDirectory/verify-final.log" -Tail 35
} finally { Pop-Location }
