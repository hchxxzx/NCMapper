# 卡审复审报告（第 2 轮）—— TB-20261212-01（NCMapper Default 终端任务书）

| 字段 | 内容 |
|---|---|
| **复审卡** | t2（team `default-terminal-impl`，owner audit-1，新建不复活） |
| **审计人 / 模型** | audit-1 / `workbuddy/glm-5.3-flash`（与首轮同员同模型——按 02A §0.2.6 复审不换人） |
| **被审对象** | `TB-20261212-01-default-terminal-taskbook.md` @ commit **191dc01**（工作区干净，HEAD 即被审字节） |
| **凭据** | 首轮报告 `TB-20261212-01-cardreview.md`（11 条：B-01/H-01/H-02/M-01~M-05/L-01~L-03） |
| **结论** | **通过（四项全 PASS）**——首轮 11 条全部闭环；M-04 按实测改判 captain 正确、首轮报告有误；新发现 2 项 low 环境缺陷备案（不阻断） |
| **报告落盘** | 仓库根 `TB-20261212-01-cardreview-r2.md`（不属于被审范围） |

---

## 一、首轮 11 条逐条闭环核对

| # | 首轮定级 | 修复核对（实读 191dc01 diff / 仓库实况） | 判定 |
|---|---|---|---|
| B-01 | blocker | C2 inScope（:150）与 deliverables（:156）均已改 `src/NCMapper/Internal/ProjectionExpressionFactory.cs`；glob 全仓确认该路径真实存在 | ✅ 闭环 |
| H-01 | high | :139 已补 `### C2 投影积极路线（dev-2，implementation，依赖 C1）`；§3 五张卡标题行齐备 | ✅ 闭环 |
| H-02 | high | C2 acceptance 1（:143）与 verify 3（:155）已写实 `test/NCMapper.IntegrationTests/FreeSqlIifGapProbeTests.cs` + 完整 `dotnet test ... --minimum-expected-tests 2` 命令，acceptance/verify/deliverables 三处同文 | ✅ 闭环 |
| M-01 | medium | acceptance 8（:102）/17（:111）已写实 `DefaultTerminalTests` 命令并括注「F70/NCMAP052 属 Fluent 侧」——归属判定与 §2 测试类写死清单一致（F70=Fluent 通道、NCMAP052=Fluent 源不可达），正确 | ✅ 闭环 |
| M-02 | medium | acceptance 13（:107）已补 `SnapshotEquivalenceComparerTests` 命令（下限 4）+ 用例名 `PropertyMappingSnapshot_CoverageProjectionUnionStripped_EqualsFullSet`；实测：该类恰 4 个 [Fact]、用例名在 :46 存在、本机实跑 16/16 通过（四 TFM）exit 0——下限 4 与类内 Fact 数吻合 | ✅ 闭环 |
| M-03 | medium | verify 6（:121）已写实 `-BaseRef origin/main`；本机复跑实测 PASS exit 0（origin/main=cbbf595 存在、脚手架 fail-closed 逻辑不触发） | ✅ 闭环 |
| M-04 | medium | **按复审实测改判**：首轮 121/54/67 引的是 `DiagnosticCoverageMatrixTests.cs:47` 陈旧注释；:186-188 真正常量 `ExpectedTotalCodes=117 / ExpectedNumericCodes=50 / ExpectedFluentCodes=67`（:182-185 注释明写 117=116+NCMAP049）。任务书 :175 修为 117/50/67 → 123/56/67（117+6/50+6/67 不变）并注明「现值以常量为准，非陈旧注释 115/48/67」——**captain 修法正确，首轮报告 M-04 数字有误，本报告为准** | ✅ 闭环 |
| M-05 | medium | C3 acceptance 9（:180）已点名 `run-demo-all.sh`（实存 scripts/run-demo-all.sh，场景从 ScenarioRegistry.cs 动态提取的描述与脚本 :28 实文一致）+ CHANGELOG grep 命令；C3 verify 已补 8（:191）/9（:192） | ✅ 闭环 |
| L-01 | low | C1→C2 串行（C2 依赖 C1），范围相交豁免成立 | ✅ 闭环 |
| L-02 | low | §2 投影翻译行（:49）已补「AutoMapper 外部仓库路径，转引自方案书 §2.5/R3 已核实，本仓不可复核」 | ✅ 闭环 |
| L-03 | low | C4 verify 已展开 8 条实命令（:214-221），含 `check-comment-symbol-refs.ps1` / `check-comment-process-noise.ps1`（两脚本实存）；与 acceptance 1/2/3 对应关系成立 | ✅ 闭环 |

