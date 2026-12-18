# Changelog

All notable changes to NCMapper will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

## [1.0.0-preview5] - 2026-12-18

### 新增

- **Default 终端（回退常量）双通道：Fluent `.Default(...)` + 特性 `[MapDefault(...)]`**（`REQ-20261209-01` / `PD-20261212-01`）：源属性值为 `null` 时把目标属性写成编译期常量，源值非 `null` 时照常赋源值（含类型转换）。两通道填同一组快照字段（`HasDefault` / `DefaultValue` / `EmptyAsNull`），共用同一发射内核，生成代码零差异（等价对 A-27，fixture `EquivalenceTests.Default.cs`）。
  - **Fluent 形态**：`MemberConfig<TSource,TTarget,TProp>.Default(TProp defaultValue, bool emptyAsNull = false, bool overrideIgnore = false)`，挂在 `Member` / `MemberConfig` 配置段（`.Member(d => d.X).Default(18)`）。
  - **特性形态**：`[MapDefault(object defaultValue)]`，命名属性 `EmptyAsNull`（默认 `false`），实现 `IProjectionPolicy` 且 `RequiresDowngrade => false`。
  - **空串口径**：空串**不**算 null（空串是合法值，默认不回退）；需要「空串也回退」须显式开 `EmptyAsNull`，且仅 `string` 目标可用（其他类型报 NCMAP055）。
  - **组合次序**：先变换（`Convert` / `Format` / `Mask` / `FromJson`）、结果为 null 才回退；`.MapWhen` 守卫在外层——条件假时整个属性不赋值（Default 亦不生效）。
  - **Ignore 优先级**：`[MapIgnore]` 最高，同标 `[MapIgnore] + [MapDefault]` 时 Default 不执行（属性完全不被赋值）并报 NCMAP051 Info；`OverrideIgnore` 不免除该否决（但可豁免全局忽略清单）。
  - **方向**：仅正向（Entity→DTO）消费。反向映射按常规类型转换写回、不回填默认值（回填会让「显式清空为 null」不可能），报 NCMAP054 Warning。深拷贝（`Mapper.DeepCopy`）拷贝原样、不消费 Default。
  - **投影路径（积极路线）**：无锚映射对的主 AsDto 路径把 Default 翻译为 SQL `CASE WHEN src IS NOT NULL THEN src ELSE 常量 END`（`emptyAsNull` 形态为 `... IS NOT NULL AND src <> '' ...`），**不**触发整个 DTO 降级为二步映射；Compose 块内的 Default 走降级二步映射、内存阶段生效。
  - **类型档（允许差异面）**：基元 / `string` / 枚举 / `null` 四档两通道均可表达；`decimal` / `Guid` / `DateTime` 在特性侧无编译期常量形态（C# 语言限制，`[MapDefault(1.5)]` 装箱为 `double`，对 `decimal` 归一失败），只能用 Fluent `.Default(...)`——这三档不列入等价对 A-27，特性侧误用报 NCMAP050 Error。
  - **新增诊断码 6 枚（数字族 NCMAP050~055）**：NCMAP050 特性侧常量归一失败（Error）/ NCMAP051 `[MapIgnore]` 否决 `[MapDefault]`（Info）/ NCMAP052 Default 源属性不可达（Error）/ NCMAP053 源为非可空值类型＝死配置（Info）/ NCMAP054 反向不消费 Default（Warning）/ NCMAP055 `EmptyAsNull` 要求 `string` 目标（Error）。同维度重复 `.Default()` 复用既有 `NCMAP_F70`（不加新码）。
- **集合构造实参拦截诊断 NCMAP049（Error）**：构造器实参为「集合→集合」对、但元素对既非 enum-path 亦非双值类型对时，不再发射 `ConvertValue<List,List>` 直转，改为构建期拦截（本码阻断编译）＋生成代码抛 `MapConfigurationException`（带类型上下文，与运行时通道构建期失败对齐）。**存量影响**：此前静默发射直转的存量代码升级后可能新见 NCMAP049 编译错误——属「配置不可能成立」的显式化（与 NCMAP019/031/035/036/037 同族）；请按诊断指引为元素对声明 `[Convert]` 或对齐集合元素类型，或经 `<NoWarn>` 单独抑制并附注释说明。

### 变更

- **JSON 反序列化/序列化失败消息携带底层原因 + 枚举配置提示**（`FromJson` / `IsFromJson` 路径）：旧行为 = `MapException` 消息为泛化描述（"JSON 格式非法、嵌套过深或包含不受支持的类型"），真实失败原因仅存于 `InnerException`（仅记录 `ex.Message` 时不可见），且目标类型名以 CLR 显示名呈现（`List\`1`）；新行为 = 消息随文附带底层异常消息（`底层原因：...`），类型名改为友好显示名（`List<Status>`），目标类型图含枚举时追加 `JsonStringEnumConverter` 配置提示——System.Text.Json 默认仅以数字形式反序列化枚举，JSON 中的枚举成员名字符串（如 `["Active"]`）需注册该转换器（替换 `JsonSerializerBase.Current` 即可，完整配置示例见 [declarative basics §2.3「枚举与 JSON 字符串」](docs/zh-CN/how-to/declarative/basics.md)）。API 面：`ErrorMessages.JsonDeserializeFailed` / `JsonSerializeFailed` 新增可选参数 `innerMessage`，新增 `ErrorMessages.JsonDeserializeEnumHint()`；异常类型与 `InnerException` 契约不变（D7 口径）。序列化方向默认输出维持数字形式不变（未注册转换器时）。

- **[行为变更] 特性通道 [Convert] 采集单点收敛（O1 敞口对齐内核窄门）**：X1-1b 内联采集块（宽门 `ConverterDeclaringType==null`）归并至共享内核 `TryCollectPropertyConverter`，特性通道与 Fluent 内核单点同口径；直接分支补 `sourceSideProp` 实参、扁平化两调用点改走内核，O1 敞口对齐内核窄门「锚点无 [Convert] 才读源侧」。等价语义不变（A-26 等价对 DirectMatch/FlattenLeaf/DualAnnotation/AnchorResolveFailure 锁定，Equivalence 792/792 绿）。

