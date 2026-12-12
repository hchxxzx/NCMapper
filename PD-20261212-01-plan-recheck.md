# PD-20261212-01《NCMapper Default 终端方案书》收口修订单路复核报告

> 复核对象：`PD-20261212-01-default-terminal-plan.md`（**修订后**，172 行，sha256 `3B6D158A6C394022A1E12A7880F1FBC6B8C756A8FF502F2709EA66ED19204CF4`）
> 前次被审版本：144 行，sha256 `E9AAD3E10AEA622BCC616F91F3E261F70831B894FDB349560A1E0CD29AD479E8`（本路 R1 报告所审版本）
> 修订依据：`PD-20261212-01-plan-summary.md` §⑤（P0×5 + P1×7 + P2×7）+ 用户两项新裁决（③A-1 重答、P1-7）
> 复核人：review-1（R1 路）｜日期：2026-12-12｜轮次：单路复核（按止损阀，不再开多轮）
> 边界：只复核、只写本文件；未修改方案书一字、未改任何代码。

---

## 0. 一句话结论

**修订的主干全部落地，5 项 P0 与 7 项 P1 的每一条都能在正文指到落点，P2 七项零遗漏，用户两项新裁决如实落进正文且无越权改写。** 复核通过基线成立。

但**不是零缺陷**：14 条发现里 5 条 high，全部落在「落了但落错」这一形态——写进了正文，可执行性没跟上。其中 3 条会让执行者照 AC 跑不通或让某条诊断永远无法被触发验证：

1. AC-1/AC-2 的验收命令里的 `--logger` 在本仓测试平台（MTP）下是未知选项，照抄必报错退出码 5；
2. AC-5 的观测面写的是 `DegradationDetectorBase.Evaluate(...)`——那是 internal abstract 基类的实例方法，测试里写不出这个调用；
3. 「Default × Ignore 由 F59 第①组天然覆盖」的依据不成立——Fluent 侧两条链都写不出该组合，特性侧的 `[MapIgnore]+[MapDefault]` 不走 NCMAP_F59。

这 5 条都是「改一句 / 补一句 / 删一句」级别的修订，不改变方向、不改变任何用户裁决、不需要重开评审。**建议 captain 在收口卡一次性落这 5 条 + 4 条 medium + 2 条 low，随后直接进用户终签。**

---

## 1. 复核方法与取证

| 取证项 | 方法 | 结果 |
|---|---|---|
| 修订后方案书 | 全文实读（172 行），与 R1 所审 144 行版本逐节 diff | 22 处节级改动，无一节遗漏 |
| 汇总 ⑤ 清单 | P0×5 / P1×7 / P2×7 共 19 项，逐项回正文定位 | 19/19 全部可定位 |
| 方案书引用的代码行号 | 逐条打开原文核对（17 处） | 17/17 全部准确（本次修订修掉了 R1 报的全部 5 处偏移） |
| **AC 命令可否执行** | **实跑**：直接调用已构建的测试 runner（`test/NCMapper.SourceGen.Tests/bin/Debug/net10.0/NCMapper.SourceGen.Tests.exe`）逐参数试验 | 见 §3.1，4 组实测（filter / filter-trait / minimum-expected-tests / logger） |
| 门禁断言 | 实读 6 个门禁测试 + 3 个脚本 | 与 R1 结论同源，新增核了 Check4/Check5 的机械枚举与分层要求 |
| 测试平台 | 读 `global.json`、4 个测试工程 csproj、`.github/workflows/ci.yml` | 全部 MTP；`--logger` 为 VSTT 专属（`ci.yml:131` 原文自述） |
| 门禁脚本实跑 | `pwsh scripts/check-locales-drift.ps1` | **exit 0，en 537 key 与 zh-Hans 一致**（AC-13② 当前为真，非恒真判据） |
| 漂移扫描 | 编号 / 状态词 / 交叉引用 / 计数 / 残留串全文 grep | 2 处口径不一致（见 §5），无编号漂移 |

**受限项**：`dotnet test <proj> --filter ...` 在本沙箱内**不可验证**——MTP 会为每个测试程序集起子进程，沙箱禁匿名管道，实测抛 `UnauthorizedAccessException: \\.\pipe\LOCAL\dotnet_...` 后退出 1。故本报告对 `dotnet test` 层的结论一律标注「runner 层实测 / dotnet test 层未实测」。CI 实际在跑 `dotnet test NCMapper.slnx`（`ci.yml:142`），说明正常环境可用。

---

## 2. 逐项三态结论

### 2.1 P0×5

