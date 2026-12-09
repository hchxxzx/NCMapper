# NCMapper `Default` 终端可行性分析

> 编号：REQ-20261209-01 ｜ 日期：2026-12-09 ｜ 状态：**草稿 v3（P0/P1 收口修订，待用户审阅后进方案书）**
> 评审要求：三路独立评审（deepseek / glm / qwen，不分工）已完成并汇总（synth-1，`REQ-20261209-01-feasibility-summary.md`）；本稿按汇总清单 ⑤ 节 P0/P1 + 用户裁决 A-1/A-2/A-4 收口修订。
> 本文所有「代码事实」均来自对仓库源码的核实（附文件:行号）；竞品部分**已用本地源码核实**（§5，Mapperly / Mapster / AutoMapper 三家）。
> **v3 改动**：① 竞品扩至三家（AutoMapper `NullSubstitute` 四面齐全含投影），结论从「行业共识 = 不值得」改为「样本分裂、无共识」（P0-1）；② 特性侧类型域按用户裁决 A-1 收口为「基元/string/enum/null」（P0-2）；③ 投影降级代价按「对级降级 + 多一次查询」重写，路线倾向留待 A-3（P0-3）；④ §7 重做触点表 + S/M/L + 保守/积极两路线总量（P0-4）；⑤ 立项判据按用户裁决 A-2 落「做（语义糖价值优先）」（P0-5）；⑥ 投影口径统一为「工厂支持 Condition 已核实 + ORM 方言已实测 CASE WHEN」（P0-6）；⑦ 特性命名按 A-4 双命名 `[MapDefault]`（P1-5）；⑧ 其余 P1 项（§4.1 引文语境、§4.2 候选 C、§4.5 判据修正、§6 风险补全、§3.1 降级两条腿等）。
> **A-3（投影路线）/ A-5（叠加处置）随方案书裁，本稿不定死**：§4.4 只落代价重写、倾向留待 A-3；§4.5 只落判据修正、选项留待 A-5。

---

## 0. 结论先行

| 维度 | 结论 |
|---|---|
| **是否需要** | **用户已裁「做」（语义糖价值优先，A-2）**。正方：可空→默认值语义直白、现状 `Convert + ??` 不直白（§1.1/§1.2）；反方：Default 不引入新能力（Convert 真超集，§1.3）、业务仓库实测映射配置内 null→常量回退 = 0 处（低频，A-2）。竞品样本分裂（AutoMapper 按成员做含投影 / Mapperly mapper 级内建 / Mapster 无，§5），**无行业共识可援引**。立项判据与权衡框架见 §4.3（R#/C# 分表）。 |
| **技术可行（已核实，§2）** | 源生成器与运行时表达式树双路径都能落地、双通道同步无技术障碍；投影侧「工厂支持 `Condition` 已核实（代码事实 `ProjectionExpressionFactory.cs:1739/1747/1839`）+ ORM 方言已实测 CASE WHEN（`temp/coalesce-probe`，EF Core/FreeSql 双证，§2.5）」。**但可行 ≠ 必要**——价值必要性是独立问题，已由用户裁决（A-2），不再交评审预设。 |
| **实现方式** | Fluent `.Default(常量)` + 特性 `[MapDefault(常量)]` **同步落地**（双命名，A-4），共用一套「null 判定 + 回退」发射内核；只支持编译期常量字面量；只处理 `null`；**特性侧类型域 = 基元/string/enum/null**（A-1），decimal/Guid/DateTime 走 Fluent 或 Convert。 |
| **待评审拍板** | ① 反向映射语义（§4.1）；② 与 Convert 的组合次序（§4.2）；③ Default 定位与立项判据（§4.3，**已裁「做」**）；④ Default 投影策略（§4.4，**倾向留待 A-3**）；⑤ Default 与 Convert 共存冲突（§4.5，**选项留待 A-5**）。完整决策点见 §4 表（5 项待拍板，本表此前漏列 ④⑤）。 |

---

## 1. 是否需要

### 1.1 场景与频率

「源字段为 null 时目标字段落默认值」是 DTO 映射的常见诉求（**频率证据见 §4.3：业务仓库实测为低频，立项依据是语义糖价值而非频率**）：

```csharp
// 特性侧 [MapDefault] 可实现的形态（A-1 类型域：基元/string/enum/null）
.Member(d => d.StudentName).From(s => s.NameMasked).Default("匿名")     // string ✅
.Member(d => d.ViewCount).From(s => s.ViewCount).Default(0)             // int ✅
.Member(d => d.Status).From(s => s.Status).Default(StatusEnum.Unknown)  // enum ✅
```

> **类型域边界（A-1）**：`DateTime` / `Guid` / `decimal` 不在特性侧 `[MapDefault]` 类型域内（既非常量表达式、也不在基元白名单，csc 实测 CS0182）；这些类型走 **Fluent `.Default(常量)`** 或 `Convert`。原 v2 示例 `.Default(DateTime.MinValue)` 已删（`DateTime.MinValue` 是 `static readonly`，既非编译期常量、DateTime 也不在特性侧白名单）。

### 1.2 现状替代方案及其不足

现状唯一出口是 `Convert` + 内联 lambda：

```csharp
.Member(d => d.StudentName).Convert(s => s.NameMasked ?? "匿名")
```

能覆盖，但语义不直白（回退逻辑埋进 `??`）、每个字段重复写 `??`、无声明式表达。NCMapper 自家 FAQ（`docs/zh-CN/how-to/faq.md:80`）就把「空值替换」按 AutoMapper 的 `.NullSubstitute()` 名字记成常见问题，给的方案是 `[Convert]` 静态方法内 `??`——**这正面承认了该诉求的存在，且承认现状只能用 Convert 间接表达**。

### 1.3 与 Convert 的重叠（正面处理——本分析的核心质疑）

**必须诚实承认：Default 与 Convert 功能重叠，Default 不引入任何 Convert 做不到的能力——但降级行为不同。**

- `Convert(s => s.X ?? 默认)` 与 `.Default(默认)` 产出完全相同的映射结果。
- **但 Convert 无条件触发投影降级**：`DegradationDetectorBase.cs:157` 见 `HasConverter` 即返回 "Convert" 类别 = 不可翻译（注释 :117 明写「HasConverter↔[Convert].RequiresDowngrade=true」），且降级是**对级**（:154 `foreach (var p in meta.Properties)` 命中即 return）→ 单字段 Convert 拖垮整个 DTO 的 `AsDto` + 多一次查询。**Default 的 `dst.X = src.X ?? c` 可投影**（CASE WHEN，不在不可翻译清单 :112-113 内——清单是 Mask/Convert/FromJson/Format/MapWhen/AfterMapping/BeforeMapping/SubclassDispatch/Compose/NoAutoMatch；已实测 EF Core/FreeSql 双证，§2.5）→ 不降级。
- 因此「是否需要 Default」**不是**「能不能做」的问题，而是「值不值得为这个特例单开一个终端」——**Default 不是纯冗余糖，是「避免降级的更优表达」**（积极路线下，§4.4）。