- **[行为变更] 白名单对（`[MapNoAutoMatch]`）ORM 投影不再强制降级——走投影 + 兜底腿白名单门**（`REQ-20261211-09` / `REQ-20261212-01`）：旧行为 = 白名单对在 EF Core / FreeSql 投影路径一律强制降级为「先投影实体、再内存映射」（协议位腿类级扫描），列裁剪优化失效。新行为 = 统一规则「明细可达 → 投影（白名单由收窄承载）；明细不可达 → 降级」，快照注册对与反射形态对（`[MapFrom]` 特性锚、无快照注册）均走 SQL 投影；投影兜底腿（顶层与嵌套）新增 NoAutoMatch 门——命中白名单且目标属性无显式声明（`[MapProperty]`）时，未声明同名列不进 SELECT（占位常量绑定，与快照腿 slot 差集重建同形态），未声明列不被读出回填，白名单语义由门承载。协议位 `RequiresDowngrade` 公共 API 面不变（仍为 `true`），类级扫描臂不再消费。**存量影响**：白名单对的 SQL 列集变化（仅声明列被 SELECT）、查询性能正向；映射结果正确性不变（未声明列仍不回填）。

### 缺陷修复

- **[行为变更] MapIgnore 否决优先级在构参路径的两处违反已修复**（`#1377` / `TB-20261213-01`）：`[MapIgnore]` / `.Ignore()` 是最高优先级否决，但此前两条路径绕过它——① **构造器形参绑定**：`.MapCtorParam` 显式绑定的属性被忽略声明命中时仍取源值写入（否决失效）；② **record 深拷贝**：有构参形态的深拷贝循环不查 `MapIgnore`，被忽略属性被真实拷贝值填充，与无构参形态行为不一致。两处现均落默认值，且两形态结果一致。
  - **新增诊断码 2 枚（数字族 NCMAP056 / NCMAP057）**：**NCMAP056**（Warning）= 构参绑定被 `[MapIgnore]` 否决（形参落默认值而非源值，含 record 深拷贝构参路径）；**NCMAP057**（Info）= 值类声明（`[Convert]` / `[Mask]` / `[MapFormat]` / `[MapWhen]` / `[ConvertBack]`）与 `[MapIgnore]` 同标被否决——方向性命中即报、不命中不报，让「标注了却不生效」的死声明可见。
  - **`AllTargetSlots` 零痕迹口径不变**：双向忽略属性仍不进入目标属性候选集与运行时信号槽（差集重建不受影响），否决判定改用新增快照字段承载，不改变既有运行时语义。
  - **文档**：新增 [Ignore 否决优先级](docs/zh-CN/explanation/ignore-priority.md)（[EN](docs/en-US/explanation/ignore-priority.md)）说明判定序与两层豁免结构；[反向映射语义 §7.3](docs/zh-CN/explanation/reverse-mapping-semantics.md) 方向组合表增 `[MapIgnore(ToDto)] + [MapWhen]` 行。

- **值类型元素集合 → 类包装目标映射构建期崩溃**（`REQ-20261210-01`）：`List<int>` → `List<包装类>` 族映射在运行时路径构建列表/数组映射委托时抛 `ArgumentException`——循环体 null 元素检查对非可空值类型源发射 `Constant(null, typeof(TSource))`，表达式构建期即非法。现非可空值类型源（元素不可能为 null）直接发射映射体、不再带 null 检查分支；引用类型与 `Nullable<T>` 源行为不变（null 元素保留占位、索引一致）。元素语义 = 既有按名匹配（值类型源无属性可配 → 目标属性落默认值；包装语义需显式声明）。锁定用例：`RuntimeCollectionDefectsTests` 用例 10c 翻转为成功断言。

## [1.0.0-preview4] - 2026-12-08

### 新增

- **跨 ORM 体检统一入口**：`Mapper.Validate()` 现在一次调用即覆盖所有已安装 ORM 的降级判定。`MapValidationResult` 新增 `OrmVerdicts`（各 ORM 的 `OrmDowngradeVerdict` 结论）与 `Notices`（报告级提示）。扩展包在自身静态构造里向核心库登记判定函数（核心库不引用扩展包），探测用程序集名 + `RuntimeHelpers.RunClassConstructor` 触碰静态构造；提示区分四种状态：未检测到扩展包 / 已加载但初始化失败 / 已加载但未登记判定函数 / AOT 下不做判定。Dapper 无表达式树投影能力，结论恒为需降级并在原因中说明。
- **集合属性漏配诊断 NCMAP010a/b/c**：DTO 集合属性「元素带 `[MapFrom]` + 属性名对不上同名源属性 + 无 `[MapProperty]`」时，按源侧导航的三种情况分别给诊断——010a（有可用导航，给出可照抄的 `[MapProperty]` 写法）、010b（导航已被其他属性占用，禁止给 `[MapProperty]` 建议，改建议拆查询）、010c（源无该类型导航，说明框架无法自动填充）。此前该形态静默 0 条、编译期零警告。

### 变更

- **[行为变更] Fluent 通道属性级 `[Convert]` 生效**（`REQ-20261207-10`）：旧行为 = 静默失效——Fluent 通道同名自动匹配 / 自动扁平化命中的目标属性上标注的 `[Convert]` 不被采集，转换声明被静默忽略、映射按默认类型转换路径走；新行为 = 生效——自动匹配构建（`BuildAutoMatch`）对直接匹配与扁平化两条产物路径采集目标属性级 `[Convert]`，与特性通道同口径（诊断 `NCMAP035/036/037` 一致）。边界：链式 `.Convert` 显式声明优先于属性级 `[Convert]`（显式声明属性不走自动匹配，二者不重叠）；`[ConvertBack]` 未新增采集（维持既有生效路径）；`[Mask]` / `[MapProperty]` 等其余属性级特性维持不生效（`[MapIgnore]` 已生效除外）。迁移说明见 [Fluent Convert——属性级 [Convert] 语义](docs/zh-CN/how-to/fluent/convert.md)。
- **[行为变更] 反向腿增量诊断由静默丢弃转为发射**（`REQ-20261207-12`）：旧行为 = 漏发——生成期以反向快照为键追加的增量诊断（`NCMAP048` / `F37` / `F54` / `NCMAP032` 等）因发射阶段只遍历正向映射而被静默丢弃；新行为 = 发射——统一转接机制（生成点登记反向键 + 消费点单点展开）使这些诊断随正向键一并发出；`NCMAP048` 旧单点重挂块删除，无双重发射。规划期反向诊断（`NCMAP009` 冲突等）本就按正向键入库，不受影响。存量工程影响面：升级后存量代码可能新见到 `NCMAP048` / `F37` / `F54` / `NCMAP032` 等反向腿诊断信号——它们本就存在于映射声明中，此前因静默丢弃而不可见，属可见性恢复而非新引入缺陷；请按诊断指引逐条处理，或经 `<NoWarn>` 单独抑制并附注释说明。
- **属性级 `[MapIgnore]` 不再触发 FreeSql 降级**：此前给 DTO 属性标 `[MapIgnore]` 会被误判为「命中全局忽略清单」，导致整个 DTO 放弃 SQL 投影、回落到查实体整行 + 内存映射——`PlatformPassword`、`IdentityCard` 这类敏感列全被 `SELECT` 进内存，字段越敏感代价越大。现属性级忽略由投影构建器剔除该属性的数据绑定，不触发降级。方向感知：`[MapIgnore(Direction.ToEntity)]` 在投影（ToDto）方向不生效时其属性仍在投影列内，命中全局清单时照旧降级。
- **全局忽略清单不再触发 FreeSql 降级（检查已退役）**：该检查原本存在的理由是「投影排除不了该列，只能降级绕过」。投影列裁剪能力就位后，命中清单的属性由投影构建器剔除数据绑定（SQL 中该列以常量占位，值为该属性在 DTO 构造完成后的初值），不再需要降级。豁免位 `OverrideIgnore=true` 经特性与 Fluent 两通道同语义生效，按（源类型, 目标类型, 属性名）映射对精确读取。
- **Fluent `overrideIgnore` 在降级判定中生效**：此前 Fluent 用户显式写的 `overrideIgnore: true` 在降级判定里完全失效（内存映射认它、降级判定不认，两边结论相反）。现新增带源类型的重载读取快照里物化的豁免位，按映射对精确匹配——并集口径会 fail-open 把未豁免源的敏感列放行进 SQL，故用精确对。
- **集合降级原因文案如实化**：原文案「FreeSql 不支持集合子查询投影，需降级为内存映射」只说了一半。现补齐三件事：降级后走「实体查询 + Include + 内存映射」；子表按 DTO 属性名与实体导航名匹配填充；异名集合属性需配 `[MapProperty]` 否则留空。名称不一致时会输出 Trace 诊断行。

