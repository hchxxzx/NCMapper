# REQ-20261209-01《NCMapper Default 终端可行性分析》三路评审 R2 报告

> 评审人：review-2（deepseek 路）｜日期：2026-12-09｜对象：REQ-20261209-01-default-terminal-feasibility.md（草稿 v2）
> 核实方式：本仓库源码逐条抽查（附本次复核结果）；竞品 Mapperly/Mapster 本地源码逐条复查；中央库（kb.sqlite）历史登记核对。
> 本报告只评审，不修改草稿原文。

---

## ① 总体判断

**必要性：框架成立，但两处关键论据不成立，须修订后才能作为评审依据。**
§0/§1.4 的开放性做得好——「待评审不预设结论」言行一致，正反论据都摆了，§4.3 的 YES/NO 双分支 + 「无证据则倾向 NO」是干净的开放姿态。但（1）「行业共识 = null 回退是转换特例」的论断只基于 Mapperly/Mapster 两家样本，且 §5.1 对 Mapperly 的归纳有一处事实性过强（详见 F3）；生态里最有历史地位的 AutoMapper 有 `NullSubstitute` 这一专门的「null→默认值」声明式 API（本次评审联网核实失败，标「待核实」，但该 API 属广为人知面，草稿竞品对照漏了这一家即不足以支撑「行业共识」措辞）。（2）任务书与经验规范（kb #1312）要求的 R1-R4 收益 / C1-C4 成本编号权衡框架在草稿里没有落地：草稿只有 §1.3 三支点表，R3 投影性能散落在 §2.5/§4.4、R4 差异化在 §1.3 被当作「逆共识」的负资产而非附兑现条件的收益项。判据的「可操作性」也存疑：§4.3 频率判据要 grep「真实业务代码」，但真实业务代码不在本仓库（本仓库 samples 内 `??` 二十来处全非映射回退场景），评审者实际上无处取证——判据写了却执行不了。

**可行性：技术论据总体扎实，本路逐条复核源码引用全部命中；但草稿在投影策略上自我矛盾，且有一处内部硬冲突。**
本路复核了草稿 §2 全部关键引用：FluentExtractor.cs:413/423（case Mask/Format）✓、MappingSnapshotBuilder.cs:1207（`pm.MaskType = declared.MaskType`）✓、CodeGenerator.Mapping.cs:1632（BuildStaticConverterCall）✓、DegradationDetectorBase.cs:157（`if (p.HasConverter) return "Convert"`）✓、ReversePlanner.cs:121（「反向映射恒无条件赋值」注释原文逐字命中）✓、NCMAP_F23/F24/NCMAP033 存在 ✓、ExpressionBuilder.cs:116-118（RequiresDynamicCode + BuildMapBody）✓、Strategies/ConvertStrategy.cs 与 ConvertUsingStrategy.cs 存在 ✓、ProjectionExpressionFactory.cs:1739/1747/1839（Expression.Condition 现用于导航/集合 null 保护）✓、dual-channel.md:84（A-xx 等价对门禁，zh-CN 行号命中）✓。竞品行号也全部命中（MapperAttribute.cs:60/51、MapValueAttribute.cs:20-32、BaseAdaptAttribute.cs:31-34、AdaptAttributeBuilder.cs:149-151、PropertySettingBuilder.cs:82-88）。引用纪律是草稿最强的一面。但：§2.4 说「Default 必须降级」、§2.5 紧接着说「Default 不一定降级」、§3.1 的 DefaultAttribute 骨架又把 `RequiresDowngrade => true` 写死——§4.4 明明是待拍板项，草稿正文和 API 骨架已经替评审答了。另外 §1.1 的招牌示例 `.Default(DateTime.MinValue)` 与草稿自己的 §3.2「只支持编译期常量字面量」硬冲突（DateTime.MinValue 是 static readonly 字段不是编译期常量；且 DateTime 类型根本不能作特性实参，特性通道永远做不了这个场景——详见 F1，这是本路发现的最重要的自洽性问题）。

**工作量：三个维度里最弱，按规范口径不成立。**
§7 只是一张 6 条定性清单，没有 S/M/L 复杂度标注，没有保守/积极两条路线的总量对比（规范 kb #1312 第 5 条明确要求，任务书核查要点也点名要 10 触点 S/M/L——草稿现状与该要求不符）。触点清单有实质遗漏：**运行时表达式树引擎没有触点**——§2.2 用整节论证了「反射映射路径可行且更轻」，§7 的清单里却没有 ExpressionBuilder/Strategies/AssignmentKind 任何一条；文档（zh/en 双语 how-to/reference/attributes-index）、诊断 resx 资源、samples 示例也全部缺席。「发射内核 1 套共用」是 §7 成本论证的核心，但 §6 没有引 REQ-20261208-03（挂账）：Convert 的两通道采集就是「声称共用、实际两份并存」的复审遗留——Default 的「共用」主张恰恰踩在同一条历史坑上却没进风险表。

