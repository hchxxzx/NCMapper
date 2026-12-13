# NCMapper Default 终端任务书

| 字段 | 内容 |
|---|---|
| **任务书编号** | TB-20261212-01 |
| **创建日期** | 2026-12-12 |
| **状态** | ✅ 已交付 ⏳ 待用户确认归档（default-terminal-impl）（2026-12-13 10:25 收官：C1~C5 全部交卷通过——C1（dev-1，`f71a346`）/ C2（dev-2，`629f357`）/ C3（dev-4，`0a01912`）/ C4 收口闸（qa-1，verdict=pass，8/8 verify exit 0、三工程四 TFM 零失败）/ C5 一路复审（review-1，verdict=pass，2 low findings 不阻塞）；coverage 全 AC passed；HEAD=`0a01912`；卡审首卡 t1 打回 11 项 → captain 修（`191dc01`）→ 复审 t2 11/11 闭环；未做项：§6 + §7 修订记录） |
| **一句话目标** | 把 Default 终端（Fluent `.Default` + 特性 `[MapDefault]`、积极投影、空串显式选项、Ignore 否决）落成可验收实现，过卡审、全量回归与一路复审 |
| **一句话结果** | Default 终端在源生成器与运行时双引擎落地：Fluent `.Default()` + 特性 `[MapDefault]` 双通道、共用发射内核、积极投影 CASE WHEN 两形态、空串 `emptyAsNull` 显式选项、MapIgnore 否决、NCMAP050~055 六枚诊断；C1~C5 全过（C4 全量回归三工程四 TFM 零失败 + C5 复审 verdict=pass），交付于 `0a01912`。 |
| **依据** | [方案书 PD-20261212-01（✅ 已通过，用户终签 2026-12-12）](PD-20261212-01-default-terminal-plan.md)；[三路评审汇总](PD-20261212-01-plan-summary.md)；[单路复核](PD-20261212-01-plan-recheck.md)；[Ignore 否决优先级审计](PD-20261212-01-ignore-priority-audit.md)；用户裁决全集见方案书表头「依据」行；中央库 #1299（本需求）、#1377（Ignore 组件化后续批次·挂账） |
| **命名与模板** | 文件名 TB-YYYYMMDD-NN；模板 v3 三册：`02-任务书模板.md` 629 行 sha256 前 16 位 CC863626D1F4DE42、`02A-流程纪律.md` 342 行 A0D179FF76E9767A、`02B-界面开发模式.md` 148 行 B1EB2757FEB9E7FF；判据 `00-契约基线.md` 366 行 53FEA2C3E2CBE8A4、`04-评审清单模板.md` 542 行 29B1E4CB7477A417（`~/.dsh/skills/write-taskbook/refs/`） |

**路线判定**：本任务书走**路线 A**（有方案/详细设计且已过三路评审）——任务书阶段不再三路评审，全部实现卡完成后由 1 路 review 复审（§8）。**按 v3 模板 §10.5 + 02A §0.2.6（用户裁决 2026-12-12），团队第一道卡必须是卡审**——本任务书设**卡审首卡**（`work` 审计卡、写进 `plan.tasks`、批准前就位）为团队第一道卡，全部实现卡依赖挂它；与「任务书不再三路评审」不冲突（卡审是实现前合同闸、非设计复审）。路线 A 适用卡审（含纯后端），仅路线 B 不做卡审。

## 1. 批次结构

| 批次 | 卡 | owner | kind | 依赖 | 范围摘要 |
|---|---|---|---|---|---|
| 0 | **卡审首卡（团队第一道卡）** | audit-1 | work | —（根卡，无依赖） | 四项核查（卡底完备/判据可验/编号对得上/结构合规），审任务书 + C1~C5 全部卡合同；报告落盘；**不通过 → captain 修任务书 → 同一审计成员复审（新建卡不复活）** |
| 0 | **R0 方案卡（栅栏锚）** | audit-1 | requirements | 卡审首卡 | 承接已终签方案书 PD-20261212-01（依赖栅栏锚点，verdict=pass 收口；acceptance 含「任务书状态行已按节点更新」条） |
| 1 | C1 核心双通道实现 | dev-1 | implementation | 卡审首卡,R0 | 双通道提取 + 共用发射内核 + 快照六步 + 运行时三件套 + 反向正向专属 + 诊断（两族） |
| 2 | C2 投影积极路线 | dev-2 | implementation | C1 | FreeSql 探针（前置闸）+ 投影工厂 CASE WHEN + IProjectionPolicy 消费面 + Compose HasDefault |
| 3 | C3 门禁同步与文档 | dev-3 | implementation | C1,C2 | 公开 API 基线 + Check4/5/6/7 登记 + 两族 rules.md + locales + architecture-map + samples + CHANGELOG |
| 4 | C4 全量回归验证 | qa-1 | verification | C1,C2,C3 | 相对基线无新增失败 + 门禁脚本复跑（收口闸） |
| 5 | C5 一路复审 | review-1 | review | C1,C2,C3,C4 | 评审范围 = 全部实现卡产物 + 跨批次接口一致性 |

- **卡审首卡 = 团队第一道卡**（v3 模板 §10.5 + 02A §0.2.6，用户裁决 2026-12-12）：`kind=work` 审计卡、写进 `plan.tasks`（批准前就位）、团队 DAG 第一张卡；**全部实现卡依赖含它**（「没审过就没有实现卡放行」的唯一机器承载）。**audit-1 显式绑 glm 模型（`workbuddy/glm-5.3-flash`），与编制者 captain（qwen）错开**——同模型换会话不算换视角。work 卡无 verdict：completed=通过（output 写四项 PASS）、failed=不通过（output 列 blocker/high/medium/low 清单）。
- **R0 = 依赖栅栏锚**：插件硬约束「实现卡依赖闭包须含 requirements 卡」（非界面模式不豁免，`quality-gates.ts:467-482`）；卡审首卡是 work 卡满足不了栅栏，故另设 R0（requirements）承接方案书。R0 依赖卡审首卡（卡审通过才正式承接方案）。
- **串行理由**：卡审首卡→R0→C1→C2→C3 有真实数据依赖（卡审闸 → 方案承接 → 快照字段 → 最终 API 面）；且各卡 `inScope` 均触及 `test/` 与 `src/`，并行会触发范围相交拒绝。
- **人员轮换**：dev-1/2/3 各做一批即换人；qa-1 ≠ 任何实现卡 owner；audit-1 做卡审首卡 + R0（实现前双锚）、review-1 做 C5（末复审）——audit-1 ≠ 编制者、review-1 ≠ 实现 owner。