| # | 修订项 | 结论 | 证据位置（修订后方案书 : 行） |
|---|---|---|---|
| P0-1 | 机械门禁七落点入 §3 | **已落（漏 2 个落点，见 F-01）** | §3 第 14 条 `:47-54` 七条逐条点名，各带 `文件:行号`；第 4 条 `:37` 六步 SOP 全列；风险表 `:131`（#11）、`:132`（#12） |
| ↳ 快照六步全列 | ✅ **已落** | `:37` 六步 ①②③④⑤⑥ 齐全；「漏 ②③ → 增量缓存判等 → 生成期陈旧复用，**测试红兜不住**」逐字在正文 |
| ↳ 受影响文件清单 | ✅ **已落** | `:72`（含 `Equivalence/`）、`:73`（含 `approved.txt`）、`:74`（IntegrationTests 4 TFM）、`:75`、`:76`（`locales/`）、`:77`（`scripts/`） |
| P0-2 | NCMAP050+ 更正 + 两族分列 + 索引句上界 | ✅ **已落** | `:41` 写「**F72+ / NCMAP050+ 预占**」并自述「NCMAP049 已被占用（`Models.cs:897`），F 族最大 F71、F72 空闲」；同句内两族登记面分列（数字族含「`docs/zh-CN` + `docs/en-US` 表格行 + **两语索引句上界**」，F 族原六处）；`:166` 第二个 `NCMAP050+`。全文 `NCMAP049+` grep = **0** |
| P0-3 | 五条 AC 换形态 | **已落 5/5（但 3 条形态有缺陷，见 F-03/F-05/F-06）** | AC-1 `:148`、AC-2 `:149`、AC-3 `:150`、AC-4 `:151`、AC-13 `:160` |
| ↳ AC-1 filter + 下限 + 测试类命名 | ⚠️ **落错** | `:46` 写死类名 `DefaultTerminalTests` / `MapDefaultAttributeTests` ✅；`:148` 命令含 `--filter "FullyQualifiedName~DefaultTerminalTests"` ✅ + `--logger "console;verbosity=normal"` ❌（F-06）；「N ≥ 12 passed」无对应参数（F-06） |
| ↳ AC-2 双工程 | ✅ **已落** | `:149`「**两个工程各跑一次**（`test/NCMapper.SourceGen.Tests` + `test/NCMapper.Tests`）」 |
| ↳ AC-3 A-27 + fixture + gate 脚本 | ⚠️ **漏 3 项登记（F-01）** | `:150` 有 A-27、`EquivalenceTests.Default.cs`、`[EqPair("A-27")]`、`EquivalenceRegistry` 登记、`--filter-trait "EqPair=A-27"`、`verify-equivalence-gate.ps1 -BaseRef {基线}` ✅；缺 `CapabilitySurfaceRegistry` A 行、`[Trait("Capability","A-27")]` 的 L3+L4 各 ≥1、`EquivalenceRegistryIntegrityTests` 计数 25/24→26/25 |
| ↳ AC-4 删反射 + 快照断言 + 变异 | ✅ **已落** | `:151` 全文无「反射/调用图检查」，并显式写「**已删除「反射/调用图检查」表述**（反射取不到调用关系，手段不存在）」；① 快照层单点断言 ② 变异验证（含 `touch` / `--no-incremental` 防缓存假结果） |
| ↳ AC-13 拆两条互不顶替 | ✅ **已落** | `:160` ① docs 逐路径人工核对 +「明写这是人工判定，本仓无机器门禁覆盖 docs 章节」；② `check-locales-drift.ps1` exit 0 +「管的是 `locales/**` 的 API 注释 key 差集，**与 docs 章节无关**」；两条各自标明「这条查什么 / 不查什么」 |
| P0-4 | 组合面六维补答 | **已落 5.5/6（F59 落点依据错，见 F-04）** | `:89-95` 六条：Mask/Format `:90`、Ignore `:91`、MapWhen `:92`、FromJson `:93`、MapTree `:94`、F70 分支 `:95` |
| ↳ FromJson | ✅ **已落** | `:93`「**叠加合法**（用户重答裁决）」+ 管线说明 +「FromJson 恒降级是组合的事实、与 Default 的组合合法性无关」；备选表 `:114` 记录了选项 A 被否决及否决依据 |
| ↳ MapTree | ✅ **已落** | `:94`「**天然写不出**（用户重答裁决）」+ 类型约束理由「Default 要求编译期常量，MapTree 的树节点类型不存在编译期常量，类型约束自动排除」 |
| ↳ F59 位置 | ⚠️ **落错** | `:91`「F59 真冲突表第①组（Ignore×一切）天然覆盖，无需新组」——依据不成立（F-04） |
| ↳ F70 分支 | ⚠️ **已落但口径冲突** | `:95` 正确要求「加分支，否则静默 last-wins」✅；但 `:41` 把「同维度重复 `.Default()`（F70 分支）」列进**新编号**覆盖清单（F-08） |
| P0-5 | AC-12 工程集合写实 | **已落 3.5/5（2 个工程纳入形态错，见 F-07）** | `:159` 明写 5 个工程 + 2 个排除理由；「IntegrationTests（必含，AC-5/6/11 载体）」逐字在正文；「相对基线无新增失败」措辞保留 |

### 2.2 P1×7

| # | 修订项 | 结论 | 证据位置 |
|---|---|---|---|
| P1-1 | `AssignmentKind` 追加末尾 | ✅ **已落** | `:38`「枚举**追加于末尾**（`Shared/assignmentplan.cs:86` 既有约束：策略数组按 `(int)Kind` 下标注册，**插中间即 14 个既有槽位全表错配、不抛异常不报警**）」；风险表 `:122` #2 两形态并列（漏注册 / 插错位置） |
| P1-2 | `RuntimePropertyMapping` + `HasDefault` 消费面 | **半落（消费面写成问句，见 F-02）** | `RuntimePropertyMapping` ✅ `:38`「加 Default 承载字段（仿 `HasConverter`/`HasMask` 形态，`Runtime/RuntimePropertyMapping.cs:11-50`）」；`HasDefault` ❌ `:39` 写成「**写明消费方**（Compose 循环 `:173-181` **是否**同步、投影工厂 Compose 对内**是否**翻译）」——两个未决问句，不是答案 |
| P1-3 | AC-5 观测面写死 + 明禁 SQL 反推 | **半落（观测面表达式不可编译，见 F-03）** | `:152`「**明禁**「SQL 里出现 CASE WHEN 就说明没降级」（降级路径第二段内存映射同样产 CASE WHEN）」✅；观测面写 `DegradationDetectorBase.Evaluate(sourceType, targetType, out _) == false` ❌ + 「`InternalsVisibleTo` 已核实含 `NCMapper.IntegrationTests`，`NCMapper.csproj:67`」✅（该行号实测准确，`NCMapper.csproj:67` 确为 `NCMapper.IntegrationTests`） |
| P1-4 | AC-9 扩四条 + 双通道 | ✅ **已落** | `:156` 四条 ①②③④ 各一，且标「**两通道各一条用例**」 |
| P1-5 | 可空边界消解双读 + AC 一正一负 | **半落（负向用例写不出，见 F-05）** | `:86` 消解双读 ✅「『不符』限定为『归一失败』：可隐式常量转换归一后写入即合法（目标 `int?` + `Default(0)` 归一为 0，不报诊断）」；`AC-1` 正向 ✅ `:148`「目标 `int?` + `.Default(0)` 归一允许不报诊断」；负向 ❌「归一失败形态（string 目标 + `.Default(1)`）报诊断」写不出来 |
| P1-6 | `overrideIgnore` 衔接（NCMAP022 先例） | **半落（先例引对、适用性错，见 F-04）** | `:91`「**`overrideIgnore=true` 不豁免该矛盾**（先例 NCMAP022，`Models.cs:738`：OverrideIgnore 同标即矛盾、豁免不免除）」——NCMAP022 行号与语义实测完全准确（`Models.cs:737-738`，`id: "NCMAP022"`，注释「属性级 `[MapIgnore]` 为显式忽略，不参与 OverrideIgnore 豁免」）✅；但 Default×Ignore 在 Fluent 侧不可达、特性侧不走 F59 ❌ |
| P1-7 | §6 未决 1 本次定死 | ✅ **已落** | §6 已无该条；`:97` 新增 §4 点 6「**构造器实参路径纳入**（构造参数源为 null 落 Default 回退值，与属性赋值同语义）；**深拷贝路径不纳入**（`Mapper.DeepCopy<T>()` 拷贝原样、克隆体 = 原件）」+ `:65` 不做什么第 8 条 + `:115` 备选表「深拷贝纳入 Default → 破坏拷贝语义」+ AC-11 `:158` 四条 ①②③④ |