---

## ② 发现项

### blocker（0 条）

无。未发现「下游必然采纳错结论」级别的缺陷；以下 high 项修订后即可进入方案书。

### high

**F1【§1.1 × §3.2 内部硬冲突：DateTime.MinValue 示例在自己定的约束下做不了】**
- 定位：§1.1（行 30）示例 `.Default(DateTime.MinValue)`；§3.2（行 151-155）「只支持编译期常量字面量…这条被特性侧实参限制自动锁死」。
- 问题：C# 里 `DateTime.MinValue` 是 `static readonly` 字段，不是编译期常量；且 C# 特性实参类型白名单（基元/string/Type/enum 及其一维数组）根本不含 DateTime——`[Default(DateTime.MinValue)]` 在语言层面编译不过。于是草稿的第三个动机示例在双通道等价的自我约束下：特性通道永远不可能，Fluent 通道若严格按 §3.2「只支持常量字面量」也做不了。动机示例与设计约束自相矛盾，方案书若照抄会直接踩坑。
- 修订建议：三选一并写明——① 示例删掉 DateTime.MinValue，只留 string/int 等真常量场景，DateTime 类场景明示「走 Convert」；② §3.2 放宽为「Fluent 侧允许符号级可转录的字面量/静态字段引用（转录引擎已支持符号级限定名重写，见 FluentMappingConfig.cs:356-357 的 Convert 无捕获 lambda 先例），特性侧维持语言白名单，等价面按交集对齐并写进 A-xx 例外清单」；③ 维持 §3.2 收紧，但把「DateTime.MinValue 属 Convert 场景」写进 §3.5 边界表。倾向 ②（机制上已存在先例，且 ①③ 都在砍动机场景的真实需求）。

**F2【「行业共识」论断证据面不足：两样本外推 + 疑似 AutoMapper 反例缺席】**
- 定位：§1.3（行 58）、§5.3.1（行 293）「行业共识是『null 回退 = 转换的一个特例』，不值得单开终端」「NCMapper 做 Default 是逆行业共识的差异化」。
- 问题：核实面只有 Mapperly/Mapster 两家，而生态内使用最广的 AutoMapper 提供 `NullSubstitute` ——按成员声明「源为 null 时替换单个默认值」的专门 API（`o => o.NullSubstitute("默认")`）。本次评审联网核实失败（web 工具不可用），**标「待核实」**；但若属实，「行业共识 = null 回退是转换特例」整句不成立，反而应写成「AutoMapper 有先例、Mapperly/Mapster 无」——这对必要性评审是方向性影响（评审者会被误导投 NO）。
- 修订建议：方案书前必须补第三家核实（AutoMapper 源码或文档，本地无源码则联网查并留链接；确实查不到就把该句降级为「两家样本对照，不构成共识判断」）。在核实完成前，§1.3/§5.3 不得把「行业共识」当作判 NO 的论据使用。

**F3【§5.1 对 Mapperly 的归纳过强：方法级默认值回退明明存在】**
- 定位：§5.1 结论（行 278）「Mapperly 的 null 哲学是『允许/抛异常』，不是『回退默认值』」。
- 问题：`ThrowOnMappingNullMismatch = false` 的官方语义（Mapperly 本地源码 MapperAttribute.cs:36-43 doc 原文）就是「tries to return a default value: string.Empty / default / new()」——这是**内建的方法级 null→默认值回退**，只是粒度是 mapper 级而非逐成员级。草稿主结论「Mapperly 无逐成员声明式 null→常量回退 API」仍然成立，但「哲学不是回退」这句被本地源码证伪了一半。
- 修订建议：§5.1 结论改为「Mapperly 无**逐成员**声明式回退 API；有 mapper 级 `ThrowOnMappingNullMismatch=false` 的整方法默认值回退（MapperAttribute.cs:36-43），粒度不可逐字段控制」——这反而让正方多了一条论据（竞品承认该需求存在，只是没做逐成员粒度）。

