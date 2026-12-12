# NCMapper「Ignore 否决优先级」规则一致性审计报告

| 字段 | 内容 |
|---|---|
| **审计对象** | NCMapper 全组件「MapIgnore 否决优先级」规则一致性 |
| **规则定义** | 用户裁决 2026-12-12（方案书 PD-20261212-01 §4 点 4）：`MapIgnore` 是最高优先级否决声明——被忽略属性不得被任何其他声明路径赋值/填充（Default、Convert、Mask、Format 等都不行）；值类声明只在「属性确实要被赋值」前提下才有意义。同族原则：MapWhen 条件假 → 不赋值 → 值类声明不生效 |
| **审计人** | review-2（kind=work 只读审计） |
| **日期** | 2026-12-12 |
| **方法** | 逐路径读源码（文件:行号 + 原文摘录）；三态判定 = 遵守 / 违反 / 未定义 |
| **总体结论** | **主流水线（源生成器赋值流、运行时 Plan 规则 1、反向、投影占位）全链遵守；发现 2 条违反项（MapCtorParam 显式绑定不查 Ignore、record 深拷贝构参路径不查 MapIgnore——后者为注释自认的既有口径）、4 条未定义项（特性侧 MapWhen×Ignore 静默不对齐、值类特性与 [MapIgnore] 同标零信号、全局清单豁免门对「属性级 Ignore」语义分层未成文、Ignore 优先级规则无全局文档承载）。** |

---

## 1. 逐路径审计（三态 + 证据）

### 1.1 Fluent 侧 `.Ignore()` / `.From(src, overrideIgnore)` / `.NoAutoInclude()` / 各终端交互

**判定：遵守（结构级 fail-fast，本仓库最强的 Ignore 优先级承载）。**

| 组合 | 优先级定义 | 证据 |
|---|---|---|
| `.Ignore()` 后链任何映射/变换 | **编译期结构禁止**（AfterIgnore 独唱终态，「不得跟任何映射/变换操作（编译期强制，Spike 反例 N3）」） | `src/NCMapper/FluentMappingConfig.cs:274-281`（「**独唱终态**：忽略即该字段段的结束声明——其后仅可链唯一例外 AfterIgnore…NoAutoInclude()，不得跟任何映射/变换操作（编译期强制，Spike 反例 N3）」）、`:747-752`、`:758-774`（AfterIgnore 类仅暴露 NoAutoInclude） |
| 同段 Ignore 与既有映射声明共存（跨段/旧面可达） | F59 真冲突①（Error）：「Ignore × 映射分支一切操作（结构规则——Ignore 独唱）」 | `src/NCMapper.SourceGen/FluentExtractor.cs:906-912`（trueConflict 清单①）、`DiagnosticDescriptors.Fluent.cs:739-747`（F59，Error） |
| `.Convert` × Ignore（组装层） | F23 矛盾门（Error）：Ignore 使属性不入候选，Convert 正向写永不执行——「丢弃 forwardDecl，Ignore 照常」 | `src/NCMapper.SourceGen/MappingSnapshotBuilder.cs:474-488`（「Ignore 使属性不入候选（无 pm 即无转换器附着），Convert 正向写永远不会执行——fail-fast」） |
| `.ConvertBack` × Ignore | F17 矛盾门（Error），同构 | `MappingSnapshotBuilder.cs:490-504` |
| `.MapWhen` × Ignore | F43 锚点落空（Error）：被 Ignore 排除的属性无 pm，「守卫无附着映射，声明永不生效，fail-fast」 | `MappingSnapshotBuilder.cs:649-673`（targetPm == null → MapWhenAnchorNotFoundRule，注释明写「被静态 Ignore 排除（Ignore 属性不入候选——无 pm）」）；`DiagnosticDescriptors.Fluent.cs:500-503` |
| `.Mask`/`.Format`/`.FromJson`/`.MapTree` × Ignore | F59 真冲突①覆盖（Ignore × 映射分支一切操作，含 Mask/Format/FromJson/MapTree 槽字段） | `FluentExtractor.cs:909-911`（existing.MaskType/FormatString/FromJsonDeclared/MapTreeDeclared 全在冲突清单） |
| `.From(src, overrideIgnore)` 豁免 | 豁免门只作用于**全局忽略清单**（fail-closed 的例外口），不作用于属性级 Ignore——属性级 [MapIgnore]/`.Ignore()` 恒生效不参与豁免 | `src/NCMapper/PropertyIgnoreChecker.cs:66-70`（「① 属性级 [MapIgnore] 命中 → 忽略（显式忽略恒生效，不参与 OverrideIgnore 豁免…）② globalIgnoreExempt=true … → 跳过全局判定 ③ 全局忽略清单命中 → 忽略」）；`MappingSnapshotBuilder.cs:526/555/562/582`（overrideIgnore 只置位 FluentOverrideIgnore → HasOverrideIgnore，消费面全在全局判定处） |
| `.NoAutoInclude()` | 与 Ignore 正交（导航收集跳过 ≠ 映射否决），AfterIgnore 上唯一例外挂点有明文 | `FluentMappingConfig.cs:765-774`；豁免面明文 `FluentExtractor.cs:975`（「豁免面：Ignore（忽略无须源）/ NoAutoInclude（导航收集跳过与源无关）」） |
| 方向性 `.Ignore(direction)` | 建 pm + FluentIgnoreDirection 值化，生成期按方向跳过赋值 | `MappingSnapshotBuilder.cs:533-549`（「null 或 Both(0) = 完全跳过…ToDto(1)/ToEntity(2) = 方向感知——建 pm + FluentIgnoreDirection 值化…正向 ShouldSkipForDirection / 反向 ShouldIgnoreInDirectionValue 自动消费」） |

