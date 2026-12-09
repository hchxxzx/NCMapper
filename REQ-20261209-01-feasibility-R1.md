# REQ-20261209-01 可行性分析 独立评审报告（R1）

> 被审对象：`REQ-20261209-01-default-terminal-feasibility.md`（草稿 v2，339 行，2026-12-09 11:09 落盘）
> 评审路次：R1（三路同任务、不分工，仅模型不同）
> 评审日期：2026-12-09
> 评审口径：必要性 / 可行性 / 工作量三维度，均不分工
> 评审边界：只评审、只写本报告；未修改草稿、未改任何代码
> 证据口径：仓库内论据一律标 `文件:行号`；竞品论据标本地源码路径（`D:\Code\2026\*`）；编译期行为标「csc 实测」
> 实测环境：本地 `dotnet --list-sdks` 见 8.0.424 / 9.0.317 / 10.0.402 / 10.0.403 / 11.0.100；csc 直调 SDK 11.0.100 Roslyn，ref pack `Microsoft.NETCore.App.Ref/9.0.21`

---

## ① 总体判断

### 必要性：框架成立，但反方论据被自己选的样本骗了，结论方向需重算

草稿把「Default 不引入新能力、只买语义直白」这条诚实前提摆在 §1.3 正面处理，并明确 §1.4「不下结论、交评审拍板」，这个姿态是对的，「可行 ≠ 必要」在 §0 表格第 2 行、§4.3、§5.3 第 2 条三处都贯彻住了，没有拿技术可行性反推价值必要性——这一条我给通过。

但必要性论证的**反方支柱断了**：§1.3 末段、§4.3 开头、§5.3 第 1 条三处同口径断言「Mapperly 与 Mapster 都没有专门 API，说明行业共识是 null 回退 = 转换特例，不值得单开终端」。草稿只取了两家，而本地同时躺着第三家主流库 AutoMapper，它恰恰**有专门的声明式 API**（`.NullSubstitute()` + `[NullSubstitute]`），**且投影路径也支持**（见 B1）。更打脸的是 NCMapper 自己的 FAQ 已经把这个能力按 AutoMapper 的名字命名成一个常见问题（`docs/zh-CN/how-to/faq.md:80-82`：「如何实现空值替换（AutoMapper 的 `.NullSubstitute()`）？」），并给出 Convert 替代方案。也就是说：行业里有人这么做过、同类问题在本文档体系里已被记为常问，草稿的「行业共识 = 不值得」是被取样偏差撑起来的，而这个结论正是 §4.3 判 NO 的默认推力。

另外 §4.3 指定的取证方法（grep `??` 密度）在本仓库得 0 个有效样本（见 H9）——库仓库里没有业务映射配置，这条判据无法执行。必要性因此**不是"站得住"，而是"论证被两处技术性缺陷卡住、尚未真正完成"**：方向没错，判据和证据源都得换。

### 可行性：§2 的引用纪律是整份草稿最好的部分，但三个论断站不住

§2 的十处 `文件:行号` 我逐条核了：`FluentExtractor.cs:413/423`（Mask/Format case）、`FluentExtractor.Declarations.cs:318-321`（SrcSegments/MaskType/FormatString 三槽）、`MappingSnapshotBuilder.cs:1207`（`pm.MaskType = declared.MaskType`）、`CodeGenerator.Mapping.cs:1632`（`BuildStaticConverterCall`）、`DegradationDetectorBase.cs:157`（`if (p.HasConverter) return "Convert"`）、`ExpressionBuilder.cs:118`（`BuildMapBody`）与 `:116-117`（两个 Requires* 特性）、`ProjectionExpressionFactory.cs:1739/1747/1839`（三处 `Expression.Condition`）——**全部准确**，且 §2.2 主动把 AOT 限制标成「不是新增限制」，这是负责任写法。这份引用纪律应当保留。

站不住的是三处**判断**（不是引用）：

1. **语义族类比错**（H3）。Mask/Format/FromJson/MapTree/Convert 五者都是在"对源值做加工"，Default 是"判空后决定这次赋值写什么"，与 `MapWhen`（条件守卫）同族。挂载点相同不等于语义族相同——而语义族决定了发射形态、跳过赋值语义、反向处置、降级分类、诊断整族的走向。这一条错位会连锁污染 §4.1 的先例选择（H1）与 §2.1 的"零新范式"论断。
2. **"保守路线简单"是量级错误**（B3）。降级判定是**对（源类型, 目标类型）整对的**，`ClassifyUntranslatableDeclaration` 遍历 `meta.Properties` 命中即返回（`DegradationDetectorBase.cs:154-166`），入口是 `Evaluate(sourceType, targetType, out reason)`（`:214`）。所以一处字段用 Default → **整个 DTO 的投影全部降级**、多一次查询（`docs/zh-CN/explanation/orm-degradation.md:149`）。草稿把这条代价写成"浪费 Default 的可投影性"，小了一个量级，§4.4 的倾向（先保守）正建立在这个小算盘上。
3. **"投影已实测"与"本地无 ORM 环境"同篇并存**（H7）。§0 表格写「投影 CASE WHEN 已实测」，§2.5 末行写「本地无 ORM 实测环境，标待核实」。而本地集成测试工程确实引了 `Microsoft.EntityFrameworkCore.Sqlite` 与 `FreeSql.Provider.Sqlite`（`test/NCMapper.IntegrationTests/NCMapper.IntegrationTests.csproj:22-34`），`C10ActionLabelTraceTests.cs:62` 就在用 `UseSqlite` + `.AsDto()`。"无环境"是事实错误，能测却没测。

双通道等价（§2.3）与 §3.1/§3.3 的具体契约另有两处硬冲突：特性实参类型集受 C# 语言限制，decimal/Guid/DateTime 的默认值**在特性侧根本写不出来**（B2），而 §3.3「类型必须 == TProp」在特性侧不可实现（H6）。§2.3 的「重叠部分逐点完全等价 + A-xx 门禁」（`docs/zh-CN/explanation/dual-channel.md:84`）在这些类型上不可能达成，必须先划「等价域」。

### 工作量：维度缺失，不是估偏了

任务书核查要点提到的「10 触点 S/M/L 拆解」「保守 5×S+4×M / 积极 +投影工厂 M-L」，在草稿里**一个字都没有**——我按字面 grep 过：`触点` 0 命中、`S/M/L` 0 命中、`5×S` 0 命中、`M-L` 0 命中、`R1`~`R4` 0 命中、`C1`~`C4` 0 命中。§7 实际只有 6 条无分级的定性清单（提取器 2 套 / 发射内核 1 套 / 物化快照 / 投影降级 / 诊断码 / 测试门禁）。

清单还漏了**六个必改触点**，其中两个漏了会直接重演历史静默坑（B4）：`[Default]` 不进 `NCMAP019` 十项家族清单 → 有特性无 `[MapFrom]` 时完全静默失效，正是 `REQ-20261207-10` 那类坑的翻版（`attributenames.cs:87-99`、`MappingExtractor.cs:1809-1882`）；运行时表达式树侧的三件套（`AssignmentKind` 枚举 + `AssignmentStrategyResolver` 槽位数组 + `AssignmentPlanner` 规则表）全缺席，而 §2.2 用了整节论证运行时路径可行——**论证了却不算钱**，成本结论必然偏低。

