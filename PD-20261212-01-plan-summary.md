# PD-20261212-01《NCMapper Default 终端方案书》三路评审汇总与裁定

> 汇总对象：`PD-20261212-01-plan-R1.md`（382 行）、`PD-20261212-01-plan-R2.md`（149 行）、`PD-20261212-01-plan-R3.md`（116 行）
> 被审文件：`PD-20261212-01-default-terminal-plan.md`（144 行，sha256 `E9AAD3E10AEA622BCC616F91F3E261F70831B894FDB349560A1E0CD29AD479E8`）
> 参照：`REQ-20261209-01-default-terminal-feasibility.md`（v3，447 行）、`REQ-20261209-01-feasibility-summary.md`（体例基准）
> 汇总人：synth-1（换模型汇总，独立于三路任何一路）｜日期：2026-12-12
> 边界：只汇总、只写本文件；方案书与三份评审报告一字未改，未改任何代码。

## 0. 汇总方法与本路独立复核

**不按票数裁定。** 三路结论不一致（R1 不可进 / R2 修订后进 / R3 可进）时，逐条打开源码自己复核再裁；三路一致处同样复核——两路同向也可能是同一处误读。

本会话实测复核（非转述）：

| # | 复核项 | 方法 | 结果 |
|---|---|---|---|
| 1 | 公开 API 基线门禁是否属机械强制 | 读 `test/NCMapper.Tests/PublicApiTests.cs:13-16` | **成立**：「任意公开成员签名变更（含"同行参数类型变化"）均导致本测试失败」 |
| 2 | 投影降级承载门禁硬编码计数 | 读 `.../Equivalence/ProjectionDowngradeCarryIntegrityTests.cs:44-48` | **成立**：`:44` missing 即红 + `Assert.Equal(12, mechanical.Count)`（注释列 12 实现链条 6→8→9→10→11→12） |
| 3 | Fluent 公开面双向锁三计数 | 读 `.../Equivalence/FluentSurfaceIntegrityTests.cs:24-45` | **成立**：`ExpectedPairs=29` / `ExpectedDistinctMethodNames=19` / `ExpectedDeclaringTypeCount=5`，`:24-28` 明写「计数守门」 |
| 4 | Check6 签名级台账 | 读 `.../Equivalence/SignatureCoverageIntegrityTests.cs:19-27` | **成立**：五类红含 `UNREGISTERED`（新增公开签名/属性未登台账）与 `UNDERCOUNT` |
| 5 | Check7 诊断矩阵硬编码码数 | 读 `.../Equivalence/DiagnosticCoverageMatrixTests.cs:14-25` | **成立**：115 = 48 + 67；四红 `UNREGISTERED`/`COUNT`/`DIAGCOVER_MISSING_POS`/`DIAGCOVER_MISSING_NEG` |
| 6 | 快照字段六步 SOP 与漏 Equals 的后果 | 读 `.../Equivalence/SnapshotFieldRegistry.cs:27-36` | **成立**：六步逐项标护栏名；②③漏项后果原文「增量缓存把不同快照判等 → 生成期陈旧复用（缺陷家族 007②/008/010）」——**静默正确性缺陷**，非测试红可兜 |
| 7 | 诊断码占用实况 | grep `src/` 全量 `NCMAP04[5-9]`/`NCMAP05` | **NCMAP045/046/047/048/049 全部已占用**（049 = 集合构参构建期拦截，`Models.cs:897`）；`NCMAP050+` 零命中 = 空闲 |
| 8 | F 族最大编号 | grep `DiagnosticDescriptors.Fluent.cs:910`、`AnalyzerReleases.Unshipped.md:59` | **F71 为最大**（F72 空闲）→ 方案书「F72+」成立、「NCMAP049+」失实 |
| 9 | 诊断三方对账脚本判定域 | 读 `scripts/check-diagnostics-sync.sh:14-36` | **成立**：①ID 集合相等 ②严重度一致 ③三态 ④无重复 ⑤索引句上界；仅数字族入对账域，F 族不判 |
| 10 | locales-drift 是否覆盖 docs 章节 | 读 `scripts/check-locales-drift.ps1:3-34` | **不覆盖**：判据为 `locales/zh-Hans/NCMapper.xml` 的 `<member name>` key 集合差集，对 `docs/**` 零覆盖 |
| 11 | NCMAP019 家族清单项数 | 读 `MappingExtractor.cs:1811-1822` | **12 项**属实（MapFrom + 11）；方案书引 `:1812-1823` 行号偏 1 |
| 12 | F59 真冲突表分组 | 读 `FluentExtractor.cs:906-923` | **四组 11 分支**属实（①Ignore×一切 ②脱敏/格式化×树递归 ③脱敏×JSON ④格式化×JSON），无 Default 槽 |
| 13 | `AssignmentKind` 追加约束与槽位注册 | 读 `assignmentplan.cs:82-97`、`AssignmentStrategyResolver.cs:28-54` | **成立**：`:86` 原文「枚举值追加于末尾（策略数组按 (int)Kind 下标注册，追加不移动既有槽位）」；槽位数组按 `Enum.GetValues<AssignmentKind>().Length` 定长（现 14 槽） |
| 14 | 可空边界双读矛盾（R2 F-04） | 读方案书 `:72` vs `:120` | **成立**：`:72` 定「目标 int? + Default(0) 归一为 0，阈值是归一失败」；`:120` AC-1 负向写「类型与 TProp 不符报诊断」——同一实现在 int vs int? 上两判 |
| 15 | `InternalsVisibleTo` 是否含 IntegrationTests（R1 标"未核实"的盲区） | grep `src/NCMapper/**` | **含**（`NCMapper.csproj:67` `NCMapper.IntegrationTests`，另含 Tests/SourceGen.Tests/AotTests/FuzzTests）→ **AC-5 观测面可解，R1-M2 的未核实前提关闭** |
| 16 | 下一个可用 A 编号（R2 F-02/H2 所需） | grep `EquivalenceRegistry.cs` 全量 A 登记 | **A-26 为最大**（A-14/A-15 已退役，编号不复用）→ 新增等价对取 **A-27** |
| 17 | 等价门禁脚本触发面与逃生门 | 读 `scripts/verify-equivalence-gate.ps1:1-34` | **成立**：diff 触 `MappingExtractor*/FluentExtractor*/ChainCallParser/Models.Snapshots/MappingSnapshotBuilder*` 且 `Equivalence/` 无改动 → exit 1；逃生门 = PR label `skip-equivalence-gate`（须登记理由） |
| 18 | 测试工程个数与 TFM | 列 `test/` + 读 `NCMapper.IntegrationTests.csproj:3` | **7 个工程**（AotTests/CrashProbe/FluentNegativeCases/FuzzTests/IntegrationTests/SourceGen.Tests/Tests）；IntegrationTests = `net8.0;net9.0;net10.0;net11.0` 四 TFM |
| 19 | 方案书是否提及承载链与 approved 基线 | grep 方案书 `CapabilitySurfaceRegistry|ProjectionDowngradeCarry|RuntimePropertyMapping|approved|FromJson|MapTree|overrideIgnore` | **仅 3 处 `overrideIgnore` 命中**（:33/:53/:89，均为 API 形态与 `From(defaultValue)` 否决）；承载链、approved 基线、FromJson/MapTree **零命中** |
| 20 | 运行时承载字段载体实况 | 读 `Runtime/RuntimePropertyMapping.cs:11-50` | **成立**：该类型为「运行时属性映射对」，逐字段承载 `HasConverter`/`ConverterDeclaringType`/`HasMask`/`MaskTypeName` 等 → 加 Default 必须同时加该处承载 |
| 21 | `MapWhen` 守卫与转换前值口径 | （转引，本路未另开原文，采 R1/R2/R3 三路同向实测） | 三路均实测 `advanced.md:27-33/:37` 内容属实，无异议 |
| 22 | `--filter` 无匹配时是否零失败退出 | 试运行 vstest（已构建产物） | **未实测**：沙箱禁止匿名管道，`dotnet vstest` 启动 testhost 失败（EPERM）。该前提按 R1 标注保留为「未实测，交任务书实测」 |
| 23 | 业务仓库 `.cs` 计数 17638 vs 20039 | （R2 提出，本路未复测外仓） | 方案书该数为可行性 v3 转引；计数差异属记账类，不影响「0 处不构成否决」结论 |

