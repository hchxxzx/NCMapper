<#
.SYNOPSIS
把 docs 叙事层构建为多语言 Wiki 页面并推送到 Gitee Wiki。

.DESCRIPTION
GitHub Wiki 由 .github/workflows/wiki-sync.yml 自动同步；Gitee Wiki 是独立 git 仓库
（<repo>.wiki.git），Gitee 不跑 GitHub Actions，故需本脚本补齐。

构建逻辑复用仓内既有脚本（与 GitHub 侧同一事实源，防两处口径漂移）：
  scripts/wiki-build-languages.sh <repo_root> <wiki_dir> [langs...]
产出 <Lang>-<Group>-<Page> 全扁平页名 + 共享 _Sidebar + Home 语言入口。

前置：
  - 环境变量 GITEE_TOKEN：Gitee 私人令牌（权限勾 projects）
  - bash 可用（Windows 下经 WSL；构建脚本为 bash 实现）

.PARAMETER Tag
仅用于提交信息标注（不参与构建）。

.PARAMETER Langs
语言列表，默认 en-US zh-CN（与 wiki-sync.yml 的 WIKI_LANGS 一致）。

.PARAMETER DryRun
只构建并显示将要推送的文件，不提交不推送。

.EXAMPLE
$env:GITEE_TOKEN='xxx'; .\scripts\sync-wiki-to-gitee.ps1 -Tag v1.0.0-preview4
#>
[CmdletBinding()]
param(
    [string]$Tag = '',
    [string[]]$Langs = @('en-US', 'zh-CN'),
    [switch]$DryRun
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

$work = Join-Path ([IO.Path]::GetTempPath()) ("gitee-wiki-" + [guid]::NewGuid().ToString('N'))
$build = Join-Path $work 'build'
$clone = Join-Path $work 'wiki'
New-Item -ItemType Directory -Path $build -Force | Out-Null

try {
    Write-Host '=== [1/4] 构建 wiki 页面（复用仓内脚本）==='
    $langArgs = ($Langs -join ' ')
    $bashCmd = "cd '$repoRoot' && bash scripts/wiki-build-languages.sh `"`$PWD`" '$build' $langArgs"
    # Windows 路径转 WSL 形式
    $bashCmd = $bashCmd -replace '\\', '/'
    $out = bash -c $bashCmd 2>&1
    if ($LASTEXITCODE -ne 0) {
        Write-Host ($out | Out-String)
        Write-Error 'wiki 构建失败'
        exit 1
    }
    $pages = @(Get-ChildItem $build -File -Filter '*.md')
    Write-Host "  构建完成：$($pages.Count) 页（$langArgs）"
    if ($pages.Count -eq 0) { Write-Error '构建产出 0 页'; exit 1 }

    Write-Host ''
    Write-Host '=== [2/4] 克隆 Gitee wiki 仓库 ==='
    $cloneUrl = "https://oauth2:$token@gitee.com/$owner/$repo.wiki.git"
    git clone -q $cloneUrl $clone 2>&1 | Out-Null
    if ($LASTEXITCODE -ne 0) {
        Write-Error "克隆失败（检查令牌权限是否含 projects）"
        exit 1
    }
    $branch = (git -C $clone rev-parse --abbrev-ref HEAD).Trim()
    Write-Host "  已克隆，分支 $branch"

    Write-Host ''
    Write-Host '=== [3/4] 同步页面（清旧页防孤儿）==='
    # 与 wiki-sync.yml 同口径：先删旧 .md，避免页名变更后留下打不开的孤儿页
    Get-ChildItem $clone -File -Filter '*.md' | Remove-Item -Force
    Copy-Item (Join-Path $build '*.md') $clone -Force
    $now = @(Get-ChildItem $clone -File -Filter '*.md')
    Write-Host "  同步后 $($now.Count) 页"

    if ($DryRun) {
        Write-Host '  [dry-run] 将提交并推送以下变更：'
        git -C $clone add -A
        git -C $clone status --short | Select-Object -First 20 | ForEach-Object { "    $_" }
        Write-Host '  （dry-run，未推送）'
        exit 0
    }

    Write-Host ''
    Write-Host '=== [4/4] 提交并推送 ==='
    git -C $clone config user.name 'wiki-sync-bot'
    git -C $clone config user.email 'wiki-sync@users.noreply.gitee.com'
    git -C $clone add -A
    $changed = (git -C $clone diff --cached --name-only | Measure-Object).Count
    if ($changed -eq 0) {
        Write-Host '  无变更，跳过推送'
        exit 0
    }
    $msg = if ($Tag) { "wiki-sync: $Tag 多语言叙事层同步（$langArgs）" } else { "wiki-sync: 多语言叙事层同步（$langArgs）" }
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
