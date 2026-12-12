<#
  用上游 lang/de.txt 的键序重建 lang/zh.txt，并确保 Lang.cs 的语言列表里有 zh。

  规则：
  - 键 = 英文原文（大小写敏感），逐字取自 de.txt。
  - 已有译文原样保留；de.txt 里新出现、中文包里还没有的词条，先保留英文原文（界面上就是英文），
    并列进 MISSING 清单，等人工翻译后写回 lang/zh.txt。
  - de.txt 里已经消失的键自动丢弃。
  - de.txt 里没有、但中文包自己带的键（Ignition 界面新加的串）原样保留，排在最后。

  用法：
    ./tools/zh-build.ps1                 重建 lang/zh.txt 并给 Lang.cs 打补丁
    ./tools/zh-build.ps1 -CheckOnly      只统计，不改任何文件
#>
[CmdletBinding()]
param(
    [string]$DePath = 'lang/de.txt',
    [string]$ZhPath = 'lang/zh.txt',
    [string]$LangCs = 'Lang.cs',
    [switch]$CheckOnly
)

$ErrorActionPreference = 'Stop'
$utf8 = New-Object System.Text.UTF8Encoding($false)

function Read-Pairs([string]$Path) {
    $lines = [IO.File]::ReadAllLines($Path, [Text.Encoding]::UTF8)
    $list = [System.Collections.Generic.List[object]]::new()
    $i = 0
    while ($i -lt $lines.Length) {
        $k = $lines[$i]
        if ([string]::IsNullOrWhiteSpace($k) -or $k.TrimStart().StartsWith('#')) { $i++; continue }
        $v = ''
        if ($i + 1 -lt $lines.Length) { $v = $lines[$i + 1]; $i += 2 } else { $i++ }
        $list.Add([pscustomobject]@{ Key = $k; Value = $v })
    }
    return ,$list
}

if (-not (Test-Path -LiteralPath $DePath)) { throw "找不到 $DePath" }
if (-not (Test-Path -LiteralPath $ZhPath)) { throw "找不到 $ZhPath" }

$de = Read-Pairs $DePath
$zh = Read-Pairs $ZhPath

$map = [System.Collections.Generic.Dictionary[string, string]]::new([System.StringComparer]::Ordinal)
foreach ($p in $zh) { $map[$p.Key] = $p.Value }

$keys = [System.Collections.Generic.List[string]]::new()
$seen = [System.Collections.Generic.HashSet[string]]::new([System.StringComparer]::Ordinal)
foreach ($p in $de) { if ($seen.Add($p.Key)) { $keys.Add($p.Key) } }

$missing = [System.Collections.Generic.List[string]]::new()
$sb = [System.Text.StringBuilder]::new()
[void]$sb.AppendLine('# Ignition: 简体中文. Pairs of lines: the English text, then its translation; "\n" is a line break.')
[void]$sb.AppendLine('# 社区汉化，译自英文原文；新增词条先保留英文，等待补译。')
[void]$sb.AppendLine('')

# 这些词条中文就该和英文一模一样（品牌名、缩写），不算没译
$sameOk = @('IGNITION', 'larp (CNF)', 'larp', 'AMD', 'NVIDIA', 'FPS', 'DLSS', 'MOD', 'MODS', 'F10', 'F1', 'DualSense', 'PlayStation', 'XBOX')

foreach ($k in $keys) {
    $v = ''
    # 没有译文、或者译文和英文原文一模一样（占位），都算没译
    if (-not $map.TryGetValue($k, [ref]$v) -or [string]::IsNullOrEmpty($v) -or ($v -ceq $k -and $sameOk -notcontains $k)) {
        $missing.Add($k)
        $v = $k
    }
    [void]$sb.AppendLine($k)
    [void]$sb.AppendLine($v)
    [void]$sb.AppendLine('')
}

# 中文包自带、上游 de.txt 里没有的键（Ignition 界面自己加的串）：原样保留
$extra = [System.Collections.Generic.List[string]]::new()
$extraSeen = [System.Collections.Generic.HashSet[string]]::new([System.StringComparer]::Ordinal)
foreach ($p in $zh) { if (-not $seen.Contains($p.Key) -and $extraSeen.Add($p.Key)) { $extra.Add($p.Key) } }
foreach ($k in $extra) {
    [void]$sb.AppendLine($k)
    [void]$sb.AppendLine($map[$k])
    [void]$sb.AppendLine('')
}

$summary = @()
$summary += "词条总数: $($keys.Count + $extra.Count)"
$summary += "上游词条: $($keys.Count)，已译 $($keys.Count - $missing.Count)，待译 $($missing.Count)"
$summary += "界面自加: $($extra.Count)"
if ($missing.Count -gt 0) { $summary += ($missing | ForEach-Object { "待译: $_" }) }
$summary | ForEach-Object { Write-Output $_ }
if ($env:GITHUB_STEP_SUMMARY) {
    $md = @("### 简体中文语言包", '', "- 词条总数：$($keys.Count + $extra.Count)",
            "- 上游词条：$($keys.Count)（已译 $($keys.Count - $missing.Count)，待译 $($missing.Count)）",
            "- 界面自加：$($extra.Count)")
    if ($missing.Count -gt 0) {
        $md += '', '上游新增、尚未翻译的词条（界面暂显英文）：', ''
        $md += ($missing | ForEach-Object { '- `' + $_ + '`' })
    }
    Add-Content -LiteralPath $env:GITHUB_STEP_SUMMARY -Value ($md -join "`n")
}

if ($CheckOnly) {
    Write-Output "KEYS=$($keys.Count)"
    Write-Output "EXTRA=$($extra.Count)"
    Write-Output "MISSING=$($missing.Count)"
    foreach ($k in $missing) { Write-Output "MISSKEY=$k" }
    return
}

[IO.File]::WriteAllText($ZhPath, $sb.ToString(), $utf8)

# —— Lang.cs：确保语言列表里有 zh ——
if (Test-Path -LiteralPath $LangCs) {
    $cs = [IO.File]::ReadAllText($LangCs, [Text.Encoding]::UTF8)
    if ($cs -notmatch '\(\s*"zh"\s*,') {
        $anchor = '("tr", "Türkçe"),'
        if (-not $cs.Contains($anchor)) { $anchor = '("en", "English"),' }
        if (-not $cs.Contains($anchor)) {
            throw 'Lang.cs 里找不到 ("tr", "Türkçe"), 也找不到 ("en", "English"), 这个锚点，语言列表可能被上游改过，需要人工确认'
        }
        $idx = $cs.IndexOf($anchor)
        $lineStart = $cs.LastIndexOf("`n", $idx) + 1
        $indent = [regex]::Match($cs.Substring($lineStart, $idx - $lineStart), '^[ \t]*').Value
        $nl = if ($cs.Contains("`r`n")) { "`r`n" } else { "`n" }
        $after = $cs.Substring($idx + $anchor.Length)
        $newLine = $indent + '("zh", "简体中文"),'
        if ([regex]::IsMatch($after, '^[ \t]*\r?\n')) {
            $cs = $cs.Insert($idx + $anchor.Length, $nl + $newLine)
        }
        else {
            $cs = $cs.Insert($idx + $anchor.Length, ' ' + $newLine)
        }
        [IO.File]::WriteAllText($LangCs, $cs, $utf8)
        Write-Output 'Lang.cs: 已插入 zh'
    }
    else {
        Write-Output 'Lang.cs: zh 已存在'
    }
}