### 1.2 特性侧 `[MapIgnore]` × `OverrideIgnore` / × 其他映射特性

**判定：遵守（行为面）；同标信号面有 1 条未定义（见 §2）。**

- **[MapIgnore] 不参与豁免（NCMAP022）**：`src/NCMapper.SourceGen/Models.cs:733-735`「属性级 [MapIgnore] 为显式忽略，不参与 OverrideIgnore 豁免（覆盖范围）；与带 OverrideIgnore=true 的显式特性同标即为矛盾配置——忽略生效（fail-closed 语义）」；采集点 `MappingExtractor.cs:146-166`；运行时判定序同源 `PropertyIgnoreChecker.cs:66-70`。
- **[MapIgnore(Both)] × 值类特性同标**：双向忽略在属性遍历门 `MappingExtractor.cs:168`（「[MapIgnore(Direction.Both)] 跳过」continue）先行，后续 [Convert]/[Mask]/[MapFormat]/[MapWhen] 采集（`MappingExtractor.Properties.cs:493-569`）根本不执行 → **Ignore 生效、值类声明不生效**，行为遵守规则；但同标无任何诊断（NCMAP022 只拦 OverrideIgnore 同标）。
- **[MapIgnore] 豁免 NCMAP001**：`MappingExtractor.Properties.cs:356-364`「含 [MapIgnore]（任意方向）的属性豁免 NCMAP001……源字段缺失正是该语义的预期」。
- **无源 [Convert] 镜像腿同判**：`MappingExtractor.cs:260-263`（TryFindSourceByReverseAttribute 先查双向 Ignore 再消费对侧特性）。
- **运行时锚门**：Fluent 对不消费属性级 [MapIgnore]、按快照明细执行（双引擎分叉收口）：`PropertyIgnoreChecker.cs:81-89`（「T5 锚门化：所在类型无锚时 [MapIgnore] 不消费……Fluent 对（仅注册表命中）不再消费属性级 [MapIgnore]，按快照明细执行」）；Fluent 对里 [MapIgnore] 生效承载面：`MappingSnapshotBuilder.cs:25`（「[MapIgnore] 已生效除外——[Mask]/[MapProperty]/[MapFormat]/[MapWhen] 不读取」）。

### 1.3 MapWhen × Ignore

**判定：Fluent 侧遵守（F43 fail-fast）；特性侧未定义（见 §2-U1）。**

