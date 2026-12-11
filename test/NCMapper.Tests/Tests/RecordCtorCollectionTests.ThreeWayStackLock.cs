// 三方叠加形态锁定 — REQ-20261211-07（PD-20261211-01 卡5 复审 R-4 挂账，2026-12-11 用户裁决立项）
// ＋ repair-round-2（t4 评审 F1-F4：让 [Convert] 叠加维度可观测）。
//
// 三方叠加形态：「锚点 [Convert] 解析失败 ＋ 源侧集合 [Convert] ＋ 集合构造实参（非 enum-path 对）」。
// 锁定动机：PD-20261211-01 卡2（D1 收敛——O1 窄口径「锚点无 [Convert] 才读源侧」，锚点带 [Convert]
// 但解析失败时不回退源侧）× 卡3（D2——NCMAP049 构建期拦截非 enum-path 集合构造实参对）的跨通道
// 一致性在此叠加形态此前为「推定」非「实测」。本文件与 RecordCtorCollectionTests.D2NegativeLock.cs
// 同族（GeneratorDriver 驱动），把推定变实测并锁定。
//
// 【路径不对称】（t4 评审 F1/F2 实测，本文件双腿设计依据）：
//   构造实参路根本不发射转换器——顶层 record 主路构造实参发射链（CodeGenerator.Mapping.
//   BuildConstructorArgs，pm.Source != null 分支）不消费 pm.ConverterDeclaringType。实测：同一载体
//   逐维剥离两 [Convert] 标注（三方叠加／剥锚点／剥源侧／全剥离）生成代码逐字节相同
//   （SHA256 前12位 778D9D533E6A、长度 28816）——[Convert] 维在构造路产物零可观测差异，
//   构造腿上「源侧转换器不得出现」类断言恒真、无变红能力。
//   属性路才是 O1 窄化的可观测面（实测，本文件属性腿承载）：
//     源侧 [Convert] ＋ 锚点无 [Convert] → 转换器发射（FromSource 命中 8，O1 窄门读源侧）；
//     源侧 [Convert] ＋ 锚点 [Convert] 解析失败 → 命中 0（O1 窄口径生效，不回退源侧）。
//   故本文件双腿分别承载：
//     构造腿——锁集合构造实参维（NCMAP035＋NCMAP049 双诊断＋throw 发射＋无 ConvertValue<List 直转）；
//       该腿 [Convert] 维不可观测（路径不对称），不作转换器消费断言（恒真断言无锁定力）。
//     属性腿——锁 O1 × [Convert] 交互（叠加变体命中 0 vs 对照变体命中 8，断言具备变红能力）。
//
// 【运行时腿已删除】（t4 评审 F3）：原运行时腿（Mapper.Map 抛 MapConfigurationException）相对既有
//   RecordCtorCollectionTests.NonEnumPathCtorArg_ListStringToListInt_Throws 零增量——实测三变体
//   （叠加／删源侧／两侧皆无）异常类型与消息结构完全同构（Src.Items(List`1) → Dto..ctor(List`1)），
//   3 条断言全成立，[Convert] 标注不改变结果。跨通道一致性改由：生成通道＝本文件构造腿，
//   运行时通道＝既有 NonEnumPathCtorArg 测试（同族同异常同消息断言）承载。
//
// 【实测结论】（探针实测＋本文件锁定；两通道一致拒绝叠加对，无真实分叉）：
//   生成通道：NCMAP035（锚点 [Convert] 解析失败）＋ NCMAP049（集合对拦截）双 Error 在案；构造实参
//     发射 throw MapConfigurationException（ErrorMessages.MapCtorIncompatible，带类型上下文）；
//     无 ConvertValue<List 直转。属性路 O1 窄化：锚点解析失败 → 源侧 [Convert] 不被消费（命中 0）。
//   运行时通道：构建期抛 MapConfigurationException（带源属性/形参类型上下文）——运行时构造器路
//     （MapperBase.BuildConstructorArgs）纯类型判定、不消费 [Convert]（既有用例锁定）。
//
// 【反证自证】（t4 评审 F4；逐维剥离实测——命令：dotnet test test/NCMapper.Tests/NCMapper.Tests.csproj
//   --filter "FullyQualifiedName~ThreeWayStackLock" -f net9.0；剥离后断言必变红，三项均实测红）：
//   M1 属性腿叠加变体剥锚点 [Convert] → 叠加变体退化为对照形态：NCMAP035 消失、FromSource 命中 0→8
//      → 红读数「Assert.Single() Failure: The collection was empty」（属性腿 NCMAP035 断言）。
//   M2 属性腿对照变体剥源侧 [Convert] → 对照变体无转换器：FromSource 命中 8→0
//      → 红读数「对照变体源侧 [Convert] 应被 O1 窄门消费（FromSource 命中 > 0）」。
//   M3 构造腿剥锚点 [Convert] → NCMAP035 消失（NCMAP049/throw 形态不变——路径不对称：构造路
//      不消费 [Convert]，印证 F1 实测）→ 红读数「Assert.Single() Failure: The collection was empty」
//      （构造腿 NCMAP035 断言）。
//   自证结论：用例断言对 [Convert] 维具备变红能力，非恒真（原评审 F1/F2 指出的恒真断言已删除/
//   迁移至属性腿可观测面）。
//
// 【载体伴生噪音】（不属叠加形态锁定面，本文件不断言）：
//   NCMAP019（源类带 [Convert] 无 [MapFrom]，Error）——「源侧标注」形态伴生，仓库经 .globalconfig
//     全仓压制（severity=none，A-26 家族同形态同处置）；驱动探针编译无 analyzer 配置时会报出，
//     真实测试工程构建不报出。
//   NCMAP032（init-only 更新映射跳过，Info）/ NCMAP033（反向映射 [Convert] 默认不消费，Info）——
//     载体伴生。
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using NCMapper.SourceGen;
using Xunit;

