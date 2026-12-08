<#
.SYNOPSIS
把 docs 叙事层构建为 Wiki 页面并推送到 Gitee Wiki（默认只推中文、页名用中文标题）。

.DESCRIPTION
GitHub Wiki 由 .github/workflows/wiki-sync.yml 自动同步，且支持 _Sidebar.md 自定义导航；
Gitee Wiki 是独立 git 仓库（<repo>.wiki.git），**不渲染 _Sidebar.md**，左侧导航由它按
文件名自动排序生成——因此 Gitee 侧唯一能影响左侧目录的手段就是改文件名。

本脚本据此做 Gitee 专用适配（与 GitHub 侧共用同一份 docs 源，内容不分叉）：
  1. 复用 scripts/wiki-build-languages.sh 构建（与 GitHub 侧同一事实源）；
  2. 只保留中文页（Gitee 面向中文读者，英文页不推）；
  3. 每个中文页按正文标题重命名（Zh-Aot-Deployment.md → AOT／NativeAOT 部署.md）；
  4. 页内 304 处跨页链接按同一映射表改写，链接不断；
  5. 额外生成 Home.md 作为入口。

文件名安全：标题中的 '/' 替换为全角'／'（半角斜杠会破坏路径）。实测 Gitee 对全角斜杠、
中文冒号、全角括号均正常（HTTP 200）。标题重名会加序号后缀。

前置：
  - 环境变量 GITEE_TOKEN：Gitee 私人令牌（权限勾 projects）
  - bash 可用（构建脚本为 bash 实现；Windows 下用 Git Bash）

.PARAMETER Tag
仅用于提交信息标注（不参与构建）。

.PARAMETER DryRun
只构建并显示将要推送的文件，不提交不推送。

.PARAMETER IncludeEnglish
额外推送英文页（默认不推）。英文页名保持 En- 前缀形态。

.EXAMPLE
$env:GITEE_TOKEN='xxx'; .\scripts\sync-wiki-to-gitee.ps1 -Tag v1.0.0-preview4
.EXAMPLE
$env:GITEE_TOKEN='xxx'; .\scripts\sync-wiki-to-gitee.ps1 -DryRun
#>
[CmdletBinding()]
param(
    [string]$Tag = '',
    [switch]$DryRun,
    [switch]$IncludeEnglish
)

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'

$repoRoot = Split-Path -Parent $PSScriptRoot
$owner = 'hchxxzx'
$repo = 'ncmapper'

if ([string]::IsNullOrWhiteSpace($env:GITEE_TOKEN)) {
    Write-Error '缺少环境变量 GITEE_TOKEN（Gitee → 设置 → 私人令牌，权限勾 projects）。'
    exit 2
}
$token = $env:GITEE_TOKEN

# 从 Markdown 正文提取页面标题：前 40 行内依次找 H1 → H2 → H3（部分页从 H2/H3 起笔），
# 命中后剥章节编号前缀。与 scripts/wiki-sync-mapping.sh 的 doc_title() 同口径。
function Get-DocTitle {
    param([string]$Path)
    $lines = Get-Content $Path -TotalCount 40
    foreach ($lvl in @('#', '##', '###')) {
        foreach ($l in $lines) {
            if ($l -match "^$([regex]::Escape($lvl))\s+(.+?)\s*$") {
                $t = $Matches[1].Trim()
                # 剥章节编号：「2. 」「11.3 」——判据与 wiki-sync-mapping.sh 的 doc_title() 一致：
                # 数字序列（段间以 '.' 连）后接空白，且该前缀里至少含一个 '.'。
                # 反例「15 分钟上手教程」：纯数字 + 空格、无点号 → 是标题内容不是编号，不剥。
                if ($t -match '^([0-9]+(\.[0-9]+)*\.?)\s+') {
                    $pre = $Matches[1]
                    if ($pre.Contains('.')) {
                        $t = $t.Substring($Matches[0].Length).Trim()
                    }
                }
                if ($t) { return $t }
            }
        }
    }
    return $null
}

# 标题 → 安全文件名：'/' 换全角（半角斜杠破坏路径）；其余 Gitee 实测均可。
function ConvertTo-SafePageName {
    param([string]$Title)
    $n = $Title -replace '/', '／'
    $n = $n -replace '\\', '＼'
    $n = $n -replace ':', '：'
    return $n.Trim()
}

$work = Join-Path ([IO.Path]::GetTempPath()) ("gitee-wiki-" + [guid]::NewGuid().ToString('N'))
$build = Join-Path $work 'build'
$stage = Join-Path $work 'stage'
$clone = Join-Path $work 'wiki'
New-Item -ItemType Directory -Path $build -Force | Out-Null
New-Item -ItemType Directory -Path $stage -Force | Out-Null