因此「工作量」这一维不是"偏保守/偏激进"，而是**尚未成立**：没有分级、没有路线总量、漏了 6 个必改点，无法支撑「成本高一档」这类结论，也无法支撑 §4.3 拿成本当反方砝码。

---

## ② 发现项

### blocker

#### B1【§1.3 末段 / §4.3 开头 / §5.3 第 1 条】「行业共识 = null 回退是转换特例」被本地源码直接推翻（取样偏差）

- **定位**：草稿 58 行、217 行、293 行
- **问题**：三处同口径断言"Mapperly 与 Mapster 均无专门 API → 行业共识是 null 回退 = 转换特例，不值得单开终端"。但本地 `D:\Code\2026\AutoMapper` 给出完整反例：
  - 配置面：`IMemberConfigurationExpression.cs:293-297` 有专属 `void NullSubstitute(object nullSubstitute)`（**声明式、按成员**）
  - 特性面：`Configuration/Annotations/NullSubstituteAttribute.cs:10-20` 有 `[NullSubstitute(value)]`（属性级特性，**形态与草稿 §3.1 的 `[Default]` 几乎同构**）
  - CLR 路径：`Execution/ExpressionBuilder.cs:178-179` `Coalesce(source, Constant(NullSubstitute))`；`Execution/TypeMapPlanBuilder.cs:536-538` 接入
  - **投影路径也支持**：`QueryableExtensions/ProjectionBuilder.cs:179-199`，条件为 `resolvedSource is MemberExpression && (IsNullableType() || string)`
  - 仓库自己的文档把这能力当作**待对标项**记录：`docs/zh-CN/how-to/faq.md:80-82`、「如何实现空值替换（AutoMapper 的 `.NullSubstitute()`）？」；`docs/zh-CN/getting-started/migrating-from-other-mappers.md:9` 把 AutoMapper 列为主要对照对象
  - 所以：既有的不是"行业共识=不做"，而是"有一家主流库做了专门的按成员 null 回退声明（含投影），另两家没有"。这削弱了 §4.3 判 NO 的默认推力，同时也给了 Default 一个**可对标的成熟形态**（尤其是 `[NullSubstitute]` 的 attribute 形态与投影支持，正是草稿 §4.4 积极路线想做的事）。
- **修订建议**：§5 扩到三家（AutoMapper 必须有），并把结论从"行业共识=不值得"改为"三家分裂：1 家专门做（含投影）、2 家不做 → 无共识，取舍看自身频率"。§5.3 第 1 条与 §1.3 末段同步改写。AutoMapper 的**投影路径条件**（仅 `MemberExpression` 源 + 可空/string）要抄进 §2.5 作为 Default 投影可翻译性的边界参考。

#### B2【§1.1 示例 / §2.3 / §3.2】特性侧无法表达 decimal / Guid / DateTime 的默认值 → 双通道「逐点完全等价」前提破缺

- **定位**：草稿 30 行（`.Default(DateTime.MinValue)` 示例）、105 行（A-xx 逐点等价）、151-155 行（只支持编译期常量字面量）
- **问题**：C# 特性实参类型集（attribute parameter types）**不含 decimal、不含任何 struct**，且不接受 static readonly 字段。csc 实测（SDK 11.0.100，`DefaultAttribute(object defaultValue)` 形态，逐条独立编译）：

  | 写法 | 结果 | 说明 |
  |---|---|---|
  | `[Default("匿名")] string` | ✅ 通过 | string 合法 |
  | `[Default(0)] int` / `[Default(1.5)] double` | ✅ 通过 | 基元合法 |
  | `[Default(Color.Red)]` | ✅ 通过 | enum 合法 |
  | `[Default(null)] DateTime?` / `string?` | ✅ 通过 | null 合法 |
  | `[Default(DateTime.MinValue)]` | ❌ **CS0182** | static readonly 非常量表达式 |
  | `[Default(default(DateTime))]` | ❌ **CS0182** | struct 不在允许类型集 |
  | `[Default(default(Guid))]` / `[Default(Guid.Empty)]` | ❌ **CS0182** | 同上 |
  | `[Default(default(DateTimeOffset))]` | ❌ **CS0182** | 同上 |
  | `[Default(1.5m)] decimal` | ❌ **CS0182** | **decimal 不在允许类型集** |
  | `[Default(1.5)] decimal` | ✅ 通过，但装箱值是 **double** | 编译过、类型不符，值与 TProp 不同型 |
  | `[Default(System.String.Empty)]` | ❌ **CS0182** | static readonly |

  后果三层：
  1. **草稿 §1.1 的示例自毁**：`.Default(DateTime.MinValue)` 是 `static readonly`，Roslyn `GetConstantValue` 取不到值（现有常量实参解析就是这个口径：`FluentExtractor.cs` 的 `ParseFormatStringArgument` 用 `sm.GetConstantValue(...)`，非常量即 `null`），Fluent 侧也物化不出来。示例本身不可实现。
  2. **能力集不对称**：Fluent 侧 `.Default(1.5m)` 是合法常量表达式（`const decimal X = 1.5m` 合法，`GetConstantValue` 返回 `decimal`），特性侧 `[Default(1.5m)]` 编译不过。**同一份能力在两条通道上表达力不同**。
  3. **最常见场景正好落在不可表达区**：`Guid` 主键、`CreatedAt`（DateTime）、`Amount`（decimal）三项——草稿 30 行给的三个示例里就有一个不可实现、一个（decimal）只能靠类型不符的 double 硬凑。
- **修订建议**：三选一并写进 §3.2 与 §2.3：
  (a) 特性侧加字符串形态 `[MapDefault("2020-01-01")]`，生成期按 `TProp` 解析（decimal/Guid/DateTime 全可覆盖）；
  (b) 明确写「特性侧支持域 = 基元 / string / enum / null；decimal / Guid / DateTime / 任意 struct 只能走 Fluent 或 Convert」，并把 §2.3 的 A-xx 等价对从"逐点完全等价"改为**按类型域分档等价**；
  (c) 撤回特性侧、只做 Fluent（但这与草稿 §2.3「按用户裁定双通道同步」冲突，需回到用户）。
  §1.1 示例必须换成可实现形态（如 `[MapDefault("匿名")]` / `.Default(DateTime.MinValue)` 改为 `.Default(new DateTime(...))` 或删除该示例）。

#### B3【§2.5 表格 / §4.4 倾向】「保守路线简单」是量级错误：一处 Default → 整对投影降级

