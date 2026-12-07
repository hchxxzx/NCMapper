using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using NCMapper.SourceGen;
using Xunit;

namespace NCMapper.Tests.Tests;

/// <summary>
/// REQ-20261207-10（W-2）：Fluent 通道属性级 [Convert] 生效化——正常 + 四条负向锚。
/// <para>语义边界（方案 20261207-002 §2.2）：仅目标属性级 [Convert] 在自动匹配路径生效；
/// [ConvertBack] 维持既有生效路径（不新增采集）；[Mask]/[MapProperty] 等其余属性级特性维持不生效。</para>
/// <para>断言方式：内存编译 + 源生成器 + Emit 加载（与 InitOnlyDefaultPreservationTests 同构），
/// 运行时值断言 + 生成代码字面锚双承载。</para>
/// </summary>
public class FluentPropertyConvertTests
{
    // ═════════════════════ 共用夹具 ═════════════════════

    private const string Fixtures = """
        using NCMapper;
        using NCMapper.Attributes;

        public class FpcEntity
        {
            public int Age { get; set; }
            public string Name { get; set; } = "";
            public string Secret { get; set; } = "";
            public string Alias { get; set; } = "";
            public string AliasTarget { get; set; } = "";
            public FpcChild Child { get; set; } = new();
        }
        public class FpcChild { public int DeepAge { get; set; } }

        public static class FpcConv
        {
            public static string Age(int value) => "CONV:" + value;
            public static string DeepAge(int value) => "DEEP:" + value;
            public static int Back(string value) => int.Parse(value.Substring("CONV:".Length));
            public static string TagBack(string value) => "TB:" + value;
        }

        public class FpcMask : IMask { public string Mask(string? v) => (v ?? "") + "***"; }
        """;

    /// <summary>目标 DTO：Age 带属性级 [Convert]；Secret/AliasTarget 带 [Mask]/[MapProperty]（应不生效）。</summary>
    private const string DtoWithConvert = """
        [MapperConfig]
        internal class FpcMapper
        {
            public static void Configure(FluentMappingConfig cfg)
                => cfg.For<FpcEntity, FpcDto>();
        }

        public class FpcDto
        {
            [Convert(typeof(FpcConv), nameof(FpcConv.Age))]
            public string Age { get; set; } = "";
            [Mask(typeof(FpcMask))]
            public string Secret { get; set; } = "";
            [MapProperty(typeof(FpcEntity), nameof(FpcEntity.Alias))]
            public string AliasTarget { get; set; } = "";
            public string Name { get; set; } = "";
        }
        """;

    // ═════════════════════ 验收 1：属性级 [Convert] 生效 ═════════════════════

    /// <summary>
    /// 直接匹配 × 目标属性级 [Convert]：转换器被调用（Age == "CONV:42"）。
    /// 旧行为（不采集）：int→string 内建转换 → Age == "42"；若 DTO 默认值为空且未映射则空串。
    /// 本夹具 Age 默认 ""，且源 int 42 与目标 string 类型不兼容——旧行为下该属性被跳过 → 值保持空串。
    /// </summary>
    [Fact]
    public void FluentAutoMatch_PropertyConvert_InvokesConverter()
    {
        var (asm, code) = CompileAndCapture(Fixtures + DtoWithConvert);
        var dto = Map(asm, "FpcEntity", "FpcDto", e => Set(e, "Age", 42));

        Assert.Equal("CONV:42", dto.Age);

        // 生成代码锚：静态转换器调用发射（三字段物化 → BuildStaticConverterCall）
        Assert.Contains("global::FpcConv.Age(src.Age)", code);
    }

    // ═════════════════════ 验收 3：防扩面——[Mask]/[MapProperty] 维持不生效 ═════════════════════

    /// <summary>[Mask] 在 Fluent 通道维持不生效：裸值直赋，无脱敏。</summary>
    [Fact]
    public void MaskAttribute_StillInactive()
    {
        var (asm, code) = CompileAndCapture(Fixtures + DtoWithConvert);
        var dto = Map(asm, "FpcEntity", "FpcDto", e => Set(e, "Secret", "1234567890"));

        Assert.Equal("1234567890", dto.Secret);
        Assert.DoesNotContain("__mask_", code);
        Assert.DoesNotContain("FpcMask", code);
    }

