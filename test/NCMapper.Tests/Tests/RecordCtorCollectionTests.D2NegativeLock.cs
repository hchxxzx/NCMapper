// NCMAP049 负向锁定 — TB-20261211-03 卡3（D2 构建期拦截）：
// 非 enum-path 集合构造实参对（集合对且元素对既非 enum-path 亦非双值类型对）在构建期拦截：
// 发 NCMAP049（Error，阻断编译）＋生成代码发射 throw MapConfigurationException（带类型上下文，
// 与运行时通道 MapperBase.BuildConstructorArgs 构建期抛出对齐），不再发射 ConvertValue<List,List> 直转。
//
// 载体形态：GeneratorDriver 驱动 NCMapperSourceGenerator（与 SourceGenEmissionShapeTests.RunGenerator
// 同族——AppDomain 全量引用）。NCMAP049 为 Error 级，载体不得入测试工程编译面（Error 阻断编译），
// 诊断与生成文本以驱动环境输出为权威（经验 #1334：生成文本检查为主证据）。
//
// 三发射点各一负向载体（漏改任一发射点，对应载体生成文本出现 ConvertValue<System.Collections.Generic.List
// → 本文件对应用例变红）：
//   Neg1 顶层 record 主路（CodeGenerator.Mapping.BuildConstructorArgs 同名臂）
//   Neg2 集合元素内联路（CodeGenerator.Collections.GenerateInlineElement 构造路——MapList 元素映射）
//   Neg3 显式绑定路（CodeGenerator.TryBuildBoundConstructorArg——Fluent MapCtorParam 绑定）
// 无误伤锁：enum-path / 双值类型元素对仍走逐元素管线，不发 NCMAP049（拦截判定域不得放宽）。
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
    /// NCMAP049 构建期拦截负向锁定（卡3 D2 诊断）——三发射点齐改断言载体＋无误伤断言载体。
    /// </summary>
    public class RecordCtorCollectionTestsD2NegativeLock
    {
        // ===================== 负向载体：三发射点 =====================

        /// <summary>
        /// Neg1（发射点 1·顶层 record 主路）：List&lt;string&gt;→List&lt;int&gt; 构造实参对
        /// 发 NCMAP049（Error）；生成文本无 ConvertValue 集合直转、发射 throw 形态。
        /// </summary>
        [Fact]
        public void NonEnumPathCollectionCtorArg_TopLevelRecord_EmitsNCMAP049_NoDirectConversion()
        {
            const string source = """
                using NCMapper.Attributes;
                using System.Collections.Generic;
                namespace D2Neg1;
                public class Src { public List<string>? Items { get; set; } }
                [MapFrom(typeof(Src))]
                public record Dto(List<int>? Items);
                """;

            RunGenerator(source, out var code, out var diagnostics, out var csErrors);

            // 诊断在案：NCMAP049 Error 级（构建期拦截）
            var d2 = Assert.Single(diagnostics.Where(d => d.Id == "NCMAP049"));
            Assert.Equal(DiagnosticSeverity.Error, d2.Severity);

            // 生成文本：无 ConvertValue 集合直转（命中数 = 0）；发射 throw 形态（带类型上下文）
            Assert.Equal(0, CountOccurrences(code, "ConvertValue<System.Collections.Generic.List"));
            Assert.Contains("NCMapper.MapConfigurationException", code);
            Assert.Contains("NCMapper.ErrorMessages.MapCtorIncompatible", code);

            // 生成代码可编译性（throw 表达式形态语法/绑定合法——CS 错误独立抽取守门）
            Assert.True(csErrors.Count == 0,
                "生成代码编译错误: " + string.Join(" ;; ", csErrors.Select(d => d.ToString())));
        }

        /// <summary>
        /// Neg2（发射点 2·集合元素内联路）：元素对 InnerSrc→InnerDto 注册映射的 MapList 内联
        /// 构造路中，InnerDto 构造实参 List&lt;string&gt;→List&lt;int&gt; 拦截——发 NCMAP049；
        /// 生成文本（含 MapList 元素映射体）无 ConvertValue 集合直转。
        /// </summary>
        [Fact]
        public void NonEnumPathCollectionCtorArg_InlineElementPath_EmitsNCMAP049_NoDirectConversion()
        {
            const string source = """
                using NCMapper.Attributes;
                using System.Collections.Generic;
                namespace D2Neg2;
                public class InnerSrc { public List<string>? Items { get; set; } }
                [MapFrom(typeof(InnerSrc))]
                public record InnerDto(List<int>? Items);
                [MapFrom(typeof(OuterSrc))]
                public class OuterDto { public List<InnerDto>? Items { get; set; } }
                public class OuterSrc { public List<InnerSrc>? Items { get; set; } }
                """;

            RunGenerator(source, out var code, out var diagnostics, out var csErrors);

            // 诊断在案：NCMAP049 Error 级（内联构造路拦截；与主路同对经 AddDistinct 去重）
            var d2 = Assert.Single(diagnostics.Where(d => d.Id == "NCMAP049"));
            Assert.Equal(DiagnosticSeverity.Error, d2.Severity);

            // 生成文本：MapList 元素映射体无 ConvertValue 集合直转（漏改发射点 2 即在此现形）
            Assert.Contains("MapList_", code);
            Assert.Equal(0, CountOccurrences(code, "ConvertValue<System.Collections.Generic.List"));
            Assert.Contains("NCMapper.MapConfigurationException", code);

            // 生成代码可编译性（throw 表达式形态语法/绑定合法）
            Assert.True(csErrors.Count == 0,
                "生成代码编译错误: " + string.Join(" ;; ", csErrors.Select(d => d.ToString())));
        }

        /// <summary>
        /// Neg3（发射点 3·显式绑定路）：Fluent MapCtorParam 绑定实参 List&lt;string&gt;→List&lt;int&gt;
        /// （形参 Tags ≠ 源属性 Colors，必经 TryBuildBoundConstructorArg）——发 NCMAP049；
        /// 生成文本无 ConvertValue 集合直转。
        /// </summary>
        [Fact]
        public void NonEnumPathCollectionCtorArg_BoundCtorParam_EmitsNCMAP049_NoDirectConversion()
        {
            const string source = """
                using NCMapper;
                using NCMapper.Attributes;
                using System.Collections.Generic;
                namespace D2Neg3;
                public class Src { public List<string>? Colors { get; set; } }
                public record Dto(List<int>? Tags);
                [MapperConfig]
                internal class Cfg
                {
                    public static void Configure(FluentMappingConfig cfg)
                        => cfg.For<Src, Dto>().MapCtorParam("tags", s => s.Colors);
                }
                """;

            RunGenerator(source, out var code, out var diagnostics, out var csErrors);

            // 诊断在案：NCMAP049 Error 级（显式绑定路拦截）
            var d2 = Assert.Single(diagnostics.Where(d => d.Id == "NCMAP049"));
            Assert.Equal(DiagnosticSeverity.Error, d2.Severity);

            // 生成文本：无 ConvertValue 集合直转（漏改发射点 3 即在此现形）；发射 throw 形态
            Assert.Equal(0, CountOccurrences(code, "ConvertValue<System.Collections.Generic.List"));
            Assert.Contains("NCMapper.MapConfigurationException", code);
            Assert.Contains("NCMapper.ErrorMessages.MapCtorIncompatible", code);

            // 生成代码可编译性（throw 表达式形态语法/绑定合法）
            Assert.True(csErrors.Count == 0,
                "生成代码编译错误: " + string.Join(" ;; ", csErrors.Select(d => d.ToString())));
        }

        // ===================== 无误伤锁：逐元素管线域不拦截 =====================

        /// <summary>
        /// 无误伤①（enum-path）：List&lt;string&gt;→List&lt;enum&gt; 构造实参对仍走逐元素管线，
        /// 不发 NCMAP049（拦截判定域放宽即在此变红——回退验证②载体）。
        /// </summary>
        [Fact]
        public void EnumPathCollectionCtorArg_StillElementPipeline_NoNCMAP049()
        {
            const string source = """
                using NCMapper.Attributes;
                using System.Collections.Generic;
                namespace D2NegOk1;
                public enum PColor { None = 0, Red = 1, Blue = 2 }
                public class Src { public List<string>? Items { get; set; } }
                [MapFrom(typeof(Src))]
                public record Dto(List<PColor>? Items);
                """;

            RunGenerator(source, out var code, out var diagnostics, out var csErrors);

            Assert.DoesNotContain(diagnostics, d => d.Id == "NCMAP049");
            // 逐元素管线形态在案（元素级 ConvertValue<string, PColor> 合法——非集合直转形态）
            Assert.Contains("System.Linq.Enumerable.Select", code);
            Assert.Contains("ConvertValue<string, D2NegOk1.PColor>", code);
            Assert.Equal(0, CountOccurrences(code, "ConvertValue<System.Collections.Generic.List"));
            Assert.True(csErrors.Count == 0,
                "生成代码编译错误: " + string.Join(" ;; ", csErrors.Select(d => d.ToString())));
        }

        /// <summary>
        /// 无误伤②（双值类型）：List&lt;int&gt;→List&lt;long&gt; 构造实参对仍走逐元素管线，
        /// 不发 NCMAP049。
        /// </summary>
        [Fact]
        public void ValueTypePairCollectionCtorArg_StillElementPipeline_NoNCMAP049()
        {
            const string source = """
                using NCMapper.Attributes;
                using System.Collections.Generic;
                namespace D2NegOk2;
                public class Src { public List<int>? Items { get; set; } }
                [MapFrom(typeof(Src))]
                public record Dto(List<long>? Items);
                """;

            RunGenerator(source, out var code, out var diagnostics, out var csErrors);

            Assert.DoesNotContain(diagnostics, d => d.Id == "NCMAP049");
            Assert.Contains("System.Linq.Enumerable.Select", code);
            Assert.Equal(0, CountOccurrences(code, "ConvertValue<System.Collections.Generic.List"));
            Assert.True(csErrors.Count == 0,
                "生成代码编译错误: " + string.Join(" ;; ", csErrors.Select(d => d.ToString())));
        }

        // ===================== 驱动辅助（SourceGenEmissionShapeTests.RunGenerator 同口径）=====================

        /// <summary>
        /// 运行源生成器并返回生成代码文本、生成器诊断与输出编译 CS 错误——AppDomain 全量程序集引用
        /// ＋运行时目录框架程序集全量补引（SourceGenEmissionShapeTests.RunGenerator 同口径扩展：
        /// .NET 9+ 将 System.Linq.Expressions 拆出核心库，AppDomain 已加载集可能缺该程序集——
        /// Fluent MapCtorParam 签名含 Expression&lt;&gt;，缺引即 CS0012 → lambda 绑定失败 →
        /// 绑定路载体不发 NCMAP049；运行时目录全量补引消除该缺口）。
        /// <para>csErrors 非空 = 片段或生成代码编译不通过——NCMAP049 为 Error 级（Emit 被生成器
        /// 诊断拦截，不可用 Emit 判生成代码合法性），CS 错误抽取为生成代码可编译性的独立证据
        /// （throw 表达式形态的语法/绑定合法性由此守门）。</para>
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
                "D2NegativeLockTest",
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
        /// 原 RecordCtorCollectionTests 同名辅助起始位未回写形态在命中 ≥1 时死循环，本文件以命中数为断言对象故修正）</summary>
        private static int CountOccurrences(string text, string pattern)
        {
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