## 2. 接口写死清单（实现者不得自设计，照此落地）

| 项 | 写死值 |
|---|---|
| Fluent API | `MemberConfig<TSource,TTarget,TProp>.Default(TProp defaultValue, bool emptyAsNull = false, bool overrideIgnore = false)`（挂 `MemberHead`/`MemberConfig` 配置段，From 之后叠加） |
| 特性 | `[MapDefault(object defaultValue)]`，命名属性 `EmptyAsNull`（bool，默认 false）；落 `NCMapper.Attributes` 命名空间；`[AttributeUsage(AttributeTargets.Property)]`；实现 `IProjectionPolicy`，`RequiresDowngrade => false` |
| 特性全名常量 | `attributenames.cs` 加 `MapDefault` 全名常量（`NCMapper.Attributes.MapDefaultAttribute`） |
| NCMAP019 家族清单 | `MappingExtractor.cs:1811-1822` 12 项 → 13 项（加 `MapDefault`） |
| 快照字段 | `PropertyMappingSnapshot` 加 `HasDefault`(bool) + `DefaultValue`(object?) + `EmptyAsNull`(bool)；六步 SOP 全做（字段→Equals→GetHashCode→注册表登记行→`SnapshotEquivalenceComparer.Compare*`→守恒期望集与缓存键，`SnapshotFieldRegistry.cs:27-36`） |
| 运行时承载 | `RuntimePropertyMapping` 加 `HasDefault`(bool)（仿 `HasConverter`/`HasMask`）；`RuntimeComposeMapping` 加 `HasDefault`(bool) |
| AssignmentKind | `Shared/assignmentplan.cs:13` 枚举**追加于末尾** `Default`（严禁插中间——14 槽全表错配） |
| 运行时策略 | 新类 `Strategies/DefaultStrategy.cs`（仿 `ConvertStrategy`）；`AssignmentStrategyResolver` 槽位注册（按 `(int)Kind` 下标）；`AssignmentPlanner` 规则表同步 |
| 发射内核 | 源生成器「null 判定 + 回退」单一发射函数（Fluent 与特性两通道物化产物共用）；`emptyAsNull=true` 发「null 或空串判定 + 回退」；发射点全部置于 `ShouldSkipForDirectionPair` 判定之后 |
| 等价对 | A-27（A-26 为当前最大，A-14/A-15 退役不复用；**落卡时动态复核登记面当前最大值，禁硬编码**）；fixture `EquivalenceTests.Default.cs`，`[EqPair("A-27")]` + `[Trait("Capability","A-27")]`，登记 `EquivalenceRegistry`；`EquivalenceRegistryIntegrityTests.cs:158-166` 四计数 25/24/1/0 → 26/25/1/0 |
| 测试类 | 源生成器路径 `DefaultTerminalTests`（落 `test/NCMapper.SourceGen.Tests`）；特性路径 `MapDefaultAttributeTests`（`test/NCMapper.SourceGen.Tests` + `test/NCMapper.Tests` 各一份） |
| 诊断码（数字族，落卡时按登记面现状复核编号） | NCMAP050 特性侧归一失败 / NCMAP051 MapIgnore 否决 Default（Info）/ NCMAP052 源不可达 / NCMAP053 源非可空死配置（Info）/ NCMAP054 反向不消费 / NCMAP055 emptyAsNull 非 string 目标 |
| 诊断码（F 族） | F72+ 预占（F71 为最大）；同维度重复 `.Default()` **复用既有 `NCMAP_F70` 加分支**（不加新码） |
| 投影翻译 | null-only：`CASE WHEN src IS NOT NULL THEN src ELSE c END`；emptyAsNull：`CASE WHEN src IS NOT NULL AND src <> '' THEN src ELSE c END`；源须可空/string 才发 Condition（`ProjectionBuilder.cs:199` 判据——AutoMapper 外部仓库路径，转引自方案书 §2.5/R3 已核实，本仓不可复核） |
| Compose | `RuntimeComposeMapping.HasDefault` 消费面 = Compose 循环降级判定（`DegradationDetectorBase.cs:173-181`）：Compose 场景带 Default 的属性走降级（二步映射、内存阶段生效）；主 AsDto 路径不降级 |

## 2.5 经验库自审对照（已并入卡面，供评审追溯）

| 经验 | 并入位置 | 要求 |
|---|---|---|
| #1255/#1209 Fluent 测试加载坑 | C1 硬性要求 | 测试类用 `[ModuleInitializer]` 加载 Fluent 配置（早于 xUnit 调度）+ `typeof(X).Assembly` 触发程序集加载；入口标 `[MapperConfig]`；Configure 体内禁局部变量（NCMAP_F08）——否则配置静默失效 / --filter 绿但全量红 |
| #1211 ProjectReference 前置 | C1 自查清单 | 落测试文件前确认目标工程对被测工程有 ProjectReference（全解决方案 build 是共享闸） |
| #1055 编号动态续编 | §2 诊断码/等价对行 | NCMAP050+ 与 A-27 落卡时动态复核登记面当前最大值，禁硬编码 |
| #962 反证实验隔离 | C1 回退验证/硬性要求 | 变异验证优先替身/隔离副本；必须改生产代码时先报备、改完立即还原，破坏态不留工作区 |
| #973 行尾归一 | §4 硬性要求 | 改文件保持 LF（仓库 blob 是 LF），避免 ENDOFLINE 格式红 |
| #1062 预跑基线 | §5 发卡时序 | 发卡前 captain 预跑 verify 命令基线一次（可断言性预检） |
| #1221/#1222 qa 期并发假红 | §5 发卡时序 | C4 qa 收口闸期间 captain 不得并发跑 build/test |
| #1226 verdict 绑定 lineage | C4/C5 + §5 | 依赖已直挂全部实现卡；交卷后核 reviewedArtifacts > 0，为 0 立即报 captain；收官先核 reviewedArtifacts 再核测试计数 |
| #934 过滤词拼错零测试也绿 | （已覆盖） | 本仓 MTP 平台，`--minimum-expected-tests` 已让零匹配退出 9（复核实测），风险已覆盖，无需 TreatNoTestsAsError（VSTest 专属） |

