# REQ-20261209-01《Default 终端可行性分析》收口修订说明（t8）

> 修订人：review-3 ｜ 日期：2026-12-09 ｜ 任务：t8（attempt 3ae3bd3d）
> 修订对象：`REQ-20261209-01-default-terminal-feasibility.md`（草稿 v2 → v3）
> 修订依据：`REQ-20261209-01-feasibility-summary.md` ⑤ 节修订清单（synth-1 汇总裁定，P0 6 项 / P1 10 项 / P2 14 项）+ 用户三项裁决（A-1 类型域 / A-2 立项 / A-4 命名）+ captain 补证（P0-6 ORM 方言实测）。
> 修订范围：**落 P0-1~P0-6 + P1-1~P1-10**；P2（14 项）攒到方案书，本卡不落（例外见文末「P2 落笔说明」）。
> 边界：只改草稿 .md + 写本说明，**未改任何代码**。

---

## 一、用户裁决落笔口径

| 裁决 | 内容 | 落笔位置 |
|---|---|---|
| **A-1 特性侧类型域** | 只支持基元/string/enum/null；decimal/Guid/DateTime 走 Fluent 或 Convert | §1.1 示例改可实现形态（删 `.Default(DateTime.MinValue)`，加 enum 示例 + 类型域边界注）；§2.3 等价门禁改「按类型域分档」表（四档逐点等价 + decimal/Guid/DateTime 档登记允许差异，挂 `dual-channel.md:146` 先例）；§3.2/§3.3 按此收口（特性侧 `==` 强校验做不到 → 改「可隐式常量转换归一」） |
| **A-2 立项判据** | 用户裁「做（语义糖价值优先）」 | §0「是否需要」行改「用户已裁做」；§1.4 立场改「立项已裁，判据如实写」；§4.3 取消「无证据则倾向 NO」，改判据表（频率弱 + 语义直白强 + 差异化中 → 裁做），如实写「业务仓库实测 0 处但语义糖价值优先」，明确「不得把库内 0 样本当低频否决证据」 |
| **A-4 特性命名** | Fluent `.Default()` / 特性 `[MapDefault]`（双命名） | §0 实现方式行、§2.1/§2.3/§3.1 及全部示例改 `[MapDefault]`；§3.1 写三重撞车理由（`MapDefaultsAttribute.cs:1-12` / `attributenames.cs:12-102` Map* 前缀族 / BCL `DefaultValueAttribute`）；§4 决策表新增 #5「特性命名（已定 A-4）」 |
| **A-3 投影路线** | 随方案书裁，本卡不定死 | §4.4 只落「代价重写」（三路线各给代价与适用场景），**倾向留待 A-3**（见下文三-1） |
| **A-5 叠加处置** | 随方案书裁，本卡不定死 | §4.5 只落「判据修正」（见下文三-2），**选项留待 A-5** |

---

## 二、P0 修订项（6 项，阻断）逐条落笔

### P0-1 竞品扩三家，结论改「样本分裂」
- **改哪节**：§1.2（faq.md:80 正面引用）、§1.3 末段（竞品佐证改样本分裂）、§5.1（Mapperly 结论修正）、§5.3（新增 AutoMapper 条目）、§5.4（启示改「无共识」）、§4.3（R4 差异化引 AutoMapper）。
- **按什么落笔**：synth-1 复核 AutoMapper `NullSubstitute` 四面齐全（配置 `IMemberConfigurationExpression.cs:297` / 特性 `NullSubstituteAttribute.cs:10-20` / CLR `ExpressionBuilder.cs:178-179` / 投影 `ProjectionBuilder.cs:179-199`）；本会话已逐条回看核实命中。Mapperly `ThrowOnMappingNullMismatch=false` 的 doc 原文「tries to return a default value」（`MapperAttribute.cs:35-43`）已核实——§5.1 据此删「哲学不是回退」，改「无逐成员 API，有 mapper 级内建回退」。
- **验收判据**：全文无「行业共识」「逆行业共识」字样；§5 三家各给 `文件:行号`；`faq.md:80` 被正面引用。✅ 已满足。

### P0-2 特性类型域定死 + 示例改可实现 + 等价门禁改分档
- **改哪节**：§1.1（示例）、§2.3（分档表）、§3.2（类型域收口）、§3.3（归一校验 + 可空边界）。
- **按什么落笔**：A-1 裁决 + synth-1 csc 实测（`[Default(DateTime.MinValue)]`/`[Default(default(Guid))]`/`[Default(1.5m)]` 全 CS0182；`[Default(1.5)]` 对 decimal 编译过但装箱是 double）。§2.3 分档表四档（基元/string/enum/null）逐点等价走 A-xx，decimal/Guid/DateTime 档登记允许差异（挂 `dual-channel.md:146` 能力差异面先例）。
- **验收判据**：文档内每条示例都能 csc 编过；有类型域表；A-xx 门禁不再声称「逐点完全等价」。✅ 已满足。

