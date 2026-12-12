# NCMapper Default 终端方案书

| 字段 | 内容 |
|---|---|
| **方案书编号** | PD-20261212-01 |
| **创建日期** | 2026-12-12 |
| **状态** | ✋ 待用户评审（2026-12-12 19:00：Ignore 否决优先级审计（t6）的 [MapDefault] 5 条遵守清单已抄进 §4 点 7；V-1/V-2 违反修复 + U 系列已登记中央库 #1377 挂账（Default 批次后另开小批次）；呈用户终签；未做项指针：§6） |
| **一句话目标** | 给 NCMapper 映射链加 `Default` 终端：源字段为 null 时目标字段落编译期常量；投影场景翻译为 CASE WHEN，不触发整个 DTO 降级 |
| **一句话结果** | （通过时填） |
| **依据** | [REQ-20261209-01 可行性分析 v3](REQ-20261209-01-default-terminal-feasibility.md)；[三路评审汇总与裁定](PD-20261212-01-plan-summary.md)；[单路复核报告](PD-20261212-01-plan-recheck.md)；[Ignore 否决优先级审计](PD-20261212-01-ignore-priority-audit.md)（t6）；私有库 #1299（挂账）、#1377（挂账，Ignore 组件化后续批次）；用户裁决 2026-12-09（立项 A-2=做 / 特性侧类型域 A-1 / 命名 A-4=`[MapDefault]`）、2026-12-12（投影路线 A-3=积极 / 反向 §4.1=正向专属 / 组合次序 §4.2=候选 B / 共存 A-5=定次序+文档约定 / 空串回退=B 显式命名参数 `emptyAsNull` / 组合面三维定稿 / ③A-1 重答=FromJson 叠加合法（先解析后回退）、MapTree 天然写不出（类型约束排除）/ P1-7=深拷贝不纳入 + 构造器实参纳入 / Default×Ignore=MapIgnore 一票否决（最高优先级，Default 不执行）+ Info 级提示 / 审计四项处置=V-1/V-2 挂账另批 + U-1/U-2 统一族诊断 + U-3/U-4 建全局原则章 + 遵守清单抄进本稿）；AC-1~AC-13 原形态用户已签字（2026-12-12），本稿按评审清单 + 复核发现修订判据形态后待终签 |
| **命名与模板** | 文件名 PD-YYYYMMDD-NN；模板 `01-方案书模板.md` 342 行 sha256 前 16 位 CCA02CFABCEBBBD3、`00-契约基线.md` 366 行 53FEA2C3E2CBE8A4（`~/.dsh/skills/write-plan-doc/refs/`） |

## 1. 目的

- **为了谁 / 什么处境**：NCMapper 用户（源生成器 + 运行时表达式树双引擎）。遇到「源字段为 null → 目标字段落默认值」场景（如 `HasVoid`(bool) ← `VoidedAt`(DateTime?)）时，现状只能写 `Convert(s => s.X ?? 默认)`——回退逻辑埋进 `??`、每字段重复、语义不直白。
- **不做的后果**：① 用户继续用 Convert 表达 null 回退，而 **Convert 无条件触发对级投影降级**——单字段 Convert 拖垮整个 DTO 的全部 `AsDto`（多一次查询 + 列裁剪失效，`DegradationDetectorBase.cs:155-167/215`、`docs/zh-CN/explanation/orm-degradation.md:149`）；② 官方 FAQ 已按 AutoMapper `NullSubstitute` 的名字把这个诉求记成常见问题（`docs/zh-CN/how-to/faq.md:80`），缺口持续存在；③ 立项硬价值（避免降级，R3）继续无法兑现。
- **本次要达到什么**：把 `Default` 终端落成可验收实现——Fluent `.Default(常量)` + 特性 `[MapDefault(常量)]` 双通道同步、积极投影路线（CASE WHEN 不降级）、空串回退为显式可选项（`emptyAsNull`，仅 string）、反向正向专属、组合次序候选 B、共存定次序+文档约定；**并同步仓库既有机械门禁与 API 参考登记面（§3 第 14 条十落点）**；全部决策点已由用户裁清，本方案书把裁决收敛为验收标准。
- **诉求 → 验收映射**：语义直白（R1）→ AC-1/AC-2；避免降级（R3，硬价值）→ AC-5/AC-6；双通道等价 → AC-3/AC-4；空串回退（显式选项）→ AC-1/AC-2/AC-5；不静默失效 → AC-7/AC-10；边界防误用 → AC-1/AC-2/AC-9/AC-10 负向条；门禁同步 → AC-3/AC-10/AC-12。

## 2. 现状与问题

- **现在是什么样（带证据）**：
  - null → 常量回退的唯一出口是 `Convert` + 内联 lambda；FAQ 给的方案是 `[Convert]` 静态方法内 `??`（`docs/zh-CN/how-to/faq.md:80`）——正面承认诉求存在且承认现状只能间接表达。
  - `Convert` 见 `HasConverter` 即判不可翻译（`DegradationDetectorBase.cs:157`），且降级是**类型对级**（`:155-167` foreach 命中即 return，入口 `Evaluate` :215）→ 单字段 Convert 拖垮整个 DTO + 多一次查询。
  - `Default` 语义（null → 常量）对应 SQL 标准 `CASE WHEN`/`COALESCE`，**可翻译**：投影表达式工厂已支持 `Expression.Condition`（Condition 注入点实为 5 处：`ProjectionExpressionFactory.cs:1351/1430/1774/1782/1874`，现用于导航 null 保护）；EF Core / FreeSql 双 ORM 已实测出 CASE WHEN SQL（可行性 §2.5，`temp/coalesce-probe`，集成测试工程 `NCMapper.IntegrationTests.csproj:22-30` 环境齐备）。
  - **仓库有一组机械门禁（守门测试 + CI 脚本）**：新增公开 API / 诊断码 / 快照字段 / IProjectionPolicy 实现时，对应守门测试自动变红，强制同步基线文件与登记表（清单见 §3 第 14 条）。方案书范围清单是任务书 `inScope` 的唯一来源——漏列门禁落点 = 实施卡照漏文件交卷、交付撞红。
  - 频率证据：业务仓库实测 20039 个 `.cs`（可行性 v3 转引 17638 已陈旧，以实测为准）映射配置内 null→常量回退 = **0 处**（低频）——**不构成否决**（库仓库 0 是必然，汇总 D-3/③A-2）；立项依据是语义糖 + 避免降级硬价值（A-2 已裁「做」）。
