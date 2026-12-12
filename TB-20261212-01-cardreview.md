# 卡审核实报告 —— TB-20261212-01（NCMapper Default 终端任务书）

| 字段 | 内容 |
|---|---|
| **审计卡** | t1（卡审首卡，team `default-terminal-impl`，owner audit-1） |
| **审计人 / 模型** | audit-1 / `workbuddy/glm-5.3-flash`（provider=local），与编制者 captain（qwen）错开 |
| **审计时刻** | 2026-12-12 21:31 ~ 22:0x（Asia/Shanghai） |
| **被审对象** | `TB-20261212-01-default-terminal-taskbook.md`（commit 124ad16，工作区干净）+ C1~C5 卡合同（任务书 §3）+ R0 卡 |
| **判据** | `04-评审清单模板.md` §10（四项核查逐条判法）+ `02A-流程纪律.md` §0.2.6 |
| **结论** | **不通过** —— 第 1 项（卡底完备）不成立：1 blocker + 2 high + 5 medium + 3 low；第 2/3/4 项 PASS（基线五项实测全绿，见 §三） |
| **报告落盘位置** | 仓库根 `TB-20261212-01-cardreview.md`（不在被审范围，未写入任务书及其 inScope 覆盖路径） |

---

## 一、四项逐条结论

### 1 卡底完备 —— **FAIL**

**实测过的基线（本项 ④「verify 基线绿」成立）：**

| 命令 | 结果 |
|---|---|
| `dotnet build NCMapper.slnx` | exit 0，0 错误（8 个既有 samples CS8602/8603 警告） |
| `dotnet test test/NCMapper.SourceGen.Tests --filter "FullyQualifiedName~EquivalenceRegistryIntegrityTests"` | exit 0，28/28 通过（四 TFM） |
| `pwsh scripts/check-locales-drift.ps1` | exit 0（537 key 全语言一致） |
| `dotnet test test/NCMapper.Tests --filter "FullyQualifiedName~PublicApiTests"`、`--filter "FullyQualifiedName~DiagnosticCoverageMatrixTests"` | 交卷时附实测结果（见审计卡 output） |

**问题清单（分级）：**

#### blocker

- **B-01｜第 1 项 / C2 幽灵交付项**：C2 `deliverables` 写 `src/NCMapper.SourceGen/ProjectionExpressionFactory.cs`——**该文件不存在**。实际路径是 `src/NCMapper/Internal/ProjectionExpressionFactory.cs`（grep 全仓唯一命中）。C2 的 `inScope` 也只列了这条幽灵路径。后果：实现者按卡落文件找不到目标、改真实路径又越出 inScope——照做即撞墙（判据一①②全中）。**修法**：C2 deliverables 与 inScope 均改为 `src/NCMapper/Internal/ProjectionExpressionFactory.cs`；同时处理与 C1 `inScope: src/NCMapper/` 的相交（修法见 L-01）。

#### high

- **H-01｜第 1 项 / C2 卡合同缺标题行**：§3 中 C1/C3/C4/C5 均有 `### Cx 标题（owner，kind，依赖）` 标题行，**唯独 C2 的卡合同主体（objective 起，任务书 :139）直接接在 C1「本卡硬性要求」之后，无标题行**。C2 的 owner（dev-2）、kind、依赖（C1）只存在于 §1 批次表。后果：captain 批准后按 §3 建质量卡时，C2 段会被误读为 C1 的第 5 条硬性要求，owner/依赖需跨表拼装——漏建依赖或建错 owner 的动作风险真实存在。**修法**：在 :139 前补 `### C2 投影积极路线（dev-2，implementation，依赖 C1）`。
- **H-02｜第 1 项 / C2 探针条无具体测试文件与命令**：C2 acceptance 1「跑探针测试 → passed」与 verify 3「FreeSql 探针测试（前置闸，产物入库）」均未点名测试文件路径与可执行命令（对照 C2 其余 6 条均有 `dotnet test ... --filter ... --minimum-expected-tests` 完整命令）。卡底完备 ①③ 对该条直接不成立。**修法**：写实探针测试文件路径（如 `test/NCMapper.IntegrationTests/FreeSqlDefaultProbeTests.cs`，以落卡时实际命名为准）与完整 `dotnet test` 命令，acceptance 与 verify 同文。