## 3. 卡合同

### 卡审首卡（audit-1，work，团队第一道卡，写进 plan.tasks）

> v3 模板 §10.5：卡审首卡是 `work` 审计卡、走 `plan.tasks`（批准前就位），**不写 acceptance/inScope/verify**（plan.tasks 不接受这些字段，work 卡完成时也不查）。下列「核查内容」写进卡 `description`，不是合同字段。

- **核查内容（写进 description，四项逐条判法见 04-评审清单模板 §10）**：
  1. **卡底完备**：C1~C5 的 deliverables 含测试文件 / acceptance 点名用例且正常异常分列 / verify 指向具体测试文件 / verify 基线是绿的；
  2. **判据可验**：每条 acceptance 的成功判据能指到权威侧核对点（答不出「用什么判/看到什么算通过」记 blocker）；
  3. **编号对得上**：诊断码 NCMAP050~055、AC-1~13、接口写死清单（§2）与方案书 PD-20261212-01 逐项对得上；
  4. **结构合规**：卡构成齐备（实现×3 + 验证×1 + 复审×1 + 栅栏锚 R0）、qa-1 ≠ 实现 owner、audit-1 ≠ 编制者；2N+6 公式不适用（本任务书纯后端、非界面开发模式）。
- **通过 → 放行**：audit 卡 `status=completed`，output 写四项逐条 PASS 结论 → 实现卡（依赖它）自动 ready。
- **不通过 → 打回**：audit 卡 `status=failed`，output 列 blocker/high/medium/low 分级问题清单 → captain 修任务书 → **同一审计成员（audit-1）建复审卡**（新建不复活，凭首轮清单逐条核对 + 四项重核）→ 通过再放行。
- **报告落盘**（不论通过与否）：另写报告文件（仓库根 `TB-20261212-01-cardreview.md`，与既有评审报告同口径），output 给出路径；报告文件不得属于被审范围。
- **模型独立**：audit-1 绑 `workbuddy/glm-5.3-flash`，≠ 编制者 captain（qwen）；复审不换人（同一审计成员凭清单闭环）。

### R0 方案卡（audit-1，requirements，栅栏锚，批准后建）

- **objective**：承接已终签方案书 PD-20261212-01，作为 implementation 依赖栅栏的 requirements 锚点（实现卡依赖闭包须含 requirements 卡）。
- **acceptance**（verdict=pass 收口）：
  1. 任务书头部状态行已按 §0.1 节点义务更新、与当前终态一致；
  2. 方案书 PD-20261212-01 终签状态可核（用户终签记录在案），本批 C1~C5 的 coverageOf 均追溯至方案书 AC-1~13。
- **依赖**：卡审首卡（卡审通过才正式承接方案）。
- **verdict**：pass（方案已终签，本卡走收口登记）。

### C1 核心双通道实现（dev-1，implementation）