### 2.3 P2×7

| # | 项 | 结论 | 证据位置 |
|---|---|---|---|
| P2-1 | 行号漂移 | ✅ **全落（7 处）** | `:43` `CodeGenerator.Mapping.cs:1639-1641`（实测 `:1639-1641` 为「优先于所有其他转换路径 / 必须最先判断」三段注释）✅、同条 `:1650`（实测为「`[Convert]` + `[Mask]` 共存：先转换再脱敏」）✅；`:35` `MappingExtractor.cs:1811-1822`（实测清单 `:1811-1822`，12 项）✅；`:37` `MappingSnapshotBuilder.cs:1208`（实测 `pm.MaskType = declared.MaskType;`）✅；`:16`/`:24` `DegradationDetectorBase.cs:155-167/215`（实测 `Evaluate` 在 `:215`）✅；`:25` Condition 注入点 5 处 `:1351/1430/1774/1782/1874`（实测 grep `Expression.Condition` 恰为这 5 行）✅ |
| P2-2 | 五处→四处 | ✅ **已落** | `:42`「**四处**初始化器同步：`:265/:306/:360/:421`；**`:119` 是注释行非初始化点**」——实测 `ReversePlanner.cs` 的 `new PropertyMappingSnapshot` 确为 4 处 |
| P2-3 | 状态词 | ✅ **已落** | `:7`「🔄 评审/修订在途」，与 `01-方案书模板.md:40` 状态词表逐字一致 |
| P2-4 | P2-14 出处 | ✅ **已落（该引用已整体删除）** | §6 无 P2-14；`P2-14` 全文 grep = 0。原未决 1 已按 P1-7 定为已定项，出处问题随之消失 |
| P2-5 | 频率计数 20039 | ✅ **已落** | `:27`「业务仓库实测 20039 个 `.cs`（**可行性 v3 转引 17638 已陈旧，以实测为准**）」——保留旧数并标注陈旧，可复核 |
| P2-6 | 性能基线措辞 | ✅ **已落** | `:143`「**本场景无历史基线**——仓库实有 45 类正式基线（`benchmarks/baselines/MANIFEST.md`）但均不覆盖 Default 新场景」 |
| P2-7 | 风险表补 3 行 | ✅ **已落** | `:133` #13 Default×Ignore 与 `overrideIgnore` 衔接、`:134` #14 Default×MapWhen 层次次序、`:135` #15 职责蚕食 |

### 2.4 用户两项新裁决

| 裁决 | 结论 | 证据位置 | 是否越权改写 |
|---|---|---|---|
| ③A-1 重答：**FromJson 叠加合法 / MapTree 天然写不出** | ✅ **如实落，未越权** | `:10` 依据栏明记「③A-1 重答=FromJson 叠加合法（先解析后回退）、MapTree 天然写不出（类型约束排除）」；`:93`/`:94` 正文落；`:114` 备选表把「汇总 ③A-1 选项 A（互斥报诊断）」列为**已否决**并逐字记否决依据「用户否决其依据：『FromJson 恒降级 → Default 价值兑现不了』是拿降级当依据，而降级由声明组合决定、与 Default 无关」 | **否**。理由写得比裁决本身更细（「降级由声明组合决定、不由 Default 决定」），但方向与裁决一致，属把裁决理由落成可执行口径，未新增裁决。**一处待确认见 F-13**（类型域边界） |
| P1-7：**深拷贝不纳入 + 构造器实参纳入** | ✅ **如实落，未越权** | `:10` 依据栏、`:65` 不做什么第 8 条（含「用户裁决 2026-12-12」署名）、`:97` §4 点 6、`:115` 备选表、`:158` AC-11 四条 | **否**。给出了裁决没给的**理由**（「`DeepCopy` 是拷贝原样语义，纳入会让克隆体 ≠ 原件」），属合理展开，方向一致 |

**附加核对**：方案书 `:162`「AC-1~AC-13 原形态已获用户签字（2026-12-12）；本稿按三路评审汇总清单修订判据形态（AC-1/2/3/4/5/9/11/12/13），**修订后终稿待用户终签**」——与 `:10` 依据栏「本稿按评审清单修订判据形态后待终签」一致，**签字段口径无误**（未把「待终签」写成「已签」）。

---

## 3. 主攻面：修订后的 AC 判据是否真的可判

### 3.1 实测：AC 命令面（本路首次实跑，前两轮评审均未跑）

实测对象：`test/NCMapper.SourceGen.Tests/bin/Debug/net10.0/NCMapper.SourceGen.Tests.exe`（构建时间 2026-12-12 16:01，xUnit v3 4.0.3 + MTP v2 Runner）。

| 试验 | 参数 | 结果 | 退出码 | 结论 |
|---|---|---|---|---|
| A | `--filter "FullyQualifiedName~ThisClassDefinitelyDoesNotExistXYZ"` | 「运行了**零个**测试」 | **8** | ✅ `FullyQualifiedName~` 语法可用；零匹配**不返回 0**——R1 担心的「零命中仍绿」在 runner 层已被平台挡住 |
| B | `--filter-trait "EqPair=A-26"` | 4 passed | **0** | ✅ AC-3 的 `--filter-trait "EqPair=A-27"` 形态可用 |
| C | `--logger "console;verbosity=normal"` | 「**未知选项：「--logger」** / 选项「--logger」使用 VSTest 语法，这是 Microsoft.Testing.Platform **不支持的**」 | **5** | ❌ **AC-1/AC-2 原文命令必报错** |
| D | `--filter ... --minimum-expected-tests 12`（零匹配） | 「**最低预期测试策略冲突**，测试已运行 0 次，最低预期 12 次」 | **9** | ✅ 下限有专属参数，且违反即红 |
| E | `--filter ... --minimum-expected-tests 12`（实配 3） | 「最低预期测试策略冲突，测试已运行 3 次，最低预期 12 次」 | **9** | ✅ 同上 |
| F | `dotnet test <proj> --filter ... --no-build -f net10.0` | `UnauthorizedAccessException: \\.\pipe\LOCAL\dotnet_...` | 1 | ⚠️ **沙箱受限，不可作为结论**（MTP 为每程序集起子进程，沙箱禁匿名管道） |