#### medium

- **M-01｜C1「同命令」回指链歧义**：C1 acceptance 8（F70）/17（NCMAP052）写「同命令」，但回指对象不明——8 的上一条（7）用的是 `MapDefaultAttributeTests`（SourceGen）命令，而 F70 是 Fluent 通道诊断；测试类写死清单（§2）规定 Fluent 路径落 `DefaultTerminalTests`、特性路径落 `MapDefaultAttributeTests`。若 8/17 的用例落 `DefaultTerminalTests`，「同命令」指向的 `--minimum-expected-tests 8` 计数就错位（该命令下限 8 是给 MapDefaultAttributeTests 的）。**修法**：8/13/17 各自写实命令（含正确的 filter 与下限），不再用「同命令」。
- **M-02｜C1 acceptance 13 无命令**：「跑 SnapshotEquivalenceComparer 断言用例 → passed」未给命令与用例名（其余 16 条均有）。**修法**：补 `dotnet test` 命令 + 断言用例名 + `--minimum-expected-tests` 下限。
- **M-03｜C1 verify 6 占位符未写实**：`pwsh scripts/verify-equivalence-gate.ps1 -BaseRef {基线}`——`{基线}` 是占位符，该命令现状无法实跑（硬性要求 4「verify 命令本地实跑过、基线绿」）。**修法**：发卡写实（如 `-BaseRef HEAD~1` 或基线分支名）并由 captain 预跑一次；或改写为「分支首提交前以 `git diff` 空集验证 exit 0」的实跑口径。
- **M-04｜C3 acceptance 4 计数写死旧值**：「计数 115/48/67 更新」——本批新增 6 个数字族码（NCMAP050~055），落地后正确值为 **121/54/67**（F 族复用 F70 不加新码，67 不变；115=48+67 为现值，实测 `DiagnosticCoverageMatrixTests.cs:47`）。保留旧值数字有被实现者当成目标值的误导风险。**修法**：改为「计数更新至 121/54/67（6 码新增后；落卡时按实际新增码数复核）」。
- **M-05｜C3 acceptance 9 / verify 未点名 samples 门禁脚本**：「跑 samples 门禁脚本 → exit 0」未写脚本名（scripts/ 下有 check-sample-readme-sync.sh / check-demo-coverage.sh / check-demo-assertions.sh / run-demo-all.sh 多个候选）；C3 verify 1~7 也不含 samples 门禁与 CHANGELOG 验证命令。**修法**：点名具体脚本并入 verify。

#### low（不阻断放行，建议 captain 修卡时顺手落实）

- **L-01｜C1/C2 inScope 相交**：C2 补真实投影工厂路径后与 C1 `inScope: src/NCMapper/` 相交。C1→C2 串行，若插件仅对并行写卡拒绝相交则无碍；稳妥修法 = C2 inScope 用精确文件路径并实测建卡（被拒即收窄 C1 inScope 措辞）。
- **L-02｜外部仓库锚点无标注**：§2 投影翻译行引 `ProjectionBuilder.cs:199`——AutoMapper 外部仓库路径（`D:\Code\2026\AutoMapper`，本仓不可复核），任务书未注明「外部仓库，转引自可行性 §2.5/方案书 R3 已核实」。建议补注。
- **L-03｜C4 verify 未逐条展开**：C4 verify 写「同 acceptance 所列命令」，而 acceptance 2 用「+」合并了多个门禁脚本；`commandsRun` 须与 verify 逐条同序同文（模板 02 §7.1），建卡时必须拆开写实（含 comment-noise 实际脚本名 `check-comment-process-noise.ps1`、symbol-refs 实际为 `check-comment-symbol-refs.ps1`）。

### 2 判据可验 —— **PASS**