- **为什么这是个问题**：见 §1 不做的后果。核心是「能表达但代价错」：现状写法在投影场景付出对级降级代价，而 `Default` 形态本可不降级。

## 3. 范围

### 做什么（逐条）

1. **Fluent 侧**：`FluentExtractor` 加 `case "Default"`（参照 `:413/:423` Mask/Format），`FluentDeclaration` 加默认值槽位 + 空串开关槽位；API 形态 `MemberConfig<TSource,TTarget,TProp>.Default(TProp defaultValue, bool emptyAsNull = false, bool overrideIgnore = false)`（参数次序落卡时定稿）；`emptyAsNull=true` **仅 string 目标可用**，默认 false = null-only。
2. **特性侧**：新增 `[MapDefault(object)]`（独立特性，按仓库惯例落 `NCMapper.Attributes` 命名空间，不复用 `[MapProperty]`），支持命名属性 `EmptyAsNull = true`（编译期常量，与 Fluent 双通道等价），实现 `IProjectionPolicy`（`RequiresDowngrade => false`，积极路线）；`MappingExtractor` 采集链仿 `[Convert]`；`attributenames.cs` 加全名常量；**`NCMAP019` 家族清单加 `MapDefault`**（`MappingExtractor.cs:1811-1822`，当前 12 项——漏改 = 无锚特性静默失效）。
3. **发射内核（单一事实源）**：源生成器路径发「null 判定 + 回退」表达式（`dst.X = src.X ?? c` 语义；`emptyAsNull=true` 时发「null 或空串判定 + 回退」）；Fluent 与特性两通道物化产物走**同一发射函数**，验收须含结构性断言（AC-4，防 kb #1250「名不副实」先例重演）。
4. **快照（六步 SOP 全列，`SnapshotFieldRegistry.cs:27-36`）**：① `PropertyMappingSnapshot` 加默认值字段 + 空串开关字段（参照 `MappingSnapshotBuilder.cs:1208`）→ ② `Equals` → ③ `GetHashCode` → ④ 注册表登记行（理由 + 迁出条件）→ ⑤ `SnapshotEquivalenceComparer.Compare*` 比较段 → ⑥ 守恒期望集与缓存键。**漏 ②③ 会让增量缓存把默认值不同的快照判等 → 生成期陈旧复用，测试红兜不住**（缺陷家族 007②/008/010，`SnapshotFieldRegistry.cs:30-31` 原文）。
5. **运行时引擎三件套**：`AssignmentKind` 枚举**追加于末尾**（`Shared/assignmentplan.cs:86` 既有约束：策略数组按 `(int)Kind` 下标注册，**插中间即 14 个既有槽位全表错配、不抛异常不报警**）+ `AssignmentStrategyResolver` 槽位注册（`:36-52`，漏注册 → 静默跳过赋值）+ `AssignmentPlanner` 规则表同步（`Shared/assignmentplanner.cs:12-31`）+ 新策略类（仿 `ConvertStrategy`）+ `RuntimePropertyMapping` 加 Default 承载字段（仿 `HasConverter`/`HasMask` 形态，`Runtime/RuntimePropertyMapping.cs:11-50`）。
6. **投影积极路线**：投影工厂把 Default 翻译为 Condition/CASE WHEN——null-only 形态 `CASE WHEN src IS NOT NULL THEN src ELSE c END`；`emptyAsNull=true` 形态 `CASE WHEN src IS NOT NULL AND src <> '' THEN src ELSE c END`（参照 AutoMapper 投影边界：源须可空/string 才发 Condition，`ProjectionBuilder.cs:199` 判据）；主 `AsDto` 路径 `DegradationDetectorBase` **不加** Default 降级分类；编译期 `IProjectionPolicy.RequiresDowngrade=false`；**`RuntimeComposeMapping.HasDefault` 能力位消费面定死**：加进 Compose 循环降级判定（`DegradationDetectorBase.cs:173-181`，仿 `HasConverter`/`HasMask`/`IsFromJson` 等五类消费面先例），**Compose 场景下带 Default 的属性走降级**（二步映射，Default 在内存阶段生效、语义不丢）——理由：投影工厂 Compose 对内的 Default 翻译位未核实（复核盲区 #2），降级是唯一保证「Default 必生效、不静默忽略」的形态；主 AsDto 路径仍走积极路线（CASE WHEN 不降级）。
7. **FreeSql IIF 缺口探针（前置卡）**：`FreeSqlNullGuardStripVisitor.cs:9-11` 判据②要求 `IfTrue` 为 null 常量，Default 的回退常量非 null → 不被剥除；动投影工厂前必须先做探针，**两种形态都要覆盖**（null-only 与 OR 空串）；**探针交付须由前置卡产出且产物入库（不得留 `temp/`）**，否则「失败时再问用户」时工厂已改完。
8. **诊断码**：新编号（**F72+ / NCMAP050+ 预占**——NCMAP049 已被「集合构造实参构建期拦截」占用（`Models.cs:897`），F 族最大 F71、F72 空闲），**新码覆盖**：源不可达 / **MapIgnore 否决 Default（Info 级，特性侧 `[MapIgnore]+[MapDefault]` 同标，见 §4 点 4）** / 源非可空死配置（Info 级）/ 反向不消费 / **`emptyAsNull=true` 用于非 string 目标** / **特性侧归一失败**（见 §4 点 1）。**复用既有码**：同维度重复 `.Default()` 走既有 `NCMAP_F70`（`SameDimensionDuplicateRule`）加分支，**不加新码**（多开码撞 Check7 计数 + rules.md 双红）。**两族登记面分列**：**数字族** = 描述符 + Register + resx×2 + Designer + AnalyzerReleases.Unshipped + `docs/zh-CN/diagnostics/rules.md` 表格行 + `docs/en-US/diagnostics/rules.md` 表格行 + **两语索引句上界**（过 `scripts/check-diagnostics-sync.sh` 三方对账）；**F 族** = 原六处（`DiagnosticDescriptors.Fluent.cs:675` 原文自述 F 系不参与该脚本对账——抄 F 族六处不覆盖数字族）。
9. **反向（正向专属，§4.1 裁决）**：`ReversePlanner` 不消费 Default（**四处**初始化器同步：`:265/:306/:360/:421`；`:119` 是注释行非初始化点），配一个反向诊断码（惯例 NCMAP046/033 有码）。
10. **组合次序（候选 B，§4.2 裁决）**：同字段 `From + Convert + Default` → 来源取值 → Convert 变换 → Default 回退 → 赋值；与既有「Convert 优先于所有其他转换路径」铁律（`CodeGenerator.Mapping.cs:1639-1641`）及「先转换再脱敏」方向（`:1650`）一致；运行时 `assignmentplanner` 规则表同步同一序。
11. **共存处置（A-5 裁决①）**：Convert+Default 共存不阻断、不加诊断；文档明示约定「Convert 输出可能为 null 时才值得叠 Default」。
12. **文档与门禁**：双语文档（`docs/zh-CN/` + `docs/en-US/`，Default 终端章节 + 与 Convert 边界表 + 空串语义明示：默认 null-only、`emptyAsNull` 显式选项仅 string + FromJson/MapTree/深拷贝组合行为说明）；`samples/` 场景门禁；CHANGELOG `[Unreleased]`。
13. **测试**：测试类命名与落点写死——源生成器路径 `DefaultTerminalTests`（落 `test/NCMapper.SourceGen.Tests`）、特性路径 `MapDefaultAttributeTests`（**两个工程各一份**：`test/NCMapper.SourceGen.Tests` 断言编译产物 + `test/NCMapper.Tests` 断言运行时行为）；AC-1/AC-2 的 `--filter` 按此类名取；其余见 §5 测试范围。
14. **仓库既有机械门禁与 API 参考登记同步义务（一类十落点，照做必红、必须入范围）**：
    - **公开 API 基线**：`test/NCMapper.Tests/PublicApi.NCMapper.approved.txt` 更新（`PublicApiTests.cs:13-16`：任何公开成员签名变更即失败）；
    - **投影降级承载登记**：`CapabilitySurfaceRegistry.ProjectionDowngradeCarry` 登记 + 计数链 12→13（`ProjectionDowngradeCarryIntegrityTests.cs:44-48`：missing 即红 + `Assert.Equal(12)` 硬编码）；
    - **Fluent 出口锚点**：`FluentExitAnchors` 登记 + 三计数 29/19/5→30/20（`FluentSurfaceIntegrityTests.cs:24-45` 计数守门）；
    - **Check4 能力面**：`[MapDefault]` 落 `NCMapper.Attributes` 命名空间即被机械枚举（`CapabilitySurfaceIntegrityTests.cs:305-310`）→ `CapabilitySurfaceRegistry.Rows` 须登记 type 行 + 构造器/属性行（`DefaultValue`/`EmptyAsNull`/`RequiresDowngrade` 至少 4 行；`RequiresDowngrade` 仿 `MapFormatAttribute` 登记 **NA 类**，`CapabilitySurfaceRegistry.cs:292` 先例）；漏登记 `UNREGISTERED` 红（`:256-259`）；登记行 Descriptor 的 `AttributeUsage` ValidOn 归一化串须与实际 `[AttributeUsage(AttributeTargets.Property)]` 逐字对应（漂移即红 `DRIFT`，`:275-276`）；
    - **Check5 能力标签分层**：A-27 登记为 A 类后，`[Trait("Capability","A-27")]` 须于 `test/NCMapper.Tests`(L3) 与 `test/NCMapper.IntegrationTests`(L4) **各 ≥1**（`CapabilitySurfaceIntegrityTests.cs:436-440`），且 A-27 组 `EndToEndAnchor`/`OrmAnchor` 两列各 ≥1 非空或显式 `N/A:<理由>`（`:444-491`）；
    - **Check6 签名台账**：新签名 + 新特性属性登记（`SignatureCoverageIntegrityTests.cs:19-27`：`UNREGISTERED`/`UNDERCOUNT` 即红）；
    - **Check7 诊断矩阵**：每码正例 + 邻界反例锚点 + 计数 115/48/67 更新（`DiagnosticCoverageMatrixTests.cs:14-25`）；
    - **诊断三方对账**：数字族过 `scripts/check-diagnostics-sync.sh:14-36`（ID 集合相等 + 严重度一致 + 三态 + 无重复 + 索引句上界；仅数字族入对账域）；
    - **API 参考 / 架构图登记**：`check-api-coverage.sh`（CI docs.yml 步骤，**拦截**）——approved.txt 与 `docs/zh-CN/reference/api/*.yml` 类型 FQN 集合须一致，新公开类型 MISSING 即 exit 1（DocFX metadata 须随新类型重生成）；`check-api-demo-coverage.sh` 查④（**拦截**）——快照公开类型须在 `docs/zh-CN/reference/architecture-map.md` 清单登记或提及（特性类接受无 `Attribute` 后缀友好名），漏登记 exit 1；`check-api-doc-backflow.sh`（**非拦截**，退出码恒 0 的核查底稿）——清单登记行的目标 wiki 页须提及该标识符；
    - **快照字段六步 SOP**：见第 4 条（漏 ②③ 是静默正确性缺陷，测试红兜不住）。