- **objective**：在源生成器与运行时双引擎落地 Default 终端的值路径——Fluent `.Default()` 与特性 `[MapDefault]` 双通道提取、共用发射内核、快照六步、运行时三件套、反向正向专属、两族诊断；达到「源 null 落常量、源非 null 赋源值、双通道等价、不静默失效」。
- **acceptance**（每条点名用例；正常 + 异常分列）：
  1. （正常）Fluent 源 null 落常量、源非 null 赋源值 → 跑 `dotnet test test/NCMapper.SourceGen.Tests --filter "FullyQualifiedName~DefaultTerminalTests" --minimum-expected-tests 12` → 退出码 0，`DefaultTerminalTests` 的 `null_source_falls_back_to_constant` 与 `non_null_source_takes_source_value` 通过；
  2. （正常）目标 `int?` + `.Default(0)` 归一允许不报诊断 → 同命令 → `nullable_target_normalization_allowed` 通过；
  3. （异常）默认空串不回退（仍赋 `""`）→ 同命令 → `empty_string_not_fallback_by_default` 通过；
  4. （异常）`emptyAsNull=true`（string 目标）空串回退到常量 → 同命令 → `empty_as_null_string_falls_back` 通过；
  5. （异常）`emptyAsNull=true` 用于非 string 目标报 NCMAP055 → 同命令 → `empty_as_null_non_string_reports` 通过；
  6. （异常）特性侧 `[MapDefault(1.5)]` 对 decimal 属性报归一失败 NCMAP050 → 跑 `dotnet test test/NCMapper.SourceGen.Tests --filter "FullyQualifiedName~MapDefaultAttributeTests" --minimum-expected-tests 8` → 退出码 0，`attribute_normalization_failure_reports` 通过；
  7. （异常）无锚 `[MapDefault]` 时生成器发 NCMAP019（生成器直跑可验）→ 同命令 → `unanchored_mapdefault_blocked` 通过；已知状况：NCMAP019 被仓库级压制（`.globalconfig` `severity=none`、`is_global=true` 不可被下游覆盖），真实工程编译期不 surface——锚闸行为（无锚→不执行）是设计，与全部无锚映射特性一致；
  8. （异常）同字段两次 `.Default()` 报 `NCMAP_F70` → 跑 `dotnet test test/NCMapper.SourceGen.Tests --filter "FullyQualifiedName~DefaultTerminalTests" --minimum-expected-tests 12` → `duplicate_default_reports_f70` 通过（F70 属 Fluent 侧、用例落 DefaultTerminalTests，非 MapDefaultAttributeTests）；
  9. （异常）特性侧 `[MapIgnore]+[MapDefault]` 同标 → Default 不生效（属性不被赋值）且报 NCMAP051 Info → 跑 `dotnet test test/NCMapper.SourceGen.Tests --filter "FullyQualifiedName~MapDefaultAttributeTests" --minimum-expected-tests 8` → `mapignore_vetoes_mapdefault_info` 通过（特性侧诊断、用例落 MapDefaultAttributeTests，非 DefaultTerminalTests）；
  10. （正常）运行时反射路径 Default 生效 → 跑 `dotnet test test/NCMapper.Tests --filter "FullyQualifiedName~MapDefaultAttributeTests" --minimum-expected-tests 8` → 退出码 0，`runtime_reflection_path_assigns_default` 通过（断言赋值发生，非「没报错」）；
  11. （异常）反向映射不写回默认值且报 NCMAP054 → 同命令 → `reverse_does_not_write_back` 通过；
  12. （正常）双通道等价 A-27（基元/string/enum/null 四档 × 两形态）→ 跑 `dotnet test test/NCMapper.SourceGen.Tests --filter-trait "EqPair=A-27"` → 退出码 0；
  13. （正常）共用发射内核结构性断言：快照层两通道默认值/空串开关字段同值 + 变异验证（删发射函数一分支 → 两通道测试同时红）→ 跑 `dotnet test test/NCMapper.SourceGen.Tests --filter "FullyQualifiedName~SnapshotEquivalenceComparerTests" --minimum-expected-tests 4` → `PropertyMappingSnapshot_CoverageProjectionUnionStripped_EqualsFullSet` 通过（比较器覆盖集 = 全集，C1 把 Default/EmptyAsNull 登记进快照与比较器比较段）；变异验证按本卡硬性要求 3 跑 `EquivalenceMutationTests`（删发射分支必红）；
  14. （正常）组合面四条（两通道各一条用例）：① Convert+Default 次序（候选 B：先变换、结果为 null 才回退）② Default+Mask（掩码作用于回退常量）③ Default+Format（同②）④ Default+MapWhen（条件假 → 属性不赋值；条件真且源 null → 落回退值）→ 跑 `dotnet test test/NCMapper.SourceGen.Tests --filter "FullyQualifiedName~DefaultTerminalTests" --minimum-expected-tests 12` → 退出码 0，`combination_order_convert_then_default`、`combination_mask_applies_to_fallback`、`combination_format_applies_to_fallback`、`combination_mapwhen_guard_inside` 通过；
  15. （正常）构造器实参路径 Default 生效（null 落回退值）+ init-only 目标回退值正确发射 + required+init-only 可达集含 Default → 同命令 → `ctor_arg_default_applies`、`init_only_fallback_emitted`、`required_init_only_reachable` 通过；
  16. （异常）深拷贝不消费 Default（克隆体 = 原件、null 保持 null）→ 同命令 → `deep_copy_does_not_consume_default` 通过；
  17. （异常）源不可达（`From` 指向不存在的源字段）报 NCMAP052 → 跑 `dotnet test test/NCMapper.SourceGen.Tests --filter "FullyQualifiedName~DefaultTerminalTests" --minimum-expected-tests 12` → `source_unreachable_reports` 通过（NCMAP052 属 Fluent 侧、用例落 DefaultTerminalTests，非 MapDefaultAttributeTests）。
- **inScope**：`src/NCMapper.SourceGen/`、`src/NCMapper/`、`test/NCMapper.SourceGen.Tests/`、`test/NCMapper.Tests/`
- **outOfScope**：`src/NCMapper.FreeSql/`、`src/NCMapper.EFCore/`、`docs/`、`samples/`、`locales/`（归 C2/C3）
- **verify**：
  1. `dotnet build NCMapper.slnx`（基线绿）；
  2. `dotnet test test/NCMapper.SourceGen.Tests --filter "FullyQualifiedName~DefaultTerminalTests" --minimum-expected-tests 12`；
  3. `dotnet test test/NCMapper.SourceGen.Tests --filter "FullyQualifiedName~MapDefaultAttributeTests" --minimum-expected-tests 8`；
  4. `dotnet test test/NCMapper.Tests --filter "FullyQualifiedName~MapDefaultAttributeTests" --minimum-expected-tests 8`；
  5. `dotnet test test/NCMapper.SourceGen.Tests --filter-trait "EqPair=A-27"`；
  6. `pwsh scripts/verify-equivalence-gate.ps1 -BaseRef origin/main`（exit 0；captain 2026-12-12 预跑实测 PASS，占位符已写实）。
- **deliverables**：`src/NCMapper.SourceGen/FluentExtractor.cs`、`src/NCMapper.SourceGen/MappingExtractor.cs`、`src/NCMapper.SourceGen/attributenames.cs`、`src/NCMapper.SourceGen/CodeGenerator.Mapping.cs`、`src/NCMapper.SourceGen/MappingSnapshotBuilder.cs`、`src/NCMapper.SourceGen/ReversePlanner.cs`、`src/NCMapper.SourceGen/DiagnosticDescriptors.Fluent.cs`、`src/NCMapper/MapDefaultAttribute.cs`、`src/NCMapper/Strategies/DefaultStrategy.cs`、`src/NCMapper/Shared/assignmentplan.cs`、`src/NCMapper/Shared/assignmentplanner.cs`、`src/NCMapper/Strategies/AssignmentStrategyResolver.cs`、`src/NCMapper/Runtime/RuntimePropertyMapping.cs`、`test/NCMapper.SourceGen.Tests/DefaultTerminalTests.cs`、`test/NCMapper.SourceGen.Tests/MapDefaultAttributeTests.cs`、`test/NCMapper.Tests/MapDefaultAttributeTests.cs`、`test/NCMapper.SourceGen.Tests/Equivalence/EquivalenceTests.Default.cs`
- **nonGoals**：不做投影翻译（C2）、不做门禁登记面/文档（C3）、不做表达式回退、不做空串默认回退、不做特性侧 decimal/Guid/DateTime、不做反向双向、深拷贝路径不消费 Default（仅断言不消费，不新增深拷贝逻辑）
- **coverageOf**：方案书 AC-1、AC-2、AC-3、AC-4、AC-7、AC-8、AC-9、AC-10、AC-11
- **回退验证**（≥2 行）：
  | 改回的错误写法 | 应被哪条验收抓住 |
  |---|---|
  | `AssignmentKind` 把 `Default` 插枚举中间 | acceptance 10（运行时槽位错配 → `runtime_reflection_path_assigns_default` 红） |
  | 快照字段漏 `Equals`/`GetHashCode` | acceptance 13（增量缓存判等 → 变异验证红） |
  | 发射内核两通道各发一份 | acceptance 13（结构性断言红） |