try {
    Write-Host '=== [1/5] 构建 wiki 页面（复用仓内脚本，与 GitHub 侧同一事实源）==='
    $langArgs = if ($IncludeEnglish) { 'en-US zh-CN' } else { 'zh-CN' }
    $bashCmd = "cd '$repoRoot' && bash scripts/wiki-build-languages.sh `"`$PWD`" '$build' $langArgs"
    $bashCmd = $bashCmd -replace '\\', '/'
    $out = bash -c $bashCmd 2>&1
    if ($LASTEXITCODE -ne 0) {
        Write-Host ($out | Out-String)
        Write-Error 'wiki 构建失败'
        exit 1
    }
    $built = @(Get-ChildItem $build -File -Filter '*.md')
    Write-Host "  构建完成：$($built.Count) 页（$langArgs）"

    Write-Host ''
    Write-Host '=== [2/5] 中文页按标题重命名（Gitee 左侧导航取文件名）==='
    $zhPages = @($built | Where-Object { $_.BaseName -like 'Zh-*' })
    if ($zhPages.Count -eq 0) { Write-Error '未产出中文页'; exit 1 }

    # 映射表：旧页名 → 新页名（不含 .md）
    $nameMap = @{}
    $used = @{}
    $renamed = 0
    foreach ($f in $zhPages) {
        $title = Get-DocTitle $f.FullName
        if (-not $title) { $title = $f.BaseName -replace '^Zh-', '' }
        $newName = ConvertTo-SafePageName $title
        # 重名加序号（保持稳定：按原标题排序后处理）
        $base = $newName; $i = 2
        while ($used.ContainsKey($newName)) { $newName = "$base（$i）"; $i++ }
        $used[$newName] = $true
        $nameMap[$f.BaseName] = $newName
        Copy-Item $f.FullName (Join-Path $stage "$newName.md") -Force
        $renamed++
    }
    Write-Host "  重命名 $renamed 页"

    if ($IncludeEnglish) {
        $enPages = @($built | Where-Object { $_.BaseName -like 'En-*' })
        foreach ($f in $enPages) {
            Copy-Item $f.FullName (Join-Path $stage "$($f.BaseName).md") -Force
            $nameMap[$f.BaseName] = $f.BaseName
        }
        Write-Host "  英文页 $($enPages.Count) 页（保持 En- 前缀名）"
    }

    # 入口页：Zh-Home → Home.md（Gitee wiki 默认打开 Home）
    $zhHome = $zhPages | Where-Object { $_.BaseName -eq 'Zh-Home' } | Select-Object -First 1
    if ($zhHome) {
        Copy-Item $zhHome.FullName (Join-Path $stage 'Home.md') -Force
        $nameMap['Zh-Home'] = 'Home'
        Write-Host '  入口页 Home.md（来自 Zh-Home）'
    }

    Write-Host ''
    Write-Host '=== [3/5] 改写页内跨页链接（按同一映射表）==='
    # 链接形态：](Zh-Xxx) / ](Zh-Xxx#anchor) / [text](En-Xxx)
    $linkFixed = 0
    foreach ($f in Get-ChildItem $stage -File -Filter '*.md') {
        $text = Get-Content $f.FullName -Raw -Encoding UTF8
        $orig = $text
        foreach ($old in $nameMap.Keys) {
            $new = $nameMap[$old]
            # 只替换链接目标位（](Old 或 ](Old#...），不碰正文普通文字
            $text = [regex]::Replace($text, "(\]\()$([regex]::Escape($old))(?=[\)#])", "`${1}$new")
        }
        if ($text -ne $orig) {
            [System.IO.File]::WriteAllText($f.FullName, $text, (New-Object System.Text.UTF8Encoding($false)))
            $linkFixed++
        }
    }
    Write-Host "  改写 $linkFixed 个文件中的跨页链接"

    Write-Host ''
    Write-Host '=== [4/5] 克隆 Gitee wiki 并同步（清旧页防孤儿）==='
    $cloneUrl = "https://oauth2:$token@gitee.com/$owner/$repo.wiki.git"
    git clone -q $cloneUrl $clone 2>&1 | Out-Null
    if ($LASTEXITCODE -ne 0) {
        Write-Error '克隆失败（检查令牌权限是否含 projects）'
        exit 1
    }
    $branch = (git -C $clone rev-parse --abbrev-ref HEAD).Trim()
    Get-ChildItem $clone -File -Filter '*.md' | Remove-Item -Force
    Copy-Item (Join-Path $stage '*.md') $clone -Force
    $now = @(Get-ChildItem $clone -File -Filter '*.md')
    Write-Host "  已克隆（分支 $branch），同步后 $($now.Count) 页"

    if ($DryRun) {
        Write-Host '  [dry-run] 页面清单：'
        $now | Select-Object -First 15 | ForEach-Object { "    $($_.Name)" }
        if ($now.Count -gt 15) { "    …（共 $($now.Count) 个）" }
        Write-Host '  （dry-run，未推送）'
        exit 0
    }

    Write-Host ''
    Write-Host '=== [5/5] 提交并推送 ==='
    git -C $clone config user.name 'wiki-sync-bot'
    git -C $clone config user.email 'wiki-sync@users.noreply.gitee.com'
    git -C $clone add -A
    $changed = (git -C $clone diff --cached --name-only | Measure-Object).Count
    if ($changed -eq 0) {
        Write-Host '  无变更，跳过推送'
        exit 0
    }
    $msg = if ($Tag) { "wiki-sync: $Tag 中文页按标题重命名（$changed 文件）" } else { "wiki-sync: 中文页按标题重命名（$changed 文件）" }
    git -C $clone commit -q -m $msg
    git -C $clone push -q origin $branch
    if ($LASTEXITCODE -ne 0) { Write-Error '推送失败'; exit 1 }
    Write-Host "  [PASS] 已推送 $changed 个文件"
    Write-Host "  查看：https://gitee.com/$owner/$repo/wiki"
    exit 0
}
finally {
    Remove-Item $work -Recurse -Force -ErrorAction SilentlyContinue
}
