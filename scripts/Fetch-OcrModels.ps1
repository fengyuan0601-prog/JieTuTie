#requires -Version 7.0
# Developer-only provisioning; the application never downloads models.
[CmdletBinding()]
param([string]$Destination = (Join-Path $PSScriptRoot '..\models\ch-v5'))
$ErrorActionPreference = 'Stop'
$Destination = [IO.Path]::GetFullPath($Destination)
if ([IO.Path]::GetPathRoot($Destination) -ne 'E:\') { throw '此工程默认要求把模型下载到 E:，请指定 E: 下的目标目录。' }
New-Item -ItemType Directory -Force -Path $Destination | Out-Null
$manifest = Get-Content -LiteralPath (Join-Path $PSScriptRoot '..\models\models.lock.json') -Raw | ConvertFrom-Json
foreach ($file in $manifest.files) {
    $target = Join-Path $Destination $file.name
    if ((Test-Path -LiteralPath $target) -and ((Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash -eq $file.sha256)) { Write-Host "Verified $($file.name)"; continue }
    $temporary = $target + '.' + [Guid]::NewGuid().ToString('N') + '.partial'
    try {
        Invoke-WebRequest -Uri $file.url -OutFile $temporary
        if ((Get-Item -LiteralPath $temporary).Length -ne $file.size -or (Get-FileHash -LiteralPath $temporary -Algorithm SHA256).Hash -ne $file.sha256) { throw "模型校验失败: $($file.name)" }
        Move-Item -LiteralPath $temporary -Destination $target -Force
        Write-Host "Downloaded and verified $($file.name)"
    } finally { if (Test-Path -LiteralPath $temporary) { Remove-Item -LiteralPath $temporary } }
}