- Fluent：`.Ignore()` + `.MapWhen` 同锚 → 属性无 pm → F43 Error（§1.1 表）。
- 特性方向性 `[MapIgnore(ToDto)]` + `[MapWhen]`：pm 保留（条件四字段注入 `MappingExtractor.Properties.cs:558-569`），正向 ShouldSkipForDirectionPair 跳过整条赋值（守卫与赋值同跳）`CodeGenerator.Mapping.cs:1485-1486`；反向派生 pm 剥离条件四字段（`ReversePlanner.cs:118-121`「条件守卫反向剥离……反向映射恒无条件赋值」）→ 反向无条件赋值。行为可推演、有代码承载，但**无文档明文**（`docs/zh-CN/how-to/declarative/advanced.md:37` 只写「守卫看到的是转换前的源字段值」）。

### 1.4 构造器实参路径（MapCtorParam / 构参绑定）

**判定：同名匹配路径遵守；显式绑定路径违反（见 §3-V1）；required 占位口径遵守。**

- 同名匹配：`CodeGenerator.Mapping.cs:581-582`「[MapIgnore] 方向控制 — 忽略的属性不匹配构造器参数，走默认值路径」（`ShouldSkipForDirectionPair` 命中即 break → default 回落 :630-637）。
- required 占位承载：`CodeGenerator.Mapping.cs:770-773`「方向跳过 pm 不排除（required 占位承载"不拷贝"语义，与 W-2 深拷贝侧对齐）」；`:1056-1060`（CollectCoveredTargetNames 注释同口径）；占位成为终值可观测（NCMAP048，`:1031-1043`）。
- 源可达集排除方向跳过 pm：`:802-806`（BuildRequiredMembersWithDeepCopyFallback：「可达集 = 存在同名 pm ∧ pm 有源属性 ∧ 未被方向跳过……方向跳过 pm 被可达集排除 → 占位」）。

### 1.5 init-only 路径

**判定：遵守（全路径一致）。**

- `CodeGenerator.Mapping.cs:1024-1028`：「[MapIgnore] 目标属性：不拷贝 —— required 义务仍须满足（CS9035），以占位值承载"不拷贝"语义（与深拷贝侧 W-2 同口径：**MapIgnore 优先于 init-only 的 src 直取**）。注意：此处必须**产出占位成员**而不是 continue 跳过——continue 会让 covered 已含该名……结果该成员完全不进初始化器 → 编译器报 CS9035，把"不拷贝"变成"编译不过"」。
- 方向跳过同样先判：`:1029-1045`（占位 + NCMAP048）。
- 深拷贝侧镜像：`CodeGenerator.DeepCopy.cs:383-385`「[MapIgnore]（优先级最高，须先判）：不拷贝……与构造器路径 :284-290 先判 MapIgnore 不一致（注：指防这种不一致）」；`:402-406`（required 分支先判 MapIgnore 再判写入性）。

### 1.6 深拷贝路径

**判定：构参外/无参路径遵守；record 构参路径违反（见 §3-V2，注释自认的既有口径）。**

- 构参外补填：`CodeGenerator.DeepCopy.cs:332-334`「跳过 [MapIgnore]」；逐属性赋值：`:451-453`「跳过 [MapIgnore]」。
- required 初始化器：`:284-290`「[MapIgnore]：不拷贝（既有补填口径跳过，占位永不覆盖 → 深拷贝保持默认值，承载"不拷贝"语义）；但 required 契约仍须初始化器占位满足」。
- **构参路径自认不查**：`:278-282`「构参覆盖：复用构参表达式同值重写……**构参拷贝既有实现不查 MapIgnore，此处同口径**」+ record 构参本体 `:229-248`（按名匹配后直接发 `src.{Name}` / DeepCopy 三元，无 MapIgnore 判定）。

### 1.7 Compose 跨表路径

**判定：遵守（经物化期承接，运行时 cm 无 Ignore 字段为正确形态）。**