- C1 acceptance 1~12/14~17：每条 = 做什么 → 完整 `dotnet test` 命令（filter + `--minimum-expected-tests` 下限）→ 退出码 0 + 点名用例；断言要求「赋值发生而非没报错」（:104）符合方案书「断言业务结果」要求。权威侧核对点成立。
- C1 acceptance 18 / C3 acceptance 7：人工核对条，方案书 AC-3/AC-13 明写「人工判定、写进交付证据」——口径一致，可验。
- C2 acceptance 2~5：断言 `EfCore/FreeSqlDegradationDetector.NeedsDegradation(...) == false` + 抓 SQL（`ToQueryString`/`ToSql`）含 CASE WHEN + 对照组 Convert 仍降级（:145 明禁反断言）——权威侧（SQL 文本 + 降级判定位），方案书 AC-5 观测面已终签。InternalsVisibleTo 前提实测成立（`src/NCMapper.EFCore/NCMapper.EFCore.csproj:19`、`src/NCMapper.FreeSql/NCMapper.FreeSql.csproj:19` 均含 `NCMapper.IntegrationTests`）。
- C4 acceptance 1：相对口径（「相对基线无新增失败，基线失败项在卡面注明登记编号」）——符合用户级 AGENTS §十.2 恒假防死锁写法。
- C5 acceptance 1~4：四问逐条 + 三段 output + reviewedArtifacts 自查，可判。
- C2 acceptance 1 探针条缺命令的缺陷已归入第 1 项 H-02，此处不重复扣。

### 3 编号对得上 —— **PASS**（逐号 grep 实测）

| 编号/锚点 | 任务书 | 权威侧实测 | 结论 |
|---|---|---|---|
| NCMAP050~055 预占 | §2「落卡时按登记面现状复核编号」 | 数字族最大实为 **NCMAP049**（`src/NCMapper.SourceGen/Models.cs:897`；全库 grep 无 050~055 占用；NCMAP099 为早占特例） | ✅ 050 起续编成立 |
| F 族 F72+ 预占、F70 复用 | §2 | F 族最大实为 **F71**（`DiagnosticDescriptors.Fluent.cs:910` `NCMAP_F71`）；F70 分支扩展语义与方案书 §3.8 一致 | ✅ |
| NCMAP019 家族 12→13 项 | §2 引 `MappingExtractor.cs:1811-1822` | 实读 ：1811-1822 恰 12 项（MapFrom/MapProperty/MapIgnore/Mask/Convert/ConvertBack/MapNoAutoInclude/BeforeMapping/AfterMapping/MapWhen/MapFormat/MapNoAutoMatch） | ✅ 行号与计数双准 |
| A-27 / A-26 最大 / A-14/A-15 退役 | §2 等价对行 | `EquivalenceRegistry.cs`：A-26 为最大在册（A-25 NoAutoMatch 迁移、A-26 ConvertSourceSide）；:138-139 注释「A-14/A-15 退役」；`EquivalenceRegistryIntegrityTests.cs:158-166` 四计数 25/24/1/0（实测行号吻合） | ✅ 26→27 与计数 26/25/1/0 双准 |
| 快照六步 SOP 锚 `SnapshotFieldRegistry.cs:27-36` | §2 | 实读 ：27-36 = 「新增快照字段 SOP 检查单」七步列表 | ✅ |
| AssignmentKind `assignmentplan.cs:13` 追加末尾 | §2 | `internal enum AssignmentKind` 实在 :13 | ✅ |
| Compose 降级锚 `DegradationDetectorBase.cs:173-181` | §2 | 实读 ：173-181 = ComposeMappings foreach 消费循环 | ✅ |
| `RuntimePropertyMapping` 仿 HasConverter/HasMask | §2 | `RuntimePropertyMapping.cs:38/:47` 两字段在；`RuntimeComposeMapping.cs:13` public sealed class 在 | ✅ |
| AC-1~13 全覆盖 | 各卡 coverageOf | C1(1,2,3,4,7,8,9,10,11) ∪ C2(3,5,6) ∪ C3(10,12,13) ∪ C4(12) ∪ C5(全部) = AC-1~13 无缺号 | ✅ |
| §2 接口写死清单 ↔ 方案书 | 逐行比对 | Fluent 签名/特性定义/attributenames 常量/快照字段/运行时三件套/发射内核/等价对/诊断码/投影两形态/Compose 承接——与 PD-20261212-01 §3/§4 逐项一致；任务书写死参数次序（方案书留「落卡定稿」）是收紧不是冲突 | ✅ |

