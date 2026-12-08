<#
.SYNOPSIS
把 GitHub Release 的附件同步到同名 Gitee Release。

.DESCRIPTION
Gitee 在本仓只是 origin 的第二 push URL（代码镜像），不跑 GitHub Actions，
故 publish.yml / offline-package.yml 产出的 nupkg 与离线文档包不会自动出现在 Gitee。
本脚本补齐这一段：读 GitHub Release 附件清单 → 在 Gitee 建同名 Release → 逐个上传附件。

前置：
  - 环境变量 GITEE_TOKEN：Gitee 私人令牌（设置 → 私人令牌，权限勾 projects）
  - 能访问 GitHub API（读附件清单；私有仓需 GH_TOKEN）

Gitee 限额（2026-12 官方文档）：单附件 ≤ 100MB，仓库附件总量 ≤ 1GB。
本仓当前附件最大约 13MB、合计约 40MB；超限时本脚本在下载前直接失败（fail-closed）。

幂等：同名 Release 已存在则复用；同名附件已存在则跳过。

.PARAMETER Tag
发布 tag，如 v1.0.0-preview4。

.PARAMETER DryRun
只打印计划，不写入 Gitee。

.EXAMPLE
$env:GITEE_TOKEN='xxx'; .\scripts\sync-release-to-gitee.ps1 -Tag v1.0.0-preview4
.EXAMPLE
$env:GITEE_TOKEN='xxx'; .\scripts\sync-release-to-gitee.ps1 -Tag v1.0.0-preview4 -DryRun
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$Tag,
    [switch]$DryRun
)

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'

$owner = 'hchxxzx'
$repo = 'ncmapper'
$giteeApi = 'https://gitee.com/api/v5'
$maxAttachMB = 100
$maxTotalMB = 1024

if ([string]::IsNullOrWhiteSpace($env:GITEE_TOKEN)) {
    Write-Error '缺少环境变量 GITEE_TOKEN（Gitee → 设置 → 私人令牌，权限勾 projects）。'
    exit 2
}
$token = $env:GITEE_TOKEN

$ghHeaders = @{ 'User-Agent' = 'ncmapper-sync'; 'Accept' = 'application/vnd.github+json' }
if ($env:GH_TOKEN) { $ghHeaders['Authorization'] = "Bearer $env:GH_TOKEN" }

Write-Host "=== [1/4] 读取 GitHub Release（$Tag）==="
$rel = Invoke-RestMethod "https://api.github.com/repos/$owner/$repo/releases/tags/$Tag" -Headers $ghHeaders
Write-Host "  标题: $($rel.name)"
Write-Host "  预览版: $($rel.prerelease)"
Write-Host "  附件: $($rel.assets.Count) 个"

# ---- 限额前置校验（fail-closed：超限直接退出，不半途上传）----
$totalMB = [math]::Round((($rel.assets | Measure-Object -Property size -Sum).Sum) / 1MB, 2)
Write-Host "  附件合计: ${totalMB}MB（Gitee 限额 ${maxTotalMB}MB）"
if ($totalMB -gt $maxTotalMB) {
    Write-Error "附件总量 ${totalMB}MB 超过 Gitee 限额 ${maxTotalMB}MB"
    exit 1
}
$oversize = $rel.assets | Where-Object { $_.size -gt ($maxAttachMB * 1MB) }
if ($oversize) {
    Write-Error ("以下附件超过单文件限额 ${maxAttachMB}MB：" + (($oversize | ForEach-Object { $_.name }) -join ', '))
    exit 1
}
Write-Host "  [OK] 全部附件在 Gitee 限额内"

Write-Host ''
Write-Host '=== [2/4] 查询 Gitee 是否已有同名 Release ==='
$listUrl = "$giteeApi/repos/$owner/$repo/releases?access_token=$token&per_page=100"
$existing = Invoke-RestMethod $listUrl -Headers @{ 'User-Agent' = 'ncmapper-sync' }
$hit = $existing | Where-Object { $_.tag_name -eq $Tag } | Select-Object -First 1