**闭环计数：11/11。**

## 二、四项重核（对 191dc01 全量重判）

### 1 卡底完备 —— PASS

- C1~C5 deliverables 全部含测试文件或测试类实体（C4 零改动验证卡合法豁免）；实存抽验：17 项 C1 deliverables 中既有文件 13 项全部实存，新增 4 项（DefaultTerminalTests.cs / MapDefaultAttributeTests.cs×2 / EquivalenceTests.Default.cs）为落卡产物、路径合法。
- acceptance 每条点名用例、正常/异常分列；verify 全部指向具体测试文件或具体脚本（C1 六条 / C2 三条 / C3 九条 / C4 八条 / C5 评审卡无 verify 合法）。
- **verify 基线实测（复审当日全量复跑）**：

| # | 命令 | 退出码 | 结果 |
|---|---|---|---|
| 1 | `dotnet build NCMapper.slnx` | 0 | 0 错误（8 个既有 samples 警告） |
| 2 | `EquivalenceRegistryIntegrityTests` 过滤 | 0 | 28/28（首轮已验，计数锚未变） |
| 3 | `PublicApiTests` | 0 | 36/36 |
| 4 | `DiagnosticCoverageMatrixTests` | 0 | 44/44（117/50/67 现值绿） |
| 5 | `check-locales-drift.ps1` | 0 | 537 key 一致 |
| 6 | `verify-equivalence-gate.ps1 -BaseRef origin/main` | 0 | PASS（M-03 复核） |
| 7 | `SnapshotEquivalenceComparerTests` 过滤 | 0 | 16/16（M-02 下限 4 复核） |
| 8 | `check-diagnostics-sync.sh` | 0 | 49 条规则三方对账通过 |
| 9 | `check-api-demo-coverage.sh` | 0 | 五查全部通过 |
| 10 | `check-api-coverage.sh`（先 `prepare-api-src.sh` + `dotnet docfx metadata`，脚本自述 :26 前置） | 0 | 72 公共类型集合一致（metadata 输出是 gitignored 生成物 :97/:99，exit 2=前置缺失非门禁红） |
| 11 | `check-comment-symbol-refs.ps1` | 0 | PASS |
| 12 | `check-comment-process-noise.ps1` | 0 | PASS |
| 13 | `check-fluent-negative-cases.sh` | 0 | **18/18 PASS**（见 §四：须两项环境修正后实测） |

### 2 判据可验 —— PASS

首轮判定维持：C1 各条 = 命令+下限+点名用例+断言业务结果；C2 探针条修复后同样齐备（文件+命令+入库判据）；C2 观测面（`NeedsDegradation==false` + CASE WHEN SQL + 明禁反断言）权威侧成立；C4 相对口径；C5 四问可判。新增核对：M-02 补的用例名 `PropertyMappingSnapshot_CoverageProjectionUnionStripped_EqualsFullSet` 语义（比较器覆盖集=全集）与 C1 登记快照字段的验收目的精确对应。

### 3 编号对得上 —— PASS

首轮 14 组逐号命中全部维持（NCMAP050~055 预占、F72+、NCMAP019 家族 12 项 :1811-1822、A-27/A-26/A-14/A-15、四计数 25/24/1/0、六步 SOP :27-36、assignmentplan.cs:13、DegradationDetectorBase.cs:173-181、AC-1~13 并集）。本轮新增：C3 计数 117/50/67→123/56/67 与 `DiagnosticCoverageMatrixTests.cs:186-188` 常量实测吻合；`check-diagnostics-sync.sh` 实跑「全索引上界 NCMAP049」进一步印证 050 起续编无占用。

### 4 结构合规 —— PASS