记账类备案（不阻断）：L-02（外部仓库锚点未标注）、`docs/zh-CN/explanation/dual-channel.md` 的「能力差异面」现文（:142-149）无「允许差异表」表格形态，C1 acceptance 18 的「允许差异表含该档」落卡时需按先例格式增补表格行（措辞以方案书 AC-3 负向条为准）。

### 4 结构合规 —— **PASS**

- **卡构成**：实现×3（C1/C2/C3）+ 验证×1（C4，verification）+ 复审×1（C5，review）+ 栅栏锚 R0（requirements）+ 卡审首卡（work，团队第一道卡）——齐备。传统单批次 1 路 review 复审，符合 02A §0.3.4。
- **2N+6 公式豁免**：本任务书纯后端、无界面卡/服务卡/组件卡/联调卡，公式（02A §0.3.8）不适用；豁免理由成立（「无界面卡 / 无跨页流程 / 无契约联调」逐条核实——全部 7 张卡均无界面语义）。
- **依赖栅栏**：C1~C3 依赖 `[卡审首卡, R0]`（requirements 卡在闭包内，`quality-gates.ts:467-482` 栅栏满足）；C4/C5 经 C1~C3 闭包亦含两锚。
- **人员独立**（team.json 实证）：qa-1（qwen3.8-flash）≠ dev-1/2/3（deepseek）；review-1（glm）≠ 实现 owner；audit-1 绑 `workbuddy/glm-5.3-flash` ≠ 编制者 captain（qwen）——模型错开成立。全量回归验证卡 C4 owner ≠ 任何实现人 ✓。
- **C2 标题行缺失**已计入第 1 项 H-01（属卡底合同完整性，不重复计入结构项）。

---

## 二、总结论与处置

**卡审结论：不通过（第 1 项卡底完备 FAIL：1 blocker + 2 high + 5 medium + 3 low；第 2/3/4 项 PASS）。**

按 02A §0.2.6 / 04-§10.3 处置：

1. 本卡 `status=failed`，审计卡 `output` 引用本报告与上述分级清单；
2. **captain 修任务书**：逐条落实 B-01、H-01、H-02（必修），M-01~M-05（应修），L-01~L-03（建议顺手修）；
3. 修订完成后由**同一审计成员（audit-1，同模型 glm）建复审卡（新建不复活）**，凭本清单逐条核对修复 + 四项重核；
4. 复审通过前，全部实现卡不得放行（依赖门禁已由 DAG 承载）。

## 三、基线实测汇总（卡审当日）

| # | 命令 | 退出码 | 备注 |
|---|---|---|---|
| 1 | `dotnet build NCMapper.slnx` | 0 | 0 错误；8 个既有 samples 警告（CS8602/8603） |
| 2 | `dotnet test test/NCMapper.SourceGen.Tests --filter "FullyQualifiedName~EquivalenceRegistryIntegrityTests"` | 0 | 28/28（四 TFM） |
| 3 | `pwsh scripts/check-locales-drift.ps1` | 0 | 537 key 一致 |
| 4 | `dotnet test test/NCMapper.Tests --filter "FullyQualifiedName~PublicApiTests"` | 0 | 36/36 通过 |
| 5 | `dotnet test test/NCMapper.SourceGen.Tests --filter "FullyQualifiedName~DiagnosticCoverageMatrixTests"` | 0 | 44/44 通过 |

工作区状态：`git status` 干净（HEAD = 124ad16，任务书重构提交）；审计过程零文件改动（本报告除外）。

---

*判据：04-评审清单模板.md §10（sha256 前 16 位 29B1E4CB7477A417）、02A-流程纪律.md §0.2.6（A0D179FF76E9767A）。审计为 work 卡、无 verdict；复审凭本清单逐条核对。*