**收益 vs 成本权衡框架（R#/C# 分表，按 kb #1312 规范）**：

| 收益项 | 说明 | 兑现条件 |
|---|---|---|
| **R1 语义直白** | `.Default("匿名")` 一眼看出是 null 回退；`Convert(s => s.X ?? "匿名")` 要读 lambda 才知道 | 团队认可「声明式 > 内联 lambda」的可读性收益 |
| **R2 高频简化** | null 回退若高频，省掉每个字段的 `??` 样板有真实收益 | **兑现条件弱**：业务仓库实测映射配置内 null→常量回退 = 0 处（低频，§4.3） |
| **R3 避免 Convert 无条件降级代价（硬价值）** | 现状 null→常量回退只能写 `Convert(s => s.X ?? c)`，Convert 无条件触发整个 DTO 投影降级（对级，`DegradationDetectorBase.cs:154-157/214`）+ 多一次查询；`.Default(c)` 可投影不降级（CASE WHEN 已实测，§2.5）——**实际性能收益，不只是语义糖** | **积极路线下兑现**（§4.4，Default 核心价值）；保守路线下与 Convert 同代价（R3 = 0，失去 Default 意义） |
| **R4 差异化** | 补齐 AutoMapper `NullSubstitute` 的按成员声明式能力（NCMapper 自有 Convert 之外的语义糖） | 竞品样本分裂（§5），差异化价值取决于是否对标 AutoMapper |

| 成本项 | 说明 |
|---|---|
| **C1 双通道实现成本** | Fluent + 特性两套提取器 + 共用发射内核 + 物化/快照 + 诊断六处 + 测试门禁（§7 触点表） |
| **C2 投影降级成本** | 保守路线下单字段触发 → 整个 DTO 全部 `AsDto` 降级 → 多一次查询 + 列裁剪失效（§2.5/§4.4，对级降级 `DegradationDetectorBase.cs:154-166/214`） |
| **C3 认知负担** | Default 与 Convert 边界糊时，用户困惑「何时用 Default 何时用 Convert」 |
| **C4 API 面扩张** | 新增公共 API（`.Default()` + `[MapDefault]` + 诊断码 + 文档），维护成本随版本累积 |

**竞品佐证（§5 已核实，三家）**：AutoMapper **有**按成员的声明式 null 回退 `NullSubstitute`（配置面/特性面/CLR 面/投影面四面齐全，`ProjectionBuilder.cs:179-199` 投影路径也支持）；Mapperly **无逐成员** API 但有 **mapper 级**内建回退（`ThrowOnMappingNullMismatch=false` 时「tries to return a default value」，`MapperAttribute.cs:35-43`）；Mapster **无**专门 API（靠 `IgnoreNullValues` + 自定义 mapFunc）。**三家样本分裂：1 家按成员做（含投影）+ 1 家 mapper 级 + 1 家无 → 无行业共识可援引**，取舍看自身频率与语义糖价值（§4.3）。

### 1.4 本节立场：立项已裁，但判据如实写

必要性是**价值判断**。本草稿 v2 不预设结论、交三路评审；**v3 按用户裁决 A-2 落「做」**，但如实记录裁决依据，不把「库内 0 样本」当低频否决证据：

- **业务仓库实测**：`D:\OpenCode\NCMapper.Migrate.TestSources`（17638 个 `.cs`，6 个项目接入 NCMapper 1.0.9）映射配置内 null→常量回退 = **0 处**（低频）。
- **用户裁决**：硬价值（R3 避免 Convert 无条件降级代价）+ 语义糖价值（R1 语义直白 + R4 对标 AutoMapper `NullSubstitute`）> 频率证据（R2 弱）→ **裁「做」**。
- **不得**把「库内 0 样本」反推为「业务上低频、不该做」——库仓库内映射配置按定义稀疏，0 是必然，不构成否决证据（汇总 D-3/③A-2）。

---

## 2. 是否可行（代码可行性）

### 2.1 源生成器路径（编译期）

挂载链路仿照现有「配置段终端」（Mask/Format/FromJson/MapTree），**挂载链路零新范式**（非挂载链路有新形态：投影可翻译性、类型域分档，见 §2.5/§2.3）：

| 环节 | 落点 | 现状参照 |
|---|---|---|
| 提取器 | `FluentExtractor` 加 `case "Default"`，声明写入 `FluentDeclaration` 新槽位 | `case "Mask"`/`case "Format"`（FluentExtractor.cs:413/423） |
| 声明承载 | `FluentDeclarationKind` 加 `Default`；`FluentDeclaration` 加默认值字段 | 现有槽位 SrcSegments（FluentExtractor.Declarations.cs:318）/MaskType（:321）/FormatString（:343） |
| 物化 | `MappingSnapshotBuilder` 把默认值写进 `PropertyMappingSnapshot` 新字段 | `pm.MaskType = declared.MaskType`（MappingSnapshotBuilder.cs:1207） |
| 发射 | `CodeGenerator.Mapping` 发「null 判定 + 回退」表达式 | Convert 发射 `BuildStaticConverterCall`（CodeGenerator.Mapping.cs:1632） |
| 投影降级 | **两条腿**：① 编译期特性自声明 `IProjectionPolicy.RequiresDowngrade`（`IProjectionPolicy.cs:8-16`，未实现触发默认降级安全网）；② 运行期能力位扫描 `DegradationDetectorBase.ClassifyUntranslatableDeclaration` 加 `"Default"` 分类 | `if (p.HasConverter) return "Convert"`（DegradationDetectorBase.cs:157）；`RequiresDowngrade` 自声明先例见 `ConvertAttribute.cs:12` |
| 诊断码 | 新增（类型不符 / 源不可达 / 与 Ignore 矛盾 / 源非可空死配置等），**新编号**（与 F23/F24 同属 Fluent 诊断族、非复用；F 族登记面六处：描述符 + Register + resx×2 + Designer.cs + AnalyzerReleases.Unshipped.md + rules.md，`DiagnosticDescriptors.Fluent.cs:675`） | NCMAP_F23/F24 已占（`DiagnosticDescriptors.Fluent.cs:252/267`） |