namespace NCMapper.Tests.Tests
{
    /// <summary>
    /// 三方叠加形态锁定（REQ-20261211-07，repair-round-2）——构造腿（集合构造实参拦截）
    /// ＋属性腿（O1 × [Convert] 可观测锁定）。纯 GeneratorDriver 驱动，不触碰运行时全局状态。
    /// </summary>
    public class RecordCtorCollectionTestsThreeWayStackLock
    {
        // ===================== 构造腿：叠加形态双诊断 + throw 发射锁定 =====================

        /// <summary>
        /// 构造腿三方叠加锁定：锚点 [Convert] 解析失败（NCMAP035）＋源侧集合 [Convert]＋
        /// 集合构造实参 List&lt;string&gt;→List&lt;int&gt;（NCMAP049 拦截域）三者叠加——
        /// 双 Error 诊断在案；构造实参发射 throw（带类型上下文）；无 ConvertValue 集合直转。
        /// <para>被锁行为：叠加形态下卡3 NCMAP049 拦截不因 [Convert] 标注失效（拦截判定域与
        /// 卡2 O1 采集正交——构造实参路不消费转换器，路径不对称实测见文件头注）。</para>
        /// <para>本腿不作「源侧转换器不得出现」断言：构造路产物对 [Convert] 维零可观测差异
        /// （逐维剥离四变体逐字节相同），该类断言恒真无锁定力——O1 × [Convert] 交互由属性腿承载。</para>
        /// </summary>
        [Fact]
        public void ThreeWayStack_TopLevelRecord_EmitsNCMAP035And049_ThrowNoDirectConversion()
        {
            const string source = """
                using NCMapper.Attributes;
                using System.Collections.Generic;
                namespace StackLock;
                public static class Conv
                {
                    public static List<int>? FromSource(List<string>? value) => null;
                    // FromTarget 故意不存在——锚点 [Convert] 解析失败（NCMAP035）
                }
                public class Src
                {
                    [Convert(typeof(Conv), "FromSource")]
                    public List<string>? Items { get; set; }
                }
                [MapFrom(typeof(Src))]
                public record Dto
                {
                    [Convert(typeof(Conv), "FromTarget")]
                    public List<int>? Items { get; init; }
                    public Dto(List<int>? items) => Items = items;
                }
                """;

            RunGenerator(source, out var code, out var diagnostics, out var csErrors);

            // 锚点 [Convert] 解析失败在案：NCMAP035 Error（方法不存在——解析失败三码之不可达形态）
            var d035 = Assert.Single(diagnostics.Where(d => d.Id == "NCMAP035"));
            Assert.Equal(DiagnosticSeverity.Error, d035.Severity);

            // 集合构造实参拦截在案：NCMAP049 Error（叠加形态不豁免——源侧 [Convert] 与锚点解析失败
            // 均不使拦截失效；卡3 判定域与卡2 O1 采集正交）
            var d049 = Assert.Single(diagnostics.Where(d => d.Id == "NCMAP049"));
            Assert.Equal(DiagnosticSeverity.Error, d049.Severity);

            // 发射形态：无 ConvertValue 集合直转（命中数 = 0）；发射 throw（带类型上下文——
            // 与运行时通道 MapperBase.BuildConstructorArgs 构建期抛出对齐）
            Assert.Equal(0, CountOccurrences(code, "ConvertValue<System.Collections.Generic.List"));
            Assert.Contains("NCMapper.MapConfigurationException", code);
            Assert.Contains("NCMapper.ErrorMessages.MapCtorIncompatible", code);

            // 生成代码可编译性（throw 表达式形态语法/绑定合法——CS 错误独立抽取守门）
            Assert.True(csErrors.Count == 0,
                "生成代码编译错误: " + string.Join(" ;; ", csErrors.Select(d => d.ToString())));
        }