---

## ① 三路共识（高可信，进任务书前必须落地）

三路独立命中且本路复核过的项。**共识不等于定级一致**，定级见 ②。

### C-1 方向正确、该做、九项裁决逐项对得上（三路全中，零异议）

方案书 `:10`/`:17`/`:33-45`/`:70-76` 把 A-2（做）/A-1（类型域）/A-4（`[MapDefault]`）/A-3（积极投影）/§4.1（正向专属）/§4.2（候选 B）/A-5（定次序+文档）/形态 B（`emptyAsNull`）/§4.4（组合面定稿）逐项落为验收标准，**无翻案、无静默缩水、无越权代拍**。三路对「该不该做」的判断完全一致。

**本路裁定：这一条不需要任何后续动作，也不需要重新裁决任何既有裁决。**

### C-2 诊断码「NCMAP049+」失实（R1 + R2 + R3 三路全中，本路核实）

- 方案书 `:40`、`:139` 两处写「F72+ / NCMAP049+ 预占」。实测 NCMAP049 已被「集合构造实参对不可转换」占用（Error，`Models.cs:897`、`AnalyzerReleases.Unshipped.md:51`、resx×2 + Designer 齐备）；`NCMAP050+` 全域零命中。
- 「F72+」成立（F71 为最大）。
- 三路定级分歧：R1 blocker（B6 内）、R2 high（F-01）、R3 medium（F-01）。**本路裁定见 ②D-1。**