首轮判定维持：卡构成齐备（实现×3+验证×1+复审×1+R0 栅栏锚+卡审首卡）、2N+6 豁免理由成立、依赖栅栏满足、人员/模型独立（team.json 实证）。C2 标题行修复后 §3 卡合同结构完整。

## 三、M-04 改判说明（本轮唯一实质修正）

首轮报告以 `DiagnosticCoverageMatrixTests.cs:47` 注释「115 码 = 数字族 48 + F 系 67」推算「新增 6 码后 121/54/67」——该注释是陈旧行。实测 :186-188：

```csharp
private const int ExpectedTotalCodes = 117;   // = 116 + NCMAP049（:184-185 注释）
private const int ExpectedNumericCodes = 50;
private const int ExpectedFluentCodes = 67;
```

本批新增 6 枚数字族码（NCMAP050~055）后正确值 = **123/56/67**（F 族复用 NCMAP_F70 不加新码，67 不变）。任务书 :175 已按实测修正并显式注明「非陈旧注释 115/48/67」。**判定：captain 修法正确；首轮 M-04 数字错误由本报告更正。** 依据（`~/.dsh/AGENTS.md` §十.2 编号自洽 + 反证）：注释行属记账类漂移，常量行是门禁活数据——判据以常量为准。

## 四、新发现（low 级备案，不阻断放行——属本地环境与脚本承载缺陷，非任务书合同缺陷）

- **R2-L1（low）**：`scripts/check-fluent-negative-cases.sh:17` `export PATH="$HOME/.dotnet:$PATH"` 把用户级 dotnet（仅 SDK 10.0.401）置于最前，而 `global.json` 钉死 11.0.100（`rollForward: disable`）→ 本机实跑时构建直接失败（SDK not found），日志零 CS 错误，门禁 0/18 全 FAIL。修法：删该行（依赖全局 PATH）或改插 `$HOME/.dotnet` 于 PATH 末尾。**CI 不受影响**（`ci.yml:346-349` 用 setup-dotnet 11.0.100 纯净环境）。
- **R2-L2（low）**：SDK 11.0.100 下 `dotnet build > 文件`（重定向且非 TTY）产出 **DTSZ 压缩二进制日志**（MSBuild 18 终端日志器行为，`-tl:false` 亦不豁免），脚本 :61/:69 grep 解析不到任何错误码 → 即使 SDK 正确也 0/18 全 FAIL。实测修法：build 行加 `-v:q`（quiet 档强制纯文本输出），加后本机实测 **18/18 全 PASS**（独立克隆 + 真实仓库双环境验证，40 条 CS 错误逐例码全部与期望表吻合）。CI ubuntu 上 stdout 非 TTY 时是否触发同压缩行为未实测——**建议 captain 落一张独立小卡修脚本（两行：PATH 顺序 + `-v:q`）并登记经验条目**；C3 acceptance 8 / C4 verify 4 引用的命令在修复后才能在本机跑绿，CI 侧现状判定以 CI 实跑为准。
- **R2-L3（low，备注）**：`check-api-coverage.sh` 依赖 `dotnet docfx metadata` 生成物（gitignored `docs/zh-CN/reference/api/`），本地裸跑报 exit 2（前置缺失，脚本 :26-27 自述口径）；C3/C4 交卷时按脚本头注先跑 metadata 或以 CI docs.yml 为准，不构成合同缺陷。

## 五、总结论

**复审结论：通过（首轮 11/11 闭环 + 四项全 PASS）。** 任务书 TB-20261212-01 @ 191dc01 可放行：R0 与 C1~C5 质量卡由 captain 建卡；audit-1 在任务书状态行「一句话依据」栏由 captain 追加「卡审通过（audit-1 + workbuddy/glm-5.3-flash + 2026-12-12 22:3x，复审 r2）」。§四 3 条 low 备案不阻断，建议随批次收口一并登记。

---

*判据：04-评审清单模板.md §10.2（复审绑首轮同一审计成员、新建不复活）、02A-流程纪律.md §0.2.6。复审为 work 卡、无 verdict；本报告与首轮报告共同构成复审凭据。*