- **交付前自查清单**：① 测试文件存在且入 deliverables ② 每条 acceptance 指到用例名 ③ verify 实跑贴输出（含退出码）④ 回退验证 ≥2 条 ⑤ deliverables 逐条真实存在 ⑥ 「无异常路径」标注如有则列理由 ⑦ 依赖接口签名与 §2 写死一致。
- **完成时回填**：`acceptanceResults`（与 acceptance 逐条同序同文）、`commandsRun`（与 verify 逐条同序同文，evidence 四段式）、`changedPaths`（全在 inScope）、`output`（含回退验证记录）。
- **本卡硬性要求（经验库并入）**：
  1. **测试加载纪律**：`DefaultTerminalTests`/`MapDefaultAttributeTests` 的 Fluent 配置入口必须用 `[ModuleInitializer] internal static void Load()` 加载（早于 xUnit 任何调度），且用 `typeof(X).Assembly` 触发程序集加载（裸 `typeof` 不加载 Mappings 程序集 → 初始化器不跑 → Fluent 配置静默失效）；入口标 `[MapperConfig]`；Configure 方法体内禁局部变量声明（NCMAP_F08，须整条链式）。违反 → 「--filter 绿但全量红」或配置静默失效。
  2. **ProjectReference 前置**：落测试文件前先确认 `test/NCMapper.SourceGen.Tests` 对 `NCMapper.SourceGen`、`test/NCMapper.Tests` 对 `NCMapper` 已有 ProjectReference；若无需先扩 inScope 加引用，别先落文件再发现编不过（全解决方案 build 是共享闸）。
  3. **变异验证反证纪律**：acceptance 13 的「删发射函数一分支验红」属反证实验——优先用替身/隔离副本；必须临时改生产代码时先向 captain 报备、改完立即还原再跑下一条，破坏态不留工作区。
  4. **行尾 LF**：改文件保持 LF（仓库 blob 是 LF），避免 ENDOFLINE 格式红。

### C2 投影积极路线（dev-2，implementation，依赖 C1）

- **objective**：落地 Default 的投影可翻译性——FreeSql IIF 缺口探针（前置闸）+ 投影工厂 CASE WHEN 翻译（两形态）+ IProjectionPolicy 消费面 + Compose HasDefault 降级承接；达到「带 Default 的 DTO 主 AsDto 不降级、SQL 含 CASE WHEN、Compose 下 Default 仍生效」。
- **acceptance**：
  1. （前置闸）FreeSql 探针翻两形态（`CASE WHEN src IS NOT NULL THEN src ELSE 常量` 与 `... AND src <> '' ...`）→ 跑 `dotnet test test/NCMapper.IntegrationTests --filter "FullyQualifiedName~FreeSqlIifGapProbeTests" --minimum-expected-tests 2` → 退出码 0，探针测试文件入库 `test/NCMapper.IntegrationTests/FreeSqlIifGapProbeTests.cs`（不留 `temp/`）；**探针任一形态失败 → 停批升级用户重裁路线，不得静默改保守**；
  2. （正常）EF Core 带 Default 的 DTO `AsDto` 不降级 → 跑 `dotnet test test/NCMapper.IntegrationTests --filter "FullyQualifiedName~DefaultProjection" --minimum-expected-tests 6` → 退出码 0，`efcore_default_no_degradation` 通过（断言 `EfCoreDegradationDetector.NeedsDegradation(...) == false`）；
  3. （正常）FreeSql 同上 → 同命令 → `freesql_default_no_degradation` 通过（断言 `FreeSqlDegradationDetector.NeedsDegradation(...) == false`）；
  4. （正常）抓 SQL 含 CASE WHEN（null-only 与 emptyAsNull 各一条）→ 同命令 → `sql_contains_case_when_null_only` 与 `sql_contains_case_when_or_empty` 通过（`ToQueryString`/`ToSql`）；
  5. （异常·反向断言）对照组同字段 Convert 仍降级 → 同命令 → `control_convert_still_degrades` 通过（**明禁**「SQL 出现 CASE WHEN 即没降级」）；
  6. （正常）Compose 场景带 Default 的属性走降级（二步映射、内存阶段 Default 生效）→ 同命令 → `compose_default_degrades_but_applies` 通过；
  7. （负向）源非可空时 Default 恒不触发报 NCMAP053 Info → 同命令 → `non_nullable_source_dead_config_info` 通过。
- **inScope**：`src/NCMapper/Internal/ProjectionExpressionFactory.cs`、`src/NCMapper.FreeSql/`、`src/NCMapper.EFCore/`、`src/NCMapper/IProjectionPolicy.cs`、`src/NCMapper/Internal/DegradationDetectorBase.cs`、`test/NCMapper.IntegrationTests/`
- **outOfScope**：`docs/`、`samples/`、`locales/`（归 C3）
- **verify**：
  1. `dotnet build NCMapper.slnx`；
  2. `dotnet test test/NCMapper.IntegrationTests --filter "FullyQualifiedName~DefaultProjection" --minimum-expected-tests 6`；
  3. `dotnet test test/NCMapper.IntegrationTests --filter "FullyQualifiedName~FreeSqlIifGapProbeTests" --minimum-expected-tests 2`（前置闸，产物入库 `FreeSqlIifGapProbeTests.cs`）。