### C-3 组合面漏 Default × FromJson / Default × MapTree 两维（R1 + R2 + R3 三路全中，本路核实）

- 可行性 `:399` 原文点名「Default × Mask/Format/FromJson/MapTree 组合面未定 …… 须明确答案：叠加合法 / 互斥 / 未定义」；方案书 `:75` 只答了 Mask/Format、Ignore、MapWhen 三维，`§6` 未决问题（`:138-140`）也未列这两维。
- 威胁面本路核实：FromJson 本身是**不可翻译声明**（`orm-degradation.md:99` 与 `features.md:69` 均列 `IsFromJson` 强制降级），与 Default「积极投影不降级」的价值主张正面接触；MapTree 是类级/属性级树递归，其消费方不是 `Default` 发射路径。两者语义都不是「可类比处置」的轻项。
- 三路定级：R1 high（H6）、R2 high（F-03）、R3 medium（F-02）。**本路裁定见 ②D-2 / ③A-1。**

### C-4 方案书漏列仓库既有机械门禁的同步义务（R1 主攻 7 条 + R2 F-02 部分同向，本路全数核实）

本路 20 项复核里 #1–#6、#9、#13、#17 共 9 条门禁断言全部成立。**这不是「方案书写得不够细」，而是照方案书做必然撞红**：新增公开 API（`.Default()` + `[MapDefault]`）→ 撞 approved.txt 基线 + Fluent 公开面双向锁 + Check6 台账；实现 `IProjectionPolicy` → 撞承载登记 + 硬编码 12；加快照字段 → 撞六步 SOP；加诊断码 → 撞 Check7（115=48+67）+ 三方对账。

**本路裁定见 ②D-3。**

### C-5 AC 判据强度不足（R1 主攻 5 条不可判，R2 命中 AC-2/AC-12）

两路交叉后确认的 AC 缺陷面：AC-1/AC-2（filter 无用例命名规范与条数下限）、AC-3（跑既有 8 对等价测试，Default 零覆盖照样绿；且 `verify-equivalence-gate.ps1` 必红）、AC-4（反射取不到调用关系）、AC-12（「两测试工程」窄于实况 7 个）、AC-13（locales-drift 顶替 docs 对照）。

R3 对 AC 体系的评价是「可判定性强」，与 R1/R2 直接冲突。**本路裁定见 ②D-4。**

---

## ② 分歧与裁定

### D-1 「NCMAP049+」是记账类还是必修项？

| 路 | 观点 | 定级 |
|---|---|---|
| R1 | 数字族新码会撞 `check-diagnostics-sync.sh` 的 ID 集合对账，属门禁红 | blocker（并入 B6） |
| R2 | 照抄取号撞已占用 id，对账门禁红 | high |
| R3 | 预占声明本身失实，但未决问题 2 已写「落卡时按现状定」有兜底 | medium |

**裁定：P0（必修），但不单列为阻断级 finding。** 理由：三路都指向同一处事实，本路实测确认 049 已占。R3 的兜底理由成立一半（§6 确写「落卡时按登记面现状定」），但方案书的预占声明是给落卡作者的**取号依据**，写错就是「照做会取错号」，按判据一答「是」。R3 的定级偏低不是因为事实错，而是因为它把这条当「编号段」看，没看它同时是三方对账的输入（R1 补的那半：数字族与 F 族登记面不同，方案书抄的六处只覆盖 F 族）。

**修法（逐字）**：`:40` 与 `:139` 的「F72+ / NCMAP049+ 预占」→「F72+ / NCMAP050+ 预占」；并在 `:40` 把数字族与 F 族的登记面**分列**（数字族 = 描述符 + Register + resx×2 + Designer + AnalyzerReleases + `docs/zh-CN/diagnostics/rules.md` 表格行 + `docs/en-US/diagnostics/rules.md` 表格行 + 两语索引句上界；F 族 = 原六处）。

### D-2 FromJson / MapTree 两维由谁定？

| 路 | 主张 |
|---|---|
| R1 | 两条都报诊断（FromJson 反序列化结果回退语义含糊；MapTree 消费方是 `TreeBuilder` 不经 Default 发射） |
| R2 | 三选一 + 说明投影行为，由方案书补 |
| R3 | 二选一：补答，或列 §6 未决问题并写决定人；若需用户拍板则呈报用户 |

**裁定：必须补答，但语义不由评审代拍——交用户（③A-1）。** 理由：这是**已裁过的同一决策面的延续**（用户 2026-12-12 已就「组合面语义」明确裁过 Mask/Format、Ignore、MapWhen 三维），评审代拍等于替用户补一个他没做过的裁决。R1 的两条诊断建议作为**候选方案**呈报，不是结论。