    /// <summary>[MapProperty] 在 Fluent 通道维持不生效：按名同名匹配取 AliasTarget，不取 Alias。</summary>
    [Fact]
    public void MapPropertyAttribute_StillInactive()
    {
        var (asm, code) = CompileAndCapture(Fixtures + DtoWithConvert);
        var dto = Map(asm, "FpcEntity", "FpcDto", e => { Set(e, "Alias", "alias-src"); Set(e, "AliasTarget", "detail-src"); });

        Assert.Equal("detail-src", dto.AliasTarget);
        Assert.NotEqual("alias-src", dto.AliasTarget);
        // 生成代码锚：按名直赋（属性不改变映射行为）
        Assert.Contains("dst.AliasTarget = src.AliasTarget;", code);
    }

    // ═════════════════════ 验收 5：回归锚——[ConvertBack] 反向腿逐字一致 ═════════════════════

    /// <summary>反向夹具：DTO 属性带 [ConvertBack]（Fluent 对上既有生效路径）。</summary>
    private const string DtoWithConvertBack = """
        public class FpcBackDto
        {
            public int Age { get; set; }
            [ConvertBack(typeof(FpcConv), nameof(FpcConv.Back))]
            public string Score { get; set; } = "";
            [ConvertBack(typeof(FpcConv), nameof(FpcConv.TagBack))]
            public string Tag { get; set; } = "";
            public int Level { get; set; }
        }
        public class FpcBackEntity
        {
            public int Age { get; set; }
            public int Score { get; set; }
            public string Tag { get; set; } = "";
            public int Level { get; set; }
        }
        [MapperConfig]
        internal class FpcBackMapper
        {
            public static void Configure(FluentMappingConfig cfg)
                => cfg.For<FpcBackEntity, FpcBackDto>();
        }
        """;

    /// <summary>
    /// Fluent 反向腿 [ConvertBack] 生成体与 HEAD 逐字一致：仍含反向转换器调用
    /// （<c>global::FpcConv.Back(src.Score)</c>），且反向腿**不**携带正向 [Convert]
    /// （防「对 [ConvertBack] 也新增采集」双源——本卡只新增 [Convert] 正向采集，反向由既有路径承接）。
    /// </summary>
    [Fact]
    public void ReverseLeg_ConvertBack_UnchangedFromBaseline()
    {
        var (asm, code) = CompileAndCapture(Fixtures + DtoWithConvertBack);

        var reverse = ExtractMethod(code, "Map_FpcBackDto_To_FpcBackEntity(");
        // HEAD 基线形态逐字锚：[ConvertBack] 转换器调用在位（既有生效路径，不新增采集）。
        Assert.Equal(
            """
            if (src is null) return null;
            var dst = new FpcBackEntity();
            dst.Age = src.Age;
            dst.Score = global::FpcConv.Back(src.Score);
            dst.Tag = global::FpcConv.TagBack(src.Tag);
            dst.Level = src.Level;
            return dst;
            """.Replace("\r\n", "\n"),
            reverse.Replace("\r\n", "\n"));

        // 正向腿逐字锚：[ConvertBack] 在正向不消费（Score 走内建回退、Tag 裸值直赋）
        var forward = ExtractMethod(code, "Map_FpcBackEntity_To_FpcBackDto(");
        Assert.Equal(
            """
            if (src is null) return null;
            var dst = new FpcBackDto();
            dst.Age = src.Age;
            // fallback to runtime: TypeConvertHelper.ConvertValue<int, string>(src.Score)
            dst.Score = NCMapper.TypeConvertHelper.ConvertValue<int, string>(src.Score)!;
            dst.Tag = src.Tag;
            dst.Level = src.Level;
            return dst;
            """.Replace("\r\n", "\n"),
            forward.Replace("\r\n", "\n"));
        // HEAD 基线形态逐字锚：[ConvertBack] 转换器调用在位（既有生效路径，不新增采集）。
        Assert.Equal(
            """
            if (src is null) return null;
            var dst = new FpcBackEntity();
            dst.Age = src.Age;
            dst.Score = global::FpcConv.Back(src.Score);
            dst.Tag = global::FpcConv.TagBack(src.Tag);
            dst.Level = src.Level;
            return dst;
            """.Replace("\r\n", "\n"),
            reverse.Replace("\r\n", "\n"));

        // 运行时：反向转换器被调用
        var entity = Map(asm, "FpcBackDto", "FpcBackEntity", d => Set(d, "Score", "CONV:7"));
        Assert.Equal(7, (int)Get(entity, "Score"));

        // 正向腿：Score 的 [ConvertBack] 在正向不消费（int→string 内建转换，非反向转换器）
        var dto = Map(asm, "FpcBackEntity", "FpcBackDto", e => Set(e, "Score", 9));
        Assert.Equal("9", (string)Get(dto, "Score"));

        // 双源防线运行时（Tag：string→string，TagBack 对正向亦为合法 T1 候选）：
        // 正向腿不把 [ConvertBack] 当正向转换器消费
        var dto2 = Map(asm, "FpcBackEntity", "FpcBackDto", e => Set(e, "Tag", "x"));
        Assert.Equal("x", (string)Get(dto2, "Tag"));
    }