if ($hit) {
    $releaseId = $hit.id
    Write-Host "  已存在 Release id=$releaseId，复用（不重复创建）"
}
elseif ($DryRun) {
    $releaseId = $null
    Write-Host "  [dry-run] 将创建 Release：tag=$Tag"
}
else {
    Write-Host '  创建 Release…'
    $payload = @{
        tag_name         = $Tag
        name             = $rel.name
        body             = $rel.body
        prerelease       = [bool]$rel.prerelease
        target_commitish = 'main'
    } | ConvertTo-Json -Depth 5
    $created = Invoke-RestMethod "$giteeApi/repos/$owner/$repo/releases?access_token=$token" -Method Post `
        -Headers @{ 'User-Agent' = 'ncmapper-sync' } -ContentType 'application/json; charset=utf-8' `
        -Body ([Text.Encoding]::UTF8.GetBytes($payload))
    $releaseId = $created.id
    if (-not $releaseId) { Write-Error "创建 Release 失败：$($created | ConvertTo-Json -Depth 3)"; exit 1 }
    Write-Host "  [OK] 创建成功 id=$releaseId"
}

Write-Host ''
Write-Host '=== [3/4] 上传附件 ==='
$already = @()
if ($releaseId) {
    $detail = Invoke-RestMethod "$giteeApi/repos/$owner/$repo/releases/$releaseId`?access_token=$token" -Headers @{ 'User-Agent' = 'ncmapper-sync' }
    $already = @($detail.assets | ForEach-Object { $_.name })
}

$uploaded = 0; $skipped = 0; $failed = 0
$tmp = Join-Path ([IO.Path]::GetTempPath()) ("gitee-sync-" + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $tmp -Force | Out-Null

try {
    foreach ($asset in $rel.assets) {
        if ($already -contains $asset.name) {
            Write-Host "  SKIP  $($asset.name)（已存在）"
            $skipped++; continue
        }
        if ($DryRun) {
            Write-Host "  [dry-run] 将上传 $($asset.name)"
            continue
        }
        $local = Join-Path $tmp $asset.name
        try {
            # 必须用 browser_download_url：$asset.url 是 GitHub API 元数据端点，
            # 直接 GET 返回的是附件 JSON（约 1.6KB），不是二进制本体。
            # 2026-12-08 实测：用 $asset.url 上传到 Gitee 的是 1667 字节的 JSON。
            Invoke-WebRequest $asset.browser_download_url -OutFile $local -Headers $ghHeaders -MaximumRedirection 5 -TimeoutSec 600
            $got = (Get-Item $local).Length
            if ($got -ne $asset.size) {
                Write-Host "  FAIL  $($asset.name)（下载字节不符：期望 $($asset.size)，实得 $got）"
                $failed++; continue
            }
        }
        catch {
            Write-Host "  FAIL  $($asset.name)（下载失败：$($_.Exception.Message)）"
            $failed++; continue
        }
        try {
            # multipart/form-data：Gitee attach_files 只收文件字段。
            # 必须带 TimeoutSec——无超时时大文件上传偶发挂死（2026-12-08 实测
            # 12.7MB zip 单传 28s 正常，但缺超时的批量循环曾卡 15 分钟无输出）。
            $resp = Invoke-RestMethod "$giteeApi/repos/$owner/$repo/releases/$releaseId/attach_files?access_token=$token" `
                -Method Post -Headers @{ 'User-Agent' = 'ncmapper-sync' } -Form @{ file = Get-Item $local } -TimeoutSec 600
            # 以返回的 size 与源字节数比对作为成功判据：Gitee 对同名附件返回 404，
            # 仅凭 id/name 存在无法区分「上传成功」与「内容截断」。
            if ($resp.size -eq $asset.size) {
                Write-Host "  OK    $($asset.name)（$($resp.size) B）"
                $uploaded++
            }
            elseif ($resp.id) {
                Write-Host "  FAIL  $($asset.name)（返回 size=$($resp.size)，期望 $($asset.size)）"
                $failed++
            }
            else {
                Write-Host "  FAIL  $($asset.name)：$($resp | ConvertTo-Json -Depth 2 -Compress)"
                $failed++
            }
        }
        catch {
            Write-Host "  FAIL  $($asset.name)：$($_.Exception.Message)"
            $failed++
        }
        finally {
            Remove-Item $local -Force -ErrorAction SilentlyContinue
        }
    }
}
finally {
    Remove-Item $tmp -Recurse -Force -ErrorAction SilentlyContinue
}

Write-Host ''
Write-Host '=== [4/4] 结果 ==='
Write-Host "  上传 $uploaded / 跳过 $skipped / 失败 $failed"
if ($DryRun) {
    Write-Host '  （dry-run，未实际写入）'
    exit 0
}
if ($failed -gt 0) {
    Write-Error "有 $failed 个附件上传失败"
    exit 1
}
Write-Host "[PASS] 同步完成：https://gitee.com/$owner/$repo/releases/tag/$Tag"
exit 0