        // ===================== 属性腿：O1 × [Convert] 可观测锁定（叠加 vs 对照）=====================

        /// <summary>
        /// 属性腿三方叠加 [Convert] 维锁定（O1 窄化可观测面）：
        /// <para>叠加变体（锚点 [Convert] 解析失败＋源侧集合 [Convert]）：NCMAP035 在案；
        /// 源侧转换器 FromSource 命中 0——O1 窄口径「锚点无 [Convert] 才读源侧」生效，
        /// 锚点带 [Convert] 但解析失败时不回退源侧；产物回落内建元素转换（ConvertValue&lt;string, int&gt;）。</para>
        /// <para>对照变体（剥锚点 [Convert]，源侧 [Convert] 保留）：无 NCMAP035；FromSource 命中 &gt; 0
        /// （实测 8）——O1 窄门判真读源侧，转换器发射（dst.Items = Conv.FromSource(src.Items)）。</para>
        /// <para>被锁行为：两变体命中数 0 vs 8 的差值即 O1 窄化本身——若 O1 窄化失效（锚点解析失败
        /// 仍回退源侧），叠加变体 FromSource 命中 &gt; 0 → 本用例变红；对照断言证明叠加侧断言具备
        /// 变红能力（非恒真，t4 评审 F1/F2 修复维）。</para>
        /// </summary>
        [Fact]
        public void ThreeWayStack_PropertyPath_O1NarrowingObservable_StackVsControl()
        {
            // ---- 叠加变体：锚点 [Convert] 解析失败 × 源侧集合 [Convert] ----
            const string stackSource = """
                using NCMapper.Attributes;
                using System.Collections.Generic;
                namespace PropStack;
                public static class Conv
                {
                    public static List<int>? FromSource(List<string>? value) => null;
                    // FromTarget 故意不存在——锚点 [Convert] 解析失败（NCMAP035）
                }
                public class Src
                {
                    [Convert(typeof(Conv), "FromSource")]
                    public List<string>? Items { get; set; }
                }
                [MapFrom(typeof(Src))]
                public class Dto
                {
                    [Convert(typeof(Conv), "FromTarget")]
                    public List<int>? Items { get; set; }
                }
                """;

            RunGenerator(stackSource, out var stackCode, out var stackDiags, out var stackCsErrors);

            // 锚点 [Convert] 解析失败在案（O1 窄口径的触发前提——锚点带 [Convert] 但解析失败）
            var d035 = Assert.Single(stackDiags.Where(d => d.Id == "NCMAP035"));
            Assert.Equal(DiagnosticSeverity.Error, d035.Severity);

            // O1 窄化锁（可观测维）：锚点带 [Convert] → 不读源侧——源侧转换器 FromSource 命中 0。
            // 变红能力：剥锚点 [Convert]（对照变体）命中 8 → 本断言必红（反证自证 M1）。
            Assert.Equal(0, CountOccurrences(stackCode, "FromSource"));

            // 回落形态：属性对 List<string>→List<int> 无转换器时走内建逐元素转换（非转换器发射）
            Assert.Contains("ConvertValue<string, int>", stackCode);
            Assert.True(stackCsErrors.Count == 0,
                "叠加变体生成代码编译错误: " + string.Join(" ;; ", stackCsErrors.Select(d => d.ToString())));

            // ---- 对照变体：剥锚点 [Convert]（源侧 [Convert] 保留）——证明叠加侧断言非恒真 ----
            const string controlSource = """
                using NCMapper.Attributes;
                using System.Collections.Generic;
                namespace PropControl;
                public static class Conv
                {
                    public static List<int>? FromSource(List<string>? value) => null;
                }
                public class Src
                {
                    [Convert(typeof(Conv), "FromSource")]
                    public List<string>? Items { get; set; }
                }
                [MapFrom(typeof(Src))]
                public class Dto
                {
                    public List<int>? Items { get; set; }
                }
                """;

            RunGenerator(controlSource, out var controlCode, out var controlDiags, out var controlCsErrors);

            // 无锚点 [Convert] → 源侧 [Convert] 解析成功，无 NCMAP035
            Assert.DoesNotContain(controlDiags, d => d.Id == "NCMAP035");

            // O1 窄门判真读源侧 → 转换器发射（命中 > 0，实测 8）——与叠加变体命中 0 形成差值区分。
            // 变红能力：剥源侧 [Convert] 命中 8 → 0 → 本断言必红（反证自证 M2）。
            Assert.True(CountOccurrences(controlCode, "FromSource") > 0,
                "对照变体源侧 [Convert] 应被 O1 窄门消费（FromSource 命中 > 0）");
            Assert.Contains("Conv.FromSource(src.Items)", controlCode);
            Assert.True(controlCsErrors.Count == 0,
                "对照变体生成代码编译错误: " + string.Join(" ;; ", controlCsErrors.Select(d => d.ToString())));
        }