- **deliverables**：`src/NCMapper/Internal/ProjectionExpressionFactory.cs`、`src/NCMapper.FreeSql/Internal/FreeSqlNullGuardStripVisitor.cs`（探针相关）、`src/NCMapper.EFCore/`（门面消费）、`test/NCMapper.IntegrationTests/DefaultProjectionTests.cs`、`test/NCMapper.IntegrationTests/FreeSqlIifGapProbeTests.cs`（探针测试，入库，**不留 `temp/`**）
- **nonGoals**：不做门禁登记面/文档（C3）、不改主 AsDto 之外的降级口径
- **coverageOf**：方案书 AC-3（投影侧等价）、AC-5、AC-6
- **回退验证**：
  | 改回的错误写法 | 应被哪条验收抓住 |
  |---|---|
  | 投影工厂把 Default 翻成恒降级（保守） | acceptance 2/3（`NeedsDegradation == false` 红） |
  | emptyAsNull 形态漏翻 OR 空串 | acceptance 4（`sql_contains_case_when_or_empty` 红） |
  | Compose HasDefault 加字段不接消费面 | acceptance 6（`compose_default_degrades_but_applies` 红） |
- **交付前自查清单**：同 C1 七条。
- **完成时回填**：同 C1 四项。

### C3 门禁同步与文档（dev-4，implementation，依赖 C1,C2）

- **objective**：同步仓库全部机械门禁登记面与双语文档——公开 API 基线、Check4/5/6/7、两族 rules.md、locales、architecture-map、samples、CHANGELOG；达到「全部守门测试绿、文档双语齐、samples 门禁过」。
- **acceptance**：
  1. （正常）公开 API 基线含 `.Default()` + `MapDefaultAttribute` → 跑 `dotnet test test/NCMapper.Tests --filter "FullyQualifiedName~PublicApiTests"` → 退出码 0；
  2. （正常）Check4 能力面登记（type 行 + 构造器/属性行，`RequiresDowngrade` 登记 NA 类）→ 跑 `CapabilitySurfaceIntegrityTests` → 退出码 0（无 UNREGISTERED/DRIFT）；
  3. （正常）Check5 能力标签分层：A-27 于 L3(`NCMapper.Tests`)+L4(`IntegrationTests`) 各 ≥1 `[Trait("Capability","A-27")]`，两列锚点各 ≥1 非空或 `N/A:<理由>` → 同测试 → 退出码 0；
  4. （正常）Check6 签名台账 + Check7 诊断矩阵（每码正例 + 邻界反例锚点 + 计数更新 117/50/67 → 123/56/67（新增 NCMAP050~055 六枚数字族码；现值以 DiagnosticCoverageMatrixTests.cs 常量 117/50/67 为准，非陈旧注释 115/48/67））→ 跑 `SignatureCoverageIntegrityTests` + `DiagnosticCoverageMatrixTests` → 退出码 0；
  5. （正常）数字族过三方对账 → 跑 `bash scripts/check-diagnostics-sync.sh` → exit 0；
  6. （正常）API 参考/架构图登记 → 跑 `bash scripts/check-api-coverage.sh` + `bash scripts/check-api-demo-coverage.sh` → 均 exit 0；
  7. （正常）双语文档章节路径一一对应（人工逐路径核对写进交付证据）+ locales-drift → 跑 `pwsh scripts/check-locales-drift.ps1` → exit 0；
  8. （异常·负向）跑 `bash scripts/check-fluent-negative-cases.sh` → exit 0（既有反例用例全过；本机 PATH 假红时用净 HOME 规避）；无锚 `[MapDefault]` 拦截用例**不在** FluentNegativeCases 内——NCMAP019 被仓库级压制（`.globalconfig` `severity=none`、`is_global=true` 不可被下游覆盖），在该工程复现机制上不可达；已知状况：锚闸行为（无锚→不执行）是设计，生成器确发 NCMAP019（生成器直跑可验），仓库级压制使其编译期不 surface（全部无锚映射特性一致）；
  9. （正常）samples 场景门禁 + CHANGELOG `[Unreleased]` → 跑 `bash scripts/run-demo-all.sh`（Samples 全场景批量驱动，场景从 ScenarioRegistry.cs 动态提取，含本批新增 Default 场景）→ exit 0；CHANGELOG 含 Default 条目 → `bash -c "grep -q 'Default' CHANGELOG.md"` → exit 0；
  10. （负向·回退）`docs/zh-CN/explanation/dual-channel.md` 与 `docs/en-US/explanation/dual-channel.md` 允许差异表含 decimal/Guid/DateTime 档（按「Fluent 独有 / Attribute 侧保留」能力差异面先例格式增补表格行，措辞照方案书 AC-3 负向条）→ 两文件存在且含指定内容（人工逐路径核对写进交付证据）。
- **inScope**：`test/NCMapper.Tests/`、`test/NCMapper.SourceGen.Tests/Equivalence/`、`test/NCMapper.FluentNegativeCases/`、`docs/zh-CN/`、`docs/en-US/`、`docs/zh-CN/reference/`、`samples/`、`locales/`、`CHANGELOG.md`、`src/NCMapper.SourceGen/AnalyzerReleases.Unshipped.md`
- **outOfScope**：`src/NCMapper/`、`src/NCMapper.FreeSql/`、`src/NCMapper.EFCore/`（实现归 C1/C2；本卡只动登记面/文档/基线/测试锚点 + AnalyzerReleases 单文件补登）
- **verify**：
  1. `dotnet test test/NCMapper.Tests --filter "FullyQualifiedName~PublicApiTests"`；
  2. `dotnet test test/NCMapper.SourceGen.Tests --filter "FullyQualifiedName~CapabilitySurfaceIntegrityTests"`；
  3. `bash scripts/check-diagnostics-sync.sh`；
  4. `bash scripts/check-api-coverage.sh`；
  5. `bash scripts/check-api-demo-coverage.sh`；
  6. `pwsh scripts/check-locales-drift.ps1`；
  7. `bash scripts/check-fluent-negative-cases.sh`；
  8. `bash scripts/run-demo-all.sh`；
  9. `bash -c "grep -q 'Default' CHANGELOG.md"`。