### 不做什么（每条写理由）

1. **表达式回退**（`.Default(() => DateTime.Now)`）不做——特性实参是编译期常量的语言限制，为双通道一致 Fluent 侧也锁死常量；表达式回退走 `Convert`（可行性 §3.2）。
2. **空串回退不是默认行为**——默认只处理 null（与 `??` 语义一致）；空串回退是**显式选项**：`emptyAsNull=true`（Fluent）/ `EmptyAsNull=true`（特性），仅 string 目标可用，非 string 目标误用报诊断（用户裁决 2026-12-12，形态 B）。
3. **特性侧 decimal/Guid/DateTime** 不做——A-1 裁决：csc 实测 CS0182（既非常量、也不在基元白名单）；这些类型走 Fluent `.Default(常量)` 或 Convert。
4. **反向双向消费**不做——§4.1 裁决正向专属；双向会打破 MapWhen 剥离惯例、阻止「显式把实体字段清空为 null」的更新场景。
5. **`From(src, defaultValue)` 重载扩展**不做——登记簿已排除：与现有 `From(src, bool overrideIgnore)` 同参数位置两种语义冲突。
6. **AOT 运行时路径**不支持——与 Convert 同口径（`[RequiresDynamicCode]`），非新增限制，AOT 下只能走源生成器。
7. **「空」的扩展定义**（纯空格串、字面 `"null"` 等）不做——`emptyAsNull` 只认 `""`；更宽的「空」定义没有行业先例且会不断被要求扩展，不开口子。
8. **深拷贝路径不消费 Default**——`Mapper.DeepCopy<T>()` 是「拷贝原样」语义（克隆体 = 原件），纳入默认值回退会让克隆体 ≠ 原件、破坏拷贝语义（用户裁决 2026-12-12）；文档明示，AC-11 回归断言。