**平台事实链**：`global.json:6-7` `"test": { "runner": "Microsoft.Testing.Platform" }` → 4 个测试工程均 `UseMicrosoftTestingPlatformRunner=true` + `TestingPlatformDotnetTestSupport=true` → 仓内已记录该约束：`.github/workflows/ci.yml:131` 原文「注意：**`--logger` 是 VSTest 专属参数，MTP 生效时被忽略并报 MTP0001**，故控制台只有模块级粒度」。

### 3.2 逐条 AC 可判性复核表

问 1 = 断言指向的机制存不存在；问 2 = 命令跑出来能不能判 pass/fail；问 3 = 实现者凭空填 passed 能不能拦住。

| AC | 问1 机制存在 | 问2 命令可判 | 问3 拦得住 | 判定 |
|---|---|---|---|---|
| AC-1 | ✅ 双路径发射语义可断言 | ⚠️ 命令含非法参数（`--logger`）；下限无参数载体 | ✅ 零匹配退出码 8（若用 runner 层 filter） | **命令需改（F-06）** |
| AC-2 | ✅ 同上 | ⚠️ 同上 + 「两工程各跑一次」但未要求类在两个工程都存在 | ⚠️ 某工程零匹配会退出 8（红），方向安全 | **命令需改（F-06）** |
| AC-3 | ⚠️ A-27 机制存在（A-26 为最大，A-27 空闲已实测），但**登记面漏 3 项** | ✅ `--filter-trait` 实测可用；`verify-equivalence-gate.ps1` 存在 | ✅ trait filter 零匹配退出 8 | **补登记项（F-01）** |
| AC-4 | ✅ 快照字段同值可断言；变异可做 | ✅ 断言对象明确 | ✅ 变异验证构成真闸 | **可判** |
| AC-5 | ⚠️ 降级判定确可观测，但**给出的调用表达式不可编译** | ⚠️ `Evaluate` 是 abstract 基类的 internal 实例方法 | ✅ 明禁 SQL 反推 | **观测面需改（F-03）** |
| AC-6 | ✅ 探针机制存在 | ✅ 探针 passed 可判；落点已写明「前置卡交付、产物入库，不留 `temp/`」 | ✅ 产物入库即可复核 | **可判** |
| AC-7 | ✅ | ✅ 断言「赋值发生」 | ✅ | **可判** |
| AC-8 | ✅ | ✅ 双向断言 | ✅ | **可判** |
| AC-9 | ⚠️ ①②③④ 四条机制存在，但 ④ Default+MapWhen 的「Default 在守卫内」运行时侧是否已具备承载需落卡确认 | ✅ 四条各一，标两通道 | ✅ | **可判（落卡需确认 ④ 载体）** |
| AC-10 | ⚠️ 七类诊断里「类型不符（归一失败）」在 Fluent 侧**不可触发**（F-05） | ✅ 每条一正例 + 邻界反例锚点（Check7 要求已写进 §3 第 14 条） | ✅ Check7 双红类挡住「只登记不写用例」 | **一条诊断需重定（F-05）** |
| AC-11 | ✅ 四条各一 | ✅ 4 TFM | ✅ | **可判** |
| AC-12 | ⚠️ 工程集合写了，但 `FluentNegativeCases` / `AotTests` 不能作 `dotnet test` 集合项（F-07） | ⚠️ 同左 | ⚠️ 相对口径无基线实测值（落卡需写） | **两个工程纳入形态需改（F-07）** |
| AC-13 | ✅ ① 人工核对（已明写无机器门禁）② `locales-drift` 实跑 exit 0 | ✅ ②有命令有退出码 | ✅ 两条互不顶替，已明写 | **可判** |

**汇总**：13 条中 **7 条完全可判**（AC-4/6/7/8/9/11/13），**6 条需修补判据**（AC-1、AC-2、AC-3、AC-5、AC-10、AC-12）——较修订前（可判 3 / 半可判 5 / 不可判 5）净改善 4 条完全可判，但**没有一条再是「断言指向不存在的机制」**（AC-4、AC-13 两条最严重的已彻底修好）。剩余 6 条的形态是「机制存在、表达式或登记项写错」，都是可局部改的。

---

## 4. 发现清单（按两问过滤后进 findings）

> 定级依据 `04-评审清单模板.md` §4.1.2.1。两问：①不修它下游会不会采纳错结论/做错动作/漏必需项/相信不成立的能力；②修它会不会改变结论。

### high（5 条）

---

**F-01 / high — P0-1 七落点漏了 Check4 能力面与 Check5 能力标签分层两个独立门禁**

- 问题：§3 第 14 条列了七落点（公开 API 基线 / 投影降级承载 / Fluent 出口锚点 / Check6 / Check7 / 三方对账 / 快照六步），**没有 Check4 与 Check5**。
- 后果：两处必红，且红在方案书未指路径上。
  - **Check4**：`[MapDefault]` 按仓库惯例落在 `NCMapper.Attributes` 命名空间（现有 16 个特性全在该命名空间，实测 `src/NCMapper/*Attribute.cs` 逐个 `namespace NCMapper.Attributes`）。Check4 的机械枚举是 `typeof(MapFromAttribute).Assembly.GetTypes().Where(t => t.IsSubclassOf(typeof(Attribute)) && (t.Namespace == "NCMapper.Attributes" || t == typeof(MapperConfigAttribute)))`（`CapabilitySurfaceIntegrityTests.cs:305-310`），新增类型自动进机械面 → `UNREGISTERED` 红（`:256-259` 原文「机械面行 (...) 无人工登记行——新增特性面必须先在 `CapabilitySurfaceRegistry` 登记」）。构造器 `[MapDefault(object)]` + 两个公开属性（`DefaultValue`/`EmptyAsNull`）+ 接口属性 `RequiresDowngrade` 至少 4 行登记，且 `RequiresDowngrade` 行须像 `MapFormatAttribute` 一样登记为 **NA 类**（`CapabilitySurfaceRegistry.cs:292` 先例）。
  - **Check5**：A-27 一旦登记为 A 类，Check5 硬要求「每 A 类 L3 桶 ≥1 且 L4 桶 ≥1」（`CapabilitySurfaceIntegrityTests.cs:436-440`，原文「Check5 分层缺口：能力 {id} 在 ... 无 `[Trait("Capability","{id}")]` 标注」），且每列 `EndToEndAnchor`/`OrmAnchor` 各须 ≥1 非空或显式 `N/A:<理由>`（`:444-491`）。方案书 AC-3 对此三项零提及。