- **deliverables**：`test/NCMapper.Tests/PublicApi.NCMapper.approved.txt`、`test/NCMapper.SourceGen.Tests/Equivalence/CapabilitySurfaceRegistry.cs`（Check4 type 行 + 属性行 + `FluentExitAnchors` 出口锚点登记）、`test/NCMapper.SourceGen.Tests/Equivalence/EquivalenceRegistry.cs`（A-27 登记）、`docs/zh-CN/diagnostics/rules.md`、`docs/en-US/diagnostics/rules.md`、`docs/zh-CN/reference/architecture-map.md`、`locales/zh-Hans/NCMapper.xml`、`samples/`（Default 场景）、`CHANGELOG.md`、双语文档章节（Default 终端 + 边界表 + 空串/FromJson/MapTree/深拷贝说明）
- **nonGoals**：不改实现逻辑（C1/C2）、不动 V-1/V-2 构参违反（中央库 #1377 后续批次）
- **coverageOf**：方案书 AC-10（登记面）、AC-12（门禁脚本）、AC-13（文档与 samples）
- **回退验证**：
  | 改回的错误写法 | 应被哪条验收抓住 |
  |---|---|
  | approved.txt 不随新 API 重生成 | acceptance 1（PublicApiTests 红） |
  | Check4 漏登记 MapDefaultAttribute | acceptance 2（UNREGISTERED 红） |
  | rules.md 只改 zh 不改 en | acceptance 6/7（api-coverage / locales-drift 红） |
- **交付前自查清单**：同 C1 七条。
- **完成时回填**：同 C1 四项。

### C4 全量回归验证（qa-1，verification，依赖 C1,C2,C3）

- **objective**：独立复跑全量回归与门禁，确认交付态相对基线无新增失败（收口闸）。
- **acceptance**：
  1. 测试执行集合相对基线无新增失败 → 跑 `dotnet test test/NCMapper.SourceGen.Tests` + `dotnet test test/NCMapper.Tests` + `dotnet test test/NCMapper.IntegrationTests`（三工程四 TFM）→ 各退出码 0，基线失败项（如有）在卡面注明登记编号；
  2. 门禁脚本集合全绿 → 跑 `bash scripts/check-fluent-negative-cases.sh` + `dotnet build test/NCMapper.AotTests`（构建门，`IsTestProject=false` 不产生测试计数）+ symbol-refs / locales-drift / comment-noise 门禁 → 各 exit 0；
  3. （负向）AotTests 仅构建、无测试运行计数 → 跑 `dotnet build test/NCMapper.AotTests` 后看输出 → 无 `Passed!`/测试汇总行（仅构建成功），退出码 0。
- **inScope**：`test/`、`scripts/`（只读复跑，零改动）
- **verify**：
  1. `dotnet test test/NCMapper.SourceGen.Tests`；
  2. `dotnet test test/NCMapper.Tests`；
  3. `dotnet test test/NCMapper.IntegrationTests`；
  4. `bash scripts/check-fluent-negative-cases.sh`；
  5. `dotnet build test/NCMapper.AotTests`；
  6. `pwsh scripts/check-comment-symbol-refs.ps1`；
  7. `pwsh scripts/check-locales-drift.ps1`；
  8. `pwsh scripts/check-comment-process-noise.ps1`。
- **deliverables**：[]（零改动验证卡）
- **nonGoals**：不改任何代码
- **coverageOf**：方案书 AC-12
- **回退验证**：qa 卡为只读验证，回退验证不适用（标注：本卡无异常路径——只读复跑，无代码改动；理由 = 验证卡不产生交付物）。
- **交付前自查清单**：① verify 实跑贴输出（含退出码）② 基线失败项注明 ③ changedPaths 为空（合法）④ **交卷后核 reviewedArtifacts 计数 > 0（依赖已直挂 C1~C3 实现卡）；若为 0 立即报 captain**（verdict 绑定 lineage 机制）。
- **完成时回填**：`acceptanceResults` + `commandsRun`（evidence 四段式）；`changedPaths: []`。

### C5 一路复审（review-1，review，依赖 C1,C2,C3,C4）

- **objective**：对全部实现卡产物做一路复审（`reviewedTaskId` 指向 C3 或任一代表整体的卡，描述写明评审范围 = C1~C4 全部产物），重点跨批次接口一致性 + 验收标准可判性 + 测试有效性。
- **acceptance**（评审卡，verdict 语义）：
  1. 先判验收标准能不能判（四问逐条）→ 任一条答不出第 1/2 问 → blocker + needs_revision；
  2. 查测试用例真实存在且有效（deliverables 含测试、三类场景、断言业务结果、acceptance 点名用例、故意失败抽查 1~2 条）；
  3. 跨批次接口一致性（C1 快照字段 ↔ C2 投影消费 ↔ C3 登记面）；
  4. output 三段齐全（逐条结论 + 命令证据 + 盲区）；pass 也至少 1 条 finding。
- **inScope**：[]（评审只读）
- **verify**：[]（评审卡无 verify；结论写 output）
- **deliverables**：评审结论（output）
- **coverageOf**：方案书全部 AC（复审覆盖）
- **回退验证**：评审卡只读，不适用。
- **交付前自查清单**：评审人 ≠ 任何实现卡 owner；判完 pass 后不再改被审文件；**交卷后核 reviewedArtifacts 计数 > 0（依赖已直挂 C1~C4）；若为 0 立即报 captain**。
- **完成时回填**：`verdict`（pass/needs_revision）+ `findings`（needs_revision 必 ≥1）+ `output` 三段。

## 4. 硬性要求（全卡适用）

1. `kind` 显式（implementation/verification/review），不得省略。
2. `inScope` 目录带尾斜杠、工作区相对 POSIX 路径、不含默认排除路径。
3. 验收标准两段式（做什么→跑命令→看到客观结果），每条点名测试用例，正常 + 异常分列。
4. verify 命令本地实跑过、基线绿；evidence 四段式（命令原文/退出码/输出首行/输出末行）。
5. 完成时 `acceptanceResults`/`commandsRun` 与合同逐条同序同文；`changedPaths` 全在 inScope。
6. 返工新建 repair 卡（sourceTaskId 指回 failed 卡），不复活旧卡。
7. 每张卡末尾带交付前自查清单 + 完成时回填 + 回退验证表。
8. 成员遇恒假判据/跑不通的 verify → 停并报 captain amend，不得伪造 passed。
9. **行尾 LF**：改文件保持 LF（仓库 blob 是 LF，`git ls-files --eol` 可验），避免 ENDOFLINE 格式红；`git status` 对此显示为空，「git 干净」≠「format 会过」。
10. **编号动态复核**：诊断码（NCMAP050+）与等价对（A-27）落卡时动态扫登记面当前最大值 +1 续编，禁硬编码历史常量。