### 受影响的目录 / 文件清单（目录带尾斜杠）

- `src/NCMapper.SourceGen/`（FluentExtractor.cs、MappingExtractor.cs、attributenames.cs、CodeGenerator.Mapping.cs、ReversePlanner.cs、MappingSnapshotBuilder.cs、DiagnosticDescriptors.Fluent.cs、ProjectionExpressionFactory.cs、Models.cs 等）
- `src/NCMapper/`（IProjectionPolicy.cs、Internal/DegradationDetectorBase.cs、Strategies/、Shared/assignmentplan.cs、Shared/assignmentplanner.cs、Runtime/RuntimePropertyMapping.cs、Runtime/RuntimeComposeMapping.cs、新 MapDefaultAttribute.cs）
- `src/NCMapper.FreeSql/`（Internal/FreeSqlNullGuardStripVisitor.cs 探针相关）
- `test/NCMapper.SourceGen.Tests/`（含 `Equivalence/` 子目录：A-27 fixture + 各完整性测试计数更新）
- `test/NCMapper.Tests/`（含 `PublicApi.NCMapper.approved.txt` 基线）
- `test/NCMapper.IntegrationTests/`（AC-5/6/11 载体，4 TFM）
- `test/NCMapper.FluentNegativeCases/`、`test/NCMapper.AotTests/`（纳入形态见 AC-12）
- `docs/zh-CN/`、`docs/en-US/`、`docs/zh-CN/reference/`（architecture-map.md + api/ DocFX 输出）、`samples/`、`locales/`
- `scripts/`（诊断对账等门禁脚本的输入文件）
- `CHANGELOG.md`

## 4. 方案与取舍

### 选定方向

**双通道同步（Fluent + 特性）+ 积极投影路线 + 候选 B 次序 + 正向专属 + 共存定次序文档约定 + 空串回退显式参数**。关键设计点：

1. **类型约束（两通道分列，口径不同）**：
   - **Fluent 侧**：`Default(TProp)` 泛型签名已完成强校验（TProp 由 `Member<TProp>(d => d.X)` 锁定为目标属性类型）——**编译器保证，无需运行期类型诊断**；可隐式转换归一即合法（目标 `int?` + `Default(0)`：int → int? 隐式，归一允许）。
   - **特性侧**：形参 `object`，须「可隐式常量转换归一后写入，**归一失败报诊断**」——`[MapDefault(1.5)]` 对 decimal 属性编译过、装箱类型是 double，这是特性侧唯一可达的归一失败形态；`==` 强校验在特性侧做不到。