**关键**：发射内核「null 判定 + 回退」是**单一事实源**，Fluent 与特性两通道共用——这点能省一半实现成本。**但此声称有风险**：kb #1250（REQ-20261208-03，挂账）正是「属性通道与 Fluent 通道 [Convert] 采集两份并存、措辞称共用同一内核」的先例，开卡验收须含**结构性断言/测试**（两通道物化产物走同一发射函数），不得只写注释声明（§6）。

### 2.2 运行时表达式树路径（反射映射）

NCMapper 有双引擎：源生成器（AOT 友好）+ 运行时表达式树（`MapperBase` → `ExpressionBuilder.BuildMapBody`，ExpressionBuilder.cs:118）。

- 现状 `[Convert]` 在运行时引擎下走 `ConvertStrategy`/`ConvertUsingStrategy`（`Strategies/ConvertStrategy.cs:19`、`ConvertUsingStrategy.cs:19`），已核实可用。
- `Default` 的表达式构造比 Convert 更简单：表达式树里发一个 `Condition(源值 != null, 源值, 默认常量)` 节点即可，**无需解析静态方法**。
- **但接入面另有一整套（成本同量级）**：运行时三件套须同步——① `AssignmentKind` 枚举加 `Default` 槽（`Shared/assignmentplan.cs:13`）；② `AssignmentStrategyResolver` 槽位数组按枚举定长注册，漏注册 → Resolve 返回 null → 属性静默跳过赋值（`Strategies/AssignmentStrategyResolver.cs:36-52`，:50 原文）；③ `AssignmentPlanner` 规则表同步（`Shared/assignmentplanner.cs:12-31`，A 链 8 步）+ 新策略类（仿 `ConvertStrategy`）。
- 运行时路径带 `[RequiresDynamicCode]`/`[RequiresUnreferencedCode]`（AOT 不支持），与 Convert 同口径——**Default 在 AOT 下同样只能走源生成器**，这不是新增限制。

**结论**：反射映射路径可行，表达式构造比 Convert 轻，但接入面（三件套 + 策略类）成本与 Convert 同量级。

### 2.3 双通道同步实现（按类型域分档，A-1）

按用户裁定：**Fluent `.Default()` 与特性 `[MapDefault]` 一同实现，不存在一先一后**（双命名，A-4）。

理由：`MapCtorParam` 之所以能当「Fluent 独有」先例，是因为它有技术硬限制（两点注入无法用编译期常量特性表达）；而 `Default` 用特性表达得出来（默认值本就是编译期常量），没有理由只做 Fluent。

- 提取器：`FluentExtractor`（`.Default()`）+ `MappingExtractor`（`[MapDefault]` 特性采集）各一套。
- 发射内核共用（§2.1）。
- **等价门禁改「按类型域分档」**（不再声称逐点完全等价）：

| 类型域 | Fluent `.Default()` | 特性 `[MapDefault]` | 等价性 |
|---|---|---|---|
| 基元（int/long/bool/char/float/double 等） | ✅ 常量 | ✅ 常量 | **逐点等价**（A-xx 门禁锁定） |
| string | ✅ 常量 | ✅ 常量 | **逐点等价** |
| enum | ✅ 常量 | ✅ 常量（枚举成员是编译期常量） | **逐点等价** |
| null | ✅ | ✅ | **逐点等价** |
| decimal / Guid / DateTime / 任意 struct | ✅ 常量（Fluent 无特性实参限制） | ❌ **不支持**（CS0182：既非常量、也不在基元白名单） | **按类型域分档**：特性侧走 Fluent 或 Convert，A-xx 允许差异栏登记（先例 `dual-channel.md:146`「Fluent 独有 / Attribute 侧保留」能力差异面） |

> **A-1 裁决**：特性侧类型域 = 基元/string/enum/null；decimal/Guid/DateTime 走 Fluent 或 Convert。两通道表达力差异是**有意设计**（特性实参的 C# 语言限制），不是缺陷；A-xx 等价门禁只锁定「逐点等价」的四档，decimal/Guid/DateTime 档登记为允许差异。

### 2.4 投影降级（按路线，A-3 待裁）

`Default` 是 CLR 路径（null 判定 + 回退）。**是否降级取决于投影路线（§4.4，倾向留待 A-3）**：

- **保守路线**（与 Convert 同口径）：Default 加入降级判定 → 投影下无条件降级，走二步映射（先查后内存映射），Default 在内存阶段生效，语义不丢。
- **积极路线**（保留可投影）：Default 不加入降级判定，投影工厂翻译 `CASE WHEN`/`COALESCE` → 投影下直接 SQL，不降级（§2.5 已实测 ORM 方言支持）。

> v2 此节写「**必须降级**」与 §2.5「**不一定降级**」正面对冲（汇总 C-7）；v3 改为「按路线」，路线选择交 A-3。降级判定其实是**两条腿**（编译期特性自声明 + 运行期能力位扫描，§2.1），v2 §2.1 只列运行期、§3.1 只写编译期，两处没对上，v3 已对齐。

### 2.5 Default 的投影可翻译性（与 Convert 的关键区别）

**Default 不一定降级——它与 Convert 有本质区别。**

- **Convert 为什么降级**：Convert 是任意值变换（调用静态方法/lambda），SQL 无法翻译任意图灵完备的变换，`DegradationDetectorBase.ClassifyUntranslatableDeclaration` 见到 `HasConverter` 即强制降级（DegradationDetectorBase.cs:157）。
- **Default 为什么可能不降级**：Default 语义是「null → 常量回退」，对应 SQL 标准 `COALESCE(src.X, default)` / `CASE WHEN src.X IS NULL THEN default ELSE src.X END`——**可翻译**。投影表达式工厂已支持 `Expression.Condition`（ProjectionExpressionFactory.cs:1739/1747/1839 现用于导航 null 保护），技术上能把 Default 翻成 Condition/COALESCE 节点。

**ORM 方言已实测（`temp/coalesce-probe`，EF Core/FreeSql 双证）**：

| ORM | 探针表达式 | 实测 SQL |
|---|---|---|
| EF Core | `x.Name != null ? x.Name : "FALLBACK"` | `SELECT CASE WHEN "i"."Name" IS NOT NULL THEN "i"."Name" ELSE 'FALLBACK' END`（`ToQueryString`） |
| FreeSql | 同上 | `SELECT case when a."Name" IS NOT NULL then a."Name" else 'FALLBACK' end`（`ToSql`） |

> 集成测试工程已引 `FreeSql.Provider.Sqlite` + `Microsoft.EntityFrameworkCore.Sqlite`（`NCMapper.IntegrationTests.csproj:22-30`），单表 `AsDto` 双 ORM 实测环境齐备——v2「本地无 ORM 实测环境」是事实错误（汇总 C-4），v3 已撤销并贴实测 SQL。