### D-3 七条机械门禁同步义务：blocker、high 还是「任务书阶段的事」？

三路对此分歧最大：R1 判 7 条 blocker 并据此裁「不能直接进任务书」；R2 只把投影承载链一条判 high（F-02）；R3 未发现。

**本路裁定：全部成立，按 P0（方案书阶段必补）处理，但定级理由要换一个更准的说法。**

- **事实层**：本路 9 条门禁断言逐一实测（复核表 #1–#6、#9、#13、#17），R1 的「必红」判断全部成立。R3 未发现这组问题，是它的视角盲区（它自己 §8 第 1 条也承认「未实测发射内核共用可行性」），不构成反证。
- **定级层**：不采纳 R1「7 条各自 blocker」的拆法，也不采纳 R2「只一条 high」的窄口径。真实结构是**一类问题、七个落点**：方案书 §3 的范围清单是任务书 `inScope` 的唯一来源，清单漏文件 → 实施卡 `inScope` 漏文件 → 交卷撞红。按评审清单判据一「执行一个错误的动作（照做仍被门禁拒绝）」= 阻断，成立；但这七条不是一个修法各改一遍，而是**同一句话的七个子项**，合为一条 P0 更准确，也更好落。
- **必须点明的例外**：B7（快照字段六步 SOP）里有一步是真静默——漏 `Equals`/`GetHashCode` 会让增量缓存把默认值不同的快照判等 → 生成期陈旧复用。这一步**不是「测试红能兜住」的**，`SnapshotFieldRegistry.cs:30-31` 原文已把它列为缺陷家族 007②/008/010。七条里只有这一条具备「红之前先出错」的性质，处置上要单独强调。

**所以 R1 的结论方向我采纳，但它「7 条 blocker」的计数不采纳**——不是七条独立的阻断，是一条范围缺口的七个落点。

### D-4 AC 体系：R3 说「可判定性强」是否成立？

**裁定：R3 的评价不成立，采 R1 的 AC 审计；但 R1 的「可判 / 半可判 / 不可判」三分我重算为两档。**

R3 给 AC 体系打的是「每条都给测试类别+业务断言、禁『没报错』断言、AC-1 有显式命令、AC-12 相对口径、AC-4 含变异验证」，这些**都对**（本路核了 AC-12 的相对口径与 AC-4 的变异条款，确属正面样本）。R3 的错在于它只判「有没有断言」，没判「断言指向的东西存不存在」：

- AC-4 的「反射/调用图检查」——技术手段不存在（反射取不到调用关系）。R3 自己写了「可操作性存疑」但仍判 ✅，并在 §8 用「变异验证构成真闸」自我开脱。**变异验证是加固，不是替代**：变异能证明「改了会红」，不能证明「现在真的共用」。R1 判不可判是对的。
- AC-13 的 locales-drift——R3 判 ✅；本路实测该脚本判据是 `locales/**/NCMapper.xml` 的 key 差集（复核表 #10），对 `docs/` 章节零覆盖。执行者按 AC-13 判「门禁 passed」就认为双语齐了，实际 en 章节可整章缺失而门禁全绿。**这是「相信一个不成立的能力」**，判据一答「是」。

R1 的三分表我按可执行性重算为两档（细节见 ⑤ P0-3）：**必修（判据指向不存在的机制 / 零覆盖 / 无下限）5 条：AC-1、AC-2、AC-3、AC-4、AC-13**；**补齐即可 4 条：AC-5、AC-9、AC-10、AC-12**；**已可判 4 条：AC-6、AC-7、AC-8、AC-11**（AC-6 的探针落点问题见 ③A-2，属「前置卡载体」而非判据缺陷）。

### D-5 AC-12 回归范围：R1 与 R2 同向，R3 未提，本路采纳并收紧

R2 判 high（F-05），R1 判 medium（M5）。本路核实：`test/` 确为 7 个工程（复核表 #18），`IntegrationTests` 是 4 TFM，且它是 AC-5/AC-6/AC-11 的载体。「两测试工程」若按字面理解为 `SourceGen.Tests` + `Tests`，则 AC-5/6/11 的载体不在回归闸内——**收口闸声称跑了全量，实际漏了它自己三条 AC 的载体**。定 P1（必修，但不阻断方向）。

### D-6 R1-M2（AC-5 观测面）与 R1-H7（枚举插中间错配）：本路补实

- **M2**：R1 标「未核实 `InternalsVisibleTo`」，因此保留 medium。本路实测已关闭（复核表 #15：`NCMapper.csproj:67` 含 `NCMapper.IntegrationTests`）→ AC-5 可写「直接断言 `DegradationDetectorBase.Evaluate(...) == false`」，**不必用 SQL 形态反推**。降为 P1（写清观测面即可）。
- **H7**：R1 的机理成立且比它写的更硬——槽位数组定长按 `Enum.GetValues<AssignmentKind>().Length`（复核表 #13），插中间会把 14 个既有槽位逐个错配，**不抛异常、不越界、不报警**，比漏注册隐蔽。方案书 §4 风险表 #2 只写「漏注册 → 静默跳过赋值」，漏了这一形态。定 P1。