    // ═════════════════════ 辅助 ═════════════════════

    private static (Assembly Asm, string Code) CompileAndCapture(string source)
    {
        var references = AppDomain.CurrentDomain.GetAssemblies()
            .Where(a => !a.IsDynamic && !string.IsNullOrEmpty(a.Location))
            .Select(a => (MetadataReference)MetadataReference.CreateFromFile(a.Location))
            .ToList();
        var ncmapper = typeof(NCMapper.Mapper).Assembly.Location;
        if (!references.Any(r => r.Display == ncmapper))
            references.Add(MetadataReference.CreateFromFile(ncmapper));

        var compilation = CSharpCompilation.Create(
            "FluentPropertyConvertTest",
            new[] { CSharpSyntaxTree.ParseText(source) },
            references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));

        var driver = CSharpGeneratorDriver.Create(new NCMapperSourceGenerator());
        driver = (CSharpGeneratorDriver)driver.RunGeneratorsAndUpdateCompilation(
            compilation, out var outputCompilation, out _);

        var code = outputCompilation.SyntaxTrees
            .Where(t => t.FilePath.EndsWith("GeneratedMapper.g.cs", StringComparison.Ordinal))
            .Select(t => t.GetText().ToString())
            .SingleOrDefault() ?? "";

        using var ms = new MemoryStream();
        var emitResult = outputCompilation.Emit(ms);
        Assert.True(emitResult.Success,
            "编译含生成器的源码失败: " + string.Join("; ",
                emitResult.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Take(10)));
        return (Assembly.Load(ms.ToArray()), code);
    }

    private static string ExtractMethod(string code, string signature)
    {
        var start = code.IndexOf(signature, StringComparison.Ordinal);
        Assert.True(start >= 0, $"生成代码缺少方法: {signature}");
        var open = code.IndexOf('{', start);
        var depth = 0;
        for (var i = open; i < code.Length; i++)
        {
            if (code[i] == '{') depth++;
            else if (code[i] == '}' && --depth == 0)
                return code[(open + 1)..i].Trim('\r', '\n', ' ').Replace("\r\n", "\n")
                    .Replace("\n            ", "\n");
        }
        throw new InvalidOperationException("方法体未闭合");
    }

    // 反射包装（夹具类型编译进动态程序集，无静态类型可用）
    private static dynamic Map(Assembly asm, string srcName, string dstName, Action<object> seed)
    {
        var src = Activator.CreateInstance(asm.GetType(srcName, throwOnError: true)!)!;
        seed(src);
        var map = asm.GetTypes().Single(t => t.Name == "GeneratedMapper")
            .GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)
            .Single(m => m.Name == "Map_" + srcName + "_To_" + dstName);
        return map.Invoke(null, new[] { src })!;
    }

    private static void Set(object o, string name, object v) => o.GetType().GetProperty(name)!.SetValue(o, v);
    private static object Get(object o, string name) => o.GetType().GetProperty(name)!.GetValue(o)!;
}