2. **类型域分档等价**（A-1）：基元/string/enum/null 四档两通道逐点等价（A-xx 门禁锁定，新等价对取 **A-27**——A-26 为当前最大，A-14/A-15 已退役不复用）；decimal/Guid/DateTime 档特性侧不支持，登记为允许差异（先例 `dual-channel.md:146`「Fluent 独有 / Attribute 侧保留」能力差异面）。
3. **投影翻译边界**：参照 AutoMapper 判据——源须 `MemberExpression` 且可空/string 才发 Condition；源非可空时 Default 恒不触发（配套 Info 级死配置诊断）。
4. **组合面语义（六维，用户 2026-12-12 两轮裁定）**：
   - **Default × Mask/Format**：叠加合法，回退常量与源值同样再过 Mask/Format（维持「一套配置处处生效」）；
   - **Default × Ignore**：**MapIgnore 一票否决（用户裁决 2026-12-12：Ignore 最高优先级，Default 不执行）**——与 MapWhen 否决同原则：Default 只在「属性确实要被赋值」的前提下才有意义。**Fluent 侧该组合由语法结构天然排除**（`Ignore()` 返回 `AfterIgnore`（`FluentMappingConfig.cs:281`）无 `Default()`；`MemberConfig` 全部公开方法（`:590-743`）无 `Ignore()`），无需处置；**可达形态是特性侧 `[MapIgnore] + [MapDefault]` 同标：Ignore 生效、Default 不消费，报 Info 级提示「MapDefault 已标注，但 MapIgnore 优先级更高，Default 不执行」**（不阻断编译）；`overrideIgnore=true` **不免除该否决**（先例 NCMAP022 口径：属性级 `[MapIgnore]` 为显式忽略，不参与 OverrideIgnore 豁免，`Models.cs:737-738`）；
   - **Default × MapWhen**：Default 在守卫**内**——条件假时整个属性不赋值（MapWhen 既有三行表行为不变，`advanced.md:27-33`），Default 不生效（与 Default×Ignore 否决同原则）；守卫看到的是转换前的源字段值（`advanced.md:37` 口径）；
   - **Default × FromJson**：**叠加合法**（用户重答裁决）——「源 null → 落默认常量；源非 null → 解析 JSON」管线清晰，次序随候选 B 原则（先解析变换、结果为 null 再回退）；FromJson 恒降级是**组合的事实**、与 Default 的组合合法性无关（降级由声明组合决定，不由 Default 决定），文档明示即可。**类型域边界**：FromJson 要求对象侧为复杂引用类型（`basics.md:250`），而 Default 要编译期常量——复杂引用类型除 `null` 外没有 C# 字面量常量 → 该组合实际可用常量仅 `null`（恒等无意义）；「解析失败落默认对象」需走 `Convert`，不在本终端能力面内；
   - **Default × MapTree**：**天然写不出**（用户重答裁决）——Default 要求目标类型 TProp 的编译期常量，MapTree 的树节点类型（类/集合）不存在编译期常量，类型约束自动排除该组合；文档一句话说明，不定义冲突语义；
   - **F70 同维度重复判定**：走既有 `NCMAP_F70` 加分支——同字段两次 `.Default()` 报矛盾诊断（`:886-895` 现为 `kind switch` + `_ => false` 兜底，不加分支则静默 last-wins）。
5. **空串回退（用户 2026-12-12 裁决，形态 B）**：默认 null-only；`emptyAsNull=true` 仅 string 目标可用（Fluent 命名参数 / 特性命名属性 `EmptyAsNull`，均为编译期常量，双通道等价）；非 string 目标误用报诊断；投影翻译 `CASE WHEN src IS NOT NULL AND src <> '' THEN src ELSE c END`（探针须覆盖）；「空」只认 `""`，不扩展到纯空格/字面 `"null"`。
6. **构造器实参 / 深拷贝（P1-7，用户 2026-12-12 裁决）**：**构造器实参路径纳入**——目标经构造器创建（`new T(参数)`）时，构造参数源为 null 落 Default 回退值（与属性赋值同语义）；**深拷贝路径不纳入**——`Mapper.DeepCopy<T>()` 拷贝原样、克隆体 = 原件，Default 不消费，文档明示。
7. **Ignore 否决优先级遵守（审计清单，用户裁决 2026-12-12 组件化）**：`MapIgnore`/`.Ignore()` 是最高优先级否决声明（与 MapWhen 否决同原则），`[MapDefault]` 五条显式遵守——① **采集位置在 MapIgnore 双向 continue 之后**（`MappingExtractor.cs:168`），pm 不建则 Default 自然不生效（复用方向性 Ignore 的 pm 附着形态，采集点不重复实现 Ignore 判定）；② 特性侧 `[MapIgnore]+[MapDefault]` 同标 → Ignore 否决 + Info 提示（§4 点 4 已裁），消息形态对齐 NCMAP021/F23；③ **Default 发射点（语句流/构造器/深拷贝/投影工厂）全部置于 `ShouldSkipForDirectionPair` 判定之后**，禁止在发射内核内独立实现 Ignore 判定；④ 进 NCMAP019 家族清单 + `CapabilitySurfaceRegistry` 登记行（§3 第 14 条）；⑤ 负向验收：同标 → Default 不生效且有信号（AC-10）；`.Ignore()`+`.Default()` 同段 → 编译期结构禁止（AfterIgnore 面天然覆盖，`FluentMappingConfig.cs:274-281`）。**两层豁免结构写进文档**：Default × 全局忽略清单可被 `overrideIgnore` 豁免、Default × 属性级 `[MapIgnore]` 恒否决（`PropertyIgnoreChecker.cs:66-70` 判定序）。

### 备选方向及否决理由