- 特性侧跨表：`[MapIgnore(Both)]` 在属性遍历门 continue（`MappingExtractor.cs:168`）→ ProcessComposeMapping 不执行；`[MapIgnore(ToDto)]` → 生成期 ShouldSkipForDirectionPair 跳过（Compose 对发射走同一 GeneratePropertyAssignments 赋值流）。
- Fluent 侧 Block-Ignore：物化期「Block-Ignore 声明在物化期『全 Ignore 组不产 cm → 不入候选集』」`src/NCMapper/Runtime/RuntimeComposeMapping.cs:57-60`；采集门 `MappingSnapshotBuilder.cs:307/353/356`（BlockKind != Ignore 才组 cm）。
- 运行时 Compose 循环（`DegradationDetectorBase.cs:173-181`）不查 Ignore——正确：cm 集合里已无被忽略属性（空组=忽略信号防御分支 `RuntimeComposeMapping.cs:59-60`）。
- 投影 Compose 对：快照腿 slot 差集重建（「可写目标属性不在 AllTargetSlots = Ignore(Both)（发射零痕迹）或矛盾门/Compose 空组剔除 → 绑定跳过」`ProjectionExpressionFactory.cs:384-392`）。

### 1.8 反向映射

**判定：遵守。**

- 方向跳过：`ReversePlanner.cs:252-253` / `:351-352`「[MapIgnore] 跳过 — 反向映射检查 DTO 属性（revSource）的 Direction，方向为 ToEntity」（ShouldIgnoreInDirectionValue(revSource, toDto: false)）。
- 全局 ToEntity 清单：`ReversePlanner.cs:619-662`（ApplyReverseGlobalIgnoreFilter，isToDto=false 双侧，OverrideIgnore 豁免与正向同构，命中 → NCMAP013 登记 + 移除；过滤后为空 → null）；文档口径 `docs/zh-CN/explanation/reverse-mapping-semantics.md:178-205`（§7.1 双引擎一致 + §7.3 方向组合表）。
- 条件守卫反向剥离（MapWhen 族原则的反向镜像）：`ReversePlanner.cs:118-121`。

### 1.9 运行时引擎（assignmentplanner / AssignmentStrategyResolver）

**判定：遵守（规则 1 是全决策链第一位）。**

- 规则 1 先于一切：`src/NCMapper/Shared/assignmentplanner.cs:115-134`「1. Ignore 判定（含 globalIgnoreExempt 双侧——以 Block 语义为基准）……ShouldIgnore(sourceItem) || ShouldIgnore(targetItem) → return AssignmentKind.Ignore」——ConvertBackUsing/ConvertUsing/Mask/Format 全部判定都在其后。
- 旧重载同口径：`:359-361`「1. MapIgnore/全局忽略 → Ignore（调用方已判定）if (globallyIgnored) return Ignore」。
- 主循环消费：`ExpressionBuilder.cs:328-333`（plan.Kind == Ignore → Trace + continue，不进策略分发）+ `MapperBase.cs:563-566`（case Ignore/Skip → return null，不构建绑定）。
- IgnoreStrategy 防御壳：`src/NCMapper/Strategies/IgnoreStrategy.cs:10-13`（「主循环对 plan.Kind==Ignore 提前 continue……本类仅防御 Plan 与分发器不一致的内部不变式违约，返回 null」）。
- 漏注册形态不适用于 Ignore：Ignore 槽已注册 `AssignmentStrategyResolver.cs:41`；且主循环提前 continue 不依赖槽位（防御壳双保险）。

### 1.10 NCMAP019 家族清单（无锚拦截）

**判定：遵守。**

- `[MapIgnore]` 在家族清单内：`src/NCMapper.SourceGen/MappingExtractor.cs:1811-1822`（12 项清单第 3 行 `|| fqn == AttributeNames.MapIgnore`）；全名常量 `attributenames.cs:20-22`。
- 降级承载登记：`DegradationDetectorBase.cs:87`（s_attributeFamilyGatedAttrs 含 typeof(MapIgnoreAttribute)）；机械面门禁 `ProjectionDowngradeCarryIntegrityTests.cs:36-49` 反射全实现特性 ↔ CapabilitySurfaceRegistry 逐行对应。
- **拟新增 `[MapDefault]` 不在清单内**（当前 12 项无 MapDefault）——方案书 PD:34/风险 1 已列为开卡必改项，与本审计结论互证。

## 2. 未定义项（组合可达但优先级无明文口径）