---

## ③A 必须用户裁决

### ③A-1 Default × FromJson / Default × MapTree 的组合语义（三选一）

**为什么必须用户裁**：可行性 §6 只给了三个选项（叠加合法 / 互斥 / 未定义），方案书已就 Mask/Format、Ignore、MapWhen 三维获用户裁定；这两维属同一决策面的**未裁部分**，由评审代拍等于替用户补裁决。

| 选项 | 语义 | 代价 / 依据 |
|---|---|---|
| **A（R1 建议）** | 两维均**互斥**，配诊断码 | FromJson 结果本身可能为 null 的回退语义含糊（且 FromJson 恒降级，Default 的「不降级」价值在该属性上无兑现面）；MapTree 的递归消费方是树构建，不经 Default 发射路径。代价：合法组合被误杀的可能（如「JSON 列解析失败 → 落默认对象」），需一个显式出路（走 `Convert`） |
| **B（R2 口径）** | 逐维给答案（可 A 可叠加），并要求说明投影行为 | 更细，但要在方案书里对每个组合写投影路径行为，增加落卡歧义面 |
| **C** | 列入 §6 未决问题，决定人 = 落卡作者 | 最省，但「可行性明确要求答」的必答题继续悬空，实施者自行决定 |

**建议（非结论）**：选 A。理由：两条都指向「Default 与这个组合叠加时语义无法在不引入第二解析层的前提下说清」，而项目已在 A-1 裁决里明确拒绝过「字符串→类型解析层」（备选表「特性侧字符串形态」否决行）。**但这是用户的语义决策，本汇总不代拍。**

### ③A-2（条件触发，现在不需要动作）FreeSql 探针失败后的回退路线

方案书 §6 未决 3 已写「探针失败须用户重裁，不得静默」，决定人 = 用户。这条**处置已正确**，不需现在裁；仅登记为「探针失败时触发」。本路唯一补强：探针必须是**前置卡**交付且产物入库（不能留 `temp/`），否则「失败时再问用户」时工厂已改完（R1-M3）。

---

## ④ 总体裁定

### 结论：**不能直接进入任务书（write-taskbook）阶段；补一轮方案书修订后可以进，无需重开三路评审。**

不是「方向有问题」，也不是「方案书质量差」——恰恰相反，方案书在裁决收敛、备选否决、断言强度纪律三处都是正面样本（R2 §7 观察项、R3 §2 的核对我复核后同意）。阻断点只有一类：**它是任务书 `inScope` 的唯一来源，而它的范围清单漏了 7 处仓库既有机械门禁的同步义务与 4 条 AC 判据形态**。带着这个缺口进任务书，实施卡会照着漏文件交卷，交卷时撞红在方案书未指过的路径上。

### 为什么不是「R2 说的修订后进」那样轻

R2 说「5 条 high 修订后可进」，方向对，但把七条门禁合并成一条（F-02）后判 high，会让人以为「补一段话就行」。实际要补的是**七个不同文件/脚本的同步义务 + 四条 AC 判据换形态**，其中 AC-4 与 AC-13 是**判据本身不成立**（不是不够细）。这类缺陷修订完必须有人复核「新判据真的可判」，不能只改文字。

### 为什么不是「R1 说的 7 条 blocker、要重开评审」那样重

R1 的七条事实全对，但它把「一类问题」拆成「七条独立阻断」，会推出「需要 7 轮」的错觉。实际上：

1. 七条同源同修法（范围清单补条 + 对应 AC 加一条门禁 passed），**一张收口卡可一次落**。
2. 按用户级纪律的**止损阀**：这些属「漏必需项 + 验收条款字面」，只要不动摇方向、结论与边界，**不得自动开第 2 轮及以后的 repair→review 循环**。修订后由 captain 收口卡落 + 单路复核即可，不必三路重审。
3. 三路成员上下文已长（R1 读了 28 个源码/脚本文件、382 行报告），换模型重审的边际收益低于收口卡自检。

### 进任务书的解锁条件（P0 五项，见 ⑤）

P0 全落 + ③A-1 获裁决 → 可进任务书。

---

## ⑤ 修订清单

定级口径：**P0 = 进任务书前必须完成（不改则任务书 `inScope`/`AC` 必然错）**｜**P1 = 方案书阶段必改（不改则落卡时歧义）**｜**P2 = 可攒到落卡一并改**。

### P0（5 项）