**F4【§7 工作量拆解未达规范口径：无 S/M/L、无路线总量、漏运行时引擎触点】**
- 定位：§7（行 312-323）。
- 问题：① 全节无 S/M/L 标注，无保守路线（5×S+4×M 口径）与积极路线（+投影工厂 M-L）的总量对比——规范 kb #1312 第 5 条与任务书均点名要求；② 触点遗漏运行时表达式树引擎（ExpressionBuilder.BuildMapBody 分支 + Strategies/AssignmentKind 注册——§2.2 论证了它可行，§7 却不给它记账）；③ 文档（zh/en 双语）、诊断 resx 资源、samples 示例三个常规触点缺席；④ 「发射内核 1 套共用」的成本假设没有对应风险条目（见 F7）。
- 修订建议：§7 重做为触点表（触点 / 通道 / S-M-L / 路线归属），至少补：运行时引擎、公共 API 面（FluentMappingConfig 新重载 + DefaultAttribute）、诊断资源、双语文档、samples；保守/积极两路线各给一行总量。

### medium

**F5【§2.4 与 §2.5 表述冲突；§3.1 骨架预设了待拍板决策 §4.4】**
- 定位：§2.4（行 109）「必须降级——与 [Convert]/[Mask] 同口径」；§2.5（行 113）「Default 不一定降级」；§3.1（行 146）骨架 `RequiresDowngrade => true`。
- 问题：同一份草稿对同一问题给出「必须」与「不一定」两种表述；且 API 骨架把保守路线写死，评审者读到 §4.4 时已被锚定。
- 修订建议：§2.4 改为「按保守路线（§4.4 待拍板）必须降级」；§3.1 骨架加注「该字段取值随 §4.4 裁决，保守=true / 积极=按源可空性与声明动态判定」。

**F6【变换槽叠用组合面缺失：Default×Mask / Default×Format / Default×MapTree 无决策、无风险】**
- 定位：§4.2 只讨论 From+Default+Convert；§4.5 只讨论 Convert+Default；§6 无对应行。现状物化判定序注释「Mask → Format → FromJson/MapTree」（MappingSnapshotBuilder.cs:1203），现有策略族已有 ConvertThenMask / FormatThenMask / ConvertUsingThenMask 等组合策略（src\NCMapper\Strategies\）。
- 问题：Default 进入「变换槽」后与 Mask/Format/MapTree/FromJson 的叠加次序、语义（如源 null → Default 常量 → 该常量是否再过 Mask/Format？）完全未讨论。这不是记账类缺引用，是机制级组合爆炸点——现有 Convert 的组合面就是靠成对的 Then-Mask 策略扛下来的，Default 至少要回答「与 Mask 叠加时谁先谁后、组合策略要不要新增」。
- 修订建议：§4.2 扩为「Default 在变换槽链路中的插入点」单一决策（与既有 条件→转换→赋值 次序兼容），§4.5 表补 Default×Mask/Format 两行场景，§6 加一行组合策略风险。

**F7【§6 漏引 REQ-20261208-03（挂账）：「两通道采集/发射共用」的历史遗留直接适用】**
- 定位：§6（行 299-308）风险表；§2.3/§7 的「发射内核共用」主张。
- 问题：登记簿 REQ-20261208-03（kb id 1250，状态挂账）记录的就是「属性通道与 Fluent 通道 [Convert] 采集两份并存、措辞却称共用同一内核」的复审遗留。Default 的核心成本论证恰是「发射内核 1 套共用」，同一类声称、同一类风险，风险表却未收。
- 修订建议：§6 加行：风险「『共用内核』名不副实（先例 REQ-20261208-03）」，处置「开卡时验收标准必须含『两通道物化产物走同一发射函数』的结构性断言/测试，而非注释声明」。

**F8【§4.3 频率判据取证对象不可操作】**
- 定位：§4.3（行 223）「真实业务代码里 null 回退的出现次数（grep ?? …）…无证据则倾向 NO」。
- 问题：真实业务代码不在本仓库（samples 内 `??` 全是防御性输出/错误消息，非映射回退）；评审者与后续方案书阶段都无处按此判据取证。判据写了等于没写，评审只能靠印象投票——恰恰违反「判据可操作」的要求。
- 修订建议：把取证对象改写为可执行口径，如「① NCMapper 已知下游/样例场景清单（kb #1299 的 HasVoid←VoidedAt 类）逐个判断是否可用 Default 表达；② samples/docs 现有配置中『Convert 内含 ?? 常量回退』形态的计数（本路实测：0 处——samples 现有 Convert 无一是 null→常量回退形态，这条实测证据本身倾向 NO，建议写进草稿供评审参考）」。