**AutoMapper 投影边界参考（免费给的判据）**：AutoMapper `NullSubstitute` 投影路径的适用条件是「源须 `MemberExpression` 且可空/string」（`ProjectionBuilder.cs:199`：`resolvedSource is MemberExpression && (resolvedSource.Type.IsNullableType() || resolvedSource.Type == typeof(string))`）。Default 积极路线翻译 `CASE WHEN` 时应参照此边界——**源非可空时 Default 恒不触发**（§6 补诊断），投影翻译也应只对可空/string 源发 Condition。

**是否降级是设计决策（§4.4，倾向留待 A-3）**：

| 路线 | 做法 | 代价 |
|---|---|---|
| 保守（与 Convert 同口径） | Default 加入降级判定 → 无条件降级，投影下二步映射 | **单字段触发 → 整个 DTO 全部 `AsDto` 降级 → 多一次查询 + 列裁剪失效**（对级降级：`DegradationDetectorBase.cs:154-166` foreach 命中即 return，入口 `Evaluate(sourceType, targetType)` :214；「多一次查询」见 `orm-degradation.md:149`） |
| 积极（保留可投影） | 不加入降级判定 + 投影工厂翻译 COALESCE → 不降级 | 复杂（动投影工厂 + 降级判定 + FreeSql IIF 缺口须先补，§6），但投影下直接 SQL，性能优 |
| 第三条（命中投影即报诊断拒绝） | Default 标注的属性若出现在投影 DTO → 编译期/运行期报诊断拒绝 | 最清晰但最激进，违背「一套配置处处生效」取舍（`orm-degradation.md:148`「报错当前未采用」） |

---

## 3. 实现方式

### 3.1 API 形态（双命名，A-4）

**Fluent 侧**（挂在 `MemberHead`/`MemberConfig` 配置段，From 之后叠加）：

```csharp
public MemberConfig<TSource, TTarget, TProp> Default(TProp defaultValue, bool overrideIgnore = false) => new();
```

**特性侧**（新增独立特性 `[MapDefault]`，**不复用 `[MapProperty]`**——后者语义是「来源声明」，塞默认值会职责混淆；**不叫 `[Default]`**——三重撞车：① 仓库已有 `MapDefaultsAttribute`（程序集级全局映射默认配置，`MapDefaultsAttribute.cs:1-12`）；② 仓库特性族统一 `Map*` 前缀（`attributenames.cs:12-102`）；③ BCL 有 `System.ComponentModel.DefaultValueAttribute`）：

```csharp
[AttributeUsage(AttributeTargets.Property)]
public sealed class MapDefaultAttribute : Attribute, IProjectionPolicy
{
    public object DefaultValue { get; }              // 编译期常量
    public bool RequiresDowngrade => /* 待 §4.4 拍板（A-3）：保守=true / 积极=false */;
    public MapDefaultAttribute(object defaultValue) => DefaultValue = defaultValue;
}
```

> v2 骨架把 `RequiresDowngrade => true` 写死，与 §4.4「投影策略待拍板」冲突（汇总 C-7）；v3 改占位，路线选择交 A-3。

### 3.2 默认值形态：只支持编译期常量字面量（按 A-1 类型域收口）

- 特性实参**必须**是编译期常量（C# 语言限制），`[MapDefault(DateTime.Now)]` 编译不过。
- 为双通道一致，Fluent 侧 `.Default()` 也**只支持常量/字面量**；表达式回退（`Default(() => DateTime.Now)`）一律走 `Convert`。
- **特性侧类型域 = 基元/string/enum/null**（A-1）：decimal/Guid/DateTime/任意 struct 在特性侧写不出来（csc 实测 CS0182），走 Fluent `.Default(常量)` 或 Convert。
- 这条被特性侧实参限制 + 类型域白名单**自动锁死**，无需额外争论。

### 3.3 类型约束（按 A-1 归一）

- **Fluent 侧**：`Default(value)` 的 `value` 类型必须 **== 目标字段类型（TProp）**，不符报防呆诊断。
- **特性侧**：`==` 强校验在特性侧做不到（`[MapDefault(1.5)]` 对 decimal 属性编译过、但装箱类型是 double）；改为「**可隐式常量转换归一后写入，归一失败报诊断**」。
- **可空值类型边界**：目标 `int?` + `Default(int)` 的匹配与拆箱须明确——`Default(0)` 对 `int?` 属性应归一为 `0`（int→int? 隐式），报诊断的阈值是「归一失败」而非「字面类型不等」。

### 3.4 触发条件：只处理 null

只处理 `null`（与 `??` 语义一致）；空串 `""` 不算「无值」，需要空串回退走 `Convert`。这条要写进文档与诊断，防止用户误以为空串也回退。

### 3.5 与 Convert 的边界（防职责蚕食）

| 场景 | 用谁 |
|---|---|
| null → 常量回退 | **Default** |
| null → 计算值回退（`?? s.Fallback`） | Convert |
| 空串 → 回退 | Convert |
| 任意类型变换（DateTime→string 等） | Convert |
| 多字段组合 | Convert（T2/T3） |

**Default 是 Convert 的真子集快捷方式，但不是冗余糖**：凡 Default 能表达的，Convert 都能表达；凡 Convert 能表达的，Default 不一定能。**关键差异在降级**——Convert 能表达 null 回退但**无条件吃降级**（`DegradationDetectorBase.cs:157`，对级拖垮整个 DTO）；Default 能表达 null 回退且**可投影不吃降级**（CASE WHEN，积极路线下，§2.5/§4.4）。所以 Default 是「避免降级的更优表达」，不是纯语义糖。文档与诊断要明示这条边界，防止用户用 Default 硬套复杂场景。

> **「真子集 ↔ 允许叠加」的逻辑矛盾（汇总 D-7）**：若严格为真子集，同字段同时写 Convert 与 Default，Default 必然冗余。§4.5 的判据须从「Convert 内部有无 `??`」改为「**Convert 输出是否可能为 null**」（这才是 Default 的触发条件）；处理选项（允许/禁止/定次序）留待 A-5。

---

## 4. 关键决策点