### P0-3 保守路线代价按「对级降级 + 多一次查询」重写
- **改哪节**：§2.5 代价表（三路线）、§4.4（三路线代价 + 适用场景）。
- **按什么落笔**：synth-1 复核降级是**类型对级**——`DegradationDetectorBase.cs:154-166` foreach 命中即 return，入口 `Evaluate(sourceType, targetType)` :214；「多一次查询」见 `orm-degradation.md:149`。本会话已回看核实 :214 = Evaluate 入口、:154-166 = 命中即 return、orm-degradation.md:149 = 「降级（当前采用）| 自动二步映射 | 多一次查询」。代价列据此从 v2「浪费 Default 的可投影性」改为「单字段触发 → 整个 DTO 全部 AsDto 降级 → 多一次查询 + 列裁剪失效」。
- **倾向留待 A-3**：见下文三-1。✅ 代价重写已落，倾向未代拍。

### P0-4 §7 重做触点表 + S/M/L + 两路线总量
- **改哪节**：§7 整节重做（16 行触点表 + 两路线总量表）。
- **按什么落笔**：synth-1 C-1 列的 6 类漏项全部补入触点表——① NCMAP019 家族清单（`MappingExtractor.cs:1812-1823`，当前 12 项，注释漂移「十项」）；② 特性全名常量（`attributenames.cs:12-102`）；③ 运行时三件套（`assignmentplan.cs:13` 枚举 / `AssignmentStrategyResolver.cs:36-52` 槽位 / `assignmentplanner.cs:12-31` 规则表 + 新策略类）；④ 诊断六处登记面（`DiagnosticDescriptors.Fluent.cs:675`）；⑤ ReversePlanner 五处初始化器（`:119/:265/:306/:360/:421`）；⑥ 双语文档 + samples 门禁 + cm 级能力位。本会话已逐条回看核实命中（家族清单确为 12 项、Resolver :50 原文「漏注册→静默跳过赋值」、F 族登记面六处）。
- **验收判据**：触点表 ≥13 行（实落 16 行）、每行有证据路径；有一条显式标注「漏了会让特性通道静默失效」（#4 NCMAP019 家族清单）；两路线各一行总量（保守 ≈4L+8M+3S / 积极 ≈5L+8M+3S）。✅ 已满足。

### P0-5 立项判据换可执行口径，取消「无证据则倾向 NO」
- **改哪节**：§4.3（判据表 + 裁决理由 + 可执行性修正）、联动 §1.3 三支点改 R#/C# 框架（P1-10）。
- **按什么落笔**：A-2 裁决（业务仓库 `D:\OpenCode\NCMapper.Migrate.TestSources` 17638 `.cs`、6 项目接入 NCMapper 1.0.9，实测映射配置内 null→常量回退 = 0 处；用户裁语义糖价值优先）。§4.3 明确「不得把库内 0 样本当低频否决证据」（库仓库内映射配置按定义稀疏，0 是必然）；判据改为「业务仓库 grep（路径已给）+ 代理指标（FAQ 被问频次/迁移用户量级/issue 检索）」，「无证据 = 挂账」而非「= NO」。已知唯一实例 kb #1299（挂账）已引。
- **验收判据**：判据在本仓库之外可执行；有「挂账」兜底而非「倾向 NO」；§1.3 与 §4.3 口径一致。✅ 已满足。

### P0-6 投影口径三处统一 + 写实测
- **改哪节**：§0（技术可行行）、§2.4（改「按路线」）、§2.5（实测 SQL 表 + AutoMapper 投影边界参考）。
- **按什么落笔**：**captain 补证**——`temp/coalesce-probe` 实测 EF Core `ToQueryString` 与 FreeSql `ToSql` 都把 `x.Name != null ? x.Name : "FALLBACK"` 翻成 SQL `CASE WHEN`（EF Core: `SELECT CASE WHEN "i"."Name" IS NOT NULL THEN "i"."Name" ELSE 'FALLBACK' END`；FreeSql: `SELECT case when a."Name" IS NOT NULL then a."Name" else 'FALLBACK' end`）。§2.5 写入实测 SQL 表；§0/§2.4/§2.5 口径统一为「工厂支持 Condition 已核实（代码事实 `ProjectionExpressionFactory.cs:1739/1747/1839`）+ ORM 方言已实测 CASE WHEN（coalesce-probe 双证）」。v2「本地无 ORM 实测环境」删除（synth-1 复核集成测试工程已引双 ORM，`NCMapper.IntegrationTests.csproj:22-30`）。§2.4「必须降级」加限定「按保守路线（路线选择见 §2.5/§4.4）」。
- **验收判据**：全文搜「已实测」「待核实」「必须降级」无互斥表述；实测 SQL 已贴。✅ 已满足。