| # | 修订项 | 方案书定位 | 具体动作 | 判「修好了」 |
|---|---|---|---|---|
| **P0-1** | 范围清单补「仓库既有机械门禁的同步义务」（**一类七落点**，合并 R1 B1–B7 + R2 F-02） | `§3` 做什么（`:33-45`）+ 受影响文件清单（`:59-64`）+ `§4` 风险表 | ① `§3` 新增一条，逐落点写：**公开 API 基线** `test/NCMapper.Tests/PublicApi.NCMapper.approved.txt`（`PublicApiTests.cs:13-16`）；**投影降级承载登记** `CapabilitySurfaceRegistry.ProjectionDowngradeCarry` + 计数链 12→13（`ProjectionDowngradeCarryIntegrityTests.cs:44-48`）；**Fluent 出口锚点** `FluentExitAnchors` + 三计数 29/19/5→30/20（`FluentSurfaceIntegrityTests.cs:24-45`）；**Check6 签名台账** 新签名 + 新特性属性三行（`SignatureCoverageIntegrityTests.cs:19-27`）；**Check7 诊断矩阵** 每码正例 + 邻界反例锚点 + 计数 115/48/67（`DiagnosticCoverageMatrixTests.cs:14-25`）；**诊断三方对账** 见 P0-2；**快照字段六步 SOP**（`SnapshotFieldRegistry.cs:27-36`）。② 受影响文件清单加 `test/NCMapper.SourceGen.Tests/Equivalence/`、`test/NCMapper.Tests/PublicApi.NCMapper.approved.txt`。③ 快照条按 SOP **六步逐条展开**（字段 → `Equals` → `GetHashCode` → 注册表登记行 + 理由 + 迁出条件 → `SnapshotEquivalenceComparer.Compare*` 比较段 → 守恒期望集与缓存键），并明写「漏 ②③ 会让增量缓存把默认值不同的快照判等 → 生成期陈旧复用，**测试红兜不住**」。④ `§4` 风险表加一行：「漏机械面登记 → 交付撞红在方案书未指路径」。 | 七落点各自能被一句话定位到文件:行号；快照条出现六步全列；风险表有该行；AC 侧有对应门禁 passed（见 P0-3） |
| **P0-2** | 诊断码编号更正 + 数字族/F 族登记面分列（C-2） | `:40`、`:139` | ①「NCMAP049+」→「NCMAP050+」（两处）。② `:40` 拆两族登记面：**数字族** = 描述符 + Register + resx×2 + Designer + AnalyzerReleases.Unshipped + `docs/zh-CN/diagnostics/rules.md` 表格行 + `docs/en-US/diagnostics/rules.md` 表格行 + **两语索引句上界**（过 `check-diagnostics-sync.sh`）；**F 族** = 原六处。③ 注明 `DiagnosticDescriptors.Fluent.cs:675-677` 原文「F 系不参与该脚本对账」——即抄 F 族六处不覆盖数字族。 | 全文 grep `NCMAP049+` 为 0；方案书内 `NCMAP050` 出现 2 处；两族登记面分行列出；出现「索引句上界」字样 |
| **P0-3** | AC 判据换形态（5 条必修：AC-1/2/3/4/13） | `:120`（AC-1）、`:121`（AC-2）、`:122`（AC-3）、`:123`（AC-4）、`:132`（AC-13） | **AC-1/AC-2**：`--filter` 改为「`dotnet test <工程> --filter "FullyQualifiedName~Default" --logger "console;verbosity=normal"` → 输出含 N ≥ {下限} passed 且 0 failed」，并在 `§3` 第 13 条写死测试类命名（`DefaultTerminalTests` / `MapDefaultAttributeTests`）；AC-2 明写**两个工程各跑一次**。**AC-3**：改为「新登记 **A-27**（A-26 为当前最大，A-14/A-15 已退役不复用）+ 新增 `EquivalenceTests.Default.cs` fixture（四档 × 两形态，继承 `EquivalenceFixtureBase`，标 `[EqPair("A-27")]` + `[Trait]`，登记 `EquivalenceRegistry`）→ 跑 `--filter-trait "EqPair=A-27"` → N passed；并跑 `pwsh scripts/verify-equivalence-gate.ps1 -BaseRef {基线}` → exit 0」。**AC-4**：三选一（R1 给的三个，本路建议②+③并取）——② 快照层单点断言（两通道产物在默认值字段与空串开关字段必须同值，并入 P0-1 的比较段）；③ 变异验证（删该函数一个分支，两通道测试必须同时红）。删除「反射/调用图检查」表述。**AC-13**：拆两条，① 「`docs/zh-CN/**` 与 `docs/en-US/**` 新增章节路径一一对应，由评审人逐路径核对并写进交付证据——**明写这是人工判定、本仓无机器门禁**」；② 「`pwsh scripts/check-locales-drift.ps1` exit 0——**管的是 `locales/**` 的 API 注释 key，与 docs 章节无关**」。两条不得互相顶替。 | 全文无「反射/调用图」；出现 A-27 与 fixture 文件名；AC-13 两条并列且各有「这条查什么/不查什么」；AC-2 出现两个工程名 |
| **P0-4** | 组合面补答 FromJson / MapTree（**待 ③A-1 裁决后落**） | `:75`（§4 点 4） | 按 ③A-1 用户裁决落：若选 A → 补「Default × FromJson 互斥，报诊断 `NCMAP050` 族之一；Default × MapTree 互斥，报诊断」并写明投影行为（FromJson 本身恒降级，Default 的积极路线价值在该属性上不兑现）；若选 C → 在 `§6` 未决问题加第 4 条并写决定人。另：明确 Default 在 **F59 真冲突表**（`FluentExtractor.cs:906-923`）的位置（第五槽 / 新一类），并要求 **F70 同维度重复判定**加分支（`:886-895` 现为 `kind switch` + `_ => false` 兜底，不加分支则两次 `.Default()` 静默 last-wins）。 | `§4` 点 4 覆盖六维（Mask/Format、Ignore、MapWhen、FromJson、MapTree、F59 位置）；或 `§6` 有第 4 条且带决定人；F70 分支要求已写 |
| **P0-5** | AC-12 回归范围写实（D-5） | `:131` | 「两测试工程全量」→ 明写工程集合：`SourceGen.Tests` + `Tests` + `IntegrationTests`（**必含，AC-5/6/11 载体**）+ `FluentNegativeCases` + `AotTests`；`FuzzTests` / `CrashProbe` 若不纳入须给理由（AOT 与 §3 不做清单 6 直接相关，不能默认略过）。相对基线口径保留不变。 | AC-12 出现工程清单；每项纳入/排除有理由；「相对基线无新增失败」措辞保留 |