**F9【§0 待拍板行与决策表不同步：3 项 vs 5 项】**
- 定位：§0 行 17 列①②③三项；§4 决策表 #5-#9 共五项待评审拍板（含 §4.4 投影策略、§4.5 共存冲突）。
- 问题：结论先行区漏列两项待拍板，评审裁决入口不完整（记账类，但发生在结论区，读者据此行动会漏裁决）。
- 修订建议：§0 行 17 补全为五项，与 §4 表逐字对齐。

### low

**F10【§5.2/竞品核实补充：Mapster 行号与路径全部复核命中，无发现；仅个别引用路径不完整】**
- PropertySettingBuilder.cs 实际路径为 `src\Mapster.Core\Register\PropertySettingBuilder.cs`，草稿写裸文件名，可补全路径免歧义。记账类。

**F11【源不可空（非可空值类型/非可空引用类型）时 Default 恒不触发，无诊断设计】**
- §2.1 诊断码行只列「类型不符 / 源不可达 / 与 Ignore 矛盾」。源为 `DateTime`（非可空）或 NRT 非空标注引用类型时 Default 是死配置，应考虑 Info 级诊断。建议补进 §2.1 诊断码清单。

**F12【§4.1 缺第三选项：显式 opt-in 反向消费】**
- API 已有 `overrideIgnore` 参数先例（§3.1 草稿自己就写了），仿此给 `Default(v, overrideReverse:false)` 一类的显式开关是介于「正向专属」与「恒双向」之间的自然选项。不必采纳，但决策表里缺席。建议补行并同样交评审。

**F13【MapWhen 链路槽位未在 §4.2 定位】**
- 现有链路次序注释「条件 → 转换 → 赋值（条件看到转换前的源字段值）」（FluentMappingConfig.cs:508）。§6 有「MapWhen 组合」行但只谈生效/不生效，未谈 Default 在该次序链里的位置。建议并入 F6 的「插入点」决策统一裁决。

**F14【Default(null)/空串常量边界】**
- §3.4 覆盖了空串，未覆盖 `Default(null)`（null→null 恒等无意义，应编译期报错或静默拒收）。建议补一句。

**F15【「本地无 ORM 实测环境」表述待斟酌】**
- samples/05-Orm 与 NCMapper.FreeSql 包在仓库内；FreeSql 自带表达式→SQL 翻译器，理论上可本地探针出 SQL 文本（EF 需关系型 provider 才看得到真 SQL）。§2.5 的「待核实」标注本身合规，但「无环境」的说法过绝对。方案书阶段可先做 FreeSql 探针消掉一半待核实项。

**F16【§2.3 MapCtorParam「技术硬限制」断言无来源】**
- 该句是论证双通道同步的关键类比，但未附文件:行号，也未标「未验证」。按草稿自己的引用纪律应补来源或标注。

**F17【构造器实参路径与深拷贝路径的 Default 语义未提】**
- [Convert] 在构造器实参路径有明确处理（CodeGenerator.cs:868 ApplyWhenToConstructorArg），深拷贝路径消费 [ConvertBack]。Default 是否进入这两条路径，§6/§4 均未提。低概率踩坑，方案书补一句即可。

---

## ③ 真歧义点（本路重点标注，疑似孤证）

1. **F1（DateTime.MinValue 与 §3.2 硬冲突）**——动机示例被自己的约束证伪，且牵出「Fluent 转录能力 vs 特性语言白名单」这个双通道等价的深水区问题（转录引擎本可支持静态字段引用，草稿用「自动锁死」一句话带过，锁死了不该锁的场景）。若另两路未提出，此条最值得单独立卡。
2. **F3（Mapperly ThrowOnMappingNullMismatch=false 就是内建默认值回退）**——本地源码 MapperAttribute.cs:36-43 原文可逐字验证，直接修正 §5.1 结论句；若属实还将反向支撑立项正方。
3. **F6（Default×Mask/Format 变换槽组合面缺失）**——机制级遗漏，现有 Convert 的组合面就是靠成对 Then-Mask 策略扛的，Default 不回答插入点就无法估工作量。
4. **F7（REQ-20261208-03 未入风险表）**——「共用内核」主张与挂账遗留同一模式，登记簿有据可查。

---

## ④ 阶段建议

**结论：暂不进入方案书阶段。存在 4 项必须修订（high），修订后可直接进入，无需第二轮完整评审（medium/low 可攒到方案书一并落）。**