---

## 三、P0-3 倾向 / P1-4 选项为何留待 A-3 / A-5

### 三-1 P0-3：§4.4 倾向「支撑积极但不定死」，交 A-3
- **落了什么**：① 代价重写（三路线各给代价与适用场景，对级降级 + 多一次查询已计入）；② **路线价值对比表**（保守 = 与 Convert 同代价、失去 Default 意义；积极 = 不降级、Default 核心价值兑现；第三条 = 投影场景不可用）；③ 倾向理由（支撑积极路线，因积极是 R3 硬价值唯一兑现路径）。
- **没落什么**：路线最终选择（保守/积极/第三条选哪个）——**不定死**。
- **为何不定死**：synth-1 ③A-3 明确「需用户裁：三选一」，A-3 是用户裁决项。captain 补充价值点（Default 解决 Convert 无条件降级）后，§4.4 倾向从 v2「先保守」/本卡初稿「留待不代拍」调整为「**支撑积极但不定死**」——积极路线是 Default 核心价值（R3 避免降级）的唯一兑现路径，保守路线下 Default 与 Convert 同代价、立项硬价值塌一半；但积极路线有 FreeSql IIF 缺口前置成本（§6），且 A-3 须用户权衡，故只写代价对比 + 倾向理由，最终交 A-3。本卡解锁了 v2 的三处锚定（§3.1 `RequiresDowngrade` 改占位、§2.4 改「按路线」、§4.4 倾向不写死），不代用户选路线。

### 三-2 P1-4：§4.5 选项留待 A-5
- **落了什么**：判据修正——从「Convert 内部有无 `??`」改为「**Convert 输出是否可能为 null**」（这才是 Default 的触发条件）；并处理 §3.5「真子集 ↔ 允许叠加」的逻辑矛盾（§3.5 加矛盾注，指向 §4.5 判据修正）。
- **没落什么**：处理选项（① 定次序 / ② 报提示 / ③ 禁止 + 豁免）选哪个。
- **为何留待**：synth-1 ③A-5 明确「需用户裁，但前置条件写死：先把判据从『Convert 内部有无 ??』改成『Convert 输出是否可能为 null』」。评审内部不一致（R1 倾向「③ 变体：默认禁止 + Warning 可豁免」、草稿 v2 倾向「① 定次序 + 文档约定」），且这是语义决策。本卡只落判据修正（前置条件），选项交 A-5。

---

## 四、P1 修订项（10 项，方案书前必改）逐条落笔