- **定位**：草稿 122 行（保守路线"代价：简单，但浪费 Default 的可投影性"）、229/232 行（倾向先保守）
- **问题**：降级判定的作用域是**类型对整体**，不是单字段：
  - `DegradationDetectorBase.cs:154-166`：`foreach (var p in meta.Properties)`，`if (p.HasConverter) return "Convert";` —— 命中即返回，不区分字段
  - `:172-180`：cm 级（跨表 Compose）同构扫描
  - `:214`：入口 `Evaluate(Type sourceType, Type targetType, out reason)` —— 判的是对
  - 降级后果见 `docs/zh-CN/explanation/orm-degradation.md:149`：自动二步映射、**多一次查询**

  所以保守路线的真实代价不是"浪费一个字段的可投影性"，而是：**只要 DTO 里有一个字段用了 Default，这个 DTO 的所有 AsDto 查询全部退化为先查实体再内存映射（多一次查询，且列裁剪优化失效）**。草稿把它写成"实现风险低"，恰恰掩盖了 Default 在保守路线下会成为"投影性能地雷"——而 Default 的正当性支柱之一（§1.3 第一条"语义直白"）在投影场景会换来整对性能回退，用户在 CRUD 列表页会直接感知。
- **修订建议**：§2.5 表格与 §4.4 的"代价"列按对级降级重写，明确「单字段触发、整对降级、多一次查询」。§4.4 的倾向必须重算：若立项且预期用于投影查询，保守路线实际上不可接受（等于给 AsDto 埋雷），积极路线（或"Default 命中投影即报诊断拒绝"的第三条）才是安全的。倾向需重新给出理由。

#### B4【§7】工作量清单漏 6 个必改触点，其中 1 个漏了会重演静默失效

- **定位**：草稿 312-323 行
- **问题**：§7 只有 6 条定性条目，缺下列必改点（均有源码/门禁证据）：

  | 漏项 | 证据 | 漏了的后果 |
  |---|---|---|
  | **① NCMAP019 十项家族清单** | `attributenames.cs:87-99`「十项家族管制」；`MappingExtractor.cs:1809-1882` 硬编码全名清单 | `[Default]` 标在无 `[MapFrom]` 的类上时**完全静默**（不采集、不报错），用户以为生效——与 `REQ-20261207-10`（`CHANGELOG.md:19`：旧行为=静默失效）同型 |
  | **② 特性全名常量** | `attributenames.cs:12-76` 每条特性一个 `const string` | 采集面找不到特性，跟①一并失效 |
  | **③ 运行时引擎三件套** | `Shared/assignmentplan.cs:13`（`AssignmentKind` 枚举）；`Strategies/AssignmentStrategyResolver.cs:37-52`（槽位数组，`:49-50` 明写「漏注册 → 静默跳过赋值」）；`Shared/assignmentplanner.cs:31+`（规则表）；`Strategies/` 新策略类 | §2.2 论证了运行时路径可行，§7 不给它记账；按现有注释，漏注册就是**静默跳过赋值** |
  | **④ 诊断六处登记面** | `DiagnosticDescriptors.Fluent.cs:675/854`「F 系登记面 = 描述符 + Register 反查表 + resx×2 + Designer.cs + AnalyzerReleases.Unshipped.md + docs/zh-CN/diagnostics/rules.md 六处」 | 少一处就有门禁红/资源缺 |
  | **⑤ ReversePlanner 四处初始化器** | `ReversePlanner.cs:265/306/360/421` 四处 `new PropertyMappingSnapshot { ... }` 显式列字段 | 反向派生漏带默认值字段（与 §4.1 决策直接相关） |
  | **⑥ 双语文档 + samples** | `docs/zh-CN` 与 `docs/en-US` 全量镜像；`scripts/check-api-demo-coverage.sh`、`check-diagnostics-sync.sh` 等门禁 | 门禁红 |

  另外 `DegradationDetectorBase` 是**两条扫描腿**（pm 级 `:154-166` + cm 级 `:172-180`），且特性侧还有编译期的 `IProjectionPolicy.RequiresDowngrade`（`IProjectionPolicy.cs`）——§2.1 只列了 `ClassifyUntranslatableDeclaration` 一处，漏了另两处。
- **修订建议**：§7 重做为触点表（触点 / 通道 / S-M-L / 路线归属 / 证据），至少补齐上表 6 项与 cm 级能力位（`RuntimeComposeMapping.cs:31-52` 需加 `HasDefault` 位）；保守/积极两路线各给一行总量；并显式说明「①漏了会让特性通道静默失效」这一风险等级。

---

### high

#### H1【§4.1】冲突基石引错语境：「反向恒无条件赋值」是 MapWhen 剥离规则的原文，不是反向的一般规则

- **定位**：草稿 195 行
- **问题**：草稿引 `ReversePlanner.cs:121` 建立冲突：「反向映射恒无条件赋值」。但原文上下文（`:118-121`）是：「条件守卫反向剥离——反向派生 pm 一律不复制条件四字段……**[MapWhen]/.MapWhen 声明语义绑定正向方向（真才映射的过滤语义不随反向翻转），反向映射恒无条件赋值**」。这句话的适用对象是 **MapWhen 条件四字段**，描述"反向不携带条件守卫"，**不是**"反向对任何声明都无条件写"。

  反向实际还有三套更强的选择性规则：
  - ToEntity 忽略清单（`docs/zh-CN/explanation/reverse-mapping-semantics.md:178-205`）
  - `[MapFormat]` 反向不赋值、报 NCMAP046 Warn（`docs/zh-CN/explanation/reverse-mapping-semantics.md:139-143`）
  - `[Convert]` 反向不消费、报 NCMAP033（`ReversePlanner.cs:382` 附近、`Models.cs:406-418`）
  - null 写回：链存在清空叶、链不存在 no-op（`reverse-mapping-semantics.md:159-174`）

  所以"反向恒无条件赋值"对字段级声明并不成立，§4.1 的冲突论证建立在一个被截断的引文上。真正的问题是「反向要不要消费 Default」，而**先例该照 MapWhen 抄（正向消费、反向剥离），不是照 Convert 抄（正向消费、反向不消费 + NCMAP033）**——两者在草稿里被混成一件事，但反向的产物不同（剥离 vs 报码不赋值），诊断口径也不同。
- **修订建议**：§4.1 重写：① 更正引文语境，把"恒无条件赋值"限定为"反向不携带 MapWhen 条件"；② 明确 Default 的语义族归属（见 H3），若归条件守卫族则反向 = 剥离 + 定一个诊断码（对齐 NCMAP046/033 的现有惯例）；③ 保留"正向专属"倾向但换依据（不是"符合现有方向门惯例"，而是"与 MapWhen 剥离同构"）。

#### H2【§3.1 vs §4.4】`RequiresDowngrade => true` 已在代码示例里写死，与"投影策略待拍板"直接矛盾

- **定位**：草稿 143-148 行（`public bool RequiresDowngrade => true;`）vs 190/225-232 行（§4.4 待拍板）
- **问题**：§3.1 把特性契约写成 `RequiresDowngrade => true`（恒降级），§4.4 又说是否降级待评审判。若评审选积极路线，`DefaultAttribute` 的接口实现必须改（`RequiresDowngrade => false`），而 `IProjectionPolicy` 的注释写明「NCMapper 命名空间内的特性如果未实现此接口，将触发默认降级（安全网）」——即 false 是把安全网关掉，要另外承担"未翻译即静默错值"的风险。

  另外：**降级判定其实是两套实现**——编译期靠特性自声明 `IProjectionPolicy`，运行期靠 `ClassifyUntranslatableDeclaration` 扫能力位（`DegradationDetectorBase.cs:124/154-180`）。草稿 §2.1 只列运行期一套、§3.1 只写编译期一套，两处没对上。