**U-1【特性侧 MapWhen × Ignore(Both) 静默不对齐】**
- 触发：`[MapIgnore]`（Both）与 `[MapWhen("pred")]` 同标。双向忽略在 `MappingExtractor.cs:168` continue，`[MapWhen]` 采集（`Properties.cs:558-569`）不执行 → 守卫声明静默无效、零诊断。
- 与 Fluent 侧不对齐：同组合 Fluent 报 F43 Error（fail-fast）。同一规则两个通道一报一静默。
- 建议：特性侧补 Info/Warning 级「值类声明被属性级 Ignore 否决」诊断（或与 §3-V2 修法合并为族诊断）。

**U-2【值类特性与 [MapIgnore] 同标零信号】**
- 触发：`[MapIgnore]` + `[Convert]`/`[Mask]`/`[MapFormat]`（非 OverrideIgnore 形态）同标。行为遵守规则（Ignore 生效、值类不生效），但死声明无信号——用户看不出 Convert 为什么不跑。
- 对照：方案书 PD:43/PD:75 已裁「Default × Ignore 真冲突报诊断」——拟新增终端有信号，既有终端没有，族内不一致。
- 建议：与 U-1 同族诊断（「X 声明与 [MapIgnore] 同标，不生效」），或文档明示静默为有意设计。

**U-3【MapWhen × 方向性 Ignore 的组合语义无文档】**
- 触发：`[MapIgnore(ToDto)]` + `[MapWhen]`：正向整条跳过（守卫同跳）、反向无条件赋值（条件剥离）。行为由代码承载（§1.3）但无任何文档条目；`advanced.md:37` 只写「守卫看到转换前源值」。
- 建议：advanced.md 或 reverse-mapping-semantics.md 补一行组合表（镜像 §7.3 方向组合表格式）。

**U-4【豁免门语义分层（全局清单豁免 / 属性级 Ignore 恒否决）未成文为全局原则】**
- 现状：两层语义只散落在 `PropertyIgnoreChecker.cs:66-70` 判定序注释、`Models.cs:733-735`（NCMAP022）、`MappingSnapshotBuilder.cs:526` 等实现注释里；`docs/zh-CN/explanation/` 无 Ignore 优先级专章（grep explanation 目录无「MapIgnore 是最高优先级」类全局表述；`mapping-config-ownership.md`/`direction-semantics.md` 只覆盖各自切面）。
- 建议：见 §5 组件化。

## 3. 违反项（被 Ignore 的属性仍被赋值/填充的路径）

**V-1【MapCtorParam 显式绑定路径不查 Ignore/方向跳过】**
- **触发条件**：Fluent 对级 `.MapCtorParam("X", s => s.Y)` + 目标属性 X 带 `.Ignore()` 或特性 `[MapIgnore]`（或方向性忽略命中当前方向）。绑定优先于同名匹配（`CodeGenerator.Mapping.cs:567-573`「显式绑定优先——绑定表命中替代同名比对」），`TryBuildBoundConstructorArg`（`CodeGenerator.cs:849-905`）全程无 MapIgnore/ShouldSkipForDirection 判定——boundPm 仅用于 Convert/When 修饰继承（`:860-862` 注释「同名 pm（修饰继承载体）」）。同名匹配路径的 Ignore 守卫（`Mapping.cs:581-582`）被绑定短路。
- **后果**：被忽略属性经构造器实参收到真实源值（`dst = new T(X: src.Y)`）——「不拷贝」意图被填充路径击穿；Fluent `.Ignore()` 独唱终态只约束**属性声明段内**（AfterIgnore 类型面），对级 `.MapCtorParam` 与 MemberHead `.Ignore()` 分属两个声明面，F59 冲突清单够不到。
- **判态依据**：任务规则定义「被忽略的属性不得被任何其他声明路径赋值/填充」——构参绑定是赋值路径。若裁决「显式构参意图优先于属性 Ignore」属有意设计，则至少须成文（当前零明文，归 U 类）；按当前规则字面判违反。
- **修法建议**：`TryBuildBoundConstructorArg` 在 boundSrc 解析后加同名 pm 方向跳过判定（复用 `ShouldSkipForDirectionPair(boundPm, isToDto)`）+ 属性面 `[MapIgnore]`/`.Ignore()` 判定（pm.Target.HasMapIgnore 或 FluentIgnoreDirection 命中当前方向）→ 命中则落 `default(paramType)` 并报诊断（Error 或 Warning，口径与 F23「Ignore 照常」一致——Ignore 赢，绑定声明给信号）。或最小改动版：仅在 F59/F23 族加「MapCtorParam 绑定形参 ↔ Ignore 声明同锚」矛盾诊断（Error），强制用户二选一，产物行为不变。

**V-2【record 深拷贝构参路径不查 MapIgnore（注释自认既有口径）】**
- **触发条件**：record 类型（无无参构造）深拷贝 + 属性名与构造形参名相同 + 该属性标 `[MapIgnore]`。构参本体 `CodeGenerator.DeepCopy.cs:229-248` 按名匹配后直接发 `src.{Name}`（简单类型）或 DeepCopy 三元（复杂类型），无 MapIgnore 判定；required 初始化器分支 `:278-282` 构参覆盖优先于 MapIgnore（ctorCoveredProps 先判），且注释自认「构参拷贝既有实现不查 MapIgnore，此处同口径」。
- **后果**：被忽略属性在深拷贝产物中收到真实拷贝值——与同文件 `:284-290`/`:402-406`/`:332-334`/`:451-453` 四处「MapIgnore：不拷贝」直接矛盾；同一类型两种深拷贝形态（有构参/无构参）结果分叉。
- **修法建议**：`GenerateDeepCopyRecordPath` 构参循环内加 `if (prop.HasMapIgnore) { args.Add(default(...)); continue; }`（镜像 `:284-290` 口径）；required 初始化器把 MapIgnore 判定提前到 ctorCoveredProps 之前（与 `:402-406` 无参路径「先判 MapIgnore 再判写入性」对齐）。注意连带：ctorArgExprByProp 复用表（`:282`）须同步排除，防占位覆盖语义被构参表达式复活。
- **备注**：此为「注释自认的既有口径」，修复属行为变更——应按 §12 纪律（正确性优先）开卡修复并配负向用例，不建议靠文档豁免维持现状。

## 4. 观察项（遵守侧值得记录的机制细节）

1. **投影路径的 Ignore 语义是「绑占位常量」而非「跳过」**：`ProjectionExpressionFactory.cs:578-589`「两条忽略判定均改走 AddIgnoredPlaceholderBinding：不再『跳过不绑定』，而是显式绑默认常量，否则 FreeSql 根层隐式补列会把该列重新查出来」；占位值 = 属性初值/类型默认（`:242-264`）。这不是从源填充，是「不拷贝」的 SQL 形态化——与规则不冲突，但拟新增 Default 时注意：Default 占位与 Ignore 占位在投影产物中都表现为常量列，SQL 形态断言（方案书 AC-5）须区分两族（Default 列 = CASE WHEN，Ignore 列 = 裸常量）。
2. **方向性 Ignore 的 pm 保留形态是规则的关键承载**：pm 不删、生成期按方向跳过（`MappingSnapshotBuilder.cs:533-548`），使「反向照常派生」「required 占位承载」等次级语义有挂载点——拟新增 Default 应复用同一形态（Default 声明附着 pm，赋值流在 ShouldSkipForDirectionPair 之后才消费 Default），而不是在 Default 采集点重复实现 Ignore 判定。
3. **全局忽略与属性级 Ignore 是两层**：全局清单命中可被 OverrideIgnore 豁免（`MappingSnapshotBuilder.cs:129/175` 等 `if (targetProp.HasOverrideIgnore) continue`），属性级恒否决（`PropertyIgnoreChecker.cs:90-99` 先判 ignoreAttr 再判豁免）。方案书 PD:33 的 `overrideIgnore` 参数只接入全局层——Default × 全局清单可豁免、Default × 属性级 [MapIgnore] 恒否决，这个两层结构应写进拟新增 Default 的文档。
4. NCMAP021 给了「显式标注命中全局忽略」双向处置指引（豁免或删冗余，`Models.cs:718-722`）——U-2 的族诊断可沿用该消息形态。

## 5. 规则组件化建议

**应写进仓库级文档，作为全局原则。** 理由：规则目前只存在于用户裁决与方案书，代码里的承载分散在 10+ 处判定点，且已有 2 条违反、4 条未定义——没有文档锚点，后续每个新终端（Default、未来的空串扩展等）都要重新问一遍「我该不该查 Ignore」。

建议落点与内容（`docs/zh-CN/explanation/ignore-priority.md` 新章 + en-US 镜像，或在 `mapping-config-ownership.md` 扩节）：

1. **总原则一句话**：`MapIgnore`（属性级）/`.Ignore()` 是最高优先级否决声明——被忽略属性在命中方向上不得被任何声明路径赋值/填充；值类声明（Convert/Mask/Format/FromJson/Default…）只在属性确实要被赋值的前提下才有意义。
2. **两层豁免结构**：全局忽略清单（可被 OverrideIgnore 豁免，NCMAP021 指引）⊂ 属性级 Ignore（恒否决，不参与豁免，同标 OverrideIgnore 即矛盾 NCMAP022）。
3. **判定序约定**（给实现者的硬规则）：属性遍历门（双向 Ignore → 属性不入候选，一切采集不执行）→ 方向跳过（pm 保留、赋值流/构参/深拷贝发射点在 ShouldSkipForDirection 判定之后才消费值类声明）→ required 占位例外（占位承载「不拷贝」，NCMAP048 可观测）。
4. **已知例外与未决**：V-1/V-2 两处构参路径违反（登记进中央库，写明触发条件与修复卡触发时机）；MapWhen 族原则（条件假 → 值类声明不生效）与 Ignore 同构，引用 advanced.md 三行表。
5. **拟新增 `[MapDefault]` 的显式遵守清单**（可直接抄进方案书/任务书验收）：
   - 采集位置在 MapIgnore 双向 continue 之后（pm 不建则 Default 自然不生效——复用 §4 观察 2 的 pm 附着形态）；
   - Default × Ignore 报矛盾诊断（方案书已裁），诊断消息形态对齐 NCMAP021/F23；
   - Default 发射点（语句流/构参/深拷贝/投影工厂）全部置于 ShouldSkipForDirectionPair 判定之后，禁止在发射内核内独立实现 Ignore 判定；
   - 进 NCMAP019 家族清单 + CapabilitySurfaceRegistry 登记行（与方案书 PD:34、R2 评审 F-02 一致）；
   - 负向验收：`[MapIgnore]` + `[MapDefault]` 同标 → Default 不生效且有信号；`.Ignore()` + `.Default()` 同段 → 编译期结构禁止（AfterIgnore 面天然覆盖）。

## 6. 取证说明

- 读源：`FluentMappingConfig.cs`、`AfterIgnore` 定义、`MapIgnoreAttribute.cs` 全文、`PropertyIgnoreChecker.cs:1-174`、`PropertyMatcher.cs:45-113`、`assignmentplanner.cs:105-273/355-370`、`AssignmentStrategyResolver.cs:30-63`、`IgnoreStrategy.cs` 全文、`ExpressionBuilder.cs:318-357`、`MapperBase.cs:540-589/790-939`、`CodeGenerator.Mapping.cs:561-640/745-824/920-1090/1440-1489`、`CodeGenerator.cs:830-914`、`CodeGenerator.DeepCopy.cs:180-465`、`ReversePlanner.cs:40-85/100-200/240-300/340-435/608-692`、`MappingExtractor.cs:100-180/240-350/1310-1340/1760-1829`、`MappingExtractor.Properties.cs:40-100/320-580`、`MappingSnapshotBuilder.cs:10-50/460-560/640-740/1280-1325`、`MappingSnapshotBuilder.When.cs` 全文、`MappingExtractor.SnapshotConfig.cs:100-300`、`RuntimeComposeMapping.cs` 全文、`RuntimePropertyMapping.cs` 全文、`ProjectionExpressionFactory.cs:240-284/380-419/570-614`、`DegradationDetectorBase.cs:80-183`、`FluentExtractor.cs:378-407/479-499/845-998`、`Models.cs:675-745`、`attributenames.cs`、文档 `reverse-mapping-semantics.md:160-230`、`advanced.md:22-41`。
- 假零自检：「explanation 目录无 Ignore 优先级全局表述」经 grep `docs/zh-CN/explanation`（MapIgnore 相关命中仅 dual-channel/orm 侧散点，无优先级原则章）后下结论；V-2 的「构参不查」以注释原文为准（非推断）。
- 本报告为只读审计产物，未修改任何代码与方案书。