- 附带：A-27 登记还要改 `EquivalenceRegistryIntegrityTests.cs:158-166` 的四条计数断言（`Assert.Equal(25, ...)` / `24` / `1` / `0` → 26/25/1/0）。方案书 AC-3 未列。
- 修法：§3 第 14 条追加两落点——「**Check4 能力面**：`CapabilitySurfaceRegistry.Rows` 加 `MapDefaultAttribute` type 行 + 属性行（`RequiresDowngrade` 登记 NA 类，仿 `MapFormatAttribute` 先例），（`CapabilitySurfaceIntegrityTests.cs:256-259/:305-310`）」「**Check5 能力标签分层**：A-27 需 `[Trait("Capability","A-27")]` 于 `test/NCMapper.Tests`(L3) 与 `test/NCMapper.IntegrationTests`(L4) 各 ≥1，且 A-27 组 `EndToEndAnchor`/`OrmAnchor` 两列各 ≥1 非空或 `N/A:<理由>`（`:436-440/:444-491`）」；AC-3 补「`EquivalenceRegistryIntegrityTests` 四计数 25/24/1/0 → 26/25/1/0」。

---

**F-02 / high — P1-2 的 `HasDefault` 消费面写成两个未决问句，不是答案**

- 问题：`:39` 原文「`RuntimeComposeMapping.HasDefault` 能力位**写明消费方**（Compose 循环 `DegradationDetectorBase.cs:173-181` **是否**同步、投影工厂 Compose 对内**是否**翻译）」。
- 后果：P1-2 的判据是「`HasDefault` 有消费面说明」——现在给的是「要求写明」而非「写明」。执行者落卡时面对两个自问句，最省的路径是「加字段、两个消费点都不动」→ 得到一个**恒为 false 且无人读**的死配置位。而 `RuntimeComposeMapping` 是 `public sealed class`（`Runtime/RuntimeComposeMapping.cs:13`），死字段会进公开 API 基线并被永久维护。这正是 R1 报告 §5.4 盲区第 6 条与评审清单「相信一个不成立的能力」所指的形态。
- 修法（三选一，在方案书内定死，不要留给落卡）：① `HasDefault` 加进 `DegradationDetectorBase.ClassifyUntranslatableDeclaration` 的 Compose 循环并分类为 **不降级**（与积极路线一致，`RuntimeComposeMapping.cs` 已有 `HasConverter`/`HasMask`/`IsFromJson`/`FormatString`/`ConditionMethodRef` 五类消费面的先例）；② 明确写「本批不加 `HasDefault`，跨表 Compose 下的 Default 走属性级扫描腿承接」，并从 §3 第 6 条删除该位；③ 加位且同时给消费方 = 投影工厂 Compose 对内翻译 + 文档明示。

---

**F-03 / high — AC-5 观测面给出的调用表达式不可编译**

- 问题：`:152` 写「直接断言 `DegradationDetectorBase.Evaluate(sourceType, targetType, out _) == false`」。
- 事实：`DegradationDetectorBase` 是 `internal abstract partial class`（`Internal/DegradationDetectorBase.cs:21`），`Evaluate` 是 `internal bool Evaluate(Type, Type, out string)`（`:215`）——**实例方法且类是 abstract**，测试里无法 `new`，也无法作为静态方法调用。`InternalsVisibleTo` 只解决可见性，不解决「abstract 类无实例」。
- 正确形态（仓库既有先例，同一测试工程）：`FreeSqlDegradationDetector.NeedsDegradation(typeof(TaskEntity), typeof(TaskSameNameDto), out var reason)`——`test/NCMapper.IntegrationTests/CollectionDegradationFillTests.cs:179` 已在用；门面定义 `src/NCMapper.FreeSql/FreeSqlDegradationDetector.cs` 与 `src/NCMapper.EFCore/EfCoreDegradationDetector.cs:43`（`internal static bool NeedsDegradation(...) => Instance.Evaluate(...)`），两程序集均 `InternalsVisibleTo` 含 `NCMapper.IntegrationTests`（各自 csproj:19）。
- 后果：执行者照 AC-5 写断言 → 编译失败 → 自己去翻仓库找到正确门面。一次自纠，不会做错实现，故不判 blocker；但方案书作为 `inScope` 唯一来源，给不可编译表达式属实质缺陷。
- 修法：改为「直接断言 `EfCoreDegradationDetector.NeedsDegradation(sourceType, targetType, out _) == false` 与 `FreeSqlDegradationDetector.NeedsDegradation(...) == false`（门面在 `NCMapper.EFCore`/`NCMapper.FreeSql`，两程序集 `InternalsVisibleTo` 均含 `NCMapper.IntegrationTests`；先例 `CollectionDegradationFillTests.cs:179`）」。

---

**F-04 / high — 「Default × Ignore 由 F59 第①组天然覆盖」依据不成立**

- 问题：`:91` 原文「F59 真冲突表第①组（Ignore×一切，`FluentExtractor.cs:906-923`）天然覆盖，无需新组」。
- 事实（三层，缺一即可否定该句）：
  1. **Fluent 侧该组合写不出来**。`Ignore()` 是 `MemberHead` 的方法，返回 `AfterIgnore<TSource,TTarget>`（`FluentMappingConfig.cs:281`）；`AfterIgnore` 只有 `NoAutoInclude()` 一个方法（`:774`），**没有 `Default()`**。反向路径也不通：`MemberConfig<TSource,TTarget,TProp>` 的全部公开方法为 `Mask`/`Format`/`FromJson`/`MapTree`/`Convert`×4/`ConvertBack`×4/`MapWhen`×2/`NoAutoInclude`（`:590-743`），**没有 `Ignore()`**。两条链都到不了「同字段既是 Ignore 又是 Default」。
  2. 因此 F59 第①组的两个分支（`:909-912`：`kind == Ignore && existing 有内容` / `existing.Kind == Ignore && kind != Ignore`）对 Default **不可触发**——不是「天然覆盖」，是「恒不进入」。
  3. **真正可达的形态在特性侧**：`[MapIgnore] + [MapDefault]` 同标。而 F59 是 `NCMAP_F59`（Fluent 族，`DiagnosticDescriptors.Fluent.cs:894` `SameAnchorCrossKindOverrideRule`，Error），特性侧不走它——特性侧的同类矛盾先例是 **NCMAP022**（`Models.cs:737-738`，`[MapIgnore]` 与 `OverrideIgnore=true` 同标）。
