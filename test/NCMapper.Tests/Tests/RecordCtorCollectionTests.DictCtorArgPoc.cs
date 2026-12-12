// POC 锁定测试（REQ-20261211-06）：字典形态构造实参跨通道分叉——双通道构建期失败对齐。
//
// 分叉形态（登记簿 REQ-20261211-06，来源 PD-20261211-01 卡5 复审 R-2）：
//   record Dto(Dictionary<string,int>? Map) ← Dictionary<string,string> 时——
//   · 生成通道（修复前）：NCMAP049 判定域 TypeRefHelpers.TryGetCollectionElementTypes 排除字典
//     （TypeRefHelpers.cs:186）→ 不拦截 → 发射 ConvertValue<Dict,Dict> 直转
//     （编译通过，映射期才抛 MapException，无构造器上下文）；
//   · 运行时通道：MapperBase.IsCtorArgConvertible 对字典对判不兼容 → 构建期抛
//     MapConfigurationException（带类型上下文）。
//
// POC 修复（双通道对齐）：
//   · 生成侧：IsCollectionCtorPairNotConvertible 判定域扩字典对（任一侧字典即拦截）——
//     发 NCMAP049（Error）＋发射 throw，不再发射 ConvertValue<Dict,*> 直转；
//   · 运行时侧：TryBuildCollectionElementCtorArg 字典排除——修复 KEY 误读崩溃边
//     （Dictionary<string,string> → Dictionary<PColor,string>：GetGenericArguments()[0] 把 KEY
//     误读为元素 → enum-path 闸命中 → List 管线 → Expression.New 类型不匹配 →
//     InvalidOperationException；排除后落 IsCtorArgConvertible → 干净 MapConfigurationException）。
//
// 载体形态：生成通道 = GeneratorDriver（与 RecordCtorCollectionTestsD2NegativeLock 同族——
// NCMAP049 为 Error 级，载体不得入测试工程编译面）；运行时通道 = Mapper.Map 反射路
// （目标 record 不标 [MapFrom] → 恒运行时路，与 RecordCtorCollectionTests AC-8 同口径）。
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
    /// 字典构参 POC 锁定——双通道构建期失败对齐断言＋无误伤锁。
    /// </summary>
    public class RecordCtorCollectionTestsDictCtorArgPoc
    {
        // ===================== 运行时通道载体（无 [MapFrom] → 反射路）=====================

        /// <summary>源 — Dictionary&lt;string,string&gt; 属性</summary>
        public class DictSrc
        {
            public Dictionary<string, string>? Map { get; set; }
        }

        /// <summary>运行时目标 record — Dictionary&lt;string,int&gt; 构参（值对不兼容）</summary>
        public record DictRuntimeDto(Dictionary<string, int>? Map);

        /// <summary>运行时目标 record — Dictionary&lt;PColor,string&gt; 构参（KEY enum-path 边形态）</summary>
        public record DictRuntimeKeyDto(Dictionary<DictPocColor, string>? Map);

        public enum DictPocColor { None = 0, Red = 1 }

        /// <summary>
        /// 锁定①（运行时通道·值对不兼容）：Dictionary&lt;string,string&gt; → Dictionary&lt;string,int&gt;
        /// 构建期抛 MapConfigurationException（带类型上下文）——修复前后行为一致（现状即干净）。
        /// </summary>
        [Fact]
        public void Probe1_RuntimeChannel_MismatchedValue_ThrowsBuildTime()
        {
            var src = new DictSrc { Map = new Dictionary<string, string> { ["a"] = "1" } };
            var ex = Assert.Throws<NCMapper.MapConfigurationException>(
                () => Mapper.Map<DictSrc, DictRuntimeDto>(src));
            // 类型上下文在案（源/目标类型）
            Assert.NotNull(ex.SourceType);
            Assert.NotNull(ex.TargetType);
        }

        /// <summary>
        /// 锁定②（运行时通道·KEY enum-path 边形态）：Dictionary&lt;string,string&gt; →
        /// Dictionary&lt;DictPocColor,string&gt;——修复前：KEY 误读为元素 → List 管线 →
        /// Expression.New 类型不匹配 → InvalidOperationException（崩溃边，POC 实测在案）；
        /// 修复后（字典排除）：落 IsCtorArgConvertible → 不兼容 → 干净 MapConfigurationException。
        /// </summary>
        [Fact]
        public void Probe2_RuntimeChannel_EnumPathKey_CleanThrow()
        {
            var src = new DictSrc { Map = new Dictionary<string, string> { ["a"] = "1" } };
            var ex = Assert.Throws<NCMapper.MapConfigurationException>(
                () => Mapper.Map<DictSrc, DictRuntimeKeyDto>(src));
            Assert.NotNull(ex.SourceType);
            Assert.NotNull(ex.TargetType);
        }

        // ===================== 生成通道载体（GeneratorDriver）=====================

        /// <summary>
        /// 锁定③（生成通道·值对不兼容）：record Dto(Dictionary&lt;string,int&gt;? Map) ←
        /// Dictionary&lt;string,string&gt;——发 NCMAP049（Error）＋发射 throw、
        /// 无 ConvertValue&lt;Dict 直转（修复前：不发 NCMAP049、直转在案——分叉证据已实测）。
        /// </summary>
        [Fact]
        public void Probe3_GenChannel_MismatchedValue_EmitsNCMAP049()
        {
            const string source = """
                using NCMapper.Attributes;
                using System.Collections.Generic;
                namespace DictPocGen1;
                public class Src { public Dictionary<string, string>? Map { get; set; } }
                [MapFrom(typeof(Src))]
                public record Dto(Dictionary<string, int>? Map);
                """;

            RunGenerator(source, out var code, out var diagnostics, out var csErrors);

            // 诊断在案：NCMAP049 Error 级（构建期拦截——判定域扩字典）
            var d = Assert.Single(diagnostics.Where(x => x.Id == "NCMAP049"));
            Assert.Equal(DiagnosticSeverity.Error, d.Severity);

            // 生成文本：无 ConvertValue<Dict 直转；发射 throw 形态（带类型上下文）
            Assert.Equal(0, CountOccurrences(code, "ConvertValue<System.Collections.Generic.Dictionary"));
            Assert.Contains("NCMapper.MapConfigurationException", code);
            Assert.Contains("NCMapper.ErrorMessages.MapCtorIncompatible", code);

            Assert.True(csErrors.Count == 0,
                "生成代码编译错误: " + string.Join(" ;; ", csErrors.Select(x => x.ToString())));
        }

        /// <summary>
        /// 锁定④（生成通道·KEY enum-path 边形态）：Dictionary&lt;string,string&gt; →
        /// Dictionary&lt;DictPocColor,string&gt;——同拦截域（任一侧字典）；运行时侧同对干净抛出
        /// （锁定②），双通道构建期失败对齐。
        /// </summary>
        [Fact]
        public void Probe4_GenChannel_EnumPathKey_EmitsNCMAP049()
        {
            const string source = """
                using NCMapper.Attributes;
                using System.Collections.Generic;
                namespace DictPocGen3;
                public enum PColor { None = 0, Red = 1 }
                public class Src { public Dictionary<string, string>? Map { get; set; } }
                [MapFrom(typeof(Src))]
                public record Dto(Dictionary<PColor, string>? Map);
                """;

            RunGenerator(source, out var code, out var diagnostics, out var csErrors);

            var d = Assert.Single(diagnostics.Where(x => x.Id == "NCMAP049"));
            Assert.Equal(DiagnosticSeverity.Error, d.Severity);
            Assert.Equal(0, CountOccurrences(code, "ConvertValue<System.Collections.Generic.Dictionary"));
            Assert.Contains("NCMapper.MapConfigurationException", code);
            Assert.True(csErrors.Count == 0,
                "生成代码编译错误: " + string.Join(" ;; ", csErrors.Select(x => x.ToString())));
        }

        /// <summary>
        /// 无误伤锁（生成通道·同型字典对）：Dictionary&lt;string,string&gt; → 同型——
        /// 同型直连臂承接，不发 NCMAP049（判定域扩字典不得误伤同型/隐式形态）。
        /// </summary>
        [Fact]
        public void Probe5_GenChannel_SameTypeDict_NoInterception()
        {
            const string source = """
                using NCMapper.Attributes;
                using System.Collections.Generic;
                namespace DictPocGen2;
                public class Src { public Dictionary<string, string>? Map { get; set; } }
                [MapFrom(typeof(Src))]
                public record Dto(Dictionary<string, string>? Map);
                """;

            RunGenerator(source, out var code, out var diagnostics, out var csErrors);

            Assert.DoesNotContain(diagnostics, d => d.Id == "NCMAP049");
            Assert.True(csErrors.Count == 0,
                "生成代码编译错误: " + string.Join(" ;; ", csErrors.Select(d => d.ToString())));
        }

        // ===================== 驱动辅助（RecordCtorCollectionTestsD2NegativeLock.RunGenerator 同口径）=====================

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
                    System.Reflection.AssemblyName.GetAssemblyName(location);
                    references.Add(MetadataReference.CreateFromFile(location));
                }
                catch (BadImageFormatException) { }
                catch (Exception) { }
            }

            foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
                AddRef(a.Location);
            var runtimeDir = Path.GetDirectoryName(typeof(object).Assembly.Location);
            if (runtimeDir != null)
                foreach (var dll in Directory.GetFiles(runtimeDir, "*.dll"))
                    AddRef(dll);

            var ncmapper = typeof(NCMapper.Mapper).Assembly.Location;
            if (!references.Any(r => r.Display == ncmapper))
                references.Add(MetadataReference.CreateFromFile(ncmapper));

            var compilation = CSharpCompilation.Create(
                "DictCtorArgPocProbe",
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

        /// <summary>子串计数（负向 grep 命中数断言用）——RecordCtorCollectionTestsD2NegativeLock 同口径</summary>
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