必须修订项（进方案书前完成）：

| # | 发现 | 最低修订动作 |
|---|---|---|
| F1 | §1.1 示例 × §3.2 约束硬冲突 | 三选一改示例/改约束（本路倾向放宽 Fluent 转录、等价面按交集），并在 §3.5 边界表落 DateTime 场景归属 |
| F2 | 「行业共识」证据面不足 | 补 AutoMapper 核实（源码/文档+链接）；核实完成前删去「行业共识/逆共识」措辞，降级为两家样本对照 |
| F3 | §5.1 Mapperly 归纳过强 | 按 MapperAttribute.cs:36-43 原文修正结论句（逐成员 vs mapper 级粒度） |
| F4 | §7 无 S/M/L、漏运行时引擎等触点 | 重做触点表，补运行时引擎/API 面/诊断资源/双语文档/samples，给两路线总量 |

可攒到方案书的建议修订项（medium/low）：F5-F17 全部——其中 F5（投影表述冲突+骨架预设）、F6（组合面）、F7（风险表补 20261208-03）、F8（频率判据改可操作口径）、F9（§0 补全五项）建议在方案书动笔前顺手改掉，成本极低且都是草稿改动一两句的事；F10-F17 纯补充性质。

**对必要性本身的评审表态**（任务要求三维度表态，供汇总参考）：在 F2/F3 修正后，本路的倾向是——Default 作为「逐成员 null→常量回退」的语义糖，竞品粒度对照显示该需求真实存在（Mapperly 有 mapper 级回退、AutoMapper 疑似有逐成员 API，待核实），NCMapper 已有 Convert 承接复杂变换、Default 边界（§3.5）清晰可写死；正方论据成立与否最终取决于频率证据，而按 F8 的实测口径（samples 现有 0 处 null→常量回退形态的 Convert），**当前仓库内可见证据倾向 NO（不立项），除非用户业务侧给出高频场景实证（kb #1299 的 HasVoid←VoidedAt 是唯一已知实例）**。此表态仅供参考，裁决权在汇总与用户。

---

## 附：本路核实清单（源码抽查记录）

| 草稿引用 | 复核结果 |
|---|---|
| FluentExtractor.cs:413/423（case Mask/Format） | ✓ 命中 |
| FluentExtractor.Declarations.cs:318-321（SrcSegments/MaskType 槽位） | ✓ 命中 |
| MappingSnapshotBuilder.cs:1207（pm.MaskType=…） | ✓ 逐字命中 |
| CodeGenerator.Mapping.cs:1632（BuildStaticConverterCall） | ✓ 逐字命中 |
| DegradationDetectorBase.cs:157（HasConverter→"Convert"） | ✓ 逐字命中 |
| ReversePlanner.cs:121（「反向映射恒无条件赋值」） | ✓ 逐字命中 |
| NCMAP_F23/F24/NCMAP033 | ✓ 存在（DiagnosticDescriptors.Fluent.cs:252/267、Models.cs:406-418） |
| ExpressionBuilder.cs:116-118（RequiresDynamicCode/BuildMapBody） | ✓ 命中 |
| Strategies/ConvertStrategy.cs、ConvertUsingStrategy.cs | ✓ 存在 |
| ProjectionExpressionFactory.cs:1739/1747/1839（Expression.Condition） | ✓ 命中 |
| dual-channel.md:84（A-xx 门禁） | ✓ 命中（zh-CN 版行号） |
| FluentMappingConfig.cs:355-368（Convert 可见性契约/无捕获 lambda 转录） | ✓ 命中 |
| 变换槽判定序 Mask→Format→FromJson/MapTree（MappingSnapshotBuilder.cs:1203） | ✓ 命中 |
| Mapperly MapperAttribute.cs:60/51、MapValueAttribute.cs:20-32 | ✓ 命中；另发现 :36-43 ThrowOnMappingNullMismatch 默认值回退语义（F3） |
| Mapster BaseAdaptAttribute.cs:31-34、AdaptAttributeBuilder.cs:149-151、PropertySettingBuilder.cs:82-88 | ✓ 命中（PropertySettingBuilder 实际在 src\Mapster.Core\Register\） |
| kb 登记 REQ-20261208-04/20261207-05/20261207-10 | ✓ 均已收口，引用属实 |
| kb 登记 REQ-20261208-03 | 挂账中，草稿未引（F7） |
| AutoMapper NullSubstitute | **待核实**（本次评审联网工具不可用，F2） |
