using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using NCMapper.SourceGen;
using Xunit;

namespace NCMapper.Tests.Tests;

/// <summary>
/// REQ-20261207-10（W-2）：Fluent 通道属性级 [Convert] 生效化——正常 + 四条负向锚。
/// <para>语义边界（REQ-20261211-01 订正，原则 1：标注位置不影响结果）：自动匹配路径的
/// [Convert] 采集为「锚点（目标属性）优先 + 源侧兜底」——直接匹配读源属性标注、扁平化读路径叶属性标注；
/// [ConvertBack] 维持既有生效路径（不新增采集）；[Mask]/[MapProperty] 等其余属性级特性维持不生效。</para>
/// <para>断言方式：内存编译 + 源生成器 + Emit 加载（与 InitOnlyDefaultPreservationTests 同构），
/// 运行时值断言 + 生成代码字面锚双承载。</para>
/// <para>扁平化路径回归（复审 F1 补测）：FlattenPath_PropertyConvert_InvokesConverter 钉住
/// BuildAutoMatch 扁平化兜底分支的 [Convert] 采集（t10 实现、review-1 探针实证能力成立，
/// 此前零回归保护——现有用例无一能在该路径被重构破坏时变红）。</para>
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

    // ═════════════════════ 验收 1b：扁平化路径 × 属性级 [Convert]（复审 F1 回归锚）═════════════════════

    /// <summary>
    /// 扁平化夹具：源嵌套对象（FpcFlatEntity.Address → FpcFlatAddress.City）→ 目标展平属性 AddressCity
    /// （PascalCase 拆解候选 ["Address","City"] 命中扁平化兜底）+ 目标属性 [Convert]。
    /// <para>转换器参数取 int?：扁平化源访问 src.Address?.City 为可空 int（中间段引用类型空条件链），
    /// 转换器参数须与该表达式实际类型一致（M(int) 会致生成码 CS1503）；R6 相等匹配按 Nullable 解包后
    /// 比较（int? ≡ int），T1SingleValue 形态命中。</para>
    /// </summary>
    private const string DtoWithFlattenConvert = """
        [MapperConfig]
        internal class FpcFlattenMapper
        {
            public static void Configure(FluentMappingConfig cfg)
                => cfg.For<FpcFlatEntity, FpcFlatDto>();
        }

        public class FpcFlatEntity
        {
            public FpcFlatAddress Address { get; set; } = new();
            public int Other { get; set; }
        }
        public class FpcFlatAddress { public int City { get; set; } }
        public static class FpcFlatConv
        {
            public static string City(int? value) => "FLAT:" + value;
        }

        public class FpcFlatDto
        {
            [Convert(typeof(FpcFlatConv), nameof(FpcFlatConv.City))]
            public string AddressCity { get; set; } = "";
            public int Other { get; set; }
        }
        """;

    /// <summary>
    /// 扁平化路径 × 目标属性级 [Convert]：转换器被真实调用——运行时值 = 转换器输出（"FLAT:42"，
    /// 非内建转换 "42"、非默认空串），且生成体含扁平化源访问（src.Address?.City 空条件链）×
    /// 静态转换器调用（global::FpcFlatConv.City(...)）。
    /// <para>旧行为（扁平化路径不采集 [Convert]）：转换器静默失效——int 叶 → string 目标
    /// 或跳过（保持默认空串）或内建 fallback，均不产生 "FLAT:42"；生成体亦无转换器调用。
    /// 未来重构破坏扁平化路径采集时本用例变红（复审 F1：能力成立但此前零回归保护）。</para>
    /// </summary>
    [Fact]
    public void FlattenPath_PropertyConvert_InvokesConverter()
    {
        var (asm, code) = CompileAndCapture(Fixtures + DtoWithFlattenConvert);
        var dto = Map(asm, "FpcFlatEntity", "FpcFlatDto", e =>
        {
            var addrType = asm.GetType("FpcFlatAddress", throwOnError: true)!;
            var addr = Activator.CreateInstance(addrType)!;
            addrType.GetProperty("City")!.SetValue(addr, 42);
            Set(e, "Address", addr);
            Set(e, "Other", 7);
        });

        // 运行时：转换器被调用（值 = 转换器输出；非内建转换 "42"、非默认空串 ""）
        Assert.Equal("FLAT:42", dto.AddressCity);
        Assert.NotEqual("42", dto.AddressCity);
        Assert.NotEqual("", dto.AddressCity);

        // 生成代码锚：扁平化源访问（多段路径空条件链）× 静态转换器调用（T1 形态直传）
        Assert.Contains("global::FpcFlatConv.City(src.Address?.City)", code);
    }

    // ═════════════════════ 验收 2：源侧 [Convert] 兜底（原则 1：标注位置不影响结果）═════════════════════

    /// <summary>
    /// 直接匹配夹具：源实体 Age 带 [Convert]（转换器 FpcConv.Age 复用共用夹具），目标 Age 无标注。
    /// <para>旧行为（只读目标属性）：源侧 [Convert] 静默失效 → int→string 内建转换 "42"；
    /// 新行为：源侧兜底消费 → "CONV:42"。</para>
    /// </summary>
    private const string DtoWithSourceConvert = """
        [MapperConfig]
        internal class FpcSrcConvMapper
        {
            public static void Configure(FluentMappingConfig cfg)
                => cfg.For<FpcSrcConvEntity, FpcSrcConvDto>();
        }

        public class FpcSrcConvEntity
        {
            [Convert(typeof(FpcConv), nameof(FpcConv.Age))]
            public int Age { get; set; }
            public string Name { get; set; } = "";
        }

        public class FpcSrcConvDto
        {
            public string Age { get; set; } = "";
            public string Name { get; set; } = "";
        }
        """;

    /// <summary>
    /// 扁平化夹具：源侧叶属性（FpcFlatSrcAddress.City）带 [Convert]，目标展平属性 AddressCity 无标注。
    /// <para>转换器参数取 int?（扁平化源访问 src.Address?.City 为可空 int），与既有
    /// FlattenPath_PropertyConvert 夹具同口径；R6 相等匹配按 Nullable 解包比较。</para>
    /// </summary>
    private const string DtoWithFlattenSourceConvert = """
        [MapperConfig]
        internal class FpcFlatSrcConvMapper
        {
            public static void Configure(FluentMappingConfig cfg)
                => cfg.For<FpcFlatSrcEntity, FpcFlatSrcDto>();
        }

        public class FpcFlatSrcEntity
        {
            public FpcFlatSrcAddress Address { get; set; } = new();
            public int Other { get; set; }
        }
        public class FpcFlatSrcAddress
        {
            [Convert(typeof(FpcFlatConv), nameof(FpcFlatConv.City))]
            public int City { get; set; }
        }
        public static class FpcFlatConv
        {
            public static string City(int? value) => "FLAT:" + value;
        }

        public class FpcFlatSrcDto
        {
            public string AddressCity { get; set; } = "";
            public int Other { get; set; }
        }
        """;

    /// <summary>
    /// 直接匹配 × 源属性 [Convert]：转换器被真实调用——运行时值 = 转换器输出（"CONV:42"，
    /// 非内建转换 "42"），生成体含静态转换器调用。
    /// <para>旧行为（源侧标注不读取）：int→string 内建转换 → "42"（或空串）；生成体无转换器调用。
    /// 未来重构破坏直接分支源侧兜底时本用例变红。</para>
    /// </summary>
    [Fact]
    public void DirectMatch_SourceConvert_InvokesConverter()
    {
        var (asm, code) = CompileAndCapture(Fixtures + DtoWithSourceConvert);
        var dto = Map(asm, "FpcSrcConvEntity", "FpcSrcConvDto", e => Set(e, "Age", 42));

        // 运行时：转换器被调用（值 = 转换器输出；非内建转换 "42"）
        Assert.Equal("CONV:42", dto.Age);
        Assert.NotEqual("42", dto.Age);

        // 生成代码锚：源侧标注 → 静态转换器调用（T1 形态直传源属性）
        Assert.Contains("global::FpcConv.Age(src.Age)", code);
    }

    /// <summary>
    /// 扁平化路径 × 源侧叶属性 [Convert]：转换器被真实调用——运行时值 = "FLAT:42"，
    /// 生成体含扁平化源访问（src.Address?.City 空条件链）× 转换器调用。
    /// <para>旧行为（源侧叶标注不读取）：叶 int → string 目标内建转换 → "42" 或空串；
    /// 与特性通道扁平化（ExtractMaskAndConverterForPath 锚点优先 + 叶兜底）语义对齐后成立。</para>
    /// </summary>
    [Fact]
    public void FlattenPath_SourceLeafConvert_InvokesConverter()
    {
        var (asm, code) = CompileAndCapture(Fixtures + DtoWithFlattenSourceConvert);
        var dto = Map(asm, "FpcFlatSrcEntity", "FpcFlatSrcDto", e =>
        {
            var addrType = asm.GetType("FpcFlatSrcAddress", throwOnError: true)!;
            var addr = Activator.CreateInstance(addrType)!;
            addrType.GetProperty("City")!.SetValue(addr, 42);
            Set(e, "Address", addr);
            Set(e, "Other", 7);
        });

        Assert.Equal("FLAT:42", dto.AddressCity);
        Assert.NotEqual("42", dto.AddressCity);

        Assert.Contains("global::FpcFlatConv.City(src.Address?.City)", code);
    }

    /// <summary>
    /// 锚点优先（边界负向）：目标属性与源属性同时带 [Convert] → 目标（锚点）赢、源侧不消费。
    /// <para>目标用 FpcConv.DeepAge（"DEEP:"）、源用 FpcConv.Age（"CONV:"）；运行时值与生成体
    /// 双锚锁定目标侧转换器，源侧转换器不得出现在生成体中。</para>
    /// </summary>
    private const string DtoWithBothConvert = """
        [MapperConfig]
        internal class FpcBothConvMapper
        {
            public static void Configure(FluentMappingConfig cfg)
                => cfg.For<FpcBothEntity, FpcBothDto>();
        }

        public class FpcBothEntity
        {
            [Convert(typeof(FpcConv), nameof(FpcConv.Age))]
            public int Age { get; set; }
        }

        public class FpcBothDto
        {
            [Convert(typeof(FpcConv), nameof(FpcConv.DeepAge))]
            public string Age { get; set; } = "";
        }
        """;

    [Fact]
    public void AnchorPriority_TargetConvertBeatsSource()
    {
        var (asm, code) = CompileAndCapture(Fixtures + DtoWithBothConvert);
        var dto = Map(asm, "FpcBothEntity", "FpcBothDto", e => Set(e, "Age", 42));

        // 目标（锚点）转换器赢
        Assert.Equal("DEEP:42", dto.Age);
        Assert.NotEqual("CONV:42", dto.Age);

        // 生成体：目标转换器在、源侧转换器不在
        Assert.Contains("global::FpcConv.DeepAge(src.Age)", code);
        Assert.DoesNotContain("global::FpcConv.Age(src.Age)", code);
    }

    /// <summary>
    /// 源侧 [Convert] 解析失败（异常路径）：发 NCMAP035/036/037 之一，不静默吞掉；
    /// 且转换器三字段不填充（生成体不出现该转换器调用，回落内建转换）。
    /// </summary>
    private const string DtoWithUnresolvableSourceConvert = """
        [MapperConfig]
        internal class FpcBadSrcConvMapper
        {
            public static void Configure(FluentMappingConfig cfg)
                => cfg.For<FpcBadSrcConvEntity, FpcBadSrcConvDto>();
        }

        public class FpcBadSrcConvEntity
        {
            [Convert(typeof(FpcConv), "NoSuchMethod")]
            public int Age { get; set; }
        }

        public class FpcBadSrcConvDto
        {
            public string Age { get; set; } = "";
        }
        """;

    [Fact]
    public void SourceConvert_Unresolvable_EmitsDiagnostic()
    {
        var (code, diagnostics) = CompileAndGetDiagnostics(Fixtures + DtoWithUnresolvableSourceConvert);

        // 诊断发射（NCMAP035 不可达 / 036 歧义 / 037 签名不匹配——解析失败三码之一）
        Assert.Contains(diagnostics, d =>
            d.Id is "NCMAP035" or "NCMAP036" or "NCMAP037");

        // 解析失败不静默降级成「假装有转换器」：生成体无该转换器调用（回落内建转换）
        Assert.DoesNotContain("FpcConv", code);
    }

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
        var (asm, code, _) = CompileAndCaptureWithDiagnostics(source);
        return (asm, code);
    }

    /// <summary>
    /// 同 <see cref="CompileAndCapture"/>，额外返回生成器诊断（异常路径用例断言 NCMAP035/036/037 用）。
    /// </summary>
    private static (Assembly Asm, string Code, IReadOnlyList<Diagnostic> Diagnostics) CompileAndCaptureWithDiagnostics(string source)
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
            compilation, out var outputCompilation, out var diagnostics);

        var code = outputCompilation.SyntaxTrees
            .Where(t => t.FilePath.EndsWith("GeneratedMapper.g.cs", StringComparison.Ordinal))
            .Select(t => t.GetText().ToString())
            .SingleOrDefault() ?? "";

        using var ms = new MemoryStream();
        var emitResult = outputCompilation.Emit(ms);
        Assert.True(emitResult.Success,
            "编译含生成器的源码失败: " + string.Join("; ",
                emitResult.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Take(10)));
        return (Assembly.Load(ms.ToArray()), code, diagnostics);
    }

    /// <summary>
    /// 只跑生成器（不 Emit）：返回生成代码 + 生成器诊断。
    /// <para>异常路径用例专用——源侧 [Convert] 解析失败时生成器发 NCMAP035/036/037（Error 级），
    /// 走 Emit 会被这些诊断拦下，故本路径只断言「诊断已发 + 生成体未冒充转换器」。</para>
    /// </summary>
    private static (string Code, IReadOnlyList<Diagnostic> Diagnostics) CompileAndGetDiagnostics(string source)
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
        driver.RunGeneratorsAndUpdateCompilation(compilation, out var outputCompilation, out var diagnostics);

        var code = outputCompilation.SyntaxTrees
            .Where(t => t.FilePath.EndsWith("GeneratedMapper.g.cs", StringComparison.Ordinal))
            .Select(t => t.GetText().ToString())
            .SingleOrDefault() ?? "";
        return (code, diagnostics);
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