- **修订建议**：§3.1 的代码示例改为占位（`RequiresDowngrade => /* 待 §4.4 拍板 */;` 或直接删除该行改正文说明），并把"编译期特性自声明 + 运行期能力位扫描"两条腿在 §2.1 里都列出（这是两个触点，不是一个）。

#### H3【§2.1】语义族类比错：Default 属 MapWhen 族（决定是否赋值），不属 Mask/Format 族（加工源值）

- **定位**：草稿 74 行（「零新范式」）、76-83 行（触发表）
- **问题**：表中五个先例（Mask / Format / FromJson / MapTree / Convert）语义统一为"读源值 → 变换 → 写目标"，即**赋值必然发生、只改变赋值内容**。Default 的语义是"读源值 → 判空 → 决定写回退值"，一旦与 Convert 组合还要决定"回退发生在变换之前还是之后"（§4.2），本质上与 `MapWhen` 同族：**守卫/条件 → 决定这次赋值写什么**。

  这一错位有四个下游后果，草稿现在全部按 Convert 口径答的：
  1. 发射形态：MapWhen 走"条件包裹 + 跳过赋值分支"（`CodeGenerator.WhenGuard.cs:255-259` 的 `HasValue ? Value : default` 模板），与 Convert 的"表达式替换"不同；
  2. 跳过赋值语义：`docs/zh-CN/how-to/declarative/advanced.md:27-33` 有完整的"条件假时结果"三行表（新建保初始化器值 / 更新保 dst 既有值 / 构造器映射落 default）——Default 要不要进这张表？
  3. 反向处置：MapWhen = 剥离（`ReversePlanner.cs:118-121`）；Convert = NCMAP033 不消费；
  4. 降级分类：MapWhen 有独立分类 `if (!string.IsNullOrEmpty(p.ConditionMethodRef)) return "MapWhen";`（`DegradationDetectorBase.cs:165`）。
- **修订建议**：§2.1 的"现状参照"列改为以 `MapWhen` 为主参照（Mask/Format 只作"挂载点形状"的参照，并明确写"挂载点同族 ≠ 语义同族"）；§4.1/§4.4/§6 的处置按 MapWhen 口径重排。

#### H4【§4.2】两候选没引既有铁律「[Convert] 优先于所有其他转换路径」，导致"平权假象"

- **定位**：草稿 206-213 行
- **问题**：草稿把候选 A（先 Default 回退再 Convert）与候选 B（先 Convert 再 Default 回退）并列。但仓库有一条明文铁律：
  - `CodeGenerator.Mapping.cs:1623-1626`：「`[Convert]` 自定义转换器 — **优先于所有其他转换路径**。必须最先判断……」
  - `CodeGenerator.Mapping.cs:1634-1640`：「`[Convert]` + `[Mask]` 共存：**先转换再脱敏**」——既有组合律是"变换之后再做后续加工"
  
  即候选 B 与既有组合序一致，候选 A **要推翻一条成文判定序**，代价远大于草稿写的"差异在源为 null 时"。草稿完全没提这个代价，读者会以为两候选等权。
  另缺**候选 C**：Default 仅在无 Convert 时生效（同字段有 Convert 则 Default 不参与、报诊断）——这正是 §3.5「Default 是 Convert 真子集快捷方式」推出的自然结论（见 H5）。
- **修订建议**：§4.2 补候选 C；给候选 A 标注「需改 `Convert 优先` 铁律（`CodeGenerator.Mapping.cs:1623-1626`）+ 与 `Convert+Mask 先转换再脱敏`（`:1634-1640`）方向相反」；给出倾向并说明是否为改铁律付出代价。同时补一句：运行时引擎侧还有 `AssignmentPlanner` 判定序（`Shared/assignmentplanner.cs:14-25` 已列 8 步）需同步，不是只改发射端。

#### H5【§3.5 vs §4.5】「Default ⊂ Convert 真子集」与「Convert+Default 叠加合法」自相矛盾

- **定位**：草稿 175 行（真子集快捷方式）vs 234-261 行（§4.5 允许叠加并定序）
- **问题**：§3.5 明写「凡 Default 能表达的，Convert 都能表达」，且 §1.3 已承认「不引入新能力」。若 Default 严格是 Convert 的子集，那么**同字段同时写 Convert 与 Default 时，Default 必然是冗余的**（无论 Convert 内部有没有 `??`：若 Convert 内无 `??`，候选 B 下 Default 才有意义——但那时 Default 承担的是"Convert 之后的 null 回退"，Convert 内部已经把 null 变成了别的值，这个回退也几乎不会触发）。§4.5 却把叠加当成一种合理组合来给三个选项，并把"机器判不了 Convert 内部是否含 `??`"当作无法报错的理由。

  更精确的判据是：**Convert 的输出是否可能为 null** 才是决定 Default 有无意义的依据，而这一点同样是静态不可判的（任意 lambda/方法）。所以"机器判不了"这个观察是对的，但结论应该是「叠加语义不可判 → 默认禁止叠加 + 需要时显式声明豁免」，而不是「按①定次序 + 文档约定」把不可判的东西交给用户自觉。
- **修订建议**：§4.5 重写判据：把"Convert 内部是否含 `??`"换成"Convert 输出是否可能为 null"（后者才是 Default 的触发条件）；倾向改为**默认禁止叠加、报 Warning（可豁免）**，理由与 §3.5 的真子集定位一致；若保留①，必须写明"Default 在 Convert 之后判 Convert 的输出"（否则 Default 会吃掉本该由 Convert 处理的源 null）。

#### H6【§3.3】「类型必须 == TProp，不符报诊断」在特性侧不可实现

- **定位**：草稿 159 行
- **问题**：B2 的实测已证：`[Default(1.5)]` 对 `decimal` 属性**编译通过**，但装箱值是 `double`；`[Default(0)]` 对 `decimal` 也通过、值是 `int`。特性实参走 `object` 形参时，编译器只做装箱、不做目标类型转换，所以"实参常量类型"与"属性类型"在语法上无约束。要么生成期按**可隐式常量转换**放宽（`int`→`decimal`/`long`/`double` 等），要么对每个不接受隐式转换的组合报错——而后者会把 `[Default(0)] decimal` 这种完全合理的写法判错。

  同时 Fluent 侧 `.Default(TProp defaultValue)` 能做强类型约束（`TProp` 由 Member 锚定推断）。于是 **§3.3 这条约束在两通道的强度必然不同**，与 §2.3「逐点完全等价 + A-xx 门禁」冲突（与 B2 同根）。
- **修订建议**：§3.3 改为「生成期按可隐式常量转换归一后写入；归一失败报诊断」，并明确两通道在此项上的强度差异写进 A-xx 等价对的"允许差异"栏（`docs/zh-CN/explanation/dual-channel.md:146` 已有"Fluent 独有/Attribute 侧保留"的先例可以挂）。

#### H7【§2.5 / §0】「投影已实测」与「本地无 ORM 环境」同篇矛盾；「无环境」是事实错误