### P1（7 项，方案书阶段必改）

| # | 修订项 | 定位 | 动作 / 判据 |
|---|---|---|---|
| **P1-1** | `AssignmentKind` 必须**追加末尾** | `:37`（§3 第 5 条） | 改为「`AssignmentKind` 枚举**追加于末尾**（`assignmentplan.cs:86` 既有约束：策略数组按 `(int)Kind` 下标注册，插中间即 14 槽全表错配且无任何异常）」；`§4` 风险表 #2 补第二形态「插错位置 → 静默错配策略」。**判据**：出现「追加于末尾」字样，风险 #2 两形态并列 |
| **P1-2** | 快照/运行时承载补 `RuntimePropertyMapping` 与 cm 消费面 | `:36`（§3 第 4 条）、`:44`（§3 第 12 条） | 加「`RuntimePropertyMapping` 加 Default 承载字段（仿 `HasConverter`/`HasMask` 形态）」；`RuntimeComposeMapping.HasDefault` 从文档条挪到投影条，并写明**消费方**（Compose 循环 `DegradationDetectorBase.cs:173-181` 是否同步、投影工厂 Compose 对内是否翻译）。**判据**：三处承载（快照 / RuntimePropertyMapping / Compose）各自点名；`HasDefault` 有消费面说明 |
| **P1-3** | AC-5 观测面写死 | `:124` | 本路已核实 `InternalsVisibleTo` 含 `NCMapper.IntegrationTests`（`NCMapper.csproj:67`）→ 写「直接断言 `DegradationDetectorBase.Evaluate(sourceType, targetType, out _) == false`」；备用：查询次数计数 / `MapTracer` 降级日志。**明禁**「SQL 里出现 CASE WHEN 就说明没降级」（降级路径第二段内存映射同样产 CASE WHEN）。**判据**：AC-5 有观测手段名，且有该禁令 |
| **P1-4** | AC-9 扩至组合面四条 + 双通道 | `:128` | ① Convert+Default 次序（B 候选）② Default+Mask（断掩码作用于回退常量）③ Default+Format（同）④ Default+MapWhen（条件假 → 属性不赋值；条件真且源 null → 落回退值）。**判据**：四条各一，且标「两通道各一条」 |
| **P1-5** | 可空值类型边界：AC 补用例 + 消解双读（R2 F-04） | `:72` vs `:120` | AC-1 增：正向「目标 `int?` + `.Default(0)` 归一允许、不报诊断」，负向「归一失败形态（如 string 目标 + `.Default(1)`）报诊断」；AC-3 等价对含该形态。并把 `:120`「类型与 TProp 不符报诊断」限定为「**归一失败**才算不符」——消除与 `:72` 的同实现两判。**判据**：AC-1 有一正一负可空用例；`:120` 措辞与 `:72` 同口径 |
| **P1-6** | `overrideIgnore` 与 Default×Ignore 豁免衔接 | `:33`、`§4` 点 4 | 写明 `Default + Ignore` 矛盾诊断是否接受 `overrideIgnore=true` 豁免，若接受则写「豁免后谁生效」。既有先例两可：NCMAP022（`Models.cs:738`，OverrideIgnore 同标即矛盾，豁免不免除）/ F23（Ignore+Convert 矛盾 Error）。**判据**：有一条明确句式 + 引用所选先例 |
| **P1-7** | §6 未决 1（构造器/深拷贝）本次定死 | `:138` | 决定人写「方案评审」= 本评审，不能带进任务书。**本路采纳 R1 建议**：构造器实参路径**纳入**（null 回退与属性赋值同语义）、深拷贝路径**不纳入**并给 Info 级诊断明示；AC-11 扩为「构造器实参 + init-only + required + 深拷贝诊断」四条。**判据**：`:138` 从「未决」改为「已定 + 依据」；AC-11 四条 |

