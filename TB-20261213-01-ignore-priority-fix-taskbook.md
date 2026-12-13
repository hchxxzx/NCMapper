# NCMapper Ignore 否决优先级修复任务书

| 字段 | 内容 |
|---|---|
| **任务书编号** | TB-20261213-01 |
| **创建日期** | 2026-12-13 |
| **状态** | ✅ 已收口（ignore-priority-fix）（2026-12-13：**全批次收口**——C1/C2/C3 实现 + t20 修复 + t21 复审 + C5 全量回归收口闸全部通过，交付态（ae0cf8a）相对基线（f327012）零新增失败；三路评审 + 三轮独立复核 + 一路复审全部收口；用户两裁决点（V-1=Warning 拆两码 / F1=选项②扩快照）已落地；终批字节 sha256(16)=41E91169；提交链 51a1a74→a5a7bbc→6c8462b→ae0cf8a。t13 止损阀收口（I1~I3 captain 直修 a62ca8a + 用户终批 + 用户确认解锁），升级锁经用户裁决「实质已收口、插件锁留着」；小尾巴（#1436~#1438 基线红 + F-3/F-4/F-5 + 观察项）已登记中央库顺延后续批次。暂不推送（用户裁决）） |
| **一句话目标** | 修复 MapIgnore 否决优先级在构参路径的两处违反（V-1/V-2），补齐特性侧同标族诊断（U-1/U-2），落成全局原则章与方向组合表（U-3/U-4）并同步门禁登记面；过三路评审、一路复审与全量回归收口 |
| **一句话结果** | MapIgnore 否决优先级在构参路径的两处违反（V-1/V-2）已修复，NCMAP056/057 双码诊断落地（U-1/U-2），忽略优先级全局原则章双语（U-3/U-4）、门禁台账同步（125/58/67）；复审两缺陷（F-1 重复报警 / F-2 否决漏判）已修复；全量回归 6976/0、格式/基线差集零新增，C5 收口闸通过 |
| **依据** | [Ignore 否决优先级审计报告](PD-20261212-01-ignore-priority-audit.md)（review-2，2026-12-12，逐路径带证据）；中央库 #1377（本批需求，用户裁决 2026-12-12：挂账 + 另开小批次，正确性优先、不靠文档豁免维持现状）；规则源 = 方案书 PD-20261212-01 §4 点 4（MapIgnore 最高优先级否决，组件级扩展） |
| **命名与模板** | 文件名 TB-YYYYMMDD-NN；模板 v3 四册 sha256 前 16 位：`02-任务书模板.md` CC863626D1F4DE42（629 行）、`02A-流程纪律.md` A0D179FF76E9767A（342 行）、`00-契约基线.md` 53FEA2C3E2CBE8A4（366 行）、`04-评审清单模板.md` 29B1E4CB7477A417（`~/.dsh/skills/write-taskbook/refs/`） |

**路线判定**：本任务书走**路线 B**（无方案书；审计报告给出修法方向，但诊断码/严重级/消息形态/测试设计/文档落点等具体决策首次在本任务书作出）——任务书须**三路评审**（deepseek / glm / mimo 三路，编制者 captain=qwen 不参与），按评审意见修订后交用户批准，再建实现卡。路线 B **不做卡审**（02A §0.2.6：唯一不做卡审的是路线 B）。实现完成后 1 路 review 复审（review-4，≠ 任何实现 owner）。

## 1. 批次结构

| 批次 | 卡 | owner | kind | 依赖 | 范围摘要 |
|---|---|---|---|---|---|
| 0 | t-doc 任务书承载卡（staged 唯一卡） | doc-1 | work | — | 锚点卡：被审文件 = 本任务书；批准后 doc-1 领取即完成（零改动），output 记文件 sha256 作修订身份 |
| 1 | R1/R2/R3 三路评审（任务书） | review-1/2/3 | review | t-doc | 审本任务书全部设计决策；三路逐字相同描述与验收、模型错开、严禁互看产出 |
| 1 | R0 承接卡（栅栏锚） | doc-1 | requirements | R1,R2,R3 | 三路评审收口 + 用户批准修订版任务书后 verdict=pass 收口；acceptance 含「状态行已按节点更新」条 |
| 2 | C1 构参路径违反修复（V-1+V-2） | dev-1 | implementation | R0 | 构参绑定/深拷贝构参查 Ignore（选项②快照承载）+ NCMAP056 + NCMAP057 双码注册 + 负向用例 + 生成基线闸（verify 不漂移，见 acceptance 11） |
| 3 | C2 族诊断发射（U-1/U-2） | dev-2 | implementation | C1 | 采集侧「值类声明与 [MapIgnore] 同标被否决」Info 发射 + 防误报用例 |
| 4 | C3 文档与门禁同步（U-3/U-4 + 登记面 + #638 候选 a） | doc-1 | implementation | C1,C2 | ignore-priority.md 双语新章 + 方向组合表行 + freesql-multi-table.md 措辞澄清（zh+en）+ rules.md/AnalyzerReleases/矩阵/CHANGELOG 同步（locales 不动——R1 F2） |
| 5 | C4 一路复审 | review-4 | review | C1,C2,C3 | 评审范围 = C1~C3 全部产物 + 跨批次一致性；零 build 纯只读 |
| 6 | C5 全量回归收口 | qa-1 | verification | C1,C2,C3,C4 | local-ci 规范门禁集合（scan/build/test/equivalence-gate/samples/generated-baseline）+ AotTests 构建门 + 格式闸 + 补测项，相对基线无新增失败 |

- **串行理由**：C1→C2 有真实依赖（C2 发射的 NCMAP057 由 C1 注册）；C3 依赖 C1,C2（文档措辞须反映修复后状态）；C4 在全部实现后统一评审；C5 为收口闸（用户级 §11：qa 依赖挂全部实现卡与评审卡）。
- **并行说明**：本批无并行写卡——C1/C2 的 inScope 均触及 `src/NCMapper.SourceGen/` 与 `test/NCMapper.SourceGen.Tests/`，且存在诊断码注册依赖，串行是真实依赖而非默认。
- **人员轮换**：dev-1（C1）→ dev-2（C2）各做一批即换人；doc-1 持 t-doc/R0/C3（前两卡为锚点/承接轻卡）；qa-1 ≠ 任何实现卡 owner ≠ review-4；review-4 ≠ 实现 owner。
- **三路评审模型**：review-1 = deepseek（`local`/`trae-cn/deepseek-v4.1-flash`）、review-2 = glm（`local`/`workbuddy/glm-5.3-flash`）、review-3 = mimo（`local`/`trae-cn/mimo-v2.6-pro`）。**第三路偏离标准三元（deepseek/glm/qwen）的原因**：编制者 captain = qwen，同模型换会话不算换视角（用户级 §5 / 02A §0.2.6 同口径），第三路改绑 mimo 保持独立性（**用户已确认 2026-12-13**）。

## 2. 接口写死清单（实现者不得自设计，照此落地）