- **定位**：草稿 15 行（§0「投影 CASE WHEN 已实测」）vs 125 行（「本地无 ORM 实测环境，标待核实」）vs 230 行
- **问题**：两句互斥；且"本地无 ORM 实测环境"不成立：
  - `test/NCMapper.IntegrationTests/NCMapper.IntegrationTests.csproj:22-34`：`FreeSql`、`FreeSql.Provider.Sqlite`、`Microsoft.EntityFrameworkCore.Sqlite`、`SQLitePCLRaw.bundle_e_sqlite3` 全在
  - `test/NCMapper.IntegrationTests/C10ActionLabelTraceTests.cs:62`：`new FreeSqlBuilder().UseSqlite(...)`；`:132-135`：`_fsql.Select<T>().AsDto().ToListAsync<TDto>()`
  - EF Core 侧有 `AutoIncludeIntegrationTests.cs:106/126/142...` 的 `.AsDto()` 用例
  - 即：**单表 AsDto 的双 ORM 实测环境齐备**，可以真跑 `COALESCE`/`CASE WHEN` 并抓 SQL
- **修订建议**：删掉"本地无 ORM 实测环境"；若坚持不测，改为「本稿未测，理由 = X（例如时间预算），已在方案书前补测」；§0 与 §2.5 的口径必须一致（已测就说测了什么、SQL 长什么样；未测就全文标未验证，不能用"已实测"字样）。这是本稿唯一一处"拿未验证冒充已核实"的痕迹，必须清掉。

#### H8【§6】风险表漏 5 个已成文的坑

- **定位**：草稿 301-308 行（现有 6 条）
- **问题**：现有 6 条（init-only / required / Fluent 对里特性不生效 / MapWhen 组合 / 空串 / 职责蚕食）都成立，但漏了下列**仓库里已有明文或已有代码现形**的坑：

  | 漏项 | 证据 | 为什么要写 |
  |---|---|---|
  | **① FreeSql 对 `Expression.Condition` 有已知翻译缺口** | `src/NCMapper.FreeSql/Internal/FreeSqlNullGuardStripVisitor.cs:1-14`：注释明写「FreeSql 翻译器不支持 **IIF 内嵌 MemberInit**，运行时抛内部异常『null.Id cannot be null』（用户不可感知根因，**已实测实证**）」；剥除判据②要求 `IfTrue` 为 **null** 常量（`:9-11`） | Default 的 Condition 是 `IIF(src IS NULL, 默认值, src)`，`IfTrue` 是**非 null 常量** → 不被剥除器覆盖。积极路线必须证明 FreeSql 能翻这个形态，否则就是"又一个只在某个 provider 上炸的 IIF" |
  | **② 与 MapWhen 的层次次序未定** | `docs/zh-CN/how-to/declarative/advanced.md:37`：「链路次序为条件 → 转换 → 赋值：**守卫看到的是转换前的源字段值**」 | §6 只问"条件假时 Default 生不生效"，更基本的是"谓词看到回退前还是回退后的值"——Default 插在条件前/后，谓词观察值不同，行为分叉 |
  | **③ 同一字段被 Fluent 与特性双声明** | `docs/zh-CN/explanation/dual-channel.md:35`（同类型对双通道声明禁止）、`:90` 起 DualDriverArbiter 四条互斥规则 | Default 新增一对等价能力，DualDriverArbiter 的互斥规则要不要加这条？没写就会漏 |
  | **④ Default × Mask / Format / FromJson / MapTree 组合合法性未定义** | `FluentExtractor.cs:906-923`（F59 真冲突表，四组互斥） | §3.5 只与 Convert 划界；这四组组合是合法、互斥还是"未定义"，直接影响"变换槽"的落点（Default 是第五个槽还是新一类） |
  | **⑤ 源非可空时 Default 恒不生效的静默 no-op** | `docs/zh-CN/explanation/mechanics/constructors-and-types.md:228`、`CodeGenerator.Mapping.cs:2064-2066`（`HasValue ? Value : default` 兜底模板） | `int → int` 上写 `.Default(0)` 永远不会触发；不报诊断就是静默无用配置。§3.3 只校验"默认值类型 == TProp"，没校验"源必须可空" |

- **修订建议**：§6 补上述 5 条，每条给"来源 + 处置"；其中 ① 与 ② 属"方案书前必须定"，③④ 属"设计决策"（进 §4），⑤ 属"诊断项"（进 §3.3）。

#### H9【§4.3】指定的取证判据在本仓库得 0 个有效样本

- **定位**：草稿 223 行（「评审需给出的证据：真实业务代码里 null 回退的出现次数（grep `??` 在映射配置/DTO 赋值的密度）」）
- **问题**：我按这条判据实测了：
  - `.Convert(` 调用点 **1136** 处、`.Member(` **843** 处、`[Convert(` 标注 **230** 处（`samples` + `test` + `src`）
  - 其中**映射表达式内含 `??` 的：0 处**（同句 `.Convert(... ?? ...)` 0 命中；跨句 `;` 段内 19 处，逐条看是测试断言/字符串插值，如 `OutputHelper.Error($"... actual: {x?.Name ?? "null"}")`）
  - 含 `FluentMappingConfig` / `[MapFrom]` 的文件里 `??` 共 **605** 处，**全为测试断言、字符串插值、掩码实现内部**（如 `samples/.../MaskScenarios.cs:249` 的 `value ?? ""`），没有一处是映射声明里的 null 回退
  - 原因很清楚：**这是库仓库，不是业务仓库**。业务映射配置不在本仓库，grep 密度按定义测不出来。
  
  再叠加"无证据则倾向 NO"（223 行末句），结果是：一个可以在用户侧判定的问题，被一条在本仓库必然得零样本的判据默认判成 NO。这是把"库内不可判"偷换成"业务上低频"。
- **修订建议**：判据换成可执行的二选一：① **找真实业务仓库/使用方**（用户提供路径）grep；② 换成**间接但可测的代理指标**——例如本仓库 FAQ 里 null 回退问题的被问频次（已有 `faq.md:80` 一条）、按 AutoMapper 迁移用户量级、或让用户在 Gitee/GitHub issue 里检索"空值替换"。并把"无证据则倾向 NO"改为「无证据 = 挂账待用户裁决」，不要把举证失败当否决票。

---

### medium

#### M1【§1.2】「现状唯一出口是 Convert + 内联 lambda」不准，至少漏两个出口
- **定位**：草稿 35-41 行
- **问题**：① 仓库 FAQ 演示的是 `[Convert]` 引用**静态方法**（`docs/zh-CN/how-to/faq.md:82-100`：`[Convert(typeof(NicknameConverter), nameof(...))]` + 方法内 `??`），不是内联 lambda；② **MapWhen 守卫 + DTO 初始化器值**在条件假时是保留初值的（`docs/zh-CN/how-to/declarative/advanced.md:31`：新建时「保持目标属性初始化器值；无初始化器则为 `default`」），所以 `[MapWhen]`+`public string Name {get;set;} = "匿名";` 是已存在的第二个出口。
- **修订建议**：§1.2 改为"主要出口"并列出三种：`.Convert` 内联 lambda、`[Convert]` 静态方法、`MapWhen` + 初始化器值；对第三种补一句"只覆盖'条件不成立'，不覆盖'源为 null 但条件成立'"（这才是它不能替代 Default 的理由）。