| # | 决策点 | 状态 | 结论 / 待拍板内容 |
|---|---|---|---|
| 1 | 双通道 | **已定** | Fluent + 特性同步实现，**按类型域分档等价**（基元/string/enum/null 逐点等价；decimal/Guid/DateTime 特性侧不支持，A-1） |
| 2 | 默认值形态 | **已定** | 只支持编译期常量字面量（特性实参限制 + 类型域白名单自动锁死） |
| 3 | 触发条件 | **已定** | 只处理 null，空串走 Convert |
| 4 | 类型约束 | **已定** | Fluent 侧 `==` 强校验；特性侧「可隐式常量转换归一」；可空值类型边界归一（A-1） |
| 5 | **特性命名** | **已定（A-4）** | Fluent `.Default()` / 特性 `[MapDefault]`（双命名，避开三重撞车） |
| 6 | **立项** | **已定（A-2）** | 用户裁「做（语义糖价值优先）」；频率证据弱但语义直白价值优先 |
| 7 | **反向映射** | **待评审拍板** | 见 §4.1 |
| 8 | **与 Convert 组合次序** | **待评审拍板** | 见 §4.2 |
| 9 | **Default 投影策略** | **待用户裁（A-3）** | 见 §4.4（三路线代价已列，倾向留待 A-3） |
| 10 | **Default 与 Convert 共存冲突** | **待用户裁（A-5）** | 见 §4.5（判据已修正，选项留待 A-5） |

### 4.1 反向映射语义（待拍板）

**引文语境更正（汇总 D-5）**：v2 引 `ReversePlanner.cs:121`「反向映射恒无条件赋值」当作反向一般规则，属**截断引用**。原文（`ReversePlanner.cs:118-121`）是「**条件守卫反向剥离**——反向派生 pm 一律不复制条件四字段……[MapWhen]/.MapWhen 声明语义绑定正向方向（真才映射的过滤语义不随反向翻转），反向映射恒无条件赋值」。这句话的适用对象是**条件四字段**，意思是「反向不携带 MapWhen 条件 → 所以反向赋值无条件」，**不是**「反向对任何声明都无条件写」。

**反向实际有三套选择规则**（逐处核实）：

| 声明 | 反向处置 | 诊断码 | 来源 |
|---|---|---|---|
| `[MapWhen]` | 反向剥离条件四字段（恒无条件赋值） | — | ReversePlanner.cs:118-121 |
| `[MapFormat]` | 反向不赋值（跳过） | NCMAP046（Fluent 侧 NCMAP_F67） | ReversePlanner.cs:145-166；reverse-mapping-semantics.md:139-147 |
| `[Convert]` | 反向不消费（需 `[ConvertBack]` 才反向写回） | NCMAP033 | ReversePlanner.cs:256-260 |
| ToEntity 忽略清单 | 反向跳过 | NCMAP013 | reverse-mapping-semantics.md:178-205 |

`Default` 反向消费技术可行（翻转时携带默认值字段、发「DTO null → 实体默认值」），但须选一套先例：

| 方案 | 反向行为 | 代价 |
|---|---|---|
| **正向专属**（与 MapWhen 剥离同构） | 反向不消费 Default，需反向回退用 ConvertBack | 无新冲突；**须指定一个反向诊断码**（现有惯例 NCMAP046/033 有码，Default 反向「不消费」也该有码） |
| 双向消费 | DTO null 时实体落默认值 | 打破「反向不携带条件四字段」的剥离惯例，且阻止「显式把实体字段清空为 null」的更新场景 |

**倾向**：正向专属（依据换为「与 MapWhen 剥离同构」，而非 v2 的「符合方向门惯例」）。但这是语义决策，交评审拍板。

### 4.2 与 Convert 的组合次序（待拍板）

同字段段 `From + Default + Convert` 三者叠加时的次序。**候选不等权（汇总 D-6）**：

- **候选 A**：来源取值 → Default 回退 → Convert 变换 → 赋值（先回退再变换）。**需改 `[Convert]` 优先铁律**——`CodeGenerator.Mapping.cs:1623-1626` 原文「`[Convert]` 自定义转换器 — **优先于所有其他转换路径**。必须最先判断」；且与 `:1634-1640`「`[Convert]` + `[Mask]` 共存：**先转换再脱敏**」方向相反。
- **候选 B**：来源取值 → Convert 变换 → Default 回退 → 赋值（先变换再回退）。与既有组合序一致（变换之后再做后续加工）。
- **候选 C**（v2 缺，汇总 D-6 补）：同字段有 Convert 则 Default 不参与（Default 仅在无 Convert 时生效）。这是 §3.5「Default 是 Convert 真子集」的自然推论。

差异在「源为 null 时」：候选 A 是「null→默认值→再 Convert(默认值)」；候选 B 是「null→Convert(null)→再判回退」；候选 C 是「有 Convert 则 Default 静默失效」。

> **运行时侧须同步**：改发射端不够，`Shared/assignmentplanner.cs:12-31` 的规则表（A 链 8 步）也要同步（汇总 D-6 补充）。需评审定一个并写进文档。

### 4.3 Default 定位与立项判据（已裁「做」，A-2）

§1.3 已论证：Default 与 Convert 重叠，不引入新能力，正当性押在 R#/C# 权衡（§1.3 分表）。竞品样本分裂（§5），无行业共识可援引。

**立项裁决（用户，A-2）**：**做（语义糖价值优先）**。

| 判据维度 | 证据 | 裁决 |
|---|---|---|
| 频率（R2） | 业务仓库 `D:\OpenCode\NCMapper.Migrate.TestSources`（17638 `.cs`，6 项目接入 NCMapper 1.0.9）实测映射配置内 null→常量回退 = **0 处**（低频） | 频率证据**弱** |
| **避免降级代价（R3，硬价值）** | 现状 null→常量回退只能写 Convert，Convert 无条件触发整个 DTO 投影降级（对级 `DegradationDetectorBase.cs:154-157/214`）+ 多一次查询；Default 可投影不降级（CASE WHEN 已实测，§2.5） | **强**（积极路线下兑现，§4.4） |
| 语义直白（R1） | `.Default("匿名")` vs `Convert(s => s.X ?? "匿名")`；FAQ（faq.md:80）正面承认该诉求 | **强** |
| 差异化（R4） | AutoMapper `NullSubstitute` 按成员声明式回退有先例（§5.3） | **中** |
| 成本（C1-C4） | §7 触点表（保守路线 S/M/L + 总量） | 可控 |

**裁决理由**：硬价值（R3 避免 Convert 无条件降级代价）+ 语义糖价值（R1 语义直白 + R4 对标 AutoMapper）> 频率证据（R2 弱）→ 用户裁「做」。**不得把「库内 0 样本」当低频否决证据**——库仓库内映射配置按定义稀疏，0 是必然，不构成否决（汇总 D-3/③A-2）。已知唯一实例：kb #1299（挂账，「Fluent 添加 Default 终端」）。