| 项 | 写死值 |
|---|---|
| 诊断码 | **拆两码（用户裁决 2026-12-13）**：**NCMAP056（Warning）**=V-1 信号（`.MapCtorParam` 绑定 × Ignore 命中被否决——行为变更、数据落 default）；**NCMAP057（Info）**=U 族死声明（U-1/U-2 值类声明与 [MapIgnore] 同标被否决、不生效）。**落卡时动态复核登记面当前最大值续编**（现状最大 = NCMAP055，`Models.cs:996` + resx 双语 + Designer.cs；#1055 禁硬编码；**编号变更替换清单**：若登记面最大值已移动，056/057 整体顺延，rules.md/AnalyzerReleases/矩阵/CHANGELOG 同步替换）。消息形态对齐 NCMAP021（`Models.cs:725-737`；**校正**：718-722 实为 NCMAP020，三路评审一致）与 NCMAP051（MapIgnore 否决 MapDefault，Info 先例）；NCMAP056 严重级对齐 NCMAP022（Warning，矛盾配置先例） |
| 诊断码覆盖组合 | U-1：`[MapIgnore(Both)]` + `[MapWhen]` 同标；U-2：`[MapIgnore]` + `[Convert]`/`[Mask]`/`[MapFormat]`/`[ConvertBack]` 同标（非 OverrideIgnore 形态；**[ConvertBack] 补入**——R3 发现同族死声明，Fluent 侧同构 F17=Error、NCMAP022 矛盾面含 ConvertBack）；V-1 信号：`.MapCtorParam` 绑定 × Ignore 命中被否决。**严重级已裁（用户 2026-12-13）**：V-1=NCMAP056 Warning（拆两码，U 族=NCMAP057 Info）——不再呈评审 |
| V-1 修法落点 | **选项②扩快照结构（用户裁决 2026-12-13，完整修法）**：`TryBuildBoundConstructorArg`（`CodeGenerator.cs:849-905`）boundSrc 解析后，**读快照 Both-Ignore 承载判定否决**（不再用「同名 pm」载体——Both 形态在物化门 continue 不建 pm，载体挂空，R2 blocker/R1 high 实证）。**修法两步写死（R1 复核 G1 校正）**：① 在 `MappingSnapshotBuilder.cs:573-576` 的 `continue` **之前**新增记录语句（把 Both-Ignore 属性名写入新快照字段）；② `continue` 本身**保留不变**——`AllTargetProperties` / `AllTargetSlots` 的零痕迹口径不动；特性侧 `MappingExtractor.cs:168` 同构记录（同样在 continue 前）。**连带硬约束（C1 不得违反）**：不得使 Both-Ignore 属性进入 `AllTargetProperties`——否则经 `SnapshotMetadataEmitter` 发射进 `AllTargetSlots`，破坏 `RuntimeTargetPropertySlot.cs:15-16` 零痕迹差集重建，`ProjectionExpressionFactory.cs:384-392` 的 `!detailSlotNames.Contains(name)` 分支不再命中 → 被忽略属性在 ORM 投影里由「绑占位常量」回归为「正常绑定查询」，而运行时侧在 C1 outOfScope 无法配套。**反向验收**：`runtime-snapshot` 基线产物的 `AllTargetSlots` 条目数须与改前**相等**（只允许新增快照字段行，不允许新增 slot 行）——见 acceptance 12。**新快照字段连带面（逐文件硬清单，R1 G3 + H2/H3 校正）**：**必改**——`Models.Snapshots.cs`（新字段 + `Equals`/`GetHashCode`）、`Models.cs`（`MappingInfo` 同构字段）、`MappingExtractor.Materialize.cs`（物化透传）、`MappingExtractor.SnapshotConfig.cs`（`ApplyToSnapshot` 重建点）、`DualDriverArbiter.cs`（`Suppress` 重建点）、`ReversePlanner.cs`（`ApplyReverseGlobalIgnoreFilter` 重建点）、`test/NCMapper.SourceGen.Tests/SnapshotConservationTests.cs`（期望行 + 三处重建点白名单）、`test/NCMapper.SourceGen.Tests/Equivalence/SnapshotFieldRegistryTests.cs`（**改期望行时若需要**）；**不改（勿误改，改了必红）**——`test/NCMapper.SourceGen.Tests/Equivalence/ComparerFieldCoverageTests.cs`（**理由**：顶层 `MappingSnapshot` 的 `ComparerMethodByType` 为 `null`，`ComparerFieldCoverageTests` 两臂 `if (methodName == null) continue;` 跳过且不计入 92/33/7——**常量不变**；若按「新字段归类」把 92 改 93 则 `checkedCompared != expectedCheckedCompared` 必红）、`test/NCMapper.SourceGen.Tests/Equivalence/SnapshotFieldRegistry.cs`（**顶层 Compared 免手列，无需登记；但不得登记为 Stripped**——见下条）、`src/NCMapper.SourceGen/SnapshotMetadataEmitter.cs`（**本卡不改**，见 acceptance 11）、`generated-baseline/`（**本卡不改**，见 acceptance 11）。**顶层 Stripped 钉死断言**：`SnapshotFieldRegistryTests.MappingSnapshot_Stripped_HasSixEntries_AfterA25Migration` 硬断言 `Assert.Equal(6, stripped.Count)`——新字段**不得**登记为 Stripped，保持「反射全集 − Stripped 免手列 = Compared」口径，否则 6→7 必红。属性侧亦可复用既有 `DeepCopyNodes.HasMapIgnore`（`Models.Snapshots.cs:1274`，先例 `BuildRequiredMembersWithDeepCopyFallback` `CodeGenerator.Mapping.cs:801-817`）作判定来源之一。**命中落 `default(paramType)` + NCMAP056（Warning）**。**「仅加诊断不改行为」的最小改动版不采纳**（用户裁决：正确性优先）；**选项①+③（Fluent 侧改方向性、Both 形态留不可判定区）不采纳**——用户裁完整修法（§12 正确性优先，否决对所有声明路径生效） |
| V-2 修法落点 | `CodeGenerator.DeepCopy.cs:229-248`（record 构参本体）：构参循环加 `HasMapIgnore → default` 分支（镜像 `:284-290` 口径）；`:278-282`（required 初始化器）：MapIgnore 判定提前到 ctorCoveredProps 之前（与 `:402-406` 无参路径「先判 MapIgnore 再判写入性」对齐）；`ctorArgExprByProp` 复用表（`:282`）同步排除，防占位覆盖语义被构参表达式复活 |
| U-1/U-2 发射落点 | **两落点覆盖全方向形态（R1 F4 校正）**：Both 形态走采集侧 `MappingExtractor.cs:168`（Both-Ignore continue 前记录被否决的值类声明）；方向性形态（`[MapIgnore(ToDto/ToEntity)]` + 值类）在 :168 判 `true&&false` 不 continue、属性正常采集建 pm，落点在生成侧 `CodeGenerator.Mapping.cs:1511`（`ShouldSkipForDirectionPair` 赋值流跳过点，定义 :1474-1479）——**方向命中（声明在当前方向失效）即报 NCMAP057、方向不命中（声明生效）不报**（R1 F5/R3 F2「命中即报」口径，与用户已裁否决规则一致）。采集点 `MappingExtractor.Properties.cs:493-569` 查 MapIgnore 同标。发射面覆盖用**通道枚举法**（#1253）：特性侧 × 值类五种（Convert/Mask/MapFormat/MapWhen/**ConvertBack**）× 方向三态（Both/ToDto/ToEntity），逐组合记「报/不报」结论进 output，防漏发射面 |
| 测试类 | `IgnorePriorityCtorTests`（V-1/V-2，落 `test/NCMapper.SourceGen.Tests/`）；`IgnorePrioritySignalTests`（U-1/U-2，落 `test/NCMapper.SourceGen.Tests/`） |
| U-3 文档落点 | **已裁（三路评审一致 + 用户确认 2026-12-13）：`docs/zh-CN/explanation/reverse-mapping-semantics.md` §7.3 方向组合表增行**（该处已是四行方向组合表 :198-203，drop-in；advanced.md:37 仅一句无表、会双源，不采纳）+ `docs/en-US/` 镜像同位增行：`[MapIgnore(ToDto)]` + `[MapWhen]` → 正向整条跳过（守卫同跳，**锚点校正 `CodeGenerator.Mapping.cs:1474-1479` ShouldSkipForDirectionPair 定义 / :1511 赋值流调用；原写 1485-1486 实为 XML 文档行，三路评审一致**）、反向无条件赋值（条件剥离，`ReversePlanner.cs:118-121`） |
| U-4 文档落点 | 新章 `docs/zh-CN/explanation/ignore-priority.md` + `docs/en-US/explanation/ignore-priority.md` 镜像 + TOC 登记（`docs/toc-zh.md`/`docs/toc-en.md` 或 `docs/*/toc.md`，落卡时动态确认）。内容四节：① 总原则一句话（MapIgnore 最高优先级否决）② 两层豁免结构（全局清单可豁免 ⊂ 属性级恒否决）③ 判定序约定（属性遍历门 → 方向跳过 → required 占位例外）④ MapWhen 族原则同构引用。**「已知例外」节按修复后状态写**（V-1/V-2 本批已修，不写「未决」）。**[MapDefault] 遵守清单（审计 §5 点 5）不在本批**（属 Default 批次，已抄进方案书 §4 点 7） |
| 门禁登记面（C3） | `docs/zh-CN/diagnostics/rules.md` + en 镜像（**NCMAP056 + NCMAP057 两行各一** + 索引上界 055→**057**，两处同改：头注行 + 正文全集句）；~~locales~~ **删除（R1 F2 实证：locales/*.xml 是 XML 文档注释侧车、0 个 NCMAP 定位键，诊断三键真落点 = DiagnosticResources.resx 由 C1 注册；check-locales-drift 只比 key 集合差、恒绿零判别力）**；`src/NCMapper.SourceGen/AnalyzerReleases.Unshipped.md`（**补两行** 056+057）；`test/NCMapper.SourceGen.Tests/Equivalence/DiagnosticCoverageMatrixTests.cs`（**矩阵两行 + 计数 ExpectedTotalCodes 123→125、ExpectedNumericCodes 56→58、ExpectedFluentCodes 67 不变**，落卡时动态复核）；`CHANGELOG.md` [Unreleased] 条目（**两码**；V-1=NCMAP056 Warning 属行为变更 + 数据落 default，须行为变更条目） |
| 既有回归基线（2026-12-13 实测） | `FluentCtorParamTests` = 80 passed / 0 failed；`RecordDeepCopyCtorTests` + `MapIgnoreTests` = 52 passed / 0 failed；`RecordCtorCollectionTests` + `MapCtorParamRuntimeTests` = 96 passed / 0 failed（R3 F4/R1 F11：原缺 96/0，补入——RecordCtorCollectionTests 是 TryBuildBoundConstructorArg 发射点 3 载体） |

## 2.5 经验库自审对照（已并入卡面，供评审追溯）

| 经验 | 并入位置 | 要求 |
|---|---|---|
| #1253 「声明被静默无视」排查判法（通道枚举 + 全组合对照） | C2 硬性要求 | U-1/U-2 属该族——发射面用通道枚举法全覆盖，防漏 |
| #1255/#1209 Fluent 测试加载坑 | C1/C2 硬性要求 | 测试类 `[ModuleInitializer]` 加载 + `typeof(X).Assembly` 触发程序集加载；入口标 `[MapperConfig]`；Configure 体内禁局部变量（NCMAP_F08） |
| #1211 ProjectReference 前置 | C1/C2 自查 | 落测试文件前确认目标工程对被测工程有 ProjectReference |
| #1055 编号动态续编 | §2 诊断码行 | NCMAP056/057 落卡时动态复核登记面当前最大值，禁硬编码 |
| #962 反证实验隔离 | C1/C2 回退验证 | 变异验证先报备、改完立即还原，破坏态不留工作区 |
| #1391 回退验证清全部 TFM 产物 | C1/C2 回退验证 | 改回后清全部 TFM bin/obj 再跑，防增量缓存假红假绿 |
| #1203 变异验证 mtime 陷阱 | C1/C2 回退验证 | 还原后必须 touch 源文件再跑——还原写回旧 mtime 比已构建 DLL 旧，MSBuild 不重编译继续跑旧二进制，假红假绿双向失效 |
| #1375 dotnet test 不支持 --no-incremental | C1/C2 回退验证 | MTP runner 下该选项恒报 exitCode 5——清产物用手动 bin/obj 删除或 build -t:Rebuild，不得写 --no-incremental |
| #973 行尾归一 | §4 硬性要求 | 改文件保持 LF |
| #1062 预跑基线 | §5 发卡时序 | 发卡前 captain 预跑 verify 命令基线一次 |
| #1221/#1222 qa 期并发假红 | §5 发卡时序 | C5 qa 收口闸期间 captain 不并发跑 build/test |
| #1226 verdict 绑定 lineage | C4/C5 | 交卷后核 reviewedArtifacts > 0，为 0 立即报 captain |
| #934 过滤词拼错零测试也绿 | C1/C2/C5 | `--minimum-expected-tests` 下限防零匹配假绿 |
| #1245 --filter 子串模糊匹配 | C1/C2 硬性要求 | 卡面「期望条数」必须用该 filter 形式实测过（本任务书 80/52/96 均实测在案）；新类名须确认无其他类被子串捞进 |
| #1242 「build 0 警告 0 错误」基线可能不可达 | C5 acceptance 1/3 + 自查清单第 9 条 | 实测本仓构建基线 = 1609 警告 / 0 错误（2026-12-13）——绝对判据恒假，一律相对口径（0 错误 + 警告 ≤ 基线，开工时点重测） |
| #1264 门禁引用以 local-ci-check.ps1 实际挂载为准 | C5 verify | 规范门禁集合 = local-ci 默认阶段（scan/build/test/equivalence-gate/samples/generated-baseline，去 aot 环境依赖）；非常驻脚本（diagnostics-sync/locales-drift/fluent-negative-cases）单列补测项，不称子门禁 |
| #1360 定向过滤器 verify 漏回归 | C1 verify 5 + §1 串行理由 | C1 定向 verify 补 RecordCtorCollectionTests（TryBuildBoundConstructorArg 发射点 3 载体，96/0 实测）；横切改动兜底 = C5 全量闸 |
| #1344/#1285 inScope 覆盖性（结构性前置文件） | C1 inScope + §6 | 按实现落面枚举全部登记面——本批实测抓出 generated-baseline 前置文件缺口（C1 inScope 已补）与 HEAD 既有基线漂移（§6 呈报） |
| #1373 改存量文档前字节级体检 | C3 硬性要求 | 改前记录被改存量文件字符计数（同族符号 >/< /→ 等），改后对比防「符号被吞」 |
| #1346 AC 判据两陷阱（表格转义 + 未标改前基线） | C3 acceptance | 含管道符判定移出表格；每条判据标「改前基线 = N（实测）」——本任务书 C3 各条已标 |
| #1378 Select-String 多级通配符不递归 | C3 硬性要求 | 验收 grep 用显式文件路径，禁多级通配（假 0 命中看起来像「确实不存在」） |
| #1334 扫描面不覆盖改动面时通过属弱证据 | C3 硬性要求 | 文档改动以 diff 逐行读为主证据，grep 锚点命中为佐证 |
| #1063 门禁自身必须有反证 | C3 硬性要求 | C3 开工先跑 verify 记「改前基线」（预期 check-diagnostics-sync/矩阵红——C1 已注册码、文档面未同步），改后转绿 = 反证闸有牙 |
| #1270 foreach 串命令 $LASTEXITCODE 被覆盖 | C5 纪律 | verify 命令逐条跑、逐条记退出码，禁 foreach 串接 |
| #1244 编译错误先辨代码缺陷还是环境漂移 | C5 纪律 | .sh 门禁 SDK 相关假红先查 global.json 钉版与用户级 ~/.dotnet SDK 冲突（#1393 备案），不误判为代码缺陷 |

## 3. 卡合同

### t-doc 任务书承载卡（doc-1，work，staged 唯一卡，写进 plan.tasks）

- **角色**：三路评审的 reviewedTaskId 锚点。被审文件 = 仓库根 `TB-20261213-01-ignore-priority-fix-taskbook.md`。
- **执行**：团队批准后 doc-1 领取即完成（零文件改动，`changedPaths: []`）；**output 须记被审文件 sha256**（`Get-FileHash` 前 16 位）作修订身份——plan.tasks 不接受 inScope/deliverables 字段，评审字节绑定按 02A §0.3.9「靠人工把关」口径以此补偿；三路评审卡描述写明被审文件路径。
- **无 acceptance/inScope/verify**（work 卡完成时不查；plan.tasks 白名单亦不接受）。

### R1/R2/R3 三路评审卡（review-1/2/3，review，批准后建，reviewedTaskId=t-doc）

- **objective**（三路逐字相同）：对任务书 TB-20261213-01（仓库根 `TB-20261213-01-ignore-priority-fix-taskbook.md`）做实现开工前的独立内容评审——审设计决策（卡合同/诊断设计/修法/测试设计/文档落点/批次结构），不审代码。
- **acceptance**（三路逐字相同；已避开净化正则字样）：
  1. 卡底完备：C1~C3 的 deliverables 含测试文件 / acceptance 点名用例且正常异常分列 / verify 指向具体测试文件 / verify 基线绿（80/0 与 52/0 实测记录在案）→ 逐条判并 output 记结论；
  2. 判据可验：每条 acceptance 能答四问（用什么判 / 看到什么算通过 / 能怎么糊弄 / 谁来抓糊弄）→ output 记逐条结论；
  3. 编号与锚点对得上：诊断码 NCMAP056、审计报告 file:line 引用、文档落点与仓库实况一致 → output 记抽查结果；
  4. 修法正确性：V-1/V-2 修法与用户已裁规则（MapIgnore 最高优先级否决）一致、用例覆盖行为变更与负向路径；U-1/U-2 发射面用通道枚举防漏 → output 记结论；
  5. output 三段齐全：逐条结论 + 抽查证据 + 本视角盲区。
- **纪律**：三路严禁互看产出（独立性载体 = 模型不同，不是分工不同）；评审只读（零 build，§0.3.9）；发现项按 02A §0.2.7 三分类写 output（①类真缺陷 / ②类属别处登记中央库 / ③类设计矛盾）。
- **汇总**：captain（qwen，≠ 三路模型）汇总三路意见 → 按用户裁决修订任务书 → 呈用户批准。

### R0 承接卡（doc-1，requirements，三路评审收口 + 用户批准后建）

- **objective**：承接修订版任务书 TB-20261213-01，作为 implementation 依赖栅栏的 requirements 锚点。
- **acceptance**（verdict=pass 收口）：
  1. 任务书头部状态行已按 §0.1 节点义务更新（🔄 执行中 + 已批团队名）、与当前终态一致；
  2. 三路评审意见已汇总、按用户裁决修订并在任务书 §7 修订记录留痕；
  3. 用户批准记录在案（批准语句原文写入 output）。
- **依赖**：R1,R2,R3。

### C1 构参路径违反修复 V-1+V-2（dev-1，implementation，依赖 R0）

- **objective**：修复构参路径两处 MapIgnore 否决违反——V-1：`TryBuildBoundConstructorArg` 读**快照 Both-Ignore 承载（选项②，用户裁决 2026-12-13）**判定否决（不用「同名 pm」载体——Both 形态物化门不建 pm、载体挂空），命中落 `default(paramType)` 并报 **NCMAP056（Warning）**；V-2：record 深拷贝构参循环加 MapIgnore→default 分支、required 初始化器先判 MapIgnore、ctorArgExprByProp 复用表同步排除；达到「被忽略属性不被任何构参路径赋值/填充（Both/方向性、特性/Fluent 全通道生效），有构参/无构参深拷贝结果一致」。
- **acceptance**（每条点名用例；正常 + 异常分列；命令均为定向）：
  1. （正常·V-1）Fluent `.MapCtorParam("X", s => s.Y)` + X `.Ignore()` → 跑 `dotnet test test/NCMapper.SourceGen.Tests --filter "FullyQualifiedName~IgnorePriorityCtorTests" --minimum-expected-tests 9` → 退出码 0，`fluent_ctorparam_ignore_emits_default` 通过（生成构参落 default，X 不被赋源值）；
  2. （正常·V-1）特性侧 `[MapIgnore]` + `.MapCtorParam` 绑定 → 同命令 → `attribute_mapignore_ctorparam_emits_default` 通过；
  3. （正常·V-1）绑定被否决时报 **NCMAP056（Warning）** → 同命令 → `ctorparam_ignore_veto_reports_ncmap056` 通过（断言诊断发射且严重级 = Warning，非「没报错」）；
  4. （异常·V-1）方向性 `[MapIgnore(ToDto)]` 命中当前方向 → 绑定被否决；反向（ToEntity 方向）绑定正常（方向感知，防误报）→ 同命令 → `directional_ignore_ctorparam_direction_aware` 通过（**R1 I3① 反向观测载体点名**：`TestHelper.ExtractAllMethods` 提取生成代码全部方法（含反向），本用例须断言反向方法 `Map_<Dto>_To_<Entity>` 的构造实参仍正常绑定——不只断言正向被否决）；
  5. （负向·V-1）无 Ignore 标注 → 绑定正常工作（回归防误报）→ 同命令 → `ctorparam_without_ignore_unaffected` 通过；
  6. （正常·V-2）record 深拷贝 + 构参同名 + `[MapIgnore]` → 构参落 default、深拷贝产物属性 = 默认值 → 同命令 → `record_deepcopy_ctor_mapignore_default` 通过；
  7. （正常·V-2）required + `[MapIgnore]` → 占位满足 required 契约、值 = 默认 → 同命令 → `record_required_init_mapignore_placeholder` 通过；
  8. （异常·V-2）有构参/无构参两种深拷贝形态结果一致（分叉修复）→ 同命令 → `record_deepcopy_ctor_vs_noctor_consistent` 通过；
  9. （负向·V-2）ctorArgExprByProp 复用表不复活占位 → 同命令 → `ctorarg_reuse_table_excludes_ignored` 通过；
  10. （回归）既有构参/Ignore 测试不破坏 → 跑 `dotnet test test/NCMapper.SourceGen.Tests --filter "FullyQualifiedName~FluentCtorParamTests" --minimum-expected-tests 80` → 退出码 0，80 passed / 0 failed（基线 2026-12-13 实测）；跑 `dotnet test test/NCMapper.Tests --filter "FullyQualifiedName~RecordDeepCopyCtorTests|FullyQualifiedName~MapIgnoreTests" --minimum-expected-tests 52` → 退出码 0，52 passed / 0 failed（基线同日实测）；跑 `dotnet test test/NCMapper.Tests --filter "FullyQualifiedName~RecordCtorCollectionTests|FullyQualifiedName~MapCtorParamRuntimeTests" --minimum-expected-tests 96` → 退出码 0，96 passed / 0 failed（基线同日实测——RecordCtorCollectionTests 是 TryBuildBoundConstructorArg 发射点 3 载体，#1360 定向过滤器盲区兜底）；
  11. （基线闸·**分支已写死：仅编译期使用**，R1 复核 H1 校正）**本卡新快照字段仅编译期使用**——**不改** `SnapshotMetadataEmitter.cs`、**不改**运行时侧（`src/NCMapper/Runtime/`）、**不需** regenerate；只跑 `pwsh scripts/verify-generated-baseline.ps1` → 退出码 0 即证明未漂移。**为何不需要运行时消费（实证）**：运行时侧靠 slot 差集重建（`RuntimeTargetPropertySlot.cs:15-16`「Both 忽略属性在发射清单中零痕迹，消费端经『运行时属性全集 - AllTargetSlots - 可写性门』差集重建」），本来就不需要「被忽略属性名集」字段；且若要 emit 须给 `RuntimeMapperMetadata`（`src/NCMapper/Runtime/RuntimeMapperMetadata.cs`）加属性，该路径在 C1 outOfScope（`src/NCMapper/` 排除）内**不可完成**。**如需运行时消费 → 先报 captain 扩 outOfScope，不属本卡可选项**（不得实现者自行选择）。**前置已满足**：HEAD 既有漂移已由独立 chore `b3a7068` 清偿（2026-12-13，verify PASS 比对 8 项全部一致，§6）——本卡从干净基线起算。
  12. （反向验收·R1 G1；**路径按 R1 I1 校正——NCMapper.Tests，非 SourceGen.Tests**）Both-Ignore 属性**未**进入 `AllTargetSlots`（零痕迹不变式守卫）→ 统计**构建产物** `test/NCMapper.Tests/obj/Generated/NCMapper.SourceGen/NCMapper.SourceGen.RuntimeSnapshotGenerator/NCMapper_RuntimeSnapshotMetadata.g.cs`（**全仓仅一份、无 Configuration/TFM 分层；经 `verify-generated-baseline.ps1:65` test→NCMapper.Tests 映射对应基线；R1 I1 校正——统计对象是 NCMapper.Tests 的产物；勿误用 `test/NCMapper.SourceGen.Tests/obj/<TFM>/generated/...`（另一项目，81 块/163 条 ≠ 基线 329/624，恒假）**）的 `AllTargetSlots = new ...[]{ ... }` **数组块数**与**块内** `new global::NCMapper.Runtime.RuntimeTargetPropertySlot` **条目数**，与基线文件（`generated-baseline/runtime-snapshot/test/NCMapper_RuntimeSnapshotMetadata.g.cs`）的 **329 / 624** 相等（改前实测基准，2026-12-13；不统计块外同名实例——`RuntimePropertyMapping.Target` 亦用该类型，文件内总实例 1519 会混淆判据）。**与 verify 第 7 条（`verify-generated-baseline.ps1` 逐文件 sha 比对）互为佐证，本条为语义级守卫**（sha 相等只说明产物一致，本条说明「一致的是零痕迹形态」）；并跑 `dotnet test test/NCMapper.SourceGen.Tests --filter "FullyQualifiedName~SnapshotConservationTests|FullyQualifiedName~SnapshotFieldRegistryTests|FullyQualifiedName~ComparerFieldCoverageTests"` → 退出码 0。
- **inScope**：`src/NCMapper.SourceGen/`、`test/NCMapper.SourceGen.Tests/`、`generated-baseline/`
- **outOfScope**：`src/NCMapper/`、`src/NCMapper.FreeSql/`、`src/NCMapper.EFCore/`、`docs/`、`locales/`、`samples/`、`test/NCMapper.Tests/`、`test/NCMapper.IntegrationTests/`（文档归 C3；测试工程只读复跑不改）。若发现运行时侧需配套改动 → 停卡报 captain 扩范围，不得越界改。
- **verify**：
  1. `dotnet build NCMapper.slnx`（基线绿 = 0 错误，警告数 ≤ 开工基线 1609——相对口径，#1242）；
  2. `dotnet test test/NCMapper.SourceGen.Tests --filter "FullyQualifiedName~IgnorePriorityCtorTests" --minimum-expected-tests 9`；
  3. `dotnet test test/NCMapper.SourceGen.Tests --filter "FullyQualifiedName~FluentCtorParamTests" --minimum-expected-tests 80`；
  4. `dotnet test test/NCMapper.Tests --filter "FullyQualifiedName~RecordDeepCopyCtorTests|FullyQualifiedName~MapIgnoreTests" --minimum-expected-tests 52`；
  5. `dotnet test test/NCMapper.Tests --filter "FullyQualifiedName~RecordCtorCollectionTests|FullyQualifiedName~MapCtorParamRuntimeTests" --minimum-expected-tests 96`；
  6. `dotnet test test/NCMapper.SourceGen.Tests --filter "FullyQualifiedName~SnapshotConservationTests|FullyQualifiedName~SnapshotFieldRegistryTests|FullyQualifiedName~ComparerFieldCoverageTests"`（新快照字段连带面，见 acceptance 12）；
  7. `pwsh scripts/verify-generated-baseline.ps1`（前置：开工时基线闸绿，见 acceptance 11；**本卡分支已写死为「仅编译期使用」，不跑 regenerate**）。
- **deliverables**：`src/NCMapper.SourceGen/CodeGenerator.cs`、`src/NCMapper.SourceGen/CodeGenerator.DeepCopy.cs`、`src/NCMapper.SourceGen/Models.cs`（056+057 双描述符 + `MappingInfo` 新字段）、`src/NCMapper.SourceGen/MappingSnapshotBuilder.cs`（选项② Fluent Both-Ignore 承载——continue 前记录）、`src/NCMapper.SourceGen/MappingExtractor.cs`（特性侧同构记录，continue 前）、`src/NCMapper.SourceGen/Models.Snapshots.cs`（选项② 新快照字段 + Equals/GetHashCode）、`src/NCMapper.SourceGen/MappingExtractor.Materialize.cs`（新字段物化透传）、`src/NCMapper.SourceGen/MappingExtractor.SnapshotConfig.cs`（`ApplyToSnapshot` 重建点）、`src/NCMapper.SourceGen/DualDriverArbiter.cs`（`Suppress` 重建点）、`src/NCMapper.SourceGen/ReversePlanner.cs`（`ApplyReverseGlobalIgnoreFilter` 重建点）、`src/NCMapper.SourceGen/Resources/DiagnosticResources.resx`、`src/NCMapper.SourceGen/Resources/DiagnosticResources.zh-CN.resx`、`src/NCMapper.SourceGen/Resources/DiagnosticResources.Designer.cs`（如生成物需同步）、`test/NCMapper.SourceGen.Tests/IgnorePriorityCtorTests.cs`、`test/NCMapper.SourceGen.Tests/SnapshotConservationTests.cs`（期望行 + 三处重建点白名单）、`test/NCMapper.SourceGen.Tests/Equivalence/SnapshotFieldRegistryTests.cs`（改顶层 Stripped 期望行时若需要）。
  - **本卡不改（列出以免误改，R1 H1/H2）**：`src/NCMapper.SourceGen/SnapshotMetadataEmitter.cs`（新字段仅编译期使用，不 emit）、`generated-baseline/`（不 regenerate）、`test/NCMapper.SourceGen.Tests/Equivalence/ComparerFieldCoverageTests.cs`（顶层 `ComparerMethodByType` 为 null → 两臂跳过、不计入 92/33/7，常量不变）、`test/NCMapper.SourceGen.Tests/Equivalence/SnapshotFieldRegistry.cs`（顶层 Compared 免手列，无需登记；**但不得登记为 Stripped**）。
  - 卡面注：属性侧 Both 判定若复用既有 `DeepCopyNodes.HasMapIgnore`（`Models.Snapshots.cs:1274`）仍需在 `MappingExtractor.cs:168` 记录方向性/Both 区分，该文件已在 deliverables；`SnapshotConservationTests.cs` 与 `SnapshotFieldRegistry.cs` 的实测路径分别为 `test/NCMapper.SourceGen.Tests/`（根）与 `test/NCMapper.SourceGen.Tests/Equivalence/`（**不在 `src/` 下**，R1 复核路径校正）。
- **nonGoals**：不做 U-1/U-2 采集侧发射（C2）、不做文档/门禁登记面（C3）、不动 NCMAP019 仓库级压制（#1392 另批）、不采纳 V-1「仅诊断不改行为」最小改动版
- **coverageOf**：审计报告 V-1、V-2（三路评审收口后按评审意见编号定稿）
- **回退验证**（≥2 行；反证样本 = 改回旧错误写法，属最易通过形态；#962 报备 + #1391 清全 TFM 产物）：
  | 改回的错误写法 | 应被哪条验收抓住 |
  |---|---|
  | `TryBuildBoundConstructorArg` 删 Ignore 判定（回到绑定短路同名守卫） | acceptance 1/2（构参收到真实源值 → 红） |
  | record 构参循环删 `HasMapIgnore → default` 分支 | acceptance 6（深拷贝产物收到拷贝值 → 红） |
  | required 初始化器 MapIgnore 判定移回 ctorCoveredProps 之后 | acceptance 7（占位被构参覆盖 → 红） |
- **交付前自查清单**（逐条打勾，缺一条不许交卷）：① 测试文件存在且入 deliverables ② 每条 acceptance 指到用例名 ③ verify 实跑贴输出（含退出码）④ 回退验证 ≥2 条（反证样本 = 最易通过实现）⑤ deliverables 逐条真实存在 ⑥ 「无异常路径」标注如有则列理由 ⑦ 依赖接口签名与 §2 写死一致 ⑧ 跳过项与范围外改动显式声明（output 含「本卡跳过项：…」固定行）⑨ 交卷前重跑全 solution 构建与格式闸——**相对口径**：`dotnet build` 0 错误且警告数 ≤ 开工基线（基线实测 1609 警告/0 错误，2026-12-13；本卡开工时点重测）+ `dotnet format --verify-no-changes` 无新增违规（格式基线红则记差集，口径发卡前预跑定）——前序卡建立的全局机器闸同样要重跑，不止本卡自己的验收命令 ⑩ 本仓无 Web 宿主，N/A ⑪ 中央库两笔已记（经验 exp-log + 新遗留登记）⑫ **零痕迹守卫（R1 G1）**：确认 Both-Ignore 属性**未**进入 `AllTargetProperties`（`continue` 保留），且 output 记 `AllTargetSlots` 条目数与改前相等（acceptance 12）。
- **完成时回填**：`acceptanceResults`（与 acceptance 逐条同序同文）、`commandsRun`（与 verify 逐条同序同文，evidence 四段式）、`changedPaths`（全在 inScope）、`output`（含回退验证记录 + 跳过项固定行）。
- **本卡硬性要求**：
  1. **测试加载纪律**（#1255/#1209）：`IgnorePriorityCtorTests` 的 Fluent 配置入口用 `[ModuleInitializer]` 加载 + `typeof(X).Assembly` 触发程序集加载；入口标 `[MapperConfig]`；Configure 体内禁局部变量。
  2. **ProjectReference 前置**（#1211）：落测试文件前确认 `test/NCMapper.SourceGen.Tests` 对 `NCMapper.SourceGen` 的引用。
  3. **变异验证隔离**（#962/#1391/#1203/#1375）：回退验证改生产代码先报备、改完立即还原；**还原后必须 touch 源文件（或清全部 TFM bin/obj 产物）再复跑**——还原写回的旧 mtime 比已构建 DLL 旧，MSBuild 判无需重编译会继续跑旧二进制，假红假绿双向失效（#1203）；`dotnet test` 不支持 `--no-incremental`（#1375，MTP 下恒 exitCode 5），清产物用手动删除或 `build -t:Rebuild`。
  4. **行尾 LF**（#973）：改文件保持 LF。
  5. **NCMAP056 + NCMAP057 注册面（双码均由本卡注册）**：Models.cs 两枚描述符（056=Warning V-1 / 057=Info U 族）+ resx 双语**各 6 键**（两码 × Title/Message/Description）+ Designer.cs（如生成物）；AnalyzerReleases/rules.md/矩阵/CHANGELOG 归 C3，本卡不动；**locales 不动**（R1 F2 实证：诊断三键真落点 = resx，locales/*.xml 是文档注释侧车、0 个 NCMAP 定位键）。

### C2 族诊断发射 U-1/U-2（dev-2，implementation，依赖 C1）

- **objective**：在采集侧 + 生成侧补「值类声明与 [MapIgnore] 同标被否决」**NCMAP057（Info）** 发射——U-1（`[MapWhen]` × `[MapIgnore(Both)]`）、U-2（`[Convert]`/`[Mask]`/`[MapFormat]`/`[ConvertBack]` × `[MapIgnore]`）；达到「死声明有信号、与 Fluent 侧 F43/F59 fail-fast 双通道对齐、方向性命中报 / 不命中与无 Ignore 形态不误报」。
- **acceptance**：
  1. （正常·U-2）`[MapIgnore]` + `[Convert]` 同标 → 报 **NCMAP057（Info）** 且 Convert 不生效（属性不被赋值）→ 跑 `dotnet test test/NCMapper.SourceGen.Tests --filter "FullyQualifiedName~IgnorePrioritySignalTests" --minimum-expected-tests 9` → 退出码 0，`mapignore_convert_together_reports_ncmap057` 通过；
  2. （正常·U-2）`[MapIgnore]` + `[Mask]` 同标 → 同命令 → `mapignore_mask_together_reports_ncmap057` 通过；
  3. （正常·U-2）`[MapIgnore]` + `[MapFormat]` 同标 → 同命令 → `mapignore_format_together_reports_ncmap057` 通过；
  4. （正常·U-2·R3 F1 补；R1 G5 写死）`[MapIgnore]` + `[ConvertBack]`（**无 OverrideIgnore**）→ 报 **NCMAP057（Info）** 且 ConvertBack 不生效（反向不被写入）→ 同命令 → `mapignore_convertback_together_reports_ncmap057` 通过。**判据唯一、无二选一**：本形态**不触发** NCMAP022（实测 `MappingExtractor.cs:151-158`：NCMAP022 需「有 MapIgnore ∧ 有 (MapProperty|Convert|Mask|ConvertBack|MapFormat) ∧ 该特性 `OverrideIgnore=true`」，本用例无 OverrideIgnore → 恒不报 NCMAP022），故无「已报 NCMAP022 则不重复报」分支；OverrideIgnore 形态的口径全部由 acceptance 9 独占，两条不重叠；
  5. （正常·U-1）`[MapIgnore(Both)]` + `[MapWhen]` 同标 → 报 NCMAP057（守卫声明被否决）→ 同命令 → `mapignore_both_mapwhen_together_reports_ncmap057` 通过；
  6. （正常·方向性命中·R1 F5/R3 F2 校正）方向性 `[MapIgnore(ToDto)]` + `[MapWhen]` **ToDto 方向命中**（守卫声明在当前方向失效）→ 报 NCMAP057 → 同命令 → `directional_ignore_mapwhen_hit_reports_ncmap057` 通过（**原 acceptance 5 把命中形态误锚为「不命中不报」、会锁错行为——校正为命中即报**）。方向判据来源：正向 = 目标 `[MapFrom]` 或 Fluent `For<S,T>` 的 S=Entity（`CodeGenerator.Mapping.cs:1460-1461` `IsToDtoMapping`）；
  7. （负向·方向性不命中·R1 G4 校正）方向性 **`[MapIgnore(ToEntity)]`** + `[MapWhen]` **正向不命中**（守卫声明在正向生效）→ 不报 NCMAP057 → 同命令 → `directional_ignore_toentity_mapwhen_no_report` 通过。**标注必须为 ToEntity 而非 ToDto**：`TestHelper.GenerateMapper` 单次生成同时产出正向与反向映射（`test/NCMapper.SourceGen.Tests/Helpers/TestHelper.cs`），`[MapIgnore(ToDto)]` 在正向必然命中 → 生成器会报 NCMAP057 → 若沿用 ToDto 则本用例「不报」断言必红（上轮 F5 只改期望未改标注，修出新矛盾）。方向判据来源同 acceptance 6；
  8. （负向·防误报）无 `[MapIgnore]` 同标 → 不报 → 同命令 → `no_ignore_no_report` 通过；
  9. （负向·边界）OverrideIgnore 同标形态 → NCMAP022 照常报、不重复报 NCMAP057 → 同命令 → `override_ignore_form_not_double_reported` 通过。
- **交接前置检查（验收第 0 条）**：开工第一件事复跑三条地基命令，任一不过停卡报 captain：① `dotnet build NCMapper.slnx --nologo` = 0 个错误且警告数 ≤ 开工基线（基线实测 1609 警告/0 错误，本卡开工时点重测，#1242）；② `dotnet test test/NCMapper.SourceGen.Tests --nologo` 失败: 0 且通过数 ≥ 开工基线（**本卡开工时点重测**，不沿用 C1 交卷旧数，02A §0.3.2）——**唯一例外 `DiagnosticCoverageMatrixTests`（R2 F2：预期红，C1 已注册 NCMAP056/057 + 测试引用、台账未由 C3 同步，属中间态；此例外须在 output 逐条归因，其余测试失败仍停卡）**；③ `git status --porcelain` = 空（#638 探针文件已删除 2026-12-13 用户终裁，无已知未跟踪文件需排除）。output 固定行：`前置检查：build=0错误/警告≤基线，SourceGen.Tests=N/0（矩阵例外已归因），工作区=空`。
- **inScope**：`src/NCMapper.SourceGen/`、`test/NCMapper.SourceGen.Tests/`
- **outOfScope**：`src/NCMapper/`、`src/NCMapper.FreeSql/`、`src/NCMapper.EFCore/`、`docs/`、`locales/`、`samples/`、`test/NCMapper.Tests/`、`test/NCMapper.IntegrationTests/`
- **verify**：
  1. `dotnet build NCMapper.slnx`；
  2. `dotnet test test/NCMapper.SourceGen.Tests --filter "FullyQualifiedName~IgnorePrioritySignalTests" --minimum-expected-tests 9`（期望条数 = 9，与 acceptance 一一对应；落卡时按实际 [Test]/[Theory] 条数动态复核，#1245）；
  3. `dotnet test test/NCMapper.SourceGen.Tests --filter "FullyQualifiedName~FluentCtorParamTests" --minimum-expected-tests 80`（**R1 G6 补**：既有构参绑定回归——方向性命中报 057 不得误伤构参路径；基线 80/0 实测）；
  4. `dotnet test test/NCMapper.SourceGen.Tests --filter "FullyQualifiedName~FluentMapWhenExtractionTests|FullyQualifiedName~DiagnosticFluentTests"`（**R1 G6 补**：生成侧 MapWhen/Fluent 诊断回归——`CodeGenerator.Mapping.cs:1511` 为全映射对共享的赋值流跳过点，属横切改动；两个类实测存在：`FluentMapWhenExtractionTests.cs:18`、`DiagnosticFluentTests.cs:14`；**期望条数落卡时实测填入**，与 §2.5 #1245 口径一致）。
- **deliverables**：`src/NCMapper.SourceGen/MappingExtractor.cs`、`src/NCMapper.SourceGen/MappingExtractor.Properties.cs`、`src/NCMapper.SourceGen/CodeGenerator.Mapping.cs`（**方向性形态发射落点，§2:41**——`:1511` `ShouldSkipForDirectionPair` 赋值流跳过点）、`test/NCMapper.SourceGen.Tests/IgnorePrioritySignalTests.cs`
- **nonGoals**：不改 C1 已注册的诊断码描述符（仅发射；**注：拆两码后 NCMAP057 描述符亦由 C1 注册**——056/057 均在 C1 注册面，本卡只发射不改描述符）、不做文档/门禁登记面（C3）、不动 NCMAP022 既有口径
- **coverageOf**：审计报告 U-1、U-2（三路评审收口后按评审意见编号定稿）
- **回退验证**（≥2 行；#962/#1391 同 C1）：
  | 改回的错误写法 | 应被哪条验收抓住 |
  |---|---|
  | 采集点删 NCMAP057 发射（回到静默） | acceptance 1~6（诊断断言红） |
  | 发射条件放宽（无 MapIgnore 也报） | acceptance 7/8/9（防误报用例红） |
- **交付前自查清单**：同 C1 十二条。
- **完成时回填**：同 C1 四项。
- **本卡硬性要求**：
  1. **通道枚举法**（#1253）：发射面覆盖 = 特性侧 × 值类五种（Convert/Mask/MapFormat/MapWhen/ConvertBack）× 方向三态全组合对照，逐组合记「报/不报」结论进 output，防漏发射面。
  2. 测试加载纪律 / ProjectReference 前置 / 变异验证隔离 / 行尾 LF：同 C1。
  3. **范围边界（R1 I3②）**：本卡**新增量** = U-1/U-2 的 NCMAP057 发射（acceptance 1~7）；**既有行为** = 既有映射生成/诊断须保持不变——由 acceptance 8/9（防误报）+ verify 3/4（FluentCtorParam 80/0、MapWhen/Fluent 诊断回归）守卫。`CodeGenerator.Mapping.cs:1511` 是全映射对共享的横切赋值流跳过点，新增发射不得波及既有赋值流（波及则 verify 3/4 回归必红）。

### C3 文档与门禁同步 U-3/U-4 + 登记面（doc-1，implementation，依赖 C1,C2）

- **objective**：落成 Ignore 否决优先级全局文档（U-4 新章双语 + U-3 方向组合表行）、澄清 freesql-multi-table.md 降级副源字段措辞（#638 候选 a，用户裁决 2026-12-13 折入本卡）并同步 **NCMAP056 + NCMAP057（双码）** 全部门禁登记面；达到「文档双语齐、TOC 可达、check-diagnostics-sync / 矩阵 / 文档闸全绿、CHANGELOG 两码有痕」。
- **acceptance**：
  1. （正常·U-4）`docs/zh-CN/explanation/ignore-priority.md` 存在且含**四节锚点**（总原则 / 两层豁免 / 判定序 / MapWhen 族同构——与 §2 U-4 内容四节对齐，R2 F3 校正：原三节缺第④节）→ 跑 `Select-String -Path docs/zh-CN/explanation/ignore-priority.md -Pattern '最高优先级否决'` + `-Pattern '两层豁免'` + `-Pattern '判定序'` + `-Pattern 'MapWhen'` 四锚点各 ≥1 命中（**四锚点串全写死，R3 F6**；锚点串避开 markdown 标记，落卡时按正文实写校准）；
  2. （正常·U-4）`docs/en-US/explanation/ignore-priority.md` 镜像存在 → 同 grep 英文锚点 ≥1；
  3. （正常）TOC 登记 → 跑 `Select-String -Path docs/toc-zh.md,docs/toc-en.md,docs/zh-CN/toc.md,docs/en-US/toc.md -Pattern 'ignore-priority'` → 每个含兄弟 explanation 页登记的 TOC 文件 ≥1 命中（落卡时按 sibling 页实际登记文件清单校准）；
  4. （正常·U-3）`reverse-mapping-semantics.md` §7.3 组合表新行（zh+en）→ 跑 `Select-String -Path docs/zh-CN/explanation/reverse-mapping-semantics.md,docs/en-US/explanation/reverse-mapping-semantics.md -Pattern '守卫同跳'` → 各 ≥1 命中（**R1 F7 校正 + R1 I3③ 预填**：锁定字面取新行唯一短语——此处预填 §2:43 新行行为短语「守卫同跳」为候选，C3 落卡时按 §7.3 实写校准并记 output；'MapWhen' 单词文件他处已有、可糊弄，不用；基线实测 0 命中，2026-12-13）；
  5. （正常）rules.md 双语 **NCMAP056 + NCMAP057 两行各一** + 索引上界 **057**（两处同改：头注行 + 正文全集句）→ 跑 `Select-String -Path docs/zh-CN/diagnostics/rules.md,docs/en-US/diagnostics/rules.md -Pattern 'NCMAP056'` 与 `-Pattern 'NCMAP057'` → 各 ≥1；索引句含 NCMAP001–057；
  6. ~~locales 三键 × 两语~~ **删除（R1 F2 实证：locales/*.xml 是 XML 文档注释侧车、0 个 NCMAP 定位键，诊断三键真落点 = DiagnosticResources.resx 由 C1 注册；check-locales-drift 只比 key 集合差、恒绿零判别力）**——本卡不动 locales（inScope/deliverables 同步删）；C5 补测项保留 check-locales-drift 作回归守卫；
  7. （正常）AnalyzerReleases **两行（056+057）** + 矩阵**两行 + 计数 ExpectedTotalCodes 123→125、ExpectedNumericCodes 56→58、ExpectedFluentCodes 67 不变（R1 F12/doc-1 移交：拆两码后 +2 非 +1）** → 跑 `bash scripts/check-diagnostics-sync.sh` → exit 0；跑 `dotnet test test/NCMapper.SourceGen.Tests --filter "FullyQualifiedName~DiagnosticCoverageMatrixTests"` → 退出码 0；
  8. （正常）CHANGELOG [Unreleased] 条目（**两码**；NCMAP056=Warning 属行为变更 + 数据落 default，须行为变更条目）→ 跑 `Select-String -Path CHANGELOG.md -Pattern 'NCMAP056'` 与 `-Pattern 'NCMAP057'` → 各 ≥1；
  9. （负向·文档闸不破坏）→ 跑 `python scripts/check-doc-anchors.py` + `bash scripts/check-markdown-links.sh`（脚本实名为 scripts/ 目录 2026-12-13 实测；check-doc-anchors 指 test 目录时须并 src 根同跑，#1349）→ 各 exit 0；
  10. （落盘三证）output 含：文件修改时间晚于开工 / 新增锚点 grep 命中数（逐条 ≥1）/ `git status` 显示 M。
  11. （正常·#638 候选 a）`docs/zh-CN/how-to/orm/freesql-multi-table.md` L298 注意句澄清：区分「手动两步形态不产出副源字段」与「多表 Compose 降级路径产出副源字段」两形态 → 跑 `Select-String -Path docs/zh-CN/how-to/orm/freesql-multi-table.md -Pattern '多表 Compose 降级路径会产出副源字段'` → ≥1 命中（**锁定字面**，实现者措辞可润色但此串须逐字出现）；英文镜像同位澄清 → 跑 `Select-String -Path docs/en-US/how-to/orm/freesql-multi-table.md -Pattern 'degraded Compose path produces secondary source fields'` → ≥1 命中。
- **交接前置检查（验收第 0 条）**：同 C2 三条（基线 = 本卡开工时点重测，不沿用前卡交卷旧数）。
- **inScope**：`docs/`、`CHANGELOG.md`、`test/NCMapper.SourceGen.Tests/Equivalence/`、`src/NCMapper.SourceGen/AnalyzerReleases.Unshipped.md`、`samples/`（**locales 已删——R1 F2**）
  - 卡面注：`samples/` 默认不动，仅当 `check-api-demo-coverage.sh` 要求补登记时动；`docs/` 含根 TOC 文件（`docs/toc-zh.md`/`docs/toc-en.md`）与 `docs/zh-CN/`、`docs/en-US/` 两树。
- **outOfScope**：`src/NCMapper/`、`src/NCMapper.FreeSql/`、`src/NCMapper.EFCore/`、`test/NCMapper.Tests/`、`test/NCMapper.IntegrationTests/`、`scripts/`（实现逻辑归 C1/C2；本卡只动文档/登记面/基线）
- **verify**：
  1. `bash scripts/check-diagnostics-sync.sh`；
  2. `dotnet test test/NCMapper.SourceGen.Tests --filter "FullyQualifiedName~DiagnosticCoverageMatrixTests"`；
  3. `bash scripts/check-api-coverage.sh`；
  4. `bash scripts/check-api-demo-coverage.sh`；
  5. `python scripts/check-doc-anchors.py`；
  6. `bash scripts/check-markdown-links.sh`。
- **deliverables**：`docs/zh-CN/explanation/ignore-priority.md`、`docs/en-US/explanation/ignore-priority.md`、`docs/zh-CN/explanation/reverse-mapping-semantics.md`、`docs/en-US/explanation/reverse-mapping-semantics.md`、`docs/toc-zh.md`、`docs/toc-en.md`、`docs/zh-CN/toc.md`、`docs/en-US/toc.md`、`docs/zh-CN/diagnostics/rules.md`、`docs/en-US/diagnostics/rules.md`、`docs/zh-CN/how-to/orm/freesql-multi-table.md`、`docs/en-US/how-to/orm/freesql-multi-table.md`、`src/NCMapper.SourceGen/AnalyzerReleases.Unshipped.md`、`test/NCMapper.SourceGen.Tests/Equivalence/DiagnosticCoverageMatrixTests.cs`、`CHANGELOG.md`（**locales 已删——R1 F2：诊断三键真落点 = C1 注册的 resx，locales/*.xml 是文档注释侧车**）
- **nonGoals**：不改实现逻辑（C1/C2）、不动 [MapDefault] 遵守清单文档（Default 批次已承接）
- **coverageOf**：审计报告 U-3、U-4 + 门禁同步（三路评审收口后按评审意见编号定稿）
- **回退验证**（≥2 行）：
  | 改回的错误写法 | 应被哪条验收抓住 |
  |---|---|
  | 只改 zh 不改 en 镜像 | acceptance 2/5（镜像 grep 红） |
  | rules.md 索引上界不随新码更新 | acceptance 7（check-diagnostics-sync 红） |
- **交付前自查清单**：同 C1 十二条（第 9 条格式闸照跑）。
- **完成时回填**：同 C1 四项。
- **本卡硬性要求**：
  1. **版本引用与字面锚**（02A §0.3.10）：验收 grep 字面在正文真实存在且不含 markdown 标记；修订记录新行位置与该册现有排列方向一致；头部行无旧版本号残留。
  2. **落盘三证**（§7.4）：output 含文件修改时间 / 锚点命中数 / git status M，缺一视为未交付。
  3. 行尾 LF 同 C1。
  4. **字节级体检**（#1373）：改存量文档（reverse-mapping-semantics.md / freesql-multi-table.md / rules.md×2）前，在 output 记录被改文件同族符号（`>`/`<`/`→`/`≠` 等）字符计数，改后对比防「符号被吞」——保护区语义反转是最危险形态，通读抓不到。
  5. **diff 为主证据**（#1334）：文档改动以 diff 逐行读为主证据、grep 锚点命中为佐证——grep 扫描面不覆盖改动面时其通过属弱证据。
  6. **门禁反证**（#1063 · R1 F1 校正）：开工先跑 verify 命令记「改前基线」——**反证目标 = `DiagnosticCoverageMatrixTests` 矩阵测试（预期红：C1 已注册 NCMAP056/057 + 测试引用、台账未由本卡同步），本卡补矩阵两行 + 计数后转绿 = 反证闸有牙**；**`check-diagnostics-sync` 不作反证目标（R1 F1 实证：它只对账 rules.md ↔ AnalyzerReleases 三源、不读 Models.cs/resx，C1 不动这两面，改前改后皆绿、零判别力）**；若矩阵改前已绿，该判据判别力存疑，停卡报 captain。
  7. **验收 grep 用显式路径**（#1378）：`Select-String -Path` 用显式文件清单，禁多级通配（不递归、静默假 0 命中）。
  8. **改前基线恒真预检**（#1346）：本卡各 grep 验收均为新增内容判定，改前基线 = 0（新码/新章/新字面不存在）；任一验收发现改前已命中 = 恒真判据，停卡报 captain。含管道符的判定命令移出表格（防转义污染正则）。

### C4 一路复审（review-4，review，依赖 C1,C2,C3，reviewedTaskId=C3）

- **objective**：对 C1~C3 全部实现卡产物做一路复审，重点跨批次接口一致性（**NCMAP056 + NCMAP057（双码）** 注册面 C1↔C3、文档措辞↔修复后行为）+ 验收标准可判性 + 测试有效性。评审范围在描述写明 = 全部实现卡（依赖直挂 C1,C2,C3，lineage 覆盖三卡，R1 F14）。
- **acceptance**（评审卡，verdict 语义；已避开净化正则字样）：
  1. 先判验收标准能不能判：C1~C3 每条 acceptance 四问逐条 → 任一条答不出第 1/2 问 → 记 blocker 级 finding；
  2. 测试有效性：deliverables 含测试文件 / 正常异常分列 / 断言业务结果 / acceptance 点名用例；故意失败抽查引用 C1/C2 回退验证留档（本卡零 build，只读 grep 抽验）；
  3. 跨批次接口一致性：**NCMAP056 + NCMAP057（双码）** 注册面（Models.cs/resx/AnalyzerReleases/rules.md/矩阵；**locales 已删——R1 F2**）C1 与 C3 逐处一致；文档「已知例外」节与修复后行为一致；
  4. output 三段齐全（逐条结论 + 命令证据 + 本视角盲区）；pass 也至少 1 条 finding；
  5. findings 按 02A §0.2.7 三分类，output 含三行固定格式（分类计数 / ②类登记编号 / 本轮修复轮次）。
- **inScope**：[]（评审只读）
- **verify**：[]（评审卡无 verify；结论写 output）
- **deliverables**：评审结论（output）
- **nonGoals**：不改任何文件（pass 后改被审文件 = 结论作废，§0.3.9）
- **coverageOf**：任务书全部卡（复审覆盖）
- **回退验证**：评审卡只读，不适用（本卡无异常路径——只读评审，无代码改动；理由 = 评审卡不产生交付物）。
- **交付前自查清单**：评审卡贴 C1 十二条，**第 9 条免执行**（零 build、纯只读，§0.3.9）、第 10 条 N/A、**第 ⑫ 条零痕迹守卫免执行**（零 build、纯只读）；评审人 ≠ 任何实现卡 owner；判完 pass 后不再改被审文件；**交卷后核 reviewedArtifacts 计数 > 0（依赖已直挂 C1~C3）；若为 0 立即报 captain**（#1226）。
- **完成时回填**：`verdict` + `findings` + `output` 三段。

### C5 全量回归收口（qa-1，verification，依赖 C1,C2,C3,C4）

- **objective**：独立复跑全量回归与门禁，确认交付态相对基线无新增失败（收口闸，用户级 §11：依赖挂全部实现卡与评审卡）。门禁集合以 `scripts/local-ci-check.ps1` 默认阶段实际挂载为准（#1264：不凭记忆罗列；非常驻脚本单列补测项）。
- **acceptance**：
  1. 规范门禁集合全绿 → 跑 `pwsh scripts/local-ci-check.ps1 -Phase scan,build,test,equivalence-gate,samples,generated-baseline`（= 默认阶段集合去 aot——aot 需 MSVC+Windows SDK 环境依赖，以 acceptance 2 构建门替代，与前批 C4 同口径）→ 退出码 0；任一阶段红 → output 归因并注明（基线红项记登记编号；generated-baseline 阶段须绿——前置：C1 开工时既有漂移已处置，§6）；
  2. AotTests 构建门 → 跑 `dotnet build test/NCMapper.AotTests` → 退出码 0（IsTestProject=false，不产生测试计数）；
  3. 格式闸相对基线无新增违规（基线本卡开工时点重测；基线红则记差集）→ 跑 `dotnet format NCMapper.slnx --verify-no-changes` → 退出码 0 或差集为空；
  4. 补测项（非常驻脚本，单列不计为 local-ci 子门禁，#1264）NCMAP056 + NCMAP057（双码）登记面机器校验 → 跑 `bash scripts/check-diagnostics-sync.sh` → exit 0；
  5. 补测项 → 跑 `pwsh scripts/check-locales-drift.ps1` → exit 0；
  6. 补测项 → 跑 `bash scripts/check-fluent-negative-cases.sh` → exit 0。
- **inScope**：`test/`、`scripts/`（只读复跑，零改动）
- **verify**：
  1. `pwsh scripts/local-ci-check.ps1 -Phase scan,build,test,equivalence-gate,samples,generated-baseline`；
  2. `dotnet build test/NCMapper.AotTests`；
  3. `dotnet format NCMapper.slnx --verify-no-changes`；
  4. `bash scripts/check-diagnostics-sync.sh`；
  5. `pwsh scripts/check-locales-drift.ps1`；
  6. `bash scripts/check-fluent-negative-cases.sh`。
- **deliverables**：[]（零改动验证卡）
- **nonGoals**：不改任何代码
- **coverageOf**：任务书全部卡（收口覆盖）
- **回退验证**：qa 卡为只读验证，不适用（本卡无异常路径——只读复跑，无代码改动；理由 = 验证卡不产生交付物）。
- **交付前自查清单**：① verify 实跑贴输出（含退出码）② 基线开工时点重测、失败项注明 ③ changedPaths 为空（合法）④ 交卷后核 reviewedArtifacts/commandsRun 覆盖（#1226）。
- **完成时回填**：`acceptanceResults` + `commandsRun`（evidence 四段式）；`changedPaths: []`。
- **纪律**：qa 期间 captain 不并发跑 build/test（#1221/#1222）；`.sh` 门禁用 Git Bash 跑（#1393 本机 WSL 桩 bash 备案）；verify 命令**逐条跑、逐条记退出码**，禁 foreach 串接（`$LASTEXITCODE` 会被后续命令覆盖，#1270）；`.sh` 门禁 SDK 相关假红先查 global.json 钉版与用户级 `~/.dotnet` SDK 冲突（#1244/#1393），不误判为代码缺陷。

### 逐卡交接前置检查适用性表（02A §0.3.11 编制者义务）

| 卡 | 上一节点 | 带第 0 条？ | 理由 |
|---|---|---|---|
| C1 | R0（requirements） | 否 | 首 dev，之前无改动，基线由 captain 现测留档 |
| C2 | C1（dev-1） | **是** | 上一 dev 可能把地基弄红而不自知 |
| C3 | C1,C2（dev） | **是** | 同上 |
| C4 | C1,C2,C3 | 否 | review 卡零 build（§0.3.9），跑 build 改 bin/obj 字节 |
| C5 | C1~C4 | 否 | verification 本身即全量门禁，子集检查多余 |

## 4. 硬性要求（全卡适用）

1. `kind` 显式（implementation/verification/review/requirements），不得省略。
2. `inScope` 目录带尾斜杠、工作区相对 POSIX 路径、不含默认排除路径。
3. 验收标准两段式（做什么→跑命令→看到客观结果），每条点名测试用例，正常 + 异常分列。
4. verify 命令本地实跑过、基线绿；evidence 四段式（命令原文/退出码/输出首行/输出末行）。
5. 完成时 `acceptanceResults`/`commandsRun` 与合同逐条同序同文；`changedPaths` 全在 inScope。
6. 返工新建 repair 卡（sourceTaskId 指回 failed 卡），不复活旧卡。
7. 每张卡末尾带交付前自查清单 + 完成时回填 + 回退验证表。
8. 成员遇恒假判据/跑不通的 verify → 停并报 captain amend，不得伪造 passed。
9. **行尾 LF**：改文件保持 LF（仓库 blob 是 LF），避免 ENDOFLINE 格式红。
10. **编号动态复核**：诊断码落卡时动态扫登记面当前最大值 +1 续编，禁硬编码历史常量（#1055）。
11. **C# 注释**：新增 public/private 成员带多行式 `/// <summary>`（仓基线 §三口径）；注释门禁 `check-comment-symbol-refs.ps1` / `check-comment-process-noise.ps1` exit 0。
12. **诊断登记面同步分工**：C1 注册**双码**（Models.cs 056+057 双描述符 + resx×2 各 6 键 + Designer 如生成物）→ C3 同步文档面（rules.md×2 各两行 + 索引上界 057 + AnalyzerReleases 两行 + **矩阵两行 + 计数 123→125/56→58** + CHANGELOG 两码；**locales 不动——R1 F2 诊断三键真落点 = resx**）→ C5 机器校验全表面。中间态（码已注册、文档面未同步）由 C3 收口——**期间 `DiagnosticCoverageMatrixTests` 预期红（C2 前置②例外归因，见 C2 卡）；C1/C2 不跑 check-diagnostics-sync**。

## 5. 发卡时序

1. **建团队（staged，批准前）**：captain 用 `agent_teams_create({approval:"required"})`——成员 review-1/review-2/review-3/doc-1/dev-1 + **t-doc 承载卡（work，doc-1）写进 `plan.tasks`**。staged 期间只建 work 卡，质量卡批准后建（02A §0.2.8）。
2. 用户批准 → doc-1 领取完成 t-doc（零改动，output 记任务书文件 sha256）。
3. captain `create_task` 建 R1/R2/R3（review，reviewedTaskId=t-doc，三路 acceptance 逐字相同）→ **建卡后回读确认落库文案未命中净化正则**（02A §0.2.2 [M] 条）→ 三路独立评审（严禁互看产出）。
4. captain（qwen）汇总三路意见 → 按用户裁决修订任务书（§7 修订记录留痕）→ 呈修订版任务书给用户。
5. 用户批准修订版 → captain 建 R0（requirements，doc-1）→ C1（dev-1，依赖 R0）→ C2（dev-2，依赖 C1）→ C3（doc-1，依赖 C1,C2）→ C4（review-4，依赖 C1,C2,C3）→ C5（qa-1，依赖 C1,C2,C3,C4）。dev-2/qa-1/review-4 届时 `add_member`（绑模型：dev-2 = deepseek；qa-1/review-4 继承 captain 模型）。
6. **C1 发卡前 captain 预跑 verify 基线一次**（#1062：build + 两定向过滤命令，确认可断言性）。
7. C4 如判 needs_revision → 插件自动建 repair + review-round-2；captain 用 `update_task` 把 C5 依赖改挂最终评审卡（C5 为 pending 未开工，可改依赖）。
8. **C5 qa 收口闸期间 captain 不并发跑 build/test**（#1221/#1222）。
9. C5 全绿 + C4 pass → captain 收官（**先核 reviewedArtifacts 计数 > 0、再核测试计数**；状态行翻 ✅+⏳ 附时刻与提交号）→ 用户确认 → 归档（团队 delete）。
10. **前置条件（C1 发卡前必须满足）**：① generated-baseline 漂移已由独立 chore `b3a7068` 清偿（2026-12-13，verify PASS）——C1 基线闸前置解除；② #638 探针文件**已删除**（用户终裁 2026-12-13：一次性取证用毕即删，结论已录中央库 #638）——工作区无未跟踪文件，交接前置检查第 ③ 条恢复严格「`git status --porcelain` 为空」；③ 本任务书文件已提交。

**卡号双口径注**：t-doc/R1/R2/R3/R0/C1~C5 是任务书引用口径；插件活合同卡号在建卡时从 t1 起顺次分配（与任务书号有偏移），发卡时在卡表下写死映射注，文档内一律用任务书号 + owner 括注辅助校验。

## 6. 遗留与挂账（非本任务书范围）

- **中央库 #1377**：本批收口后翻「已收口」（附修复提交与验证判据）。
- **★ generated-baseline 既有漂移（自审发现，已清偿）**：`verify-generated-baseline.ps1` 曾在 HEAD 为红——6 项 DIFF，归因 = Default 批次 TB-20261212-01 新增的 MapDefault 测试模型（RtPrim/RtNorm 等 pair）与样本场景 110；基线 2026-12-08（45c865e）后未重建，该批 qa 卡未跑此门禁。**用户裁决 2026-12-13：选项 1 独立 chore——已完成 `b3a7068`**（diff 审查：映射计数新旧相等 NoPublicCtorSource 288/288、Map_PrivateCtorDto 15/15，行数纯增 test +4270 / samples +1574，无净删除零语义丢失；verify 复跑 PASS 比对 8 项全部一致）。C1 基线闸前置解除。
- **#638 改进候选**：候选 a（freesql-multi-table.md L298 措辞澄清）**用户裁决 2026-12-13：顺手修掉、不另立项——已折入本批 C3（acceptance 11）**；候选 b（单表无导航形态默认关 Trace 下的信号可见性）维持挂账、待裁决。**探针文件处置（用户终裁 2026-12-13）：已删除**——一次性取证用毕即删，结论已录中央库 #638（三形态对照方法在案，可重建）；交接前置检查第 ③ 条恢复严格「git status 为空」。
- **#1392**（NCMAP019 文案陈旧 + 仓库级粒度缺口）：另批。
- **三路评审裁决点（已全部收口）**：① V-1 诊断严重级 → **用户裁决 2026-12-13：Warning、拆两码（NCMAP056=V-1 Warning / NCMAP057=U 族 Info）**（R1 deepseek 路建议 Warning / R3 mimo 路建议 Info，冲突呈用户定夺）；② U-3 文档落点 → **§7.3 方向组合表**（R1/R3 两路一致）；③ 三路评审第三路模型 → 用户已确认 mimo；④ **F1 V-1 修法载体缺口（R2 blocker / R1 high；doc-1 实证双通道 Both 形态不建 pm、Fluent 侧快照无承载）→ 用户裁决 2026-12-13：选项②扩快照结构（完整修法、否决对所有声明路径生效、§12 正确性优先）**——选项①+③（Fluent Both 形态留不可判定区）不采纳。

## 7. 修订记录

| 日期 | 修订 | 理由 |
|---|---|---|
| 2026-12-13 | 建文（路线 B 草案，自审零残留，状态 ✋） | #1377 触发条件达成（Default 批次 TB-20261212-01 已收口），用户指示按六项范围编任务书、开团队排卡 |
| 2026-12-13 | C3 扩范围：折入 #638 候选 a（freesql-multi-table.md L298 降级副源字段措辞澄清，zh+en，acceptance 11 锁定字面）；nonGoals 移除对应排除项；§6 同步 | 用户裁决 2026-12-13：「同意 a 顺手修掉（纯文档、零风险）」——不另立项，随本批文档卡落 |
| 2026-12-13 | **经验库对照自审**（用户指示「先结合经验库对任务书进行自审」）：① C5 acceptance 1 与自查清单第 9 条改相对口径——实测构建基线 1609 警告/0 错误，「0 警告」绝对判据恒假（#1242）② C1 inScope 补 `generated-baseline/` + verify 补基线闸（acceptance 11）+ acceptance 10 补 RecordCtorCollectionTests/MapCtorParamRuntimeTests（96/0 实测，#1360/#1344 发射点 3 载体盲区）③ C5 verify 改以 local-ci-check.ps1 默认阶段实际挂载为准 + 非常驻脚本单列补测项（#1264）④ §2.5 经验表扩至 25 条 ⑤ C1/C2 回退验证补 #1203 touch/#1375 --no-incremental 不可用 ⑥ C3 硬性要求补 #1373 字节体检/#1334 diff 主证/#1063 门禁反证/#1378 显式路径/#1346 恒真预检 ⑦ C5 纪律补 #1270 逐条记退出码/#1244 SDK 环境假红 ⑧ §6 记 generated-baseline 既有漂移（6 项 DIFF 归因 Default 批次） | 实测基线：build 1609/0、FluentCtorParamTests 80/0、RecordDeepCopy+MapIgnore 52/0、RecordCtor+MapCtorParamRuntime 96/0、基线闸 6 项 DIFF（diff 行归因 MapDefault 模型/场景 110） |
| 2026-12-13 | **用户裁决落地**：① 基线漂移 = 选项 1 独立 chore——**已完成 `b3a7068`**（diff 审查：计数相等/行数纯增/verify PASS），C1 acceptance 11 前置、§5.10、§6 同步；② 三路评审第三路 = mimo 确认；③ V-1 严重级 + U-3 落点 → 交三路评审裁决；④ #638 探针文件 = 本地保留不提交 → 交接前置检查第 ③ 条放宽排除该已知未跟踪文件（§5.10/C2 卡面同步，C3 继承） | 用户裁决 2026-12-13：「1/2 同意；3、4 三路评审；5 本地保留但不提交」 |
| 2026-12-13 | **探针删除 + 状态翻牌**：① #638 探针文件 `SingleTableCrossTableNoNavProbeTests.cs` 已删除（用户终裁，取代此前「本地保留不提交」）——§5.10/C2 卡面/§6 同步，交接前置检查第 ③ 条恢复严格「git status 为空」；② 状态行翻 🔄 执行中（ignore-priority-fix）（用户批准团队计划，t-doc 锚点卡完成）；③ 任务书 sha 因本次修订变更，R1/R2/R3 以重采 sha 为准（t1 快照 AAD2C3BF2174A9E9 为修订前版本） | 用户指示「那就删除探针文件」+ 团队计划批准 |
| 2026-12-13 | **三路评审收口 + 合并修订**（captain 汇总三路发现 + 用户裁决单轮修订）：① 诊断码拆两——NCMAP056=V-1 Warning / NCMAP057=U 族 Info（用户裁决采 R1 案；R3 的 Info 案被压倒），C1 注册双码 + resx 各 6 键、C2 只发射 057、C3 登记面上界 055→057 / 矩阵计数 123→125 + 56→58；② V-1 修法载体改选项②扩快照（用户裁决，§12 正确性优先）——MappingSnapshotBuilder.cs:573-576 Fluent Both-Ignore 承载 + 新快照字段 + generated-baseline 重建；③ C2 acceptance 5 极性校正（方向性命中即报，R1 F5/R3 F2）+ 补 ConvertBack（R3 F1）+ 前置②矩阵红例外归因（R2 F2）；④ C3 门禁反证改挂矩阵测试（R1 F1：check-diagnostics-sync 只对账 rules.md↔AnalyzerReleases 恒绿）+ 删 locales 幽灵验收/交付（R1 F2）+ 四节锚点写死（R2 F3/R3 F6）+ U-3 锁定字面（R1 F7）；⑤ 锚点校正：NCMAP021→Models.cs:725-737、守卫同跳→Mapping.cs:1474-1479/:1511（三路一致）；⑥ 基线补 96/0（R3 F4/R1 F11）；⑦ C4 lineage 写明覆盖 C1~C3（R1 F14）；⑧ §4.12 登记面分工同步 | 三路评审（R1/R2 needs_revision、R3 pass）+ 用户裁决 2026-12-13（拆两码 / 选项②） |
| 2026-12-13 | **一轮复核修订（R1 复核 G1~G8 处置）**：① G1（blocker）V-1 修法改「两步写死」——`MappingSnapshotBuilder.cs:573-576` 的 continue **之前**新增记录语句、**continue 本身保留**，并补硬约束「C1 不得使 Both-Ignore 属性进入 AllTargetProperties」（否则破坏 `RuntimeTargetPropertySlot.cs:15-16` 零痕迹差集重建，运行时侧在 outOfScope）+ 反向验收 acceptance 12（`AllTargetSlots` 条目数与改前相等）；② G2 C2 deliverables 补 `CodeGenerator.Mapping.cs`（方向性形态发射落点，§2:41）；③ G3 连带面改逐文件硬清单 + 补进 C1 deliverables + 定向验收；④ G4 C2 acceptance 7 标注改 `[MapIgnore(ToEntity)]` + 用例名 `directional_ignore_toentity_mapwhen_no_report`，6/7 各补方向判据来源；⑤ G5 acceptance 4 删二选一、写死「无 OverrideIgnore → 必报 057」，OverrideIgnore 口径归 acceptance 9；⑥ G6 C2 verify 补两条既有回归（FluentCtorParamTests 80/0 + FluentMapWhenExtractionTests/DiagnosticFluentTests）；⑦ G7 acceptance 11 改条件化二选一；⑧ G8 三路评审卡 acceptance 保留原单码 / 两组基线措辞（历史卡面，结论绑定 161257F7 字节）；拆两码与 96/0 口径以本版 §2/§3 为准 | R1 复核（t9）needs_revision：G1 blocker + G2/G3/G4 high + G5/G6 medium + G7/G8 low；复核实测路径校正：`SnapshotConservationTests.cs` 在 `test/NCMapper.SourceGen.Tests/` 根（非 `Equivalence/`）、`SnapshotFieldRegistry.cs` 在 `test/NCMapper.SourceGen.Tests/Equivalence/`（非 `src/`） |
| 2026-12-13 | **二轮复核修订（R1 复核 H1~H6 收口）**：① H1（high）acceptance 11 分支①不可执行（emit 须给 `src/NCMapper/Runtime/RuntimeMapperMetadata.cs` 加属性，在 C1 outOfScope 内）→ **写死分支②「仅编译期使用」**：不改 emitter、不改运行时侧、不需 regenerate，只跑 verify exit 0；分支①改写为「如需运行时消费 → 先报 captain 扩 outOfScope，不属本卡可选项」；deliverables 里 emitter 与 `generated-baseline/` 改列「本卡不改」；② H2（high）`ComparerFieldCoverageTests.cs` 从必改移到**不改**（顶层 `ComparerMethodByType` 为 null → 两臂 `continue` 跳过、不计入 92/33/7，常量不变），`SnapshotFieldRegistry.cs` 改「顶层 Compared 免手列、无需登记，但不得登记为 Stripped」；③ H3（medium）连带清单补顶层 Stripped 钉死断言（`MappingSnapshot_Stripped_HasSixEntries_AfterA25Migration` 硬断言 = 6，新字段不得入 Stripped）+ `SnapshotFieldRegistryTests.cs` 列入 deliverables；④ H4（medium）§1:22 批次表「必做重建」→「verify 不漂移，见 acceptance 11」，与 acceptance 11 同口径；⑤ H5（low）三处「十一条」→「十二条」+ C4 补「第 ⑫ 条零痕迹守卫免执行」；⑥ H6（low）acceptance 12 判据改为「构建产物 `obj/Generated` 下的数组块数/块内条目数 vs 基线 329/624 相等」，并注明与 verify 7 的 sha 比对互为佐证、本条为语义级守卫 | R1 二轮复核（t11）needs_revision：H1/H2 high + H3/H4 medium + H5/H6 low；H6 复算基准 329/624 与 t10 实测吻合 |
| 2026-12-13 | **三轮复核收口（R1 复核 I1~I3 处置，止损不再开四轮）**：① I1（blocker）acceptance 12 统计路径校正为 `test/NCMapper.Tests/obj/Generated/NCMapper.SourceGen/NCMapper.SourceGen.RuntimeSnapshotGenerator/NCMapper_RuntimeSnapshotMetadata.g.cs`（全仓仅一份、无 Configuration/TFM 分层；经 `verify-generated-baseline.ps1:65` test→NCMapper.Tests 映射对应基线；captain 实测 329 块 / 总 RuntimeTargetPropertySlot 实例 1519 与基线一致）——doc-1 H6 误改成 `test/NCMapper.SourceGen.Tests/obj/<TFM>/generated/...`（另一项目，R1 复核实测 81 块/163 条 ≠ 基线 329/624，恒假判据会永久阻塞 C1）；② I2 acceptance 12 与 §7 二轮条目口径统一（均「obj/Generated 下」，删 H6 误注「注意不在 obj/Generated/ 下」）；③ I3① C1 acceptance 4 点名反向观测载体（`TestHelper.ExtractAllMethods` 提取全部方法含反向，断言反向方法 `Map_<Dto>_To_<Entity>` 构造实参仍正常绑定）；④ I3② C2 补硬性要求第 3 条范围边界（新增量 = acceptance 1~7 NCMAP057 发射；既有行为 = acceptance 8/9 防误报 + verify 3/4 回归守卫；`:1511` 为全映射对共享横切点，新增发射不得波及）；⑤ I3③ C3 acceptance 4 锁定字面预填候选「守卫同跳」（§2:43 新行行为短语，C3 落卡时按 §7.3 实写校准） | R1 三轮复核（t13）needs_revision：I1 blocker + I2/I3 low；review-1 建议止损收口（改完直接呈用户终批、不开第 4 轮），captain 依用户级 AGENTS.md §1 止损阀执行 |

---

*本任务书照审计报告 PD-20261212-01-ignore-priority-audit.md 与用户裁决（2026-12-12）拆分（路线 B，任务书须三路评审）；接口写死清单见 §2，各卡合同见 §3；解释性内容归模板，本任务书只写结果与要求。*