#### M2【§3.1】`[Default]` 命名与 `[MapDefaults]` 语义撞车，且脱离仓库特性族前缀
- **定位**：草稿 141-148 行
- **问题**：`MapDefaultsAttribute` 已存在且是**程序集级全局映射默认配置**（`src/NCMapper/MapDefaultsAttribute.cs:1-12`，注释：「程序集级全局映射默认配置 — 对该程序集中所有映射生效」）。`[Default]` 与 `[MapDefaults]` 在"默认值"这个语义上直接撞车；且仓库特性族统一 `Map*` 前缀（`attributenames.cs:12-76` 全清单：MapFrom / MapProperty / MapIgnore / MapFormat / MapWhen / MapTree / MapSubclass / MapNoAutoInclude / MapNoAutoMatch / MapDefaults）。另 `DefaultValueAttribute` 是 BCL 现成类型（`System.ComponentModel`），易混。
- **修订建议**：特性名改 `[MapDefault(value)]`（Fluent 侧 `.Default(...)` 可保留，因为 Fluent 面本来就是短词）；命名决策应补进 §4 决策点表（当前 §4 九条里没有命名这条，而它是公共 API 面，后改代价最高）。

#### M3【§0】结论表的"待评审拍板"只列 3 项，§4 列 5 项待拍板——漏了 §4.4 与 §4.5
- **定位**：草稿 17 行 vs 187-191 行
- **问题**：§0 第 4 行写「待评审拍板：① 反向映射语义；② 与 Convert 的组合次序；③ Default 定位与是否立项的频率判据」——3 项。§4 决策点表列为待评审拍板的是 5、6、7、8、9 共 5 项，即 §4.1/§4.2/§4.3/**§4.4**/**§4.5**。§0 漏的 §4.4（投影策略）恰是 B3/H2 所在、权重不低。
- **修订建议**：§0 补全 5 项，或改成「见 §4 决策点表（5 项待拍板）」。

#### M4【§7】无 S/M/L、无路线总量；与任务书期待的结构不对应
- **定位**：草稿 312-323 行
- **问题**：全文 grep `触点` / `S/M/L` / `5×S` / `M-L` 均 **0 命中**。§7 只有 6 条定性条目。保守路线与积极路线的差异只出现在 §2.5/§4.4 的定性描述，**没有总量对比**，读者无法判断"积极路线贵多少"。
- **修订建议**：与 B4 合并处理——触点表 + 两路线总量 + 每项 S/M/L。另 §7 末句「若判 NO，此成本全部省下」是对的，但缺 YES 分支的成本结构（最贵的三项是谁）。

#### M5【§6】`REQ-20261207-05` 全仓库无来源，应标待核实
- **定位**：草稿 304 行
- **问题**：`REQ-20261208-04` 有源（`CHANGELOG.md:33`）、`REQ-20261207-10` 有源（`CHANGELOG.md:19`、`docs/zh-CN/how-to/fluent/convert.md:80`）；但 `REQ-20261207-05` 在 CHANGELOG / src / test / docs **全仓库 0 命中**，只在本草稿里出现一次。
- **修订建议**：标「待核实（本仓库未见登记）」或换成本仓库可追溯的 CS9035 证据（`src/NCMapper.SourceGen/CodeGenerator.Collections.cs:324/403/447/478/526` 有 5 处 CS9035 防护注释，可直接引）。

#### M6【§2.2】「Default 比 Convert 更简单」对运行时引擎低估：不是更简单，是另一套
- **定位**：草稿 91-95 行
- **问题**：「表达式树里发一个 `Condition(...)` 节点即可，无需解析静态方法」——在**表达式构造**这一层是对的。但运行时引擎的接入面不是一处：`AssignmentPlanner.Plan` 的规则表（`Shared/assignmentplanner.cs:14-25` 已列 8 步 A 链）、`AssignmentKind` 枚举（`assignmentplan.cs:13`，`Strategies/AssignmentStrategyResolver.cs:36` 按 `Enum.GetValues<AssignmentKind>().Length` 定长数组）、新策略类注册（`:49-50` 明写漏注册 = 静默跳过赋值）、`MapperBase.TryBuildSingleBinding`（`MapperBase.cs:557`）。所以是"另一套触点"，不是"更轻"。
- **修订建议**：§2.2 结论改为「表达式构造更轻，但接入面另有一整套（4 处），成本与 Convert 同量级」；并把 4 处写进 §7（B4 ③）。

#### M7【§8】流程与任务书冲突
- **定位**：草稿 329-331 行
- **问题**：§8 第 1-2 步写「用户审阅本草稿 v2（当前步骤）→ 审阅反馈后修订 → 三路独立评审」。本次三路评审是**直接对 v2 做的**，没有经过"用户审阅反馈 → 修订"这一步。
- **修订建议**：§8 按实际流程修正，明确 v2 已进三路评审；若用户审阅也在并行，写清两者谁先谁后、评审结论与用户意见冲突时以谁为准。

---

### low

- **L1【§2.1 诊断码行】** 草稿 83 行写「新增（类型不符 / 源不可达 / 与 Ignore 矛盾等）| NCMAP_F24/F23 同族」。F23/F24 是 Fluent 族已占号，F 族当前最大号 **F71**（`DiagnosticDescriptors.Fluent.cs:9-12` 头部注释 + F68/F69/F70/F71 为 Member 三段式防呆族），主族最大 **NCMAP048**。建议写「F72+ / NCMAP049+」，避免编号争用。（注：F 族登记面为六处，`DiagnosticDescriptors.Fluent.cs:675/854` 明写。）
- **L2【§5 引用格式】** 竞品引用用 `MapperAttribute.cs:54-60` 等裸文件名，与 §2 的 `文件:行号` 口径不一，且没标仓库相对路径。建议统一为 `Riok.Mapperly/src/Riok.Mapperly.Abstractions/MapperAttribute.cs:54-60`，并给出仓库版本（commit/分支），否则他人无法复核。
- **L3【§2.4 vs §2.5 标题句】** §2.4 首句「**必须降级**」与 §2.5「**不一定降级**」正面对冲。§2.5 是对 §2.4 的升级论述，但 §2.4 未加限定，顺序阅读者先得的结论会被后文推翻。建议 §2.4 改为「按保守路线**必然降级**（路线选择见 §2.5/§4.4）」。
- **L4【引用完整性】** 全文仅 2 处「待核实」（125、230 行），但 §2.2 的「现状 `[Convert]` 在运行时引擎下走 `ConvertStrategy`/`ConvertUsingStrategy`，**已核实可用**」未给行号（实际可引 `ExpressionBuilder.cs:244/377/458`、`Strategies/AssignmentStrategyResolver.cs:38/45`）；§0 的「已实测」也未给 SQL 输出。建议给行号 / 给 SQL。
- **L5【§0 表格结构】** 第 15、16、17 行是两列，但第 15 行「**技术可行（已核实，§2）**：……」只有一个单元格（表格语法破损），markdown 渲染会错列。建议补齐 `| 技术可行 | ... |`。
- **L6【§2.1 "零新范式"措辞】** 「零新范式」与 §2.2（运行时引擎另加 Condition 节点）、§2.5（投影工厂新增翻译）自相矛盾——严格说这是"挂载链路零新范式，非挂载链路有新形态"。建议加限定词。