- 后果：执行者读「天然覆盖、无需新组」→ 不加特性侧诊断 → AC-10 的「与 Ignore 矛盾」那一类诊断**在唯一可达的通道上没有码**，AC-10「各有诊断码与用例」只能靠 Fluent 侧一条恒不可达的路径假绿。属「漏必需项 + 相信不成立的能力」。
- 修法：`:91` 改为「Default × Ignore：真冲突报诊断。**Fluent 侧该组合由语法结构天然排除**（`Ignore()` → `AfterIgnore` 无 `Default()`；`MemberConfig` 无 `Ignore()`），故 F59 第①组不会触发、无需新组；**可达形态是特性侧 `[MapIgnore] + [MapDefault]`，须新开特性侧诊断码（参照 NCMAP022 的「同标即矛盾、豁免不免除」口径）**；`overrideIgnore=true` 不豁免该矛盾」。

---

**F-05 / high — AC-1/AC-10 的「归一失败」诊断在 Fluent 侧恒不可触发；AC-1 的负向用例写不出来**

- 问题：`:148` AC-1 负向「**归一失败**形态（string 目标 + `.Default(1)`）报诊断」；`:86` §4 点 1「Fluent 侧 `Default(value)` 的 value 类型必须 == 目标字段类型（TProp），不符报防呆诊断——『不符』限定为『归一失败』」；`:157` AC-10 诊断族第一类「类型不符（归一失败）」。
- 事实：API 签名是 `Default(TProp defaultValue, ...)`（`:34`），TProp 由 `Member<TProp>(d => d.X)` 锁定为目标属性类型。因此：
  - `string` 目标 → 形参类型即 `string`，传 `1`（int）是 **CS1503（实参无法转换为形参类型）**——编译不过，运行不到任何诊断。**该负向用例写不出来。**
  - 泛型签名本身已完成强校验，因此「Fluent 侧类型不符报防呆诊断」是一条**恒不可触发的死诊断**——编译器已挡在前面，诊断器永远没有输入。
  - 真正存在「归一失败」的只有特性侧（形参是 `object`，`[MapDefault(1.5)]` 对 decimal 属性编译过、装箱类型是 double——这一点方案书 `:86` 自己的括号里写对了，但把它和 Fluent 侧混在同一句里说「同口径」）。
  - 反证：`int?` 目标 + `Default(0)` 这条路是通的（int → int? 有隐式转换），所以「归一允许」正向成立（`:148` 正向条可判），只有「归一失败」负向不成立。
- 后果：AC-10 要求七类诊断「各有诊断码与用例」，其中「类型不符（归一失败）」在 Fluent 侧无输入，若只做特性侧则 Fluent 族少一码（而 §3 第 8 条按两族分列登记面，F 族那侧永远缺一条 → Check7 台账与 rules.md 对不上或挂着永不触发的码）。
- 修法：`:86` 拆两段——「**Fluent 侧**：`Default(TProp)` 泛型签名已完成强校验，无需运行期诊断（可隐式转换归一即合法）」+「**特性侧**：形参 `object`，须「可隐式常量转换归一后写入，归一失败报诊断」」；`:148` 把该负向从 AC-1 移到 AC-2；`:157` AC-10 该类的「类型不符」标注为**特性侧诊断**，并说明 Fluent 侧为「编译器保证、无对应码」。

---

**F-06 / high — AC-1/AC-2 的验收命令含 MTP 不支持的 `--logger`，且「N ≥ 12」无参数载体**

- 问题：`:148` 命令 `dotnet test test/NCMapper.SourceGen.Tests --filter "FullyQualifiedName~DefaultTerminalTests" --logger "console;verbosity=normal"`；`:149` AC-2 同口径命令。
- 实测（§3.1）：直接调用 runner，`--logger "console;verbosity=normal"` → 「**未知选项：「--logger」/ 选项「--logger」使用 VSTest 语法，这是 Microsoft.Testing.Platform 不支持的**」，退出码 **5**。仓内已有同口径记录：`ci.yml:131`「`--logger` 是 VSTest 专属参数，MTP 生效时被忽略并报 MTP0001」。
- 第二个缺口：「输出含 N ≥ 12 passed」依赖评审人数输出文本，无机器载体。而平台已内建该能力：`--minimum-expected-tests N`（实测：实际 0 或 3 次、预期 12 → 「最低预期测试策略冲突」退出码 **9**）。方案书没用它，等于把可机器判的下限写成人工计数。
- 后果：执行者照抄命令 → 命令直接报错（非测试失败）→ 需自行排查平台参数；即使去掉 `--logger`，下限仍靠数数，可被「报 12 条实际只跑 3 条」糊弄过去（退出码 0）。属「执行错误动作」。
- 修法：`:148`/`:149` 命令改为（已在 runner 层实测可用）：
  ```
  dotnet test <工程> --filter "FullyQualifiedName~DefaultTerminalTests" --minimum-expected-tests 12
  ```
  判据改为「**退出码 0**（零匹配 = 8、低于下限 = 9、有失败 = 1，三者皆非 0）；下限 N 随用例清单落卡写实并同步写进 `--minimum-expected-tests`」。删掉 `--logger`。§6 未决第 3 条（`:168`「`--filter` 无匹配时的退出行为未实测」）可同时关闭：实测零匹配退出码 **8**。

### medium（4 条）

---

**F-07 / medium — AC-12 把 `FluentNegativeCases` 与 `AotTests` 当作 `dotnet test` 回归闸集合项，纳入形态错**

- 问题：`:159`「回归闸工程集合写实——`SourceGen.Tests` + `Tests` + **`IntegrationTests`** + `FluentNegativeCases` + `AotTests`」。
- 事实：
  - `FluentNegativeCases` 的 csproj 注释原文「**本工程编译必失败**（非法写法本体）——刻意**不入 `NCMapper.slnx` / 不入 `verify-linux`**，仅经脚本显式构建并解析输出断言」（`test/NCMapper.FluentNegativeCases/NCMapper.FluentNegativeCases.csproj:8-9`）。CI 走的是 `bash scripts/check-fluent-negative-cases.sh`（`ci.yml:331/352`）。把它列进 `dotnet test` 集合 → build 失败，整条回归闸红。
  - `AotTests` `IsTestProject=false`（csproj:9）、`PublishAot=true`（:10）、`OutputType=Exe`，全部源码只有一个 `Program.cs`（`static int Main`），**无 xunit 引用、无 `[Fact]`**（实测 grep 计数 0）。`dotnet test` 对它的效果只是「构建」，`ci.yml:90` 注释同口径「全量测试门禁（含 **AotTests 构建**，其 IL 警告为 PublishAot 程序本性）」。它在 `NCMapper.slnx:14` 里，会随 `dotnet test NCMapper.slnx` 被构建——但那是「构建」不是「跑测试」。