| 备选 | 否决理由 |
|---|---|
| 保守路线（Default 也加入降级判定，与 Convert 同口径） | A-3 用户裁「积极」。保守路线下 Default 相对 Convert 的唯一硬价值（R3 避免降级）归零，立项理由塌一半；且对级降级代价（整个 DTO + 多一次查询）照付 |
| 第三条（Default 命中投影即报诊断拒绝） | 违背「一套配置处处生效」取舍（`orm-degradation.md:148`「报错当前未采用」）；最激进 |
| 候选 A（先 Default 回退再 Convert 变换） | 需推翻「`[Convert]` 优先于所有其他转换路径」成文铁律（`CodeGenerator.Mapping.cs:1639-1641`），且与「Convert+Mask 先转换再脱敏」（`:1650`）方向相反 |
| 候选 C（同字段有 Convert 则 Default 不参与） | 用户裁候选 B；C 会误杀「Convert 纯变换 + Default 兜底 null」的合法组合（B 下 Default 对 Convert 输出兜底有明确职责） |
| 共存禁止（编译期 Error + 豁免）/ 共存报 Warning | A-5 用户裁①「定次序 + 文档约定」。禁止误杀合法组合；Warning 在合法组合上误报噪音，用户习惯性忽略后真信号也失效 |
| 特性侧字符串形态（`[MapDefault("2020-01-01")]` 生成期解析） | A-1 用户裁「类型域分档」；字符串形态引入「字符串→类型」解析层与失败诊断，复杂度不值 |
| 只做 Fluent 不做特性 | 与双通道同步裁决冲突（A-4 / 可行性 §4 表第 1 项）；`Default` 用特性表达得出来（默认值本就是编译期常量），没有理由只做 Fluent |
| 扩展 `From(src, defaultValue)` | 登记簿已排除：与 `From(src, bool overrideIgnore)` 重载冲突，且 `From` 职责是「声明来源」 |
| 空串回退形态 A（维持 null-only，空串走 Convert） | 用户讨论后否决：空串回退+投影不降级的场景无路可走，痛点保留 |
| 空串回退形态 C（string 目标直接纳入，无开关） | 隐性行为变更：用户不知道 string 上 Default 会多挡空串；类型行为不对称、语义最糊 |
| 空串回退形态 D（新终端 `.DefaultOrEmpty()`） | 终端数量+1，API 面扩张；显式参数已足够表达 |
| FromJson/MapTree 互斥报诊断（汇总 ③A-1 选项 A） | 用户否决其依据：「FromJson 恒降级 → Default 价值兑现不了」是拿降级当依据，而降级由声明组合决定、与 Default 无关；改按语义重答（FromJson 叠加合法 / MapTree 天然写不出） |
| 深拷贝纳入 Default | 破坏拷贝语义（克隆体 ≠ 原件）；用户裁不纳入 |
| `HasDefault` 加位但不定消费面（留给落卡） | 复核 F-02：执行者最省路径 = 加字段、消费点不动 → 恒 false 死配置位，且 `RuntimeComposeMapping` 是 public sealed class，死字段进公开 API 基线永久维护；本稿已定死消费面（§3 第 6 条） |
| Default×Ignore 按「矛盾 Error 阻断」（原复核修法，NCMAP022 口径） | 用户裁决：MapIgnore 最高优先级，Default 不执行——组合有明确解析（否决），Error 阻断过度；改「Ignore 生效 + Info 提示」（不阻断、不静默） |

### 主要风险与应对

| # | 风险 | 应对 |
|---|---|---|
| 1 | `MapDefault` 漏进 NCMAP019 家族清单 → 无锚特性编译期不拦截、标注静默无效（重演 REQ-20261207-10） | 开卡必改清单（当前 12 项）+ `attributenames.cs` 常量；AC-10 负向用例验证拦截 |
| 2 | 运行时三件套注册问题：漏注册 → 静默跳过赋值（`AssignmentStrategyResolver.cs:49-50`）；**插错位置**（枚举不追加末尾）→ 14 槽全表错配、不抛异常不报警（`assignmentplan.cs:86`） | AC-7 断言「赋值发生」而非「没报错」；§3 第 5 条写死「追加于末尾」 |
| 3 | 「发射内核 1 套共用」名不副实（kb #1250 挂账先例：声称共用、实际两份并存） | AC-4 快照层单点断言 + 变异验证（删发射函数一个分支 → 两通道测试同时红），不得只写注释声明 |
| 4 | FreeSql IIF 缺口：剥除器判据②只认 null 常量，Default 非 null 回退不被覆盖 → 「只在某个 provider 上炸的 IIF」 | AC-6 探针前置（前置卡交付、产物入库），**null-only 与 OR 空串两种形态都测**；探针失败 → 升级用户重裁路线，不静默降级 |
| 5 | init-only 目标回退值被静默丢弃（REQ-20261208-04 刚修过 Convert 同坑） | AC-11 回归用例 |
| 6 | required 成员可达集（kb #1213：required DTO 生成不可编译代码 CS9035） | AC-11 含 required + init-only 组合用例 |
| 7 | 源非可空 → Default 恒不触发的静默 no-op | Info 级死配置诊断（AC-10）+ 文档明示 |
| 8 | 空串误判（用户以为默认就挡空串） | 默认 null-only；`emptyAsNull` 显式开启；文档+诊断明示（AC-1 负向条） |
| 9 | `emptyAsNull=true` 用于非 string 目标（如 `int?`）的误用 | 编译期/运行期诊断拒绝（AC-10 诊断族之一）；文档明示仅 string |
| 10 | Fluent 对里属性级 `[MapDefault]` 不生效（Fluent 通道下属性级 `[Convert]` 静默无效先例 REQ-20261207-10） | 继承同一行为：要么静默无效要么报错，写进诊断/文档，不得假装生效 |
| 11 | **漏机械面登记 → 交付撞红在方案书未指路径**（§3 第 14 条十落点） | 十落点全部入范围清单与受影响文件清单；AC-3/AC-10/AC-12 各含对应门禁 passed 判据 |
| 12 | 快照字段漏 `Equals`/`GetHashCode` → 增量缓存把默认值不同的快照判等 → 生成期陈旧复用（**静默正确性缺陷，测试红兜不住**） | §3 第 4 条六步 SOP 全列；AC-12 回归闸覆盖 |
| 13 | MapIgnore 否决 Default 后用户无感知（标了 Default 却不生效） | §4 点 4 定死「Ignore 生效、Default 不消费 + Info 提示」；overrideIgnore 不免除否决（NCMAP022 口径） |
| 14 | Default × MapWhen 层次次序未定 → 谓词观察值分叉 | §4 点 4 写死「Default 在守卫内、守卫看转换前源值」；AC-9 含用例 |
| 15 | 职责蚕食（用户用 Default 硬套复杂场景） | 文档/诊断明示 Default 只吃 null→常量（+显式空串），复杂场景走 Convert（§3 不做清单） |
| 16 | Compose 场景 Default 静默忽略（投影工厂 Compose 对内翻译位未核实） | §3 第 6 条定死「Compose 下带 Default 的属性走降级（二步映射、内存阶段生效）」——保证 Default 必生效 |

## 5. 验收标准

### 测试范围（哪些测、哪些不测）