### P2（可攒，7 项）

| # | 项 | 动作 |
|---|---|---|
| P2-1 | 行号漂移（方案书 5 处 + 可行性同源） | `CodeGenerator.Mapping.cs` `:1623-1626`→`:1639-1641`、`:1634-1640`→`:1650`；`MappingExtractor.cs` `:1812-1823`→`:1811-1822`；`MappingSnapshotBuilder.cs` `:1207`→`:1208`；`DegradationDetectorBase.cs` `:214`→`:215`（`:214` 是 `[RequiresUnreferencedCode]` 属性）、`:154-166`→`:155-167`；`ProjectionExpressionFactory.cs` `:1739/1747/1839`→Condition 注入点实为 5 处（`:1351/:1430/:1774/:1782/:1874`） |
| P2-2 | 「`ReversePlanner` 五处初始化器」表述 | 实测 `new PropertyMappingSnapshot` 只有 **4 处**（`:265/:306/:360/:421`），`:119` 是注释行。照做不会做错，改表述即可 |
| P2-3 | 状态词 | `:7`「🔄 评审在途」→ 模板状态词表为「🔄 评审/修订在途」（`01-方案书模板.md:40`） |
| P2-4 | `§6` 未决 1 的 P2-14 出处 | P2-14 实为三路汇总 `REQ-20261209-01-feasibility-summary.md:372`，可行性 v3 正文无此编号 |
| P2-5 | 频率计数 | 业务仓库 `.cs` 数 17638（可行性 v3 转引）vs R2 实测 20039；结论「0 处不构成否决」不受影响，落卡时按实测值 |
| P2-6 | `§5`「性能基准无基线可比」措辞 | 仓库实有 45 类正式基线（`benchmarks/baselines/MANIFEST.md`）；对 Default 新场景「无基线」成立，建议限定为「本场景无历史基线」 |
| P2-7 | `§4` 风险表缺 3 行 | 与 Ignore 矛盾 / Default×MapWhen 层次次序 / 职责蚕食——正文已处理，风险表补行即可 |

### 不采纳的修订建议（记录理由，避免重复争）

| 建议 | 来源 | 不采纳理由 |
|---|---|---|
| 重开三路评审复验修订结果 | R1 隐含（7 blocker 语气） | 按用户级纪律**止损阀**：本批缺陷属「漏必需项 + 验收条款字面」，不动摇方向与结论；修订后由 captain 收口卡一次落 + 单路复核即可。三路成员上下文已长，重审边际收益低。**且方案书在冻结期，任何改动须攒到评审链交齐后一次性落** |
| 把 AC-4 判为「已可判」（R3 口径） | R3 §2 表 | 变异验证是加固不是替代：能证「改了会红」，不能证「现在真的共用」。kb #1250 要防的恰是「两份并存但产物一致」，产物等价断言（L2 层已有）对它无效 |
| 把 P0-1 拆成七条独立 finding 各自修复 | R1 结构 | 七条同源同修法（范围清单补条 + AC 加门禁），拆开会让收口卡变成七轮。合并成一条、七落点，落一次核一次 |
| 由汇总代拍 FromJson/MapTree 语义 | R1/R2 隐含 | 属用户已裁决策面的未裁部分，评审代拍越权（见 ③A-1） |

---

## ⑥ 一句话结论

**三路在「方向正确、该做、九项裁决无冲突」上完全一致，分歧只在能不能直接进任务书：R1 判 7 条 blocker（本路核实 7 条门禁事实全对，但它把一类范围缺口拆成了七条独立阻断）、R2 判 5 条 high（把七落点合并成一条，低估了要补的面）、R3 判可进（漏了机械门禁这一整面，且 AC-4/AC-13 两条判据指向不存在的机制却仍判 ✅）。合并裁定：方案书不能直接进任务书——不是方向问题，是它的范围清单漏了 7 处既有机械门禁的同步义务与 4 条 AC 判据形态；补完 5 项 P0（其中 1 项须用户先裁 FromJson/MapTree 语义）+ 7 项 P1 即可进任务书，不必重开三路评审。**

---

*本报告为 PD-20261212-01 方案书三路评审之汇总裁定，独立于三路任何一路的结论；只写本文件，未修改方案书、未修改三份评审报告、未改任何代码。*