**判据可执行性修正（汇总 C-3）**：v2「grep `??` 在映射配置/DTO 赋值的密度」在本仓库必然 0 样本（库仓库），判据不可执行；v3 改为「业务仓库 grep（路径已由用户给：`NCMapper.Migrate.TestSources`）+ 代理指标（FAQ 被问频次 / 迁移用户量级 / issue 检索）」，且「无证据 = 挂账」而非「= NO」。

### 4.4 Default 投影策略（待用户裁，A-3）

§2.5 已论证 Default 语义可投影（CASE WHEN，ORM 方言已实测），与 Convert（恒降级）不同。投影策略**三选一**（代价已按「对级降级 + 多一次查询」重写，汇总 P0-3）：

- **保守路线**：Default 加入 `ClassifyUntranslatableDeclaration` 降级判定，与 Convert 同口径无条件降级。投影下走二步映射，Default 在内存阶段生效。**代价**：单字段触发 → 整个 DTO 全部 `AsDto` 降级 → 多一次查询 + 列裁剪失效（对级降级 `DegradationDetectorBase.cs:154-166/214`；「多一次查询」`orm-degradation.md:149`）。**适用**：投影非主场景、首版降复杂度。
- **积极路线**：Default 不加入降级判定，投影表达式工厂新增 Default → CASE WHEN/Condition 翻译，投影下直接 SQL 不降级。**代价**：动投影工厂 + 降级判定 + **FreeSql IIF 缺口须先补**（§6，`FreeSqlNullGuardStripVisitor.cs:9-11` 判据②要求 IfTrue 为 null 常量，Default 的 IfTrue 是非 null 常量 → 不被剥除）+ ORM 方言核实（已实测 CASE WHEN，§2.5）。**适用**：投影是主场景、列表页性能敏感。
- **第三条（命中投影即报诊断拒绝）**：Default 标注的属性若出现在投影 DTO → 报诊断拒绝。**代价**：最清晰但最激进，违背「一套配置处处生效」取舍（`orm-degradation.md:148`「报错当前未采用」）。**适用**：愿为投影正确性牺牲配置通用性。

**路线价值对比（Default 的核心价值所在）**：

| 路线 | 投影降级行为 | 对 Default 的意义 |
|---|---|---|
| 保守 | Default 也走降级检测 → 与 Convert 同代价（整个 DTO 降级 + 多一次查询） | **失去 Default 的意义**——Default 相对 Convert 的唯一硬价值（避免降级，R3）归零，只剩语义糖（R1） |
| 积极 | Default 走投影 CASE WHEN → 不降级 | **Default 的核心价值兑现**——避免 Convert 无条件降级代价（R3），这是 Default 不是冗余糖的根本依据（§1.3/§3.5） |
| 第三条 | 命中投影即拒绝 | Default 在投影场景不可用，价值同样受损 |

**倾向**：**支撑积极路线，但最终交 A-3（用户裁），本稿不定死**。理由：积极路线是 Default 核心价值（避免降级，R3）的唯一兑现路径；保守路线下 Default 与 Convert 同代价，「单开终端」的立项理由（A-2 裁「做」所依据的硬价值）就塌了一半。v2 倾向「先保守」建立在「浪费 Default 的可投影性」这个小算盘上，未计入对级降级代价与 R3 硬价值；v3 代价已重写、价值对比已列，倾向积极但**不代拍**——A-3 是用户裁决项（汇总 ③A-3），且积极路线有 FreeSql IIF 缺口前置成本（§6），须用户权衡。

### 4.5 Default 与 Convert 共存的冲突处理（待用户裁，A-5）

**尖锐案例**：同字段段同时声明 Convert（内部可能已做 null 回退）与 Default：

```csharp
.Member(d => d.Name).From(s => s.Name)
    .Convert(s => s.Name ?? "默认")   // Convert 内含 ?? 回退
    .Default("兜底")                   // 又声明 Default 回退
```

**判据修正（汇总 D-7/P1-4）**：v2 问「Convert 内部是否含 null 回退」——**问错了问题**。Convert 是任意 lambda/方法，源生成器无法静态分析它内部有没有 `??`；正确的问题是「**Convert 的输出是否可能为 null**」（这才是 Default 的触发条件）。两者都静态不可判，但前者才是正确问题。

**两个子问题**：

1. **次序决定结果**（与 §4.2 联动）：候选 A/B/C 结果不同（§4.2），次序必须定死并写进文档。
2. **「Convert 输出是否可能为 null」机器判不了**：所以「Convert 已处理 null → Default 冗余」这个判据**无法机器报错**。

**处理选项（留待 A-5）**：

| 选项 | 做法 | 代价 |
|---|---|---|
| ① 定次序 + 文档约定 | 定死 §4.2 次序，文档明示「Convert 输出可能为 null 时勿再叠 Default」 | 简单，但靠用户自觉，误用无信号 |
| ② 共存报 Info/Warning | 同字段 Convert+Default 共存即报提示（不阻断） | 有信号，但纯变换 Convert+Default 正交共存时会误报噪音 |
| ③ 禁止共存 + 可豁免 | 同字段 Convert 与 Default 互斥，编译期 Error；显式豁免可解 | 最清晰，但误伤「Convert 纯变换 + Default null 回退」的正交组合（候选 C 下确有正交用例） |

**倾向**：**留待 A-5（用户裁）**。v2 倾向「选项 ① 为主 + 可选 ②」；汇总 D-7 指出 R1 倾向「③ 变体：默认禁止 + Warning 可豁免」。评审内部不一致，且这是语义决策，本稿不代拍，只落判据修正（「Convert 输出是否可能为 null」）。

---

## 5. 竞品对照（已用本地源码核实，三家）

> 核实来源：`D:\Code\2026\Mapperly`（Riok.Mapperly）、`D:\Code\2026\Mapster`（Mapster）、`D:\Code\2026\AutoMapper`（AutoMapper）本地源码。每条附文件:行号。

### 5.1 Mapperly（Riok.Mapperly）——无逐成员 API，有 mapper 级内建回退

| 能力 | 事实 | 来源 |
|---|---|---|
| null 赋值策略 | `AllowNullPropertyAssignment`（默认 true：源 null 且目标允许 null 则赋 null；false 则永不赋 null） | MapperAttribute.cs:54-60 |
| 非空目标收 null | `ThrowOnPropertyMappingNullMismatch`（true 抛 ArgumentNullException；false 忽略赋值） | MapperAttribute.cs:46-51 |
| **mapper 级内建回退** | `ThrowOnMappingNullMismatch=false` 时「the mapper **tries to return a default value**: string.Empty / default / new()」——**mapper 级**内建默认值回退（非逐成员） | MapperAttribute.cs:35-43 |
| 常量映射 | `MapValueAttribute(target, value)`——映射**固定常量**到目标成员（值须与目标同类型），**非 null 回退** | MapValueAttribute.cs:16-33 |
| 逐成员默认值回退 | **无声明式 API**，靠用户自定义映射方法（`UserMappingAttribute` / 部分方法）间接实现 | — |