- **必测三类**：成功路径（AC-1/2/3/5/7，含 `emptyAsNull` 形态）；校验拒绝（AC-1/AC-2 类型域负向、AC-8 反向、AC-10 诊断族含 emptyAsNull 非 string 与特性侧归一失败）；失败恢复/降级边界（AC-6 探针失败升级路径）。
- **链式测试**：① Fluent 配置 → 源生成 → `AsDto` 投影 → 抓 SQL 断言 CASE WHEN（两种形态）且不降级（AC-5 端到端）；② 同一映射 Fluent 通道 vs 特性通道 → 物化产物等价（AC-3/AC-4）。
- **显式不测**（有意识取舍）：并发映射（无状态，不引入共享可变状态）；AOT 运行时路径（既有 `[RequiresDynamicCode]` 限制，与 Convert 同口径）；性能基准（**本场景无历史基线**——仓库实有 45 类正式基线（`benchmarks/baselines/MANIFEST.md`）但均不覆盖 Default 新场景；投影收益以「不降级 + SQL 形态」为判据）。
- **断言要求**：全部断言业务结果（赋值值、SQL 文本、诊断码、降级位），不得只断言「没报错」。

### AC 清单

- **AC-1 Fluent 基础语义**：新增 `DefaultTerminalTests` 测试类（落 `test/NCMapper.SourceGen.Tests`）→ 跑 `dotnet test test/NCMapper.SourceGen.Tests --filter "FullyQualifiedName~DefaultTerminalTests" --minimum-expected-tests 12` → **判据 = 退出码 0**（零匹配 = 8、低于下限 = 9、有失败 = 1，三者皆非 0；下限 N 随用例清单落卡写实并同步写进 `--minimum-expected-tests`；`dotnet test` 层参数透传落卡时实跑确认一次）。**正向**：源 null 落常量、源非 null 赋源值、目标 `int?` + `.Default(0)` 归一允许不报诊断；**负向**：默认（`emptyAsNull` 未开）源为空串 `""` 不回退（仍赋 `""`）；`emptyAsNull=true`（string 目标）空串回退到常量；`emptyAsNull=true` 用于非 string 目标报诊断。（「归一失败」负向用例在 Fluent 侧写不出——泛型签名编译器已挡，见 §4 点 1，该形态归 AC-2。）
- **AC-2 特性基础语义**：新增 `MapDefaultAttributeTests` 测试类（**两个工程各一份**），两条独立命令各带 `--minimum-expected-tests` 下限：`dotnet test test/NCMapper.SourceGen.Tests --filter "FullyQualifiedName~MapDefaultAttributeTests" --minimum-expected-tests {N1}`（断言编译产物）与 `dotnet test test/NCMapper.Tests --filter "FullyQualifiedName~MapDefaultAttributeTests" --minimum-expected-tests {N2}`（断言运行时行为）→ 各退出码 0；`[MapDefault(常量)]` 与 `[MapDefault(常量, EmptyAsNull = true)]` 与 Fluent 语义逐点一致；**负向**：`[MapDefault(1.5)]` 作用于 `decimal` 属性 → 断言编译通过（装箱类型 double）但**生成器报归一失败诊断**（特性侧唯一可达的归一失败形态）；decimal/Guid/DateTime 档其余形态特性侧不可表达（CS0182），无运行时用例——已由 §3 不做清单第 3 条排除、AC-3 允许差异栏登记。
- **AC-3 双通道等价门禁**：新登记 **A-27** 等价对 + 新增 `EquivalenceTests.Default.cs` fixture（四档 × 两形态，继承 `EquivalenceFixtureBase`，标 `[EqPair("A-27")]` + `[Trait("Capability","A-27")]`，登记 `EquivalenceRegistry`）→ 跑 `dotnet test test/NCMapper.SourceGen.Tests --filter-trait "EqPair=A-27"` → 退出码 0；并跑 `pwsh scripts/verify-equivalence-gate.ps1 -BaseRef {基线}` → exit 0；**登记面同步**：`EquivalenceRegistryIntegrityTests.cs:158-166` 四计数 25/24/1/0 → 26/25/1/0；`[Trait("Capability","A-27")]` 于 `test/NCMapper.Tests`(L3) 与 `test/NCMapper.IntegrationTests`(L4) 各 ≥1，A-27 组 `EndToEndAnchor`/`OrmAnchor` 两列各 ≥1 非空或 `N/A:<理由>`（§3 第 14 条 Check5）；**负向**：等价门禁对 decimal/Guid/DateTime 档**不声称**逐点等价，登记进允许差异栏（`dual-channel.md` 先例格式）。
- **AC-4 共用发射内核结构性断言**：① **快照层单点断言**——两通道产物在默认值字段与空串开关字段必须同值（并入 `SnapshotEquivalenceComparer` 比较段）；② **变异验证**——删发射函数一个分支，两通道测试必须同时红（`touch` 源文件或 `--no-incremental` 防缓存假结果）→ 跑断言 → passed；**负向**：断言在「两通道各发一份」的变异下必须失败。**已删除「反射/调用图检查」表述**（反射取不到调用关系，手段不存在）。
- **AC-5 投影不降级（积极路线核心）**：带 Default 的 DTO 走 `AsDto`（EF Core + FreeSql 双 ORM 集成测试）→ **观测面写死**：直接断言 `EfCoreDegradationDetector.NeedsDegradation(sourceType, targetType, out _) == false` 与 `FreeSqlDegradationDetector.NeedsDegradation(...) == false`（门面在 `NCMapper.EFCore`/`NCMapper.FreeSql`，两程序集 `InternalsVisibleTo` 均含 `NCMapper.IntegrationTests`（各自 csproj:19）；先例 `CollectionDegradationFillTests.cs:179`；备用：查询次数计数 / `MapTracer` 降级日志）+ 抓 SQL（`ToQueryString`/`ToSql`）断言含 CASE WHEN（null-only 与 `emptyAsNull` 两种形态各一条用例）；**明禁**「SQL 里出现 CASE WHEN 就说明没降级」（降级路径第二段内存映射同样产 CASE WHEN）；**负向**：对照组（同字段 Convert）仍降级，两种行为差异被断言记录。
- **AC-6 FreeSql 探针前置**：探针测试（**前置卡交付、产物入库，不留 `temp/`**）证明 FreeSql 能翻两种形态（`CASE WHEN src IS NOT NULL THEN src ELSE 常量` 与 `CASE WHEN src IS NOT NULL AND src <> '' THEN src ELSE 常量`）→ 跑探针 → passed；**负向**：任一形态探针失败时本方案升级用户重裁路线，不得静默改走保守路线交付。
- **AC-7 运行时引擎生效**：反射映射路径（`MapperBase`）Default 生效 → 跑运行时单测 → 断言属性被赋默认值（三件套全注册 + `RuntimePropertyMapping` 承载）；**负向**：断言「赋值发生」而非「没报错」（防静默跳过）。
- **AC-8 反向正向专属**：反向映射不消费 Default → 跑反向单测 → 断言反向不写回默认值 + 报反向诊断码；**负向**：反向映射结果中目标默认值字段不被回填。
- **AC-9 组合面四条（两通道各一条用例）**：① Convert+Default 次序（候选 B：先变换、变换结果为 null 才回退）；② Default+Mask（断掩码作用于回退常量）；③ Default+Format（同②）；④ Default+MapWhen（条件假 → 属性不赋值；条件真且源 null → 落回退值）。共存不阻断编译；文档明示「Convert 输出可能为 null 时才值得叠 Default」约定。
- **AC-10 诊断族齐备**：源不可达 / **MapIgnore 否决 Default（Info，特性侧 `[MapIgnore]+[MapDefault]` 同标，提示文案「MapDefault 已标注，但 MapIgnore 优先级更高，Default 不执行」，overrideIgnore 不免除否决；断言行为与信号两面——Default 不生效（属性不被赋值）且 Info 码触发）** / 源非可空死配置（Info）/ 反向不消费 / `emptyAsNull` 非 string 目标 / **特性侧归一失败**（Fluent 侧为编译器保证、无对应码），各有诊断码与用例 → 跑诊断用例 → 全 passed；**复用既有码**：同维度重复 `.Default()` 走 `NCMAP_F70` 加分支（不加新码）；**两族登记面分列齐改**（数字族含两语 rules.md 表格行 + 索引句上界，过 `check-diagnostics-sync.sh`；F 族六处）；**负向**：无锚 `[MapDefault]` 被 NCMAP019 编译期拦截（家族清单已改的验证）。
- **AC-11 构造器实参 / init-only / required / 深拷贝四条**：① 构造器实参路径 Default 生效（null 落回退值）；② init-only 目标回退值正确发射；③ required + init-only 可达集含 Default；④ 深拷贝不消费 Default（断言克隆体 = 原件、null 保持 null）→ 跑回归用例（4 TFM）→ 全 passed。
- **AC-12 全量回归（两类集合，纳入形态写实）**：**测试执行集合**（`dotnet test`）：`SourceGen.Tests` + `Tests` + **`IntegrationTests`（必含，AC-5/6/11 载体）**（三工程四 TFM）；**门禁脚本集合**：`FluentNegativeCases` 走 `bash scripts/check-fluent-negative-cases.sh`（该工程编译必失败——非法写法本体，刻意不入 slnx，**不可入 `dotnet test`**）；`AotTests` 走构建门（`dotnet build` + IL 警告基线 + `AotReflectionGuard` 脚本，`IsTestProject=false` 无测试计数，`ci.yml:90` 口径）→ 相对基线无新增失败（基线失败项及登记编号在卡面注明，相对口径）+ symbol-refs / locales-drift / comment-noise 门禁 → 全 passed。
- **AC-13 文档与 samples（两条并列、不得互相顶替）**：① `docs/zh-CN/**` 与 `docs/en-US/**` 新增章节路径一一对应——**由评审人逐路径核对并写进交付证据（明写这是人工判定，本仓无机器门禁覆盖 docs 章节）**；② `pwsh scripts/check-locales-drift.ps1` exit 0——**管的是 `locales/**` 的 API 注释 key 差集，与 docs 章节无关**。另 samples 场景门禁 + `docs/zh-CN/reference/architecture-map.md` 清单登记（§3 第 14 条 API 参考落点）+ CHANGELOG `[Unreleased]`。