| # | 修订项 | 改哪节 | 按什么落笔 |
|---|---|---|---|
| P1-1 | `RequiresDowngrade => true` 写死 vs §4.4 待拍板 | §3.1（改占位 `/* 待 §4.4 拍板（A-3） */`）、§2.1（补「两条腿」：编译期特性自声明 `IProjectionPolicy` + 运行期能力位扫描） | `IProjectionPolicy.cs:8-16`（注释「未实现此接口将触发默认降级（安全网）」）+ `DegradationDetectorBase.cs:124`；v2 §2.1 只列运行期、§3.1 只写编译期，两处没对上，v3 对齐 |
| P1-2 | §4.1 引文语境更正 + 补反向诊断码 | §4.1（引文限定为「反向不携带 MapWhen 条件四字段」+ 补反向三套选择规则表 + 指定反向诊断码） | `ReversePlanner.cs:118-121`（MapWhen 剥离段）/:145-166（MapFormat NCMAP046）/:256-260（Convert NCMAP033）；`reverse-mapping-semantics.md:139-147/178-205`（ToEntity 清单 NCMAP013）；倾向「正向专属」依据换为「与 MapWhen 剥离同构」 |
| P1-3 | §4.2 补候选 C + 候选 A 改铁律代价 + 运行时同步 | §4.2（补候选 C「有 Convert 则 Default 不参与」+ 候选 A 标注「需改 [Convert] 优先铁律」+ 补运行时 `assignmentplanner.cs` 规则表同步） | `CodeGenerator.Mapping.cs:1623-1626`（「优先于所有其他转换路径/必须最先判断」）/:1634-1640（「先转换再脱敏」）；`assignmentplanner.cs:12-31`（A 链 8 步） |
| P1-4 | §4.5 判据换核心问题，与 §3.5 解矛盾 | §4.5（判据改「Convert 输出是否可能为 null」）+ §3.5（加「真子集 ↔ 允许叠加」矛盾注） | 逻辑自洽（§3.5 与 §4.5 不能同时为真）；选项留待 A-5（见三-2） |
| P1-5 | 特性命名避三重撞车 | §3.1（改 `[MapDefault]` + 三重撞车理由）、§4 决策表（新增 #5 命名项）、§0/§2.1/§2.3 及示例 | A-4 裁决；`MapDefaultsAttribute.cs:1-12`（程序集级全局默认配置）/`attributenames.cs:12-102`（Map* 前缀族）/BCL `DefaultValueAttribute` |
| P1-6 | §6 补 FreeSql IIF 缺口 | §6（加行：剥除器判据②要求 IfTrue 为 null 常量，Default 的 IfTrue 非 null → 不被覆盖；处置：积极路线前必须做 FreeSql 探针） | `FreeSqlNullGuardStripVisitor.cs:9-11/106-109`（IfTrue 须为 null 常量）；本会话已回看核实 |
| P1-7 | §6/§4 补 Default × Mask/Format/FromJson/MapTree 组合面 | §6（加行：F59 真冲突表只有四组，Default 是第五槽还是新一类没定；「源 null → Default 常量 → 是否再过 Mask/Format」须回答） | `FluentExtractor.cs:906-923`（F59 真冲突四组）；本会话已回看核实 |
| P1-8 | §6 补「共用内核名不副实」风险 | §6（加行）+ §2.1（关键段加风险注） | kb #1250（REQ-20261208-03，挂账）：「属性通道与 Fluent 通道 [Convert] 采集两份并存、措辞称共用同一内核」；处置：开卡验收须含结构性断言/测试 |
| P1-9 | 源非可空 → 恒不触发 no-op，补诊断 | §6（加行：`int→int` 上 `.Default(0)` 永不触发，诊断加「源不可空 → Default 死配置」Info 级）、§3.3（可空值类型边界） | 草稿 §2.1 诊断行 v2 未含此项；`[Default(0)]` 在 `int→int` 永不触发 |
| P1-10 | §1.3/§4.3 补 R#/C# 权衡框架 | §1.3（三支点表改 R1-R4 收益表 + C1-C4 成本表，收益附兑现条件）、§4.3（判据表引 R#/C#） | kb #1312（可行性分析文档编写规范：收益成本权衡、R#/C# 分表）；R3 投影性能标「只在积极路线兑现」、R2 高频标「兑现条件弱」 |

---

## 五、P2 落笔说明（例外项）

captain 指令「P2（14 项）攒到方案书，本卡不落」。**默认遵守**，但以下 2 项因故落笔，特此注明：

| P2 项 | 为何落 | 落笔位置 |
|---|---|---|
| **P2-1**（§0 待拍板 3 项 → 5 项） | 属三路共识 C-5（R1 M3/R2 F9/R3 M2 全中），且是 §0 结论先行表与 §4 决策表的自洽性修复；重写 §0 时自然带上，改动小、无争议 | §0「待评审拍板」行列 ①-⑤ 五项 + 注「本表此前漏列 ④⑤」 |
| **P2-4**（`REQ-20261207-05` 引用改 kb #1213） | 任务描述（t8 卡面）明确列为 **P1-10**「REQ-20261207-05 引用改 kb #1213」；synth-1 D-9 裁定「必须改」（该编号全仓库 0 处外部来源，kb 实为 #1213） | §6「required 成员可达集」行来源改「kb #1213（CS9035，已收口）」 |

其余 P2 项（P2-2 MapWhen 层次次序、P2-3 与 Ignore 矛盾、P2-5 §2.2 行号、P2-6 零新范式措辞、P2-7 诊断码预占、P2-8 FormatString 行号、P2-9 §2.4 限定、P2-10 竞品引用格式、P2-11 §0 表格语法、P2-12 MapCtorParam 来源、P2-13 Default(null) 边界、P2-14 构造器/深拷贝路径）**攒到方案书，本卡不落**。