- 后果：执行者照 AC-12 把这 5 个工程写成一条 `dotnet test` 命令或一次多工程调用 → 红；需自己发现两个工程的特殊形态。一次自纠，故 medium。
- 修法：`:159` 拆两类——「**测试执行集合**（`dotnet test`）：`SourceGen.Tests` + `Tests` + `IntegrationTests`（三工程四 TFM）」+「**门禁脚本集合**：`FluentNegativeCases` 走 `bash scripts/check-fluent-negative-cases.sh`（该工程编译必失败，不可入 `dotnet test`）；`AotTests` 走构建门（`dotnet build` + IL 警告基线，`ci.yml:90` 口径）+ `AotReflectionGuard` 脚本，不产生测试计数」。

---

**F-08 / medium — §3 第 8 条把「F70 分支」列进「新编号」覆盖清单，与 §4 点 4 的「复用既有 F70」冲突**

- 问题：`:41` 原文「新编号（**F72+ / NCMAP050+ 预占**...），覆盖：类型不符（归一失败）/ 源不可达 / 与 Ignore 矛盾 / 源非可空死配置（Info 级）/ 反向不消费 / `emptyAsNull=true` 用于非 string 目标 / **同维度重复 `.Default()`（F70 分支）**」。
- 事实：F70 是既有码（`NCMAP_F70`，`SameDimensionDuplicateRule`，已在 `AnalyzerReleases.Unshipped.md` 登记）。§4 点 4（`:95`）写的才是正确口径——「**F70 同维度重复判定**：加分支」。两处口径冲突会让执行者以为要多开一个码。
- 后果：多开一个码 → Check7 计数（115/48/67）与 rules.md 表格行多一条 → 双红；少开则无碍。一次读 §4 自纠，medium。
- 修法：`:41` 把「/ 同维度重复 `.Default()`（F70 分支）」从「新编号覆盖」清单移出，另起一句「**复用既有码**：同维度重复 `.Default()` 走既有 `NCMAP_F70` 加分支（不加新码）」。

---

**F-09 / medium — AC-2 负向「特性侧 decimal/Guid/DateTime 不生效」仍不可判（幸存缺陷）**

- 问题：`:149` 负向「特性侧 decimal/Guid/DateTime 形态不生效且有明确信号（**诊断或不编译**，实测形态记录在案）」。
- 事实：csc 层面 `[MapDefault(DateTime.MinValue)]` / `[MapDefault(1.5m)]` 直接 CS0182（可行性 v3 §3.2 与汇总 csc 实测均已坐实），**写不出该标注**，因此测试里无法观察「不生效」。「诊断或不编译」两种结果都算通过 = 没有通过条件。此条在 R1 报告 M1 已提，未进汇总 ⑤ 清单，故本次未改。
- 后果：这条 AC 空转，但不导致实现错误（类型域已由 §3 不做什么第 3 条定死）。
- 修法：`:149` 负向改为「`[MapDefault(1.5)]` 作用于 `decimal` 属性 → 断言编译通过（装箱类型 double）但**生成器报归一失败诊断**（特性侧唯一可达的归一失败形态）」；或直接写「本档特性侧不可表达，无运行时用例——已由 §3 不做什么第 3 条排除」，并把该档从 AC-2 移入 AC-3 允许差异栏。

---

**F-10 / medium — AC-2「两个工程各跑一次」未要求测试类在两个工程都存在**

- 问题：`:149`「新增 `MapDefaultAttributeTests` 测试类，**两个工程各跑一次**（`test/NCMapper.SourceGen.Tests` + `test/NCMapper.Tests`）」；`:46` 只写了类名，没写类落在哪个工程。
- 后果：若类只放在源生成器测试工程，跑 `NCMapper.Tests` 会零匹配 → 按 F-06 修法建议的退出码口径会红（8），反倒安全；但若只靠数输出文本（现行口径），零匹配那一次会被当成「通过」。属判据强度不足。
- 修法：`:46`/`:149` 写死「`MapDefaultAttributeTests` 两个工程各有一份（源生成器路径断言编译产物；`NCMapper.Tests` 断言运行时行为）」，并对两个工程各给一条独立命令 + 各一个 `--minimum-expected-tests` 下限。

### low（2 条）

---

**F-11 / low — §6 未决第 3 条现已可关闭（实测零匹配退出码 8，非 0）**

- 问题：`:168`「`--filter` 无匹配时的退出行为未实测（汇总复核 #22：沙箱禁匿名管道，vstest 启动 EPERM）——影响 AC-1/AC-2 命令判据——决定人：实施卡作者」。
- 事实：本路已实测（§3.1 试验 A）：MTP runner 层零匹配退出码 **8**，且加 `--minimum-expected-tests` 后退出码 **9**——两者皆非 0，「零命中仍绿」的风险不存在。
- 为何仍要报：这条未决项的存在会让落卡作者再花一轮复测。方向安全（不影响动作），故 low。
- 修法：`:168` 改为已定项或直接删除，并把结论并入 AC-1 的判据说明（见 F-06 修法）。

---

**F-12 / low — 「Default × FromJson 叠加合法」在类型域上只剩 `Default(null)`，值得写明边界**

- 问题：`:93` 落「叠加合法」为用户裁决（本路不质疑裁决本身），但未写该组合在类型域上的实际可用面。
- 事实链：FromJson「仅支持**对象 ↔ string**双向：对象侧必须是复杂引用类型（非 `string`、非值类型）」（`docs/zh-CN/how-to/declarative/basics.md:250`）→ Default 的常量须为编译期常量（`[MapDefault(object)]` 实参限制）→ 复杂引用类型除 `null` 外没有 C# 字面量常量（`new()` 不是常量、`static readonly` 实例不是常量）→ 该组合实际只能写 `[MapDefault(null)]` / `.Default(null)`，而 null→null 恒等无意义。
- 为什么报：不修它，执行者落 AC 时会试着造「JSON 解析失败 → 落默认对象」的用例（正是可行性 §6 与汇总 ③A-1 选项 A 提及的场景），会发现写不出来，可能退而使用非编译期常量 → 违反 §3 不做什么第 1 条。
- 按两问：①是（执行错误动作）/ ②否（不改用户裁决，只补边界）→ 按模板 §4.1.2 处置为 low 备忘 + 同步告知 captain。
- 修法：`:93` 补一句「**类型域边界**：FromJson 要求对象侧为复杂引用类型，而 Default 要编译期常量——该组合实际可用常量仅 `null`（恒等无意义）；『解析失败落默认对象』需走 `Convert`，不在本终端能力面内」。

---