---

## ③ 真歧义点（本路独有，重点标注）

下列 6 条是我这一路独立发现的，且都不是"读漏了"而是"读到了另一处证据"。三路汇总时若只出现在本路，建议按真歧义点走用户裁决，不要按少数票丢掉。

1. **★ 语义族归属之争（H3 + H1）**：Default 到底该照 `MapWhen`（决定是否赋值）还是照 `Convert`（加工源值）建模。草稿全程按 Convert，我判按 MapWhen。这一条会改写 §2.1、§4.1、§4.4、§6 四处结论，是本次评审**分歧面最大**的单点。若另两路也按 Convert 走，说明这是真歧义，需要一次明确的架构裁决，而不是三票两胜。

2. **★ 特性侧能力集硬限制（B2 + H6）**：decimal / Guid / DateTime / DateTimeOffset / 任意 struct 的默认值**在特性侧写不出来**（CS0182，csc 实测 7 组）；decimal 更是"编译过但值类型是 double"。这直接判死 §2.3「逐点完全等价」。我看另两路不太可能都去实测编译器——这条最可能是孤证。

3. **★ 降级的对级放大效应（B3）**：一处 Default → 整对投影降级、多一次查询。草稿把代价写成"浪费一个字段的可投影性"。这是**量级级**的事实分歧，不是措辞分歧。若三路都按草案的"简单"结论走，§4.4 的倾向就是错的。

4. **★ 行业共识被 AutoMapper 推翻（B1）**：任务书只点名 Mapperly/Mapster 两家，我主动扩到 `D:\Code\2026\AutoMapper`（本地就有）才看到完整链路 + 投影支持。取样范围不同 → 结论相反。这是"取样边界"造成的真歧义，需要明确定"行业共识"这个词的样本定义。

5. **★ §4.3 判据在本仓库得 0 样本（H9）**：1136 处 `.Convert(`、843 处 `.Member(`、230 处 `[Convert(`，映射表达式内 `??` 命中 **0**。这说明"grep 密度"这条判据在本仓库不可执行——判据本身的可行性是个独立问题，容易被当成"证据不足=倾向 NO"直接跳过。

6. **★ FreeSql IIF 缺口与 Default 正面相撞（H8①）**：`FreeSqlNullGuardStripVisitor` 的存在证明 FreeSql 对 `IIF 内嵌 MemberInit` 有实测炸点，且补丁判据要求 `IfTrue` 是 **null** 常量；Default 的 `IfTrue` 是非 null 常量 → 补丁覆盖不到。这条只有读到那个 visitor 的注释才会发现，直接影响 §4.4 积极路线的可行性判断。

---

## ④ 阶段建议

### 结论：**不可进入方案书阶段**。必须先修 8 项（4 blocker + 4 high）。

理由不是"瑕疵多"，而是四个维度里三个的**结论方向会被推翻**：必要性（B1 反方支柱断）→ §4.3 判据要重做；可行性（B2/B3/H3）→ 双通道等价前提与 §4.4 倾向都要重算；工作量（B4）→ 成本结论偏低且漏了会静默失效的点。在方向未定的情况下写方案书，等于把待定项当已定项落进设计。

### 必须修订项（blocker / high，方案书前完成）

| # | 项 | 章节 | 判"修好了"的标准 |
|---|---|---|---|
| 1 | **B1** 竞品扩到三家（含 AutoMapper 全链路 + 投影支持），结论从"行业共识=不值得"改为"无共识" | §1.3 末段、§4.3、§5 | §5 有 AutoMapper 条目且引 `NullSubstitute` 配置面/特性面/CLR 面/投影面四处行号；§1.3 与 §5.3 同口径 |
| 2 | **B2** 明确特性侧可用类型域，§1.1 示例换成可实现形态，A-xx 等价对改按类型域分档 | §1.1、§2.3、§3.2、§3.3 | 给出类型域表格（基元/string/enum/null ✅；decimal/Guid/DateTime ⚠️ 走哪条路）；示例逐条可编译 |
| 3 | **B3** 按"对级降级 + 多一次查询"重写保守路线代价，重算 §4.4 倾向 | §2.5 表格、§4.4 | 代价列写明"单字段触发、整对降级、多一次查询"；倾向有对应理由（或新增第三条路线） |
| 4 | **B4** §7 重做为触点表（含 NCMAP019 家族清单、特性全名常量、运行时三件套、诊断六处、ReversePlanner 四处、双语+samples、cm 级能力位），保守/积极各给总量 + S/M/L | §7 | 触点表不少于 13 行，每行有证据路径；两条路线各一行总量 |
| 5 | **H1** 更正 `ReversePlanner.cs:121` 引文语境，反向先例改按语义族归属选（MapWhen 剥离 or Convert 不消费） | §4.1 | 引文带完整上下文；反向处置与诊断码口径变明确 |
| 6 | **H3** 语义族改判为 MapWhen 族（或明确论证为何仍按 Convert），并同步 §2.1/§4.1/§4.4/§6 | §2.1 | §2.1 参照列以 MapWhen 为主，"挂载点同族≠语义同族"写明 |
| 7 | **H7** 清掉"本地无 ORM 实测环境"，§0 与 §2.5 口径一致（测了给 SQL，没测全文标未验证） | §0、§2.5 | 全文搜「已实测」与「待核实」，无互斥表述 |
| 8 | **H9** §4.3 取证判据换成可执行的（业务仓库 / 代理指标），"无证据则倾向 NO"改为"挂账待用户裁决" | §4.3 | 判据能被执行，且不把举证失败当否决 |

### 建议修订项（可攒到方案书，但要带进方案书的输入清单）

| # | 项 | 章节 | 归属 |
|---|---|---|---|
| 9 | **H2** §3.1 的 `RequiresDowngrade => true` 改占位；§2.1 补"编译期特性自声明 + 运行期能力位扫描"两条腿 | §3.1、§2.1 | 方案书（依赖 §4.4 拍板） |
| 10 | **H4** §4.2 补候选 C（Default 仅无 Convert 时生效）+ 标注候选 A 需改「Convert 优先」铁律 + 运行时判定序同步 | §4.2 | 方案书（决策点） |
| 11 | **H5** §4.5 判据换成"Convert 输出是否可能为 null"；倾向改"默认禁止叠加 + Warning 可豁免" | §4.5 | 方案书（决策点） |
| 12 | **H6** §3.3 改"可隐式常量转换归一"，两通道强度差异进 A-xx 允许差异栏 | §3.3 | 方案书 |
| 13 | **H8** §6 补 5 条风险（FreeSql IIF / MapWhen 次序 / 双通道双声明 / Default×Mask/Format/FromJson/MapTree / 源非可空 no-op） | §6 | ①②必须方案书前定；③④⑤进决策点/诊断项 |
| 14 | **M1** §1.2 补静态方法 + MapWhen+初始化器两个出口 | §1.2 | 方案书 |
| 15 | **M2** 特性改名 `[MapDefault]`（或明确保留 `[Default]` 的理由），命名补进 §4 决策点表 | §3.1、§4 | 方案书（公共 API 面，越早定越好） |
| 16 | **M3** §0 待拍板 3 项 → 5 项（补 §4.4、§4.5） | §0 | 随手改 |
| 17 | **M4** 与 B4 合并 | §7 | 随手改 |
| 18 | **M5** `REQ-20261207-05` 标待核实或换 CS9035 代码证据 | §6 | 随手改 |
| 19 | **M6** §2.2 结论改"接入面另一套（4 处），成本与 Convert 同量级" | §2.2 | 随手改 |
| 20 | **M7** §8 流程按实际修正 | §8 | 随手改 |
| 21 | **L1~L6** 编号预占（F72+/NCMAP049+）、竞品引用加路径与版本、§2.4 加限定、补行号与 SQL、§0 表格补单元格、"零新范式"加限定 | 各处 | 随手改 |