## 5. 发卡时序

1. **建团队（staged，批准前）**：captain 用 `agent_teams_create({approval:"required"})` 建团队——成员 dev-1/dev-2/dev-3/qa-1/review-1/audit-1 + **卡审首卡（work，audit-1）写进 `plan.tasks`**。staged 期间只建 work 卡，质量卡批准后建（v3 §0.2.8）。
2. **发卡前 captain 预跑 verify 命令基线一次**（可断言性预检：确认命令存在、能跑、基线绿；红基线会让闸门失效）。
3. 用户批准 → **卡审先跑**（卡审首卡，audit-1/glm）：通过 → 实现卡自动 ready；不通过 → captain 修任务书 → **audit-1 复审（新建卡不复活）** → 通过再放行。
4. 批准后 `create_task` 建质量卡：R0（requirements，承接 PD-20261212-01，依赖卡审首卡）→ C1（依赖卡审首卡,R0）→ C2（依赖 C1）→ C3（依赖 C1,C2）→ C4（依赖 C1,C2,C3）→ C5（依赖 C1~C4）。
5. 按批次串行派工；每批完成即换人。
6. **C4 qa 收口闸期间 captain 不得并发跑 build/test**（并发会造成 testhost 假红）；等 qa-1 结果。
7. C4 全绿 + C5 pass → captain 收官（**先核 reviewedArtifacts 计数 > 0、再核测试计数**，状态行翻 ✅+⏳，附时刻与提交号）→ 用户确认 → 归档。

**卡号双口径注**：卡审首卡/R0/C1~C5 是任务书引用口径；插件活合同卡号在建卡时从 t1 起顺次分配（与任务书号有偏移），发卡时在卡表下写死映射注，文档内一律用任务书号 + owner 括注辅助校验。

## 6. 遗留与挂账（非本任务书范围）

- **中央库 #1377（挂账）**：Ignore 否决优先级组件化后续批次——V-1（MapCtorParam 构参绑定不查 Ignore）/ V-2（record 深拷贝构参不查 MapIgnore）违反修复 + U-1/U-2 统一族诊断 + U-3/U-4 全局原则章（`docs/zh-CN/explanation/ignore-priority.md`）。**触发条件：Default 批次（本任务书）收口后另开小批次开卡。**
- **方案书 §6 未决 2 项**：诊断码具体编号（C1/C3 落卡时按登记面现状复核）、FreeSql 探针失败回退处置（触发时用户重裁）。

## 7. 修订记录

| 日期 | 修订 | 理由 |
|---|---|---|
| 2026-12-13 | C1 acceptance 7 订正：原「无锚 `[MapDefault]` 被 NCMAP019 编译期拦截」→「无锚 `[MapDefault]` 时生成器发 NCMAP019（生成器直跑可验）；NCMAP019 被仓库级压制（`.globalconfig` `severity=none`），真实工程编译期不 surface——锚闸行为（无锚→不执行）是设计」 | C3 实测 NCMAP019 被全局压制（`is_global=true` 不可被下游覆盖、四条启用路径实测全无效），C1 acceptance 7 原属 overclaim（取证用生成器直跑绕开压制层、假绿）；用户裁决选项 (b)：记为已知状况，不改功能代码、不建仓库级单码开关 |
| 2026-12-13 | C3 acceptance 8 订正：原「无锚 `[MapDefault]` 拦截用例在 FluentNegativeCases 可复现」→「`check-fluent-negative-cases.sh` exit 0（既有用例全过）；无锚 `[MapDefault]` 拦截用例不在 FluentNegativeCases 内（NCMAP019 仓库级压制、复现机制上不可达）」 | 同上（用户裁决 b） |
| 2026-12-13 | C3 inScope 加 `src/NCMapper.SourceGen/AnalyzerReleases.Unshipped.md`（单文件）；outOfScope 由 `src/` blanket 改 `src/NCMapper/`、`src/NCMapper.FreeSql/`、`src/NCMapper.EFCore/`；acceptance 5 注明补登六行 | `check-diagnostics-sync.sh` 三源含 AnalyzerReleases.Unshipped.md，原 outOfScope `src/` 致 acceptance 5 在 inScope 内不可能完成（合同缺陷）；用户裁决扩 inScope（补登六行已实测 → 门禁 exit 0） |
| 2026-12-13 | t6（C3）重试（attempt 2）+ 合同 amend，未新建 repair 卡 | C3 失败属合同/机制缺陷（8/10 acceptance 绿、磁盘 17 文件工作正确），非实现错误；dev-4 在其在途工作之上续做 |
| 2026-12-13 | 状态行翻 ✅ 已交付 ⏳ 待归档 + 一句话结果回填（收官） | C1~C5 全交卷通过、coverage 全 AC 绿、HEAD=`0a01912`（§5.7 收官义务） |
| 2026-12-13 | C5 复审 2 low findings 处置：F1 L4 文件 `MapDefaultProjectionTests.cs` 归 C1 提交 `f71a346`（提交信息明写「随 C1 落袋」、非无主；t4 终态不可回溯 amend inScope/deliverables，归属以提交为准）；F2 A-27 `EndToEndAnchor` 与 L3 桶 Capability 标注分腿（弱校验不红），登记中央库挂账、下次触碰该登记行时对齐 | review-1 C5 verdict=pass、2 low 不阻塞交卷 |
| 2026-12-13 | 收官闸注记：t1（卡审首卡）failed 属设计（打回 11 项）→ 被 t2 复审通过取代，交付闸「t1 not completed」是 v3 卡审流程的机械工件；t3（R0 requirements 卡）verdict 未绑字节身份（predates content-bound verdicts），方案书已终签未变、verdict 实质有效，记为已知工件 | 收官对账（§5.7） |

---

*本任务书照已终签方案书 PD-20261212-01 拆分（路线 A，不重新设计）；接口写死清单见 §2，各卡合同见 §3；解释性内容归模板，本任务书只写结果与要求。*