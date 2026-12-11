<#
  把上游 zro-zro-zro-zro/Ignition 的 main 同步进本仓库，然后重建简体中文语言包。

  做三件事：
  1. 取上游 main 的最新提交，和 .zh-upstream 里记的比对，没变就跳过。
  2. 有变化：工作区整体切到上游内容（历史也跟着重置，保持一条干净的上游基线），
     再把中文资产（lang/zh.txt、tools/、本工作流）放回去，重建语言包、给 Lang.cs 补 zh。
  3. 提交并 push 到 main，供构建 job 使用。

  有任何一步不成立就直接失败退出，不会把仓库推成半成品。
#>
[CmdletBinding()]
param(
    [switch]$Force
)

$ErrorActionPreference = 'Stop'
$utf8 = New-Object System.Text.UTF8Encoding($false)

function Run-Git {
    param([string[]]$a)
    & git @a
    if ($LASTEXITCODE -ne 0) { throw ("git " + ($a -join ' ') + " 失败，退出码 $LASTEXITCODE") }
}
function Set-Output([string]$k, [string]$v) {
    if ($env:GITHUB_OUTPUT) { Add-Content -LiteralPath $env:GITHUB_OUTPUT -Value "$k=$v" }
    Write-Output "$k=$v"
}

$assets = @('lang/zh.txt', 'tools/zh-build.ps1', 'tools/zh-sync.ps1', '.github/workflows/zh-sync.yml')

Run-Git @('config', 'user.name', 'Ignition 简体中文')
Run-Git @('config', 'user.email', 'w-noah@users.noreply.github.com')

& git remote remove upstream 2>$null | Out-Null
Run-Git @('remote', 'add', 'upstream', 'https://github.com/zro-zro-zro-zro/Ignition.git')
Run-Git @('fetch', '--no-tags', 'upstream', 'main')

$up = (& git rev-parse upstream/main).Trim()
$prev = (& git rev-parse HEAD).Trim()
Write-Output "上游最新: $up"
Write-Output "本地当前: $prev"

$stamp = ''
if (Test-Path -LiteralPath '.zh-upstream') { $stamp = (Get-Content -LiteralPath '.zh-upstream' -Raw).Trim() }
if (-not $Force -and $stamp -eq $up) {
    Write-Output "已经和上游 $up 同步过，跳过"
    Set-Output 'changed' 'false'
    Set-Output 'upstream' $up
    exit 0
}

# 备份中文资产，切到上游内容后放回
$tmp = Join-Path $env:RUNNER_TEMP 'zh-assets'
if (-not $tmp) { $tmp = Join-Path ([IO.Path]::GetTempPath()) 'zh-assets' }
if (Test-Path $tmp) { Remove-Item $tmp -Recurse -Force }
New-Item -ItemType Directory -Force -Path $tmp | Out-Null
foreach ($f in $assets) {
    if (Test-Path -LiteralPath $f) {
        Copy-Item -LiteralPath $f -Destination (Join-Path $tmp ($f -replace '[\\/]', '__')) -Force
    }
}

Run-Git @('checkout', '-B', 'main', $up)

foreach ($f in $assets) {
    $src = Join-Path $tmp ($f -replace '[\\/]', '__')
    if (Test-Path -LiteralPath $src) {
        $dir = Split-Path -Parent $f
        if ($dir) { New-Item -ItemType Directory -Force -Path $dir | Out-Null }
        Copy-Item -LiteralPath $src -Destination $f -Force
    }
}

& "$PSScriptRoot/zh-build.ps1" -DePath 'lang/de.txt' -ZhPath 'lang/zh.txt' -LangCs 'Lang.cs'
if ($LASTEXITCODE -ne 0) { throw 'zh-build.ps1 执行失败' }

[IO.File]::WriteAllText('.zh-upstream', $up + "`n", $utf8)

Run-Git @('add', '-A')
$status = (& git status --porcelain)
if (-not $status) {
    Write-Output '同步后没有实际改动，跳过提交'
    Set-Output 'changed' 'false'
    Set-Output 'upstream' $up
    exit 0
}

Run-Git @('commit', '-m', "同步上游 $($up.Substring(0,8)) 并重建简体中文语言包")

if ($env:GH_TOKEN) {
    Run-Git @('remote', 'set-url', 'origin', "https://x-access-token:$($env:GH_TOKEN)@github.com/w-noah/Ignition.git")
}
Run-Git @('push', '--force', 'origin', 'main')

Write-Output '已推送到 main'
Set-Output 'changed' 'true'
Set-Output 'upstream' $up