### ④.2 本路对 §4.1–§4.5 五个待拍板点的意见（供汇总时对比三路）

| 决策点 | 本路意见 | 依据 |
|---|---|---|
| **§4.1 反向映射** | **正向专属**（与草案倾向一致），但**理由要换**：不是"符合现有方向门惯例"，而是"与 MapWhen 条件守卫的反向剥离同构"。反向需要一个诊断码（对齐 NCMAP046/033 有码惯例），草案缺这条。 | H1、H3 |
| **§4.2 组合次序** | **候选 B（先 Convert 再 Default 判）**，即与既有「Convert 优先于所有其他转换路径」铁律一致；并补候选 C（Default 仅在无 Convert 时生效）作为**首选**——理由见 H5：Default ⊂ Convert，叠加本身就是冗余。若必须支持叠加，取 B。 | H4、H5 |
| **§4.3 是否立项** | **本路不投"立项/不立项"票**，因为判据当前不可执行（H9）。本路给的是：① 反方支柱（行业共识）不成立 → 默认推力消失；② 存在成熟对标形态（AutoMapper `[NullSubstitute]` + 投影支持），做的话有参照；③ 但 §3.5 的真子集定位决定它只是语义糖。**建议把这条交用户裁决**，而不是评审代拍——评审没有业务频率数据。 | B1、H5、H9 |
| **§4.4 投影策略** | **本路反对草案倾向（先保守）**。保守路线的真实代价是对级降级（B3），等于给 AsDto 全局埋雷；若立项且预期用于列表页，应走积极路线，或走**第三条：Default 命中投影即报诊断拒绝使用**（明确"本字段不支持投影"，把选择权交用户，不静默降级）。 | B3、H8① |
| **§4.5 共存冲突** | **选项 ③ 变体：默认禁止共存 + Warning 可豁免**。草案说 ③ 会误伤"Convert 纯变换 + Default 回退"，但按 §3.5 的真子集定位，这个组合的正确写法是**在 Convert 的 lambda 里做回退**（`s => s.X ?? 默认`），不需要 Default。所以"误伤"的前提不成立。 | H5 |

---

## 附：本报告的核实清单（可复核）

**仓库内引用（已逐条打开确认）**
`FluentExtractor.cs:413/423/434`、`FluentExtractor.cs:324/560/1333`（三处 switch）、`FluentExtractor.cs:906-923`（F59 真冲突）、`FluentExtractor.Declarations.cs:318-321/360-380`、`FluentDeclarationKind` 枚举、`MappingSnapshotBuilder.cs:1207`、`CodeGenerator.Mapping.cs:1623-1640/1632/2064-2066`、`CodeGenerator.WhenGuard.cs:255-259`、`CodeGenerator.ConverterCall.cs:14/38-40`、`CodeGenerator.Conversion.cs:211-213`、`DegradationDetectorBase.cs:124/154-166/172-180/214`、`ExpressionBuilder.cs:116-118/244/377/458`、`ProjectionExpressionFactory.cs:1739/1747/1839`、`ReversePlanner.cs:118-121/265/306/360/382/421`、`Shared/assignmentplan.cs:13`、`Shared/assignmentplanner.cs:14-25`、`Strategies/AssignmentStrategyResolver.cs:36-52`、`FluentMappingConfig.cs:86/101/231/253/307/327/366/575/590/601`、`IProjectionPolicy.cs`、`MapFormatAttribute.cs`、`MapDefaultsAttribute.cs:1-12`、`attributenames.cs:12-76/87-99`、`MappingExtractor.cs:1809-1882`、`RuntimeComposeMapping.cs:31-52`、`Models.cs:1315/1322/406-418`、`Models.Snapshots.cs:518-520`、`DiagnosticDescriptors.Fluent.cs:9-12/675/756-768/854`、`FreeSqlNullGuardStripVisitor.cs:1-14`、`CHANGELOG.md:19/33`、`docs/zh-CN/explanation/dual-channel.md:31/35/84/90/146`、`docs/zh-CN/explanation/reverse-mapping-semantics.md:139-143/159-174/178-205`、`docs/zh-CN/explanation/orm-degradation.md:149`、`docs/zh-CN/explanation/mechanics/constructors-and-types.md:228`、`docs/zh-CN/how-to/declarative/advanced.md:27-33/37`、`docs/zh-CN/how-to/faq.md:80-100`、`docs/zh-CN/getting-started/migrating-from-other-mappers.md:9`、`test/NCMapper.IntegrationTests/NCMapper.IntegrationTests.csproj:22-34`、`test/NCMapper.IntegrationTests/C10ActionLabelTraceTests.cs:62/132-135`、`test/NCMapper.IntegrationTests/AutoIncludeIntegrationTests.cs:106+`

**仓库外本地源码（竞品）**
`D:\Code\2026\AutoMapper/src/AutoMapper/Configuration/IMemberConfigurationExpression.cs:293-297`、`Configuration/MemberConfigurationExpression.cs:29`、`Configuration/Annotations/NullSubstituteAttribute.cs:10-20`、`Execution/ExpressionBuilder.cs:178-179`、`Execution/TypeMapPlanBuilder.cs:536-538`、`QueryableExtensions/ProjectionBuilder.cs:179-199`、`MemberMap.cs:35`、`PropertyMap.cs:44/56/65`
`D:\Code\2026\Mapperly/src/Riok.Mapperly.Abstractions/MapperAttribute.cs:43/51/60`、`MapValueAttribute.cs:8-32`
`D:\Code\2026\Mapster/src/Mapster.Core/Attributes/BaseAdaptAttribute.cs:31-35`、`Register/AdaptAttributeBuilder.cs:149-153`、`Register/PropertySettingBuilder.cs:33-38/82-88`

**本路自测（非仓库既有数据）**
- csc 直调编译探针 7 组（`[Default(...)]` 类型集边界），结论见 B2 表格
- 频率统计：`.Convert(` 1136、`.Member(` 843、`[Convert(` 230、映射表达式内 `??` 0、含配置文件的 `??` 605
- 字面量检索：`触点`/`S/M/L`/`5×S`/`M-L`/`R1`~`R4`/`C1`~`C4` 在草稿中均 0 命中

---

*本报告为三路评审之 R1，独立完成，未参考另两路结论；结论以三路汇总为准。*