**结论（修正）**：Mapperly **无逐成员**声明式回退 API（主结论成立），但**有 mapper 级内建回退**（`ThrowOnMappingNullMismatch=false`）——v2「Mapperly 的 null 哲学是允许/抛异常，不是回退默认值」被证伪一半（汇总 B-1）：竞品承认这需求存在，只是没做到逐成员粒度。这条**反向支撑正方**。

### 5.2 Mapster——无专门「null→默认值」API

| 能力 | 事实 | 来源 |
|---|---|---|
| 忽略 null | `IgnoreNullValues`（true 则 null 值不映射） | BaseAdaptAttribute.cs:31-34；AdaptAttributeBuilder.cs:149-151 |
| 自定义映射 | `PropertySettingBuilder.Map(member, mapFunc)`——用户 lambda 自定义映射函数 | PropertySettingBuilder.cs:82-88 |
| 忽略属性 | `PropertySettingBuilder.Ignore(member)` | PropertySettingBuilder.cs:33-37 |
| 默认值回退 | **无声明式 API**，靠 mapFunc / BeforeMapping·AfterMapping 钩子间接实现 | — |

**结论**：Mapster 的 null 哲学是「忽略 null」，默认值回退靠用户自定义函数。

### 5.3 AutoMapper——有按成员的声明式 null 回退（含投影路径）

| 能力 | 事实 | 来源 |
|---|---|---|
| 配置面 | `NullSubstitute(object nullSubstitute)`——源成员解析为 null 时替换为自定义值 | IMemberConfigurationExpression.cs:297 |
| 特性面 | `[NullSubstitute(value)]`——按成员标注，须配合 `[AutoMap]` | NullSubstituteAttribute.cs:10-20 |
| CLR 面 | `NullSubstitute` → `Coalesce(sourceExpression, ToType(Constant(memberMap.NullSubstitute), ...))` | ExpressionBuilder.cs:178-179 |
| **投影面** | `ProjectTo` 路径也支持：判据「源须 `MemberExpression` 且可空/string」 | ProjectionBuilder.cs:179-199（:199 判据原文） |

**结论**：AutoMapper **有**按成员的声明式 null 回退 `NullSubstitute`，且**投影路径也支持**——这是 v2 漏掉的第三家，直接推翻「行业共识 = 不值得单开终端」（汇总 D-1）。NCMapper 自家 FAQ（faq.md:80）就按 AutoMapper 名字记此问题。

### 5.4 对 NCMapper 的启示（样本分裂，无共识）

1. **三家样本分裂**：AutoMapper 按成员做（含投影）+ Mapperly mapper 级内建 + Mapster 无 → **无行业共识**可援引。v2「行业共识 = null 回退是转换特例、不值得单开终端」不成立；「逆行业共识」这个负资产定性也不成立。取舍看自身频率与语义糖价值（§4.3）。
2. **NCMapper 已有 Convert**（等价于竞品的自定义转换能力），Default 不补能力空白，只补「语义直白」+ 对标 AutoMapper `NullSubstitute` 的按成员声明式形态。这支持「Default 定位语义糖」的判断（§4.3）。
3. **竞品的 null 处理哲学各异**（AutoMapper 回退 / Mapperly 允许或 mapper 级回退 / Mapster 忽略）——若 NCMapper 做 Default 回退，要与现有反向语义（§4.1）协调，避免引入第四种 null 哲学。
4. **AutoMapper 投影边界参考**：源须 `MemberExpression` 且可空/string（`ProjectionBuilder.cs:199`）——Default 积极路线翻译 CASE WHEN 时应参照（§2.5）。

---

## 6. 风险与坑（开卡时必须覆盖）

| 风险 | 来源 | 处置 |
|---|---|---|
| **init-only 目标回退值被丢弃** | REQ-20261208-04 刚修过 Convert 在初始化器路径被静默丢弃的坑 | Default 的回退赋值必须在初始化器路径正确发射，别重蹈 |
| **required 成员可达集** | kb #1213（源生成器对 required 成员 DTO 生成不可编译代码 CS9035，已收口；v2 引「REQ-20261207-05」无源，汇总 D-9 改 kb #1213） | required + init-only 的可达集判定要带上 Default（参考豁免门） |
| **Fluent 对里属性级特性不生效** | REQ-20261207-10（Fluent 通道下属性级 [Convert] 静默无效） | `[MapDefault]` 必须继承同一行为——Fluent 对里标 `[MapDefault]` 要么静默无效要么报错，不能假装生效；写进诊断/文档 |
| **`[MapDefault]` 不进 NCMAP019 家族清单 → 静默失效** | `MappingExtractor.cs:1812-1823` `IsMappingAttributeClass` 硬编码清单当前 **12 项**（注释仍写「十项」，已漂移）；`NCMAP019` 靠它判定「映射配置特性无锚」 | **漏改 = 无锚 `[MapDefault]` 不被编译期拦截、标注静默无效**（重演 REQ-20261207-10 那种静默失效）；开卡必改家族清单 + `attributenames.cs` 加全名常量 |
| **与 MapWhen 组合（层次次序未定）** | `advanced.md:37` 明写「守卫看到的是**转换前**的源字段值」；Default 插在守卫前还是后，谓词观察值不同，行为分叉 | 须定义「Default × MapWhen 层次次序」+ 把 Default 进「条件假时的结果」三行表（`advanced.md:27-33`：新建保初始化器值 / 更新保 dst 既有值 / 构造器落 default）；反向先例：MapWhen 反向剥离（§4.1） |
| **FreeSql IIF 缺口（积极路线前置）** | `FreeSqlNullGuardStripVisitor.cs:9-11` 判据②要求 `IfTrue` 为 **null** 常量；Default 的 `IfTrue` 是非 null 常量 → 不被剥除 | 积极路线前必须做 FreeSql 探针，证明能翻 `CASE WHEN src IS NOT NULL THEN src ELSE 常量` 形态，否则是「又一个只在某个 provider 上炸的 IIF」 |
| **「发射内核 1 套共用」名不副实** | kb #1250（REQ-20261208-03，挂账）：「属性通道与 Fluent 通道 [Convert] 采集两份并存、措辞称共用同一内核」 | 开卡验收须含**结构性断言/测试**（两通道物化产物走同一发射函数），不得只写注释声明 |
| **与 Ignore 矛盾** | §2.1 诊断码行自己列了「与 Ignore 矛盾」，v2 §6 风险表没收（汇总 P2-3） | 同字段 `.Default()` + `.Ignore()` 共存须报诊断（一个要回退一个要忽略，语义冲突） |
| **源非可空 → 恒不触发的静默 no-op** | `int → int` 上写 `.Default(0)` 永不触发（源非可空，null 判定恒假） | 诊断清单加「源不可空 → Default 死配置」Info 级；文档明示 |
| **Default × Mask/Format/FromJson/MapTree 组合面未定** | `FluentExtractor.cs:906-923` F59 真冲突表只有四组（Ignore×一切、脱敏/格式化×树递归、脱敏×JSON、格式化×JSON），Default 是第五个槽还是新一类没定 | 须明确答案：叠加合法 / 互斥 / 未定义；「源 null → Default 常量 → 该常量是否再过 Mask/Format」必须回答 |
| **空串误判** | — | 只处理 null，空串不回退；文档+诊断明示 |
| **职责蚕食** | §1.3 重叠 | 文档/诊断明示 Default 只吃 null→常量，复杂场景走 Convert（§3.5） |