> 注：P2-3（与 Ignore 矛盾）、P2-5（§2.2 行号）、P2-6（零新范式措辞）、P2-8（FormatString 行号）、P2-9（§2.4 限定）在重写过程中因相邻章节修订顺带触及（如 §2.1 诊断码行补了「与 Ignore 矛盾」、§2.2 补了 ConvertStrategy 行号、§2.1 加了「挂载链路零新范式，非挂载链路有新形态」限定、§2.1 声明承载行 FormatString 改 :343、§2.4 加了按路线限定），但这些是修订的连带产物而非独立落 P2 项，不另列。

---

## 六、修订后草稿自洽性自查

- **章节交叉引用**：§0 ↔ §4 表（5 项待拍板对齐）；§1.3 R#/C# ↔ §4.3 判据表；§2.5 代价表 ↔ §4.4 三路线；§3.5 矛盾注 ↔ §4.5 判据修正；§6 风险 ↔ §2.1/§2.5/§4.1。✅ 无悬空引用。
- **编号**：§0-§8 连续；§4 决策表 #1-#10 连续（新增 #5 命名、#6 立项，原 #5-#9 顺延为 #7-#10）。✅
- **「可行 ≠ 必要」贯彻**：§0 技术可行行保留「但可行 ≠ 必要」；立项已裁「做」是用户裁决（A-2），非技术结论反推。✅
- **A-3/A-5 不预设**：§4.4 倾向「支撑积极但不定死，交 A-3」、§4.5 选项「留待 A-5」、§3.1 `RequiresDowngrade` 占位、§2.4「按路线」。✅ 无写死（§4.4 写了倾向理由但未代拍最终路线）。
- **实测口径统一**：§0/§2.4/§2.5 均「工厂支持 Condition 已核实 + ORM 方言已实测 CASE WHEN（coalesce-probe 双证）」，无「待核实/无环境」残留。✅

---

## 七、captain 补充价值点落笔（Default 解决 Convert 无条件降级）

captain 在修订中途补充一条硬价值：**Default 的一个重要作用是解决 Convert 无条件降级的问题**。源码证据（本会话已核实）：`DegradationDetectorBase.cs:157` 见 `HasConverter` 即返回 "Convert" 类别 = 不可翻译（注释 :117 明写「HasConverter↔[Convert].RequiresDowngrade=true」）；降级是对级（:154 `foreach (var p in meta.Properties)` 命中即 return）→ 单字段 Convert 拖垮整个 DTO + 多一次查询；Default 的 `dst.X = src.X ?? c` 可投影（CASE WHEN，不在不可翻译清单 :112-113 内——清单是 Mask/Convert/FromJson/Format/MapWhen/AfterMapping/BeforeMapping/SubclassDispatch/Compose/NoAutoMatch；coalesce-probe 实测 EF Core/FreeSql 双证）→ 不降级。

落笔 6 处：

| 落点 | 草稿节 | 落了什么 |
|---|---|---|
| 1 | §1.3 开头「功能重叠」段 | 加「但降级行为不同」论点：Convert 无条件降级（对级）vs Default 可投影不降级；结论改「Default 不是纯冗余糖，是避免降级的更优表达」 |
| 2 | §1.3 收益表 R3 | R3 从「投影性能」改名为「**避免 Convert 无条件降级代价（硬价值）**」，说明写清对比，兑现条件「积极路线下兑现；保守路线下与 Convert 同代价」 |
| 3 | §1.4 用户裁决依据 | 裁决理由补「硬价值（R3 避免降级代价）」在前 |
| 4 | §3.5「真子集」论证 | 强化「Default 是真子集但不是冗余糖」：Convert 吃降级、Default 不吃降级（积极路线），Default 是「避免降级的更优表达」 |
| 5 | §4.3 立项判据表 | 新增「避免降级代价（R3，硬价值）」行（裁决「强」），裁决理由补硬价值 |
| 6 | §4.4 路线价值对比 | 新增三路线价值对比表（保守 = 失去 Default 意义 / 积极 = 核心价值兑现 / 第三条 = 投影不可用）；倾向改「支撑积极但不定死，交 A-3」 |

与 A-2「做」的裁决呼应：频率证据弱（R2 = 0 处），但硬价值（R3 避免降级）+ 语义糖（R1/R4）支撑立项；A-3 投影路线倾向积极（R3 唯一兑现路径）但留用户裁。

---

*本说明为 t8 收口修订的逐条落笔记录；修订后草稿 v3 达到「可进入方案书」状态（P0 全落、P1 全落、captain 补充价值点已落、A-3/A-5 留待方案书）。*