## 5. 已知瑕疵（记账类，两问皆否，不进 findings）

1. **`:41` 与 `:167` 的取号口径**：两处都写「F72+ / NCMAP050+ 预占」，`:166` 写「已预占」，`:41` 写「预占」——措辞一致，无漂移。取号本身无冲突。
2. **§5「必测三类」引用错位**：`:141` 写「校验拒绝（**AC-2 类型域负向**、AC-8 反向、AC-10 诊断族...）」——修订后「类型域负向」在 AC-1（`:148`）与 AC-2（`:149`）各有一半，此处只指 AC-2。不影响动作。
3. **`:16` 引用块尾部编号**：`DegradationDetectorBase.cs:155-167/215` 与 `:24` 的 `:157`/`:155-167`/`:215` 一致；可行性 v3 原件仍用旧号（`:154-166`/`:214`），属跨文件未同步，不影响本方案书判定。
4. **`:151` AC-4 的「不得只写注释声明」表述已随修订消失**：原方案书此处有该短语，新稿改为「已删除「反射/调用图检查」表述」——语义更硬，无缺陷，仅记录改动。
5. **`locales/` 目录**：`:76` 受影响清单列了 `locales/`，但本方案无 API 注释新增时该目录无需改（`check-locales-drift.ps1` 实测当前 537 key 全一致）。列上属保守，不算错（若新增 `MapDefaultAttribute` 的公开 API 注释，`locales/zh-Hans/NCMapper.xml` 由构建+DocTranslate 生成，确实会变）。

**漂移扫描结果**：编号无漂移（`NCMAP049+` 全文 0、`NCMAP050+` 2 处）；状态词已对齐模板；AC 编号 AC-1~AC-13 连续无断档；交叉引用（§3↔§4↔§5↔§6、风险表 #1-#15、P0/P1 的落点引用）全部指向存在对象；除 F-08 与 §5 引用错位外无新矛盾。

**模板合规（复核通过）**：表头七项两列表格齐全；`01-方案书模板.md` 342 行 sha `CCA02CFABCEBBBD3`、`00-契约基线.md` 366 行 `53FEA2C3E2CBE8A4` 与 `:11` 逐字一致（本会话实算）；六节骨架齐全；`:162` 用户确认行在位且区分「原形态已签 / 修订后待终签」；§6 三条未决各带「影响哪条 AC + 决定人」。

---

## 6. 观察（pass 侧，本路认为改得对且值得固化的三条）

1. **§2 新增的门禁段落（`:26`）是本次修订里最值钱的一句**——它把「范围清单漏列 = 实施卡 `inScope` 漏文件 = 交付撞红」这条因果链**写给下游读**，而不只是把七条落点列成清单。这是把「为什么」压成一句可执行判断，符合「删掉它读者会不会做出不同动作」的标准。
2. **§3 第 14 条把七落点合为一条**（而非七条并列）落地有效：一条带 7 个带 `文件:行号` 的子项，落卡时能一次写成一条 `inScope` 分组，也不至于让实施卡拆成七张。汇总 D-3 的这个结构判断在正文里兑现了。
3. **AC-4 与 AC-13 的修订是彻底的**——不是「弱化表述」，而是给出了替代机制（快照层单点断言 + 变异验证；两条并列互不顶替并各自标明「这条查什么/不查什么」）。这两条从「不可判」直接跳到「可判且不被糊弄」，是本轮修订质量最高的两处。

---

## 7. 本视角盲区

1. **`dotnet test <工程> --filter ...` 在正常环境（非沙箱）下的行为未实测**。本路只在 MTP runner 层验证了 `--filter` / `--filter-trait` / `--minimum-expected-tests` / 零匹配退出码，`dotnet test` 层因沙箱禁匿名管道无法验证。**F-06 的修法建议（含 `--minimum-expected-tests`）已在 runner 层实测，但 `dotnet test` 是否把它透传给子进程未验证**——落卡时请以 `dotnet test` 实跑一次确认。
2. **`RuntimeComposeMapping.HasDefault` 的真实消费面**（F-02）本路只指到 `DegradationDetectorBase.cs:173-181` 的 Compose 循环五类消费点，未核投影工厂 Compose 对内是否已有可插入 Default 翻译的位置。三选一修法里 ① 与 ③ 的可行性需落卡时确认。
3. **AC-9 ④「Default + MapWhen，Default 在守卫内」的运行时载体**未核。`AssignmentStrategyResolver` 现行是两两组合专用槽（`ConvertUsingThenMask`/`FormatThenMask`），加 Default 后若要与 MapWhen 复合序共存，可能需要三段组合槽——这是实现形态问题，本路不在方案层代答，只提示落卡时确认。
4. **`check-api-coverage.sh` / `check-api-demo-coverage.sh` / `check-api-doc-backflow.sh` 三道 API 覆盖门未核**（R1 盲区第 3 条仍未关闭）。新增 `.Default()` + `MapDefaultAttribute` 可能触发这三道，若成立 §3 第 14 条还要加落点。**这是本报告 F-01 之外唯一可能再加一条 blocker 的已知未知。**
5. **未核 `[MapDefault]` 的 `AttributeUsage` 归一化串**（Check4 的 Descriptor 列要求 `AttributeUsage` ValidOn 归一化后精确比对，漂移即红 `DRIFT`，`CapabilitySurfaceIntegrityTests.cs:275-276`）。落卡时登记行的 Descriptor 须与实际 `[AttributeUsage(AttributeTargets.Property)]` 逐字对应，本路未预写该值。

---

## 8. 交付证据

| 项 | 值 |
|---|---|
| 被复核文件 | `PD-20261212-01-default-terminal-plan.md`（172 行） |
| 被复核文件 sha256 | `3B6D158A6C394022A1E12A7880F1FBC6B8C756A8FF502F2709EA66ED19204CF4` |
| 前次版本 sha256 | `E9AAD3E10AEA622BCC616F91F3E261F70831B894FDB349560A1E0CD29AD479E8`（144 行，R1 所审） |
| 本报告 | `PD-20261212-01-plan-recheck.md` |
| 修改被复核文件 | **无** |
| 修改代码 | **无** |
| 实跑命令 | `pwsh scripts/check-locales-drift.ps1`（exit 0）；TestRunner ×7 组参数试验（退出码 8/0/5/9/9/1/1） |
| git 工作区 | 只有未跟踪的 `PD-20261212-01-*` 文件，无已跟踪文件改动 |

---

*本报告为 PD-20261212-01 方案书收口修订的单路复核（R1 路），独立出具；只写本文件，未修改方案书、未改任何代码。*