**用户确认**：AC-1~AC-13 原形态已获用户签字（2026-12-12）；本稿按三路评审汇总清单 + 单路复核发现（F-01~F-12 + 三道 API 覆盖门补核）修订判据形态，并并入用户追加裁决「Default×Ignore=MapIgnore 一票否决 + Info 提示」（2026-12-12），**修订后终稿待用户终签**。

## 6. 未决问题

- [ ] 诊断码具体编号（F72+ / NCMAP050+ 已预占，落卡时按两族登记面现状定）——影响 AC-10——决定人：实施卡作者。
- [ ] FreeSql 探针失败时的回退处置（回保守路线须用户重裁，不得静默）——影响 AC-6——决定人：用户。

（原未决 3「`--filter` 无匹配退出行为」已关闭：复核实测 MTP runner 层零匹配退出码 8、低于下限退出码 9，皆非 0，「零命中仍绿」风险不存在。）

（**指针，非本方案书未决项**：Ignore 否决优先级组件化后续批次——V-1/V-2 构参路径违反修复 + U-1/U-2 统一族诊断 + U-3/U-4 全局原则章——已登记中央库 #1377（挂账），Default 批次收口后另开小批次开卡，见 [审计报告](PD-20261212-01-ignore-priority-audit.md)。）

---

*本方案书依据 REQ-20261209-01 可行性分析 v3、用户 2026-12-09/12-12 裁决、PD-20261212-01 三路评审汇总与单路复核修订；实现方案由后续任务书（write-taskbook）承接，本方案书不设计实现代码细节。*