        // ===================== 驱动辅助（RecordCtorCollectionTests.D2NegativeLock.RunGenerator 同口径）=====================

        /// <summary>
        /// 运行源生成器并返回生成代码文本、生成器诊断与输出编译 CS 错误——AppDomain 全量程序集引用
        /// ＋运行时目录框架程序集全量补引（D2NegativeLock.RunGenerator 同口径——含 System.Linq.Expressions
        /// 等拆分件补引与原生 PE 预检滤除）。
        /// </summary>
        private static void RunGenerator(string source, out string generatedCode, out ImmutableArray<Diagnostic> diagnostics, out IReadOnlyList<Diagnostic> csErrors)
        {
            var references = new List<MetadataReference>();
            var seen = new HashSet<string>(System.StringComparer.OrdinalIgnoreCase);
            void AddRef(string? location)
            {
                if (string.IsNullOrEmpty(location) || !File.Exists(location)) return;
                if (!seen.Add(location)) return;
                try
                {
                    // 原生 PE（coreclr/clrjit/mscorrc 等）无托管元数据——AssemblyName 预检滤除，
                    // 否则 CS0009 污染输出编译诊断（可编译性门禁假红）
                    System.Reflection.AssemblyName.GetAssemblyName(location);
                    references.Add(MetadataReference.CreateFromFile(location));
                }
                catch (BadImageFormatException) { /* 原生/非托管程序集，跳过 */ }
                catch (Exception) { /* 损坏文件等其余加载失败，跳过 */ }
            }

            foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
                AddRef(a.Location);
            // 运行时目录框架程序集全量补引（含 System.Linq.Expressions 等拆分件）
            var runtimeDir = Path.GetDirectoryName(typeof(object).Assembly.Location);
            if (runtimeDir != null)
                foreach (var dll in Directory.GetFiles(runtimeDir, "*.dll"))
                    AddRef(dll);

            var ncmapper = typeof(NCMapper.Mapper).Assembly.Location;
            if (!references.Any(r => r.Display == ncmapper))
                references.Add(MetadataReference.CreateFromFile(ncmapper));

            var compilation = CSharpCompilation.Create(
                "ThreeWayStackLockTest",
                new[] { CSharpSyntaxTree.ParseText(source) },
                references,
                new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));

            var driver = CSharpGeneratorDriver.Create(new NCMapperSourceGenerator());
            driver = (CSharpGeneratorDriver)driver.RunGeneratorsAndUpdateCompilation(
                compilation, out var outputCompilation, out var diags);

            generatedCode = string.Join("\n", driver.GetRunResult().GeneratedTrees.Select(t => t.GetText().ToString()));
            diagnostics = diags;
            csErrors = outputCompilation.GetDiagnostics()
                .Where(d => d.Severity == DiagnosticSeverity.Error && d.Id.StartsWith("CS", StringComparison.Ordinal))
                .ToList();
        }

        /// <summary>子串计数（负向 grep 命中数断言用）——IndexOf 起始位递进（命中 ≥1 时不死循环；
        /// 空模式短路返回 0——REQ-20261211-08 加固，t4 评审 F5 同口径）</summary>
        private static int CountOccurrences(string text, string pattern)
        {
            if (string.IsNullOrEmpty(pattern)) return 0;
            var count = 0;
            var idx = 0;
            while ((idx = text.IndexOf(pattern, idx, System.StringComparison.Ordinal)) >= 0)
            {
                count++;
                idx += pattern.Length;
            }
            return count;
        }
    }
}