### 缺陷修复

- **FreeSql 投影不裁剪 SELECT 列导致敏感列泄露**：FreeSql 的 `ToList(Expression)` 在根层按「目标 DTO 的属性集合」决定 SELECT 列，不按表达式里赋了哪些属性——DTO 上有该属性、表达式没赋值时自动补列。因此 `[MapIgnore]` 标注的列虽被投影表达式剔除，SQL 仍会查出并回填。修法为给被忽略属性绑一条占位常量（取该属性在 DTO 构造完成后的初值），堵死隐式补列。该缺陷此前被「误降级」掩盖（降级走内存映射会正确忽略该属性），属性级忽略不再误触发降级后才暴露。EFCore 走 LINQ Select 投影本就严格裁剪，不受影响（`ProjectionStrategy.BindIgnoredAsDefaultConstant` 开关控制，EFCore 侧为 false）。
- **两个属性映射同一源时生成 CS0128**：集合映射临时变量名原为 `_list_{目标属性名}`，反向映射时两个源属性映射到同一目标属性会在同一方法体内重复定义。现加源属性名后缀保证唯一。
- **`[MapIgnore]` 三方向契约与投影列锁定补测**：`Direction.Both` / `ToDto` / `ToEntity` 三态均不降级，`ToEntity` 标注的属性仍在投影列内；负向覆盖全局清单命中场景。
- **Fluent 投影明细腿敏感列泄露（占位绑定遗漏）**：全局忽略清单不再触发降级后，快照明细腿（Fluent 映射走投影的路径）命中忽略清单或属性级映射缺失时仍用「跳过不绑定」老写法——FreeSql 根层隐式补列会把被压掉的敏感列照样 SELECT 出来并回填进 DTO。现改绑占位常量（与兜底腿 / slot 差集同形态；EFCore 通道经 `BindIgnoredAsDefaultConstant=false` 开关不受影响）。新增「两源同 DTO、仅一源声明 overrideIgnore」SQL 级用例锁定精确对判别：豁免源 SQL 含列且结果有值，未豁免源 SQL 不含列且结果占位 null；变异验证（并集注入）确认用例能抓住精确对→并集回归。
- **投影豁免残余面敏感列泄露封堵**：单段/明细腿占位绑定修复后，三类残余面仍存在「忽略命中→跳过不绑定」形态，FreeSql 根层隐式补列会把被压掉的敏感列照样 SELECT 出来回填进 DTO，本批一并封死。①**点路径/扁平化叶节点**：`TryBuildDotPathExpression`/`TryBuildFlattenedExpression` 及顶层可达调用方（明细腿多段分支、`BuildSingleSourceProjection`、顶层兜底腿）忽略命中改绑占位常量——契约改造给四方法加 `out bool ignored` 出参、原签名薄转发、嵌套腿调用点零改动；②**八处 fail-closed 判定点并集口径→精确对**：旧 `HasOverrideIgnore(prop)` 并集语义在多源共用 DTO 场景会放行「未豁免源的 B 源同名敏感列」（fail-open），改精确对 `HasOverrideIgnore(prop, sourceType)` 按（源类型, 目标类型, 属性名）映射对精确读取豁免位，双侧豁免（⑧）按 `isToDto` 方向取侧；③**Compose 多表通道③副源腿/④主源腿/⑤兜底腿**：跳过不绑定分支改绑占位常量（补列实证触发；⑤兜底腿前置解析源类型 `fieldSourceType` 后再精确对判别）。EFCore 通道走 LINQ Select 投影本就严格裁剪，`BindIgnoredAsDefaultConstant=false` 开关保持跳过形态、改动前后零差异。嵌套/集合腿同形态分支（5 处）实证不触发补列（MemberInit 严格按表达式取列、SQL 只含嵌套层列），按裁决登记不修本批（`REQ-20261207-04` 已实证不触发·已收口）。
- **init-only 目标成员的转换器声明被静默无视（对象初始化器路径丢弃链式 `.Convert` / `[Convert]`）**（`REQ-20261208-04`）：旧行为 = 目标成员为 init-only（带不带 `required` 均命中）时，Fluent 链式 `.Convert` 与属性级 `[Convert]` 声明不被初始化器路径消费——表达式化决策链（`PlanInitOnlyExpr`）不查 `ConverterDeclaringType`：类型可原生映射的位（如枚举→string）发内建兜底表达式（枚举 switch / 源值直取），类型不可原生映射的位（如 `DateTime?→bool`）被类型不相容门跳过、required 位落 `default` 占位且因 init-only 无赋值流覆盖而成为终值；`Map_Cv_*` 辅助方法照常生成但 0 调用点。全程零编译错误、零警告、零运行时异常，业务拿到静默错误值（展示名出原始成员名而非业务文案、已作废记录显示「未作废」、null 样本出空串非 null）。新行为 = 表达式化决策层新增 `ConverterCall` 分支（镜像语句版 `GenerateSinglePropertyAssignment` 的「Convert 优先原则」——判定序首站，先于 Format/类型形态决策），且 `BuildInitOnlyInitializerMembers` 与 `BuildRequiredMembersWithDeepCopyFallback` 可达集两处类型门给转换器声明豁免——初始化器位发射 `Map_Cv_*` 调用（A 形态方法引用与 B 形态转录产物同模板），与非 init-only 路径 `dst.X = Map_Cv_X(src)` 对齐。边界：init-only 目标 `[Convert]`+`[Mask]` 共存维持 `NotExpressible` 降级（语句版先转换再脱敏、初始化器形态无脱敏字段承载点，不扩面——另行登记 `REQ-20261208-05`）；属性通道非 required init-only + `[Convert]` 同根因一并修复（此前仅 required 形态经 F4 占位链承载）。回归覆盖：`FluentConvertInitOnlyWiringTests`（4 例，含运行期业务值断言）+ `RequiredMemberGenerationTests` 场景 14；既有基线 8 项逐字节一致（基线固件无 init-only+转换器成员）。

## [1.0.0-preview.3] - 2026-12-04

### 新增

- **支持 .NET 11（`net11.0` 目标框架）**：核心库与全部扩展包新增 `net11.0` 目标框架（多目标顺序 `net8.0;net9.0;net10.0;net11.0`），SDK 由 `global.json` 锁定 11.0.100。

### 变更

- **依赖声明改为下限式，不再精确锁定版本（下游可用性问题修复）**：`NCMapper` 与 `NCMapper.EFCore` 包对 `Microsoft.Extensions.*` 与 `Microsoft.EntityFrameworkCore.*` 的依赖，原以精确版本 `[x.y.z]` 声明并原样写入 nuspec，强制下游只能使用该单一版本；同一大版本内的锁定会与下游自身的引用冲突——下游已直接引用更高补丁版时报 `NU1608` 警告，下游经传递依赖拿到更高版时报 `NU1107` 还原失败。现改为下限式裸版本，仅声明最低可用版本、不设上界，下限按目标框架对齐该框架的最低大版本：`net8.0 → 8.0.0`、`net9.0 → 9.0.0`、`net10.0 → 10.0.0`、`net11.0 → 11.0.0`（`net11.0` 的 `Configuration.Abstractions` / `DependencyInjection.Abstractions` 由该框架共享框架自带，NuGet 不再列入包依赖）。可复现性不受影响——仍由 `packages.lock.json` + `RestoreLockedMode` 保证，锁定模式还原通过。同时修正 `Directory.Packages.props` 中两处失实注释：①「裸版本号等于浮动范围、restore 取最新版」经实测为误（裸版本取满足条件的最低可用版本，真正浮动的是 `10.*` 星号写法）；②原称 `DI.Abstractions` 固定 `10.0.10` 是「CVE-2025-6965 覆盖口径」，经核 NVD 该 CVE 属 SQLite（`<3.50.2` 聚合项数越界导致内存破坏），与 `Microsoft.Extensions.*` 无关，归因不成立。
- **[行为变更] 浮点数 → 小整型的窄化映射结果在 .NET 11 下由「模截断」变为「饱和」**（`.NET 11` 行为变更，上游说明：[Floating-point to integer conversions now saturate](https://learn.microsoft.com/en-us/dotnet/core/compatibility/jit/11/fp-to-small-int)）。NCMapper 的可空条件转换路径（`double?/float?` → `sbyte/byte/short/ushort/char` 等小整型目标）经由 `Expression.Convert`（`src/NCMapper/Strategies/ConvertStrategy.cs` 的 `BuildNullableConditionalValue`）编译为非检查窄化指令，转换语义随目标运行时变化：`.NET 8/9/10` 越界值按模截断（例：`298.0 → byte` 得 `42`，`65578.0 → short` 得 `42`）；`.NET 11` 越界值饱和到目标类型边界（例：`298.0 → byte` 得 `255`，`65578.0 → short` 得 `32767`）。同一映射结果在不同目标框架下可能不同，依赖越界窄化具体值的用法请按目标框架核对。回归覆盖见 `test/NCMapper.Tests/ConvertSaturationTests.cs`。
- **`Convert.ChangeType` 行为零差异**：`double → byte` 越界经 `Convert.ChangeType` 在 `.NET 10` 与 `.NET 11` 下均抛 `OverflowException`（走 checked 语义），不受上条行为变更影响——差异仅存在于 `Expression.Convert` 编译出的非检查窄化路径（即 NCMapper 的可空条件转换）。

### 缺陷修复

- **递归深度守卫在长驻进程中失效（虚假「递归深度超过 64，可能存在循环引用」异常）**：`MapperBase` 的递归防护原用两个每线程静态计数器（入计数 / 出计数）表达「当前活跃递归深度 = 入计数 − 出计数」。两者只在深度超限时一并归零，正常路径上从不回落到起点——每完成一次映射，入计数与出计数各加一次、差值归零，但两个计数的**绝对值随累计调用量单调增长**。同一线程累计调用超过 2^31 次后入计数 `int` 回绕为负值，而出计数仍停在正值，「出计数不得超过入计数」的配对钳制从此恒不成立、出计数不再回减；差值于是每调用一次就 +1 累积，不再等于真实嵌套深度——数十次正常调用后差值即越过 `MaxRecursionDepth`，只有一两层的普通映射被判为循环引用并抛 `MapException`（抛后计数器归零，故表现为「跑到某个点突然开始抛」）。长驻线程（如基准跑批复用的工作线程）上即表现为跑批中段起误抛异常、性能数据点被静默吞掉。修法改为**单深度计数器**：进入映射调用 +1、退出 −1，回减写在既有的 `try/finally` 中（异常路径同样平衡），计数器因此恒等于当前活跃递归深度、不随累计调用量累积；超限时归零并抛 `MapException` 的自清洁语义不变。影响：长驻线程与长时间跑批不再误抛虚假的循环引用异常，`Mapper.MaxRecursionDepth`（默认 64、上限 4096）恢复为「只约束真实嵌套深度」。

## [1.0.0-preview.2] - 2026-11-30

### 架构

- **投影消费面快照化（架构演进，非行为变更）**：ORM 投影（`AsDto`）、降级检测与内存映射管道现统一消费同一份编译期发射的运行时快照——源生成器把 `[MapFrom]` / Fluent 声明发射为 `RuntimeSnapshotStore` 注册元数据（身份段 + 属性明细段 + `ComposeMappings` 跨表明细），投影主链与降级检测器经 `TryGetMappingDetail`（(源, 目标) 精确对）三态分流：①明细命中按快照构建（零反射、零特性读取）②off 态身份键维持 Fluent 通道强制降级（reason 文本逐字不变）③未注册对反射解析兜底（纯运行时模式行为不变）。投影表达式缓存按注册表 `ContentVersion` 版本化，声明变更加载后自动生效。架构口径："投影与映射消费同一快照"——见 [ORM Projection](docs/zh-CN/explanation/orm-projection-design.md#1101-快照消费架构快照优先反射兜底)

### 新增

- **Fluent 字段链式声明（新面）**：`.Member(d => …)` 三段式全量可用——来源段（`.From(…)`，可省略走同名默认）与变换段（`.Mask(…)` / `.Format(…)` / `.FromJson(…)` / `.MapTree(…)`）分槽叠加；同链多操作组合（如"自定义来源 + 脱敏 / 格式化"）编译期一体生成完整取值链，真冲突组合编译期报错（见下条变更）
- **对级新名 `NoAutoMatch()`**：对级"禁用自动匹配"写法，消除与字段级 `NoAutoInclude` 的同名异义；旧对级名 `NoAutoInclude()` 已随断代清扫退役（旧字段版 `.NoAutoInclude(dest)` 双签名族同批退役——字段级形态由 `.Member(d => d.X).NoAutoInclude()` 承载）
- **防呆诊断族 `NCMAP_F68`–`NCMAP_F71`**：裸 `Member` 提醒（F68）、省略来源且无同名可依（F69）、同维度重复声明（F70）、`MapWhen` 整源类型参不符（F71）
- **`[MapNoAutoMatch]` 类级特性（特性通道对级白名单开关）**：与 Fluent 侧 `cfg.For<S,T>().NoAutoMatch()` 语义逐项对等（双通道填同一承载位）。标注在 DTO 类上：该 (S,T) 对不再做同名自动匹配与自动扁平化，**只映射显式声明的属性**（特性侧 = 同身 `[MapProperty]`；Fluent 侧 = `.Member(d => d.X)` 点名），未声明的目标属性归 `default`；反向映射只翻转正向显式声明。沿继承链生效（派生 DTO 自动继承基类白名单）
- **公共 API：`RuntimeSnapshotStore.IsNoAutoMatch(Type, Type)`**：方向无关的白名单查询门面（先查注册表条目——含无序对两侧查找与按对校验，再查两侧类型的 `[MapNoAutoMatch]` 探针），供下游引擎与自定义映射路径消费
- **诊断 `NCMAP047`（Error）**：白名单模式下属性带映射变换特性（`[Convert]` / `[Mask]` / `[MapFormat]` / `[MapWhen]`）却未同身标注 `[MapProperty]`——白名单只映射显式声明的属性，该属性既不参与映射也不入候选。**两条出路**：补一条 `[MapProperty]` 显式声明，或移除该变换特性

### 变更

- **[行为变更] Compose 跨表明细掩码在内存映射腿生效（PII 泄露修复）**：Fluent `From<Sub>(…).Mask<TMask>()` 跨表声明（cm 级明细）此前在降级后二步映射的内存腿被静默忽略（注册表明细解析只扫属性明细，Compose-only 对整体返回 null → PII 明文，仅投影降级报告面可见）；现注册表明细解析同时覆盖 pm 级与 cm 级（仅 Mask 位——其余承载位属跨表取值语义维持现状），cm 级带 Mask 字段照常强制降级、降级后内存腿经同一注册表腿消费掩码（同目标属性 pm 优先 cm 补位，特性腿优先与"同一属性不双重施加"防线保持）；跨表明细取值以同名直配形态为限（非同名/多段路径取值属已登记限制）
- **[行为变更] 白名单门补齐运行时反射腿两通道**：`[MapNoAutoMatch]` 白名单对的"未声明同名不配对"此前只在 Block 路径属性赋值循环执行，运行时反射映射的 **MemberInit 快路径**与**构造器按名匹配腿**（record / 带参构造目标——执行序先于快路径/Block 分流）两条通道无门，白名单被静默绕过（`Mapper.Map<Ent, Dto>` 返回自动匹配值而非 `default`）；现两通道一体执行同一判定——快路径对白名单整对回退 Block 路径由既有门逐属性判定，构造器腿按名匹配命中后复用同一显式声明谓词（语义单源），未声明参数一律取 `default`。显式 `[MapProperty]` 声明（含跨表 `FromField` 与反向图镜像）在任一通道照常生效；生成通道行为零变化（快照显式映射天然不自动匹配）
- **[缺陷修复] ORM 投影嵌套⑤腿 `InvalidCastException`**：三层注册链中嵌套层 slots 含注册 DTO 属性但矩阵 miss 时，嵌套投影递归入口对成员表达式强转 `(ParameterExpression)` 必抛异常（投影构建整体失败）；现取消强转直传（两处内部签名第三参同步放宽为 `Expression`，`Expression.Property(Expression, PropertyInfo)` 对任意表达式合法——同文件 `:813`/`:856`/`:1194` 既有先例形态），嵌套 DTO 属性照常递归投影；全部调用点传参本为 `ParameterExpression`，源码兼容零适配
- **[测试修复] GateB 断言跨平台 EOL 归一**：`RuntimeMaskRegistryLegTests` GateB 基线常量硬编码 `\r\n`，而 trace 报告由内部 `StringWriter`（`NewLine = Environment.NewLine`）组装，Linux 上实际 trace 以 `\n` 结尾必红（推定 CI ubuntu test job 现红）；现比较前双侧 `ReplaceLineEndings()` 归一（仓内五处既有惯例同款），Windows/Linux 双侧皆绿，trace 语义零变化
- **[行为变更] 运行时内存映射补齐注册表 Mask 明细消费（缺口修复）**：经 Fluent `.Mask<TMask>()` 或手工注册写入注册表明细的脱敏声明，此前在运行时反射映射路径被静默忽略（明文输出，仅投影降级链的报告面可见）；现于内存映射全路径生效——单标 Mask（脱敏类型名按类型对两侧程序集解析，含嵌套形态与已加载程序集扫描，解析失败显式抛 `MapException` 不静默降级）、与 `[Convert]`/`[MapFormat]` 双标组合（先转换/格式化后脱敏）、点路径与命名扁平化叶节点、新建（MemberInit 尝试）与就地更新（Block 渲染）双渲染路径。分派边界：特性腿（`[Mask]`）优先、注册表腿补位、同一属性不双重施加；带声明但无类型名、目标面无同名属性、非 `string` 目标均输出 Trace 警告并照常/常规映射（与特性腿同口径）。已知限制不变：先映射后注册的类型对，已物化委托不因后续注册改变
- **[行为变更] Fluent Compose 多源合成解锁——恒降级内存映射改为明细可译性判定**：Fluent 通道的多源 `FromSource` 声明对（`cfg.For<S,T>()` 块内 `From<Sub>(…)` 合成）此前在 ORM 投影面恒判定为不可投影、强制走"查实体 → 内存映射"降级路径，且降级内存映射**不产出副源字段**（跨表字段静默缺失）；现按声明明细逐条判定可译性：**可译**（副源字段直取/点路径/索引段，无脱敏/转换/格式化/JSON/条件守卫承载，对级无钩子/多态分派）→ 走 SQL 侧投影（单表导航推断 + 双表 Compose 门面双路生效，跨表字段首次真正可映射——**查询形态变化：一条 SQL 直出含跨表字段的 DTO，性能特征正向**）；**不可译**（cm 级 Mask/Convert/Format/FromJson/When 任一，或对级 AfterMapping/BeforeMapping/SubclassDispatch）→ 维持强制降级（reason 细化为具体类别）；"声明有、产出无"形态保守维持降级。判定失败排查入口 = 降级 Trace 的 reason 类别；Mapper.Compose 内存多源合成渠道为特性对专属（Fluent 对不受本变更影响）。详见 [FreeSql 多表查询](docs/zh-CN/how-to/orm/freesql-multi-table.md) 的"Fluent Compose 解锁"节
- **`NCMAP_F59` 级别 Warning → Error，语义改写为"真冲突报错"**：同锚点跨种类声明覆盖（Ignore×映射操作、脱敏/格式化×树递归、脱敏×JSON、格式化×JSON、同维度重复）在编译期强制暴露；Error 级不可被 `#pragma` / NoWarn 抑制
- **`NCMAP_F29` 计数口径修正**：块内 `Format` / `MapTree` 为修饰型/递归型，不计入路径承载计数——块内"From + Format/MapTree"组合不再被误拒
- **Fluent 对不再消费属性级标注（行为语义变更）**：属性级配置标注（`[MapProperty]` / `[MapIgnore]` / `[Mask]` / `[Convert]` / `[ConvertBack]` / `[MapFormat]`）的运行时准入由"任一锚"收紧为**特性锚**——仅由 `cfg.For<S,T>()` 声明（无 `[MapFrom]`）的 Fluent 对，其 DTO 上残留的属性级标注在运行时回退路径、ORM 投影与降级判定中一律不再生效，配置以 Fluent 声明为准；`[MapFrom]` 特性对与无锚类型行为零变化，`[MapWhen]` 仍按既有口径触发投影降级。此前"生成端不读 / 运行时读"的双引擎分叉就此消除，详见[映射配置所有权三原则](docs/zh-CN/explanation/semantics/mapping-config-ownership.md)
- **`MapTracer` / `MapValidator` 报告口径同步**：Fluent 对上的属性级标注如实报为 `⚠️ not consumed (Fluent pair — attribute ignored; use Fluent declarations)`，与"无锚 = `⚠️ invalid config`"分列两态；`MapValidator` 统计面同步（该类属性进入未映射统计而非被当作已忽略）
- **Fluent 提取期缺陷修复**：① 无效成员头（如 `.Member(d => 5)`、`.Member(d => d.Items[0])`）不再导致生成器崩溃或声明静默写入——按段锚有效性统一拒绝，既有段开诊断（F05/F06/F07/F55）如约单报、不叠加 F69；② `Convert` / `ConvertBack` 的 `overrideIgnore` 实参不可静态求值时，由"声明静默丢失"改为 **`NCMAP_F58` 诊断 + 默认值生效 + 声明照常生成**
- **Fluent 索引段投影修复（EF Core `AsDto` 投影路径）**：注册表明细携带 `SourceIndexes`（索引段承载，生成器发射契约早已约定）时，投影工厂此前仅按段名拼点路径、索引信息被丢弃——`Items[0].Title` 类索引段声明绑定静默跳过（发射了没有消费方）；现按契约逐段重建段名索引字面量（`Items` + `0` → `Items[0]`）交既有点路径解析，索引段投影由"静默跳过"变"投影成功"；多段与单段带索引形态同口径修复
- **段名含 `[` 的手写索引字面量形态保持原行为**：段名已含索引字面量（如手写注册 `SourcePathNames = ["Items[0]"]`）时不再叠加重建（防 `Items[0][0]` 类双重索引）——防御性锁定既有合法形态
- **开启白名单后反向映射语义收窄（行为变更，需显著注意）**：特性通道对标注 `[MapNoAutoMatch]`（或 Fluent 侧 `.NoAutoMatch()`）后，**反向映射只覆盖正向显式声明的属性**；不开白名单时（默认态）反向仍覆盖同名自动匹配属性。同对的正反向因此不再对称——迁移既有"靠反向自动匹配回填"的写法时需一并复核
- **白名单对 ORM 投影强制降级**：`[MapNoAutoMatch]` 实现 `IProjectionPolicy`（`RequiresDowngrade = true`），EF Core / FreeSql 投影路径遇到白名单对一律降级为"先投影实体、再内存映射"，保证未声明列不被读出（正确性优先）。代价 = 该对的列裁剪优化失效；投影引擎消费白名单裁剪列为后续评估方向
- **白名单对不再产出 `NCMAP007`**：白名单模式下"源属性未被映射"是声明意图而非缺陷信号，`NCMAP007`（Info）对该对抑制——含类级 `[NCMapperOptions(ReportUnmappedSourceMembers = true)]` 显式开报告的形态；需要未映射源成员审计时请勿对该对开启白名单
- **`NCMAP019` 家族扩至十一项**：`[MapNoAutoMatch]` 纳入属性级配置家族——所在类无映射声明锚（`[MapFrom]` 或 `cfg.For<S,T>()`）时与其他十项同样报 `NCMAP019`（Error），配置不再静默失效
- **[用户可观测] EF Core `AsDto().Single<T>()` / `SingleAsync<T>()` 异常消息统一为本库资源文案**：零条或多条记录时抛出的消息不再来自 BCL 英文默认串，改由本库错误资源产出——**含目标 DTO 类型名**并按当前 UI 区域性在中英文之间切换，且与 FreeSql 包在对应场景下**消息文本逐字一致**；**异常类型不变**（仍为 `InvalidOperationException`），`First` / `FirstOrDefault` / `SingleOrDefault` 族口径未变

### 修复（FreeSql 多表 Compose 降级路径行数守恒）

- **[行为变更] FreeSql 多表 Compose 降级路径不再丢弃「附加源为 null」的行**：`AsDto<T1,T2>()` / `AsDto<T1,T2,T3>()` 走内存 Compose 降级时，原实现把「任一源为 null」当作剔除条件，Left Join 无匹配的行被整行丢弃，导致降级路径比投影路径**少行**（`ToList` / `ToPagedList` / `ToChunkDto` 三条终端同时受影响），且 `ToPagedList` 出现「`Items.Count` 小于 `TotalCount`」的分叉。现改为两档判据：**主源为 null → 剔除**（Compose 缺少主源无法创建 DTO），**附加源为 null → 保留**（DTO 照常创建，源出字段落默认值，与单表通道对无匹配行的既有表现一致）。降级 Trace 也由单句「过滤了 N 条含 null 实体的行」拆为「剔除主源为 null」与「保留附加源为 null」两条，行数可对账。
- **[行为变更] FreeSql 多表 `First` / `FirstAsync` 与列表终端口径对齐**：降级路径的 `First` / `FirstAsync` 原判据为「任一源为 null 即返回 null」，与上述行保全口径相反——同一行数据用 `ToList().FirstOrDefault()` 拿得到 DTO、用 `First()` 却拿到 `null`（查询单条详情时会表现为「记录明明存在却报不存在」）。现改为只跳过主源为 null 的行，附加源缺失的行照常产出 DTO；跳过走按块向后查找，Left Join / Inner Join 形态下首行即命中，往返次数与改造前一致。
- **两表双层嵌套（内层源未 join）改为构建期 fail-closed**：该形态原会静默保留未 join 的导航链交给 FreeSql 自建 JOIN，多层嵌套时翻译器无限递归直至 **StackOverflow 进程崩溃**（`catch` 不住）。现于构建期抛 `MapConfigurationException`（消息含缺失类型名、源参数集清单与处置建议）；触发条件收窄为嵌套深度大于一跳，单跳嵌套仍由 provider 自建 JOIN 照常工作。
- **分页 `TotalCount` 语义注释订正**：`ToPagedList` / `ToPagedListAsync`（双表与三表共 4 处）的 XML 注释原称「降级路径 TotalCount 可能大于各页实际返回行数之和」，该表述描述的是修复前的行为；现改为按当前判据说明：`Count()` 统计 JOIN 行数、早于内存侧剔除，Left Join / Inner Join 下与各页 `Items` 之和对齐，仅 Right Join（或等价自定义 JOIN）会让主源出现 null 行而仍可能不一致。

### 构建与测试基础设施（不进发布包）

- **依赖版本统一改为精确锁定**：`Directory.Packages.props` 全部 32 个包由裸版本号改为 `[x.y.z]`。裸版本号（如 `18.7.0`）在 NuGet 中等于浮动范围 `[18.7.0, )`：本机有缓存时取缓存版本，全新 CI runner 却会取范围内最新版，与 `packages.lock.json` 记录值冲突后报 `NU1004` 直接失败——上游一发版，任何推送都会无故转红。锁文件与 `RestoreLockedMode=true` 本意是「版本不许漂」，裸版本号让这道防线失效。改后依赖升级成为显式动作（改文件 + 重新生成 lock）。
- **测试工具链主版本迁移**：`xunit.v3` 3.2.2 → 4.0.3、`xunit.runner.visualstudio` 3.1.5 → 4.0.1、`Microsoft.Testing.Extensions.CodeCoverage` 18.0.6 → 18.12.0、`FsCheck.Xunit.v3` 3.3.3 → 3.6.0。三处破坏性变更逐一处置：`CollectionBehaviorAttribute.DisableTestParallelization` 已废弃（改 `[assembly: Parallelization(Mode = ParallelMode.None)]`，命名空间 `Xunit.v3`）；MTP 2.x 在 .NET 10 SDK 上拒绝 VSTest 模式（`global.json` 增 `"test": { "runner": "Microsoft.Testing.Platform" }`）；xunit 4 传递 `xunit.v3.mtp-v2`（MTP 2.5.0），故 CodeCoverage 与 FsCheck 须同步升——四项成套升级后约束自洽。
- **测试隔离缺陷修正（换序后暴露）**：某用例用 `AssemblyBuilder.DefineDynamicAssembly` 注入畸形 `[MapDefaults]` 程序集，动态程序集进程级永久驻留、无法卸载；`GlobalMapConfig` 冻结时扫描全部已加载程序集，必然再扫到它并补一行留痕，污染后续用例的「trace 全文精确相等」断言。xunit 3 下靠执行顺序侥幸避开，xunit 4 换序后稳定复现（实测加 `--parallel none` 与 `MaxThreads=1` 仍失败，证明与并发无关）。修法为在两个用例之间隔离该环境噪音（过滤冻结扫描行再比对），未改动产品代码——全量扫描是冻结语义的既有设计要求，不应为测试让步。
- **CI 输出格式变化**：MTP 2.x 下 `dotnet test` 汇总行由「已通过! - 失败: 0，通过: N」变为「测试运行摘要: 已通过! / 失败: 0」。`ci.yml` 的断言正则（`已通过!|Passed!|failed:|失败:`）仍匹配，无需改动。

### 修复（注释与交付面清洁，零行为变更）

- **源码注释去过程信息**：XML doc（IntelliSense 与 docfx API 页的文本源）、实现层 `//` 注释、示例工程注释中残留的任务编号、需求 / 评审条目号、批次标记、内部文档章节引用与日期全部清除；语义主体逐条保留——线程语义、AOT 形态、容量与淘汰策略、异常行为、缓存清除口径等契约一字未改（公共 API 快照门与逐字节生成基线门双重证明零行为变更）。
- **生成码注释同步清洁**：`obj/Generated/**.g.cs` 的头部与成员注释不再含内部任务编号与内部文档引用；生成器的输出结构、发射条件与可执行内容零变化（逐字节基线在逐行归因后重建，差异全部落在注释文本）。
- **诊断文案仅剥括注**：`NCMAP033` / `NCMAP036` / `NCMAP_F15` / `NCMAP_F44` / `NCMAP_F45` / `NCMAP_F52` / `NCMAP_F54` 的 message / description 去掉内部编号注记（中英成对），`{0}` / `{1}` 占位、建议文案与诊断 ID、严重度全部不变。
- **贡献者规范与门禁**：`CONTRIBUTING.md` 新增 "Comment Content Contract" 节（注释三层归属 + 一句话判别法 + 禁写清单 + 四步写法）；新增 `scripts/check-comment-process-noise.ps1` 门禁，挂在 `scripts/local-ci-check.ps1 -Phase scan`，注释面出现过程信息即判红。

### 并存期已知行为差异（已全部解除——2026-10-10 断代清扫落位，旧名退役）

1. ~~对级开关位序限制~~ **已解除**：旧对级名退役后，`NoAutoMatch()` 在继承面任意链位可用
2. ~~同名双写怪相~~ **已解除**：`.Ignore().NoAutoInclude().NoAutoInclude()` 已被编译期拦截
3. ~~重复写 `NoAutoInclude` 暂不拦截~~ **已解除**（反例 N5 恢复拦截）：旧名删除后恢复编译期拦截

## [1.0.0-preview.1] - 2026-10-03

这是 NCMapper 的首个公开预览版本。作为初始版本，本版没有更早的版本可供对照，因此下面列出的是该版本提供的能力范围，而不是相对上一版的改动。

### 声明方式

- **双通道声明**：**Fluent 通道**（`[MapperConfig]` 配置类 + 链式声明）与 **Attribute 通道**（`[MapFrom]`、`[MapProperty]` 等特性族）能力对等、长期并存。同一类型对只能由其中一个通道声明一次（`NCMAP_F11` 互斥校验），不同类型对之间可自由混用
- **双引擎**：已声明的类型对走**源生成器**路径（编译期生成映射代码、零反射、AOT 友好）；未声明的类型对回退到**表达式树**路径；两条路径语义一致

### 映射能力

- **单对象映射**：`Mapper.Map<S,T>(src)` — 同名属性自动匹配（忽略大小写 + 扁平化），一次声明覆盖双向（Entity ↔ DTO）
- **就地更新**：`Mapper.Map(src, dst)` — 只覆盖参与映射的字段
- **批量映射**：`Mapper.MapList<S,T>(srcs)`；`MapListInto` 复用已分配的目标对象，零顶层分配
- **名称匹配与嵌套**：同名 / 忽略大小写 / 扁平化 / 前后缀剥离、点路径、任意深度嵌套对象
- **集合映射**：支持 List / 数组 / 字典 / 集合等常见集合类型
- **构造器与 record**：主构造器参数自动匹配、支持 `with` 形态；record 类型存在环引用或静态不可解析边时在源生成阶段自动检出并回退运行时（`NCMAP012`）
- **自定义转换**：`[Convert]` / `[ConvertBack]`（静态方法引用，4 种签名形态）↔ 链式 `.Convert` / `.ConvertBack`
- **条件守卫**：`[MapWhen]` / 链式 `.MapWhen`（具名方法 + 内联 lambda 两种形态）
- **多态子类型分派**：`[MapSubclass]` / 链式 `.MapSubclass<TSrcDerived, TTargetDerived>()` — 最派生优先 + 基类兜底
- **生命周期钩子**：类级 `[BeforeMapping]` / `[AfterMapping]` ↔ 链式 `.BeforeMapping` / `.AfterMapping`
- **构造器参数绑定**：链式 `.MapCtorParam`（Fluent 独有能力，无特性侧形态）
- **JSON 展开**：`[MapProperty(IsFromJson = true)]` / 链式 `.FromJson(dest)` — JSON 文本列 ↔ 强类型对象
- **属性级格式化**：`[MapFormat("格式串")]` / 链式 `.Format(dest, format)` — 源实现 `IFormattable` 的类型（DateTime / DateTimeOffset / TimeSpan / Guid / 全部数值类型 / 枚举，含 `Nullable<T>` 包装）格式化输出到目标 `string` 字段；格式串作为编译期常量内嵌生成代码，双引擎产物一致
- **数据脱敏**：`[Mask]` / 链式 `.Mask` — 9 种内置实现 + 自定义 `IMask`，可与值转换正交组合
- **多源合成**：`Compose()` 从多个源对象装配聚合 DTO；`ComposeList()` 批量合成
- **深拷贝**：三级策略 — 源生成器（约 181 ns，最快）→ `Fast`（默认，三元分类 + 条件分派）→ `ExpressionTree`（环引用检测 + DAG 共享引用保持）；覆盖 POCO / record / 16 种集合类型
- **全局映射配置**：`[assembly: MapDefaults]`（命名策略 / 前后缀剥离 / 忽略清单，双向 + ToEntity 两层），或经 MSBuild 属性（`NCMapperXxx`）配置
- **分页包装**：`PagedList<T>` + `ToPagedList` / `ToPagedListAsync`

### ORM 集成

三个相互独立的扩展包，`AsDto()` 终端操作直接产出 SQL 到 DTO；遇到无法翻译的声明时自动降级为两步映射：

- **NCMapper.FreeSql** — `AsDto<T>()` 投影、分页、树构建（`ToTreeList`）
- **NCMapper.EFCore** — `AsDto<T>()` 投影、降级检测
- **NCMapper.Dapper** — `AsDto` 列名映射、`ToPagedList`、`ToTreeList`

### 诊断与可观测性

- **编译期诊断**：`NCMAP0xx`（特性族）+ `NCMAP_Fxx`（Fluent 族），Error / Warn / Info 三级；完整诊断码索引见[诊断码规则](docs/zh-CN/diagnostics/rules.md)
- **映射验证**：`Validate()` 扫描程序集产出 OK / Warning / Error 三级报表；`ValidateOrThrow()` 快速失败
- **映射追踪**：开关控制、逐映射路径输出（全局 / 单次调用两种粒度）
- **映射管道**：`Mapper.Pipeline` 支持可插拔的 PostMap 回调；管道为空时零开销
- **性能指标**：`MetricsEnabled` 统计调用次数 / 缓存命中 / 编译次数

### 部署与集成

- **AOT / NativeAOT**：已声明的类型对走源生成路径，裁剪与 AOT 友好；运行时回退路径标注 `[RequiresDynamicCode]`
- **裁剪兼容声明**：`IsTrimmable` / `IsAotCompatible`
- **DI 集成**：`AddNCMapper()` 一行注册 `IMapper`，支持 Options 回调与 `appsettings.json` 配置绑定
- **可插拔策略**：JSON 序列化器（`JsonSerializerBase.Current`）与深拷贝提供程序（`DeepCopyProviderBase.Current`）均可替换

### 国际化

- 运行时错误消息双语（zh-CN / en-US，随 `CurrentUICulture` 切换）
- 编译期诊断消息双语（英文默认 + zh-CN）
- 双语 IntelliSense XML 文档：zh-Hans / en

### 包与目标框架

| 包 | 说明 |
| -- | ---- |
| `NCMapper` | 核心库（运行时引擎 + 表达式树 + 反射回退）；源生成器以 Analyzer 资产内嵌，引用核心包即自动生效 |
| `NCMapper.FreeSql` | FreeSql 集成 |
| `NCMapper.EFCore` | EF Core 集成 |
| `NCMapper.Dapper` | Dapper 集成 |

目标框架：**net8.0 / net9.0 / net10.0**。

### 已知事项

- 本版为**预览版本**，公开 API 在正式版发布前仍可能调整。后续行为变更会在本文件与文档站同步说明。
- 预览版本需显式指定才能安装：`dotnet add package NCMapper --prerelease`。