---

## 7. 实现成本评估（触点表 + S/M/L + 两路线总量）

**双通道同步落地触点表**（S=小/M=中/L=大；路线归属：保=保守路线、积=积极路线、共=两路线共用）：

| # | 触点 | 通道 | S/M/L | 路线 | 证据 / 备注 |
|---|---|---|---|---|---|
| 1 | FluentExtractor 加 `case "Default"` + 声明槽位 | Fluent | M | 共 | FluentExtractor.cs:413/423 参照；FluentDeclaration 新字段 |
| 2 | MappingExtractor `[MapDefault]` 特性采集 | 特性 | M | 共 | 仿 `[Convert]` 采集链 |
| 3 | `attributenames.cs` 加 `MapDefault` 全名常量 | 特性 | S | 共 | attributenames.cs:12-102（Map* 前缀族） |
| 4 | **NCMAP019 家族清单加 `MapDefault`** | 特性 | S | 共 | **漏了会让特性通道静默失效**；MappingExtractor.cs:1812-1823（当前 12 项，注释漂移「十项」） |
| 5 | 发射内核「null 判定 + 回退」表达式（共用） | 双 | L | 共 | CodeGenerator.Mapping 发 Condition；单一事实源，须结构性断言防「名不副实」（kb #1250） |
| 6 | `PropertyMappingSnapshot` 加默认值字段 + `SnapshotMetadataEmitter` 携带 | 双 | M | 共 | MappingSnapshotBuilder.cs:1207 参照 |
| 7 | 运行时三件套①：`AssignmentKind` 枚举加 `Default` 槽 | 运行时 | S | 共 | assignmentplan.cs:13 |
| 8 | 运行时三件套②：`AssignmentStrategyResolver` 槽位注册 + 新策略类 | 运行时 | M | 共 | AssignmentStrategyResolver.cs:36-52（漏注册→静默跳过赋值）；仿 ConvertStrategy |
| 9 | 运行时三件套③：`AssignmentPlanner` 规则表同步 | 运行时 | M | 共 | assignmentplanner.cs:12-31（A 链 8 步） |
| 10 | 投影降级①：编译期特性自声明 `IProjectionPolicy.RequiresDowngrade` | 特性 | S | 保/积 | IProjectionPolicy.cs:8-16；保守=true / 积极=false（A-3 待裁） |
| 11 | 投影降级②：运行期 `DegradationDetectorBase` 加 `"Default"` 分类 | 双 | M | 保 | DegradationDetectorBase.cs:154-166/157；积极路线不加 |
| 12 | 投影工厂翻译 CASE WHEN（积极路线） | 双 | L | 积 | ProjectionExpressionFactory.cs:1739/1747/1839 已支持 Condition；**FreeSql IIF 缺口须先补**（§6） |
| 13 | 诊断码：两通道各一套 + F 族登记面六处 | 双 | M | 共 | DiagnosticDescriptors.Fluent.cs:675（描述符+Register+resx×2+Designer+AnalyzerReleases+rules.md）；新编号非复用 F23/F24 |
| 14 | `ReversePlanner` 五处初始化器同步 | 双 | M | 共 | ReversePlanner.cs:119（列表初始化）/:265/:306/:360/:421；反向处置按 §4.1 拍板 |
| 15 | 双语文档 + `samples` 门禁 + cm 级能力位（`RuntimeComposeMapping` 加 `HasDefault`） | 文档 | M | 共 | docs/zh-CN + docs/en-US；samples 场景；Compose 能力位 |
| 16 | 测试门禁：A-xx 等价对（按类型域分档）+ init-only/required 回归 + 结构性断言 | 测试 | L | 共 | dual-channel.md:84/146；A-xx 只锁基元/string/enum/null 四档 |

**两路线总量**：

| 路线 | 触点数 | 估算 | 说明 |
|---|---|---|---|
| **保守路线** | 15 项（除 #12 投影工厂翻译外全落） | ≈ 4×L + 8×M + 3×S | #11 降级分类 + #10 RequiresDowngrade=true；不动投影工厂 |
| **积极路线** | 16 项（全落，含 #12） | ≈ 5×L + 8×M + 3×S | 多 #12 投影工厂翻译（L）+ FreeSql IIF 缺口前置（§6）；#10/#11 改 false/不加 |

> **成本结论**：保守路线比「只做 Fluent」高一档（双通道 + 运行时三件套 + 诊断六处 + 测试门禁），积极路线再高一档（投影工厂 L + FreeSql 缺口）。**若 §4.3 立项判据翻案（当前已裁「做」），此成本全部省下**——但立项已裁，成本按上表计。

---

## 8. 下一步

1. **用户审阅本草稿 v3**（当前步骤）——重点看 §4.3 立项裁决（A-2 已裁「做」）是否符合预期、§4.4/§4.5 留待 A-3/A-5 的口径是否接受。
2. 审阅反馈后 → **落方案书**（write-plan-doc）；方案书须明确「§4.1/§4.2/§4.4/§4.5 是待用户裁决项，按分支写」，不能当已定项落设计。
3. 方案书通过 → 开实施卡（含 qa 全量回归验证卡）；开卡必改 NCMAP019 家族清单（§6 静默失效风险）。

---

*本文档为可行性分析草稿 v3（P0/P1 收口修订），立项已裁「做」（A-2），投影路线（A-3）/叠加处置（A-5）留待方案书。结论以方案书为准。*