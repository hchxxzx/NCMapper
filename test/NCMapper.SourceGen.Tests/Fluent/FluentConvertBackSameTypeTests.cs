using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using NCMapper.SourceGen.Tests.Helpers;
using Xunit;

namespace NCMapper.SourceGen.Tests.Fluent;

/// <summary>
/// F-0 同型 [ConvertBack] 双通道对照钉住（REQ-20261208-01 验证结论——现象不复现）。
/// <para>背景：REQ-20261208-01 登记「Fluent 对下 Dst 同名同型 string 属性 + [ConvertBack]，
/// 反向腿裸值直赋不调用转换器」现象（定性待裁决：缺陷 or 设计）。F-0 实测（2026-12-08，当前 HEAD）：
/// 现象不复现——属性通道（Fluent 对 cfg.For&lt;Src,Dst&gt; 自动匹配 + 属性级 [ConvertBack]）反向腿
/// 生成体含转换器调用（<c>dst.Tag = global::FcbStConv.Back(src.Tag)</c>）；运行时反射路径
/// （[MapFrom] 锚、无源生成 → MapperBase 反射回退）同组合亦调用转换器（值 = 转换器输出）；
/// 异型对照（string→int）两通道均调用。两通道行为一致，同型/异型无分叉——不构成缺陷，
/// 亦不存在「同型限制」需要文档说明。</para>
/// <para>本文件钉住实测结论：未来重构若使同型 [ConvertBack] 被静默跳过（反向腿退化为裸赋值），
/// 对应用例变红。夹具全部为内存编译字符串（不进测试程序集自身生成面）——不影响 generated-baseline 门禁。</para>
/// </summary>
public class FluentConvertBackSameTypeTests
{
    // ── 属性通道夹具（规范形态 cfg.For<Entity, Dto> 自动匹配 + 同型 string + 属性级 [ConvertBack]）──

    /// <summary>同型夹具：实体/DTO 同名属性同为 string，DTO 属性标 [ConvertBack]</summary>
    private const string FluentSameTypeFixture = """
        using NCMapper;
        using NCMapper.Attributes;

        public class FcbStEntity { public string Tag { get; set; } = ""; }
        public class FcbStDto
        {
            [ConvertBack(typeof(FcbStConv), nameof(FcbStConv.Back))]
            public string Tag { get; set; } = "";
        }
        public static class FcbStConv { public static string Back(string v) => "F0:" + v; }

        [MapperConfig]
        public class FcbStMapper
        {
            public static void Configure(FluentMappingConfig cfg) => cfg.For<FcbStEntity, FcbStDto>();
        }
        """;

    /// <summary>异型对照夹具（REQ 对照口径）：DTO string → 实体 int，DTO 属性标 [ConvertBack]</summary>
    private const string FluentCrossTypeFixture = """
        using NCMapper;
        using NCMapper.Attributes;

        public class FcbXEntity { public int Score { get; set; } }
        public class FcbXDto
        {
            [ConvertBack(typeof(FcbXConv), nameof(FcbXConv.Back))]
            public string Score { get; set; } = "";
        }
        public static class FcbXConv { public static int Back(string v) => int.Parse(v.Substring(4)); }

        [MapperConfig]
        public class FcbXMapper
        {
            public static void Configure(FluentMappingConfig cfg) => cfg.For<FcbXEntity, FcbXDto>();
        }
        """;

    // ── 运行时反射路径夹具（[MapFrom] 锚 + 同型 string + [ConvertBack]；无注册 → 反射回退）──

    /// <summary>运行时夹具：[MapFrom] 锚定 DTO，同名同型 string 属性标 [ConvertBack]</summary>
    private const string RuntimeSameTypeFixture = """
        using NCMapper.Attributes;

        [MapFrom(typeof(FcbRtEntity))]
        public class FcbRtDto
        {
            [ConvertBack(typeof(FcbRtConv), nameof(FcbRtConv.Back))]
            public string Tag { get; set; } = "";
        }
        public class FcbRtEntity { public string Tag { get; set; } = ""; }
        public static class FcbRtConv { public static string Back(string v) => "RT:" + v; }
        """;

    /// <summary>
    /// 属性通道（Fluent 对自动匹配）同型 string + [ConvertBack]：反向腿生成体含转换器调用（文本锚）
    /// + 运行期值 = 转换器输出（双路验证）；正向腿不消费（裸赋值——「正向不消费」契约）。
    /// <para>REQ-20261208-01 现象口径（反向腿裸赋值不调转换器）在当前 HEAD 不复现——本用例钉住实测行为。</para>
    /// </summary>
    [Fact]
    public void SameType_FluentPair_AttributeConvertBack_ReverseLegCallsConverter()
    {
        // ① 文本锚：反向方法体含静态转换器调用（T1 单值形态直传 src.Tag）
        var result = TestHelper.GenerateMapper(FluentSameTypeFixture);
        var rev = result.Methods["Map_FcbStDto_To_FcbStEntity"][0].Body;
        Assert.Contains("global::FcbStConv.Back(src.Tag)", rev);

        // 正向腿不消费 [ConvertBack]（同型裸赋值——与 REQ 引文 `new T { Tag = src.Tag }` 同形态，
        // 该形态属正向腿而非反向腿）
        var fwd = result.Methods["Map_FcbStEntity_To_FcbStDto"][0].Body;
        Assert.DoesNotContain("FcbStConv.Back", fwd);

        // ② 运行期值：调用生成反向方法 → 转换器输出（非裸值 "hello"）
        var asm = TestHelper.CompileWithGeneratorsAndLoad(FluentSameTypeFixture, emitRuntimeSnapshot: false);
        var entType = asm.GetType("FcbStEntity", throwOnError: true)!;
        var dtoType = asm.GetType("FcbStDto", throwOnError: true)!;
        var dto = Activator.CreateInstance(dtoType)!;
        dtoType.GetProperty("Tag")!.SetValue(dto, "hello");
        var mapperType = asm.GetType("NCMapper.Generated.GeneratedMapper", throwOnError: true)!;
        var entity = mapperType.GetMethod("Map_FcbStDto_To_FcbStEntity")!.Invoke(null, new object[] { dto })!;
        Assert.Equal("F0:hello", (string)entType.GetProperty("Tag")!.GetValue(entity)!);
    }

    /// <summary>
    /// 运行时反射路径（[MapFrom] 锚 + **无源生成** → GeneratedCache 未注册 → MapperBase 反射回退）
    /// 同组合：转换器被调用（值 = 转换器输出 "RT:hello"，非裸值 "hello"）。
    /// <para>注意：主生成器的 [ModuleInitializer] 注册行无条件发射（CodeGenerator.cs:589-667），
    /// 故本夹具必须经 <see cref="CompileWithoutGenerators"/> 编译（不跑生成器）——否则
    /// Mapper.Map 命中已注册生成委托，测的将是生成端而非反射回退腿。</para>
    /// <para>与属性通道（生成端）行为一致——双通道无分叉。</para>
    /// </summary>
    [Fact]
    public void SameType_RuntimeReflectionPath_AttributeConvertBack_CallsConverter()
    {
        var asm = CompileWithoutGenerators(RuntimeSameTypeFixture);
        var dtoType = asm.GetType("FcbRtDto", throwOnError: true)!;
        var entType = asm.GetType("FcbRtEntity", throwOnError: true)!;
        var dto = Activator.CreateInstance(dtoType)!;
        dtoType.GetProperty("Tag")!.SetValue(dto, "hello");
        var entity = InvokeMap(dtoType, entType, dto);
        Assert.Equal("RT:hello", (string)entType.GetProperty("Tag")!.GetValue(entity)!);
    }

    /// <summary>
    /// 异型对照（string→int，REQ 对照口径「类型不同时 [ConvertBack] 正常调用」）：
    /// Fluent 对反向腿调用转换器——同型/异型行为一致，无「仅异型生效」分叉。
    /// </summary>
    [Fact]
    public void CrossType_FluentPair_AttributeConvertBack_ContrastCallsConverter()
    {
        var result = TestHelper.GenerateMapper(FluentCrossTypeFixture);
        var rev = result.Methods["Map_FcbXDto_To_FcbXEntity"][0].Body;
        Assert.Contains("global::FcbXConv.Back(src.Score)", rev);
    }

    /// <summary>
    /// 无源生成编译（不跑 NCMapperSourceGenerator）——夹具程序集零 GeneratedMapper/零 ModuleInitializer
    /// 注册行，Mapper.Map 必走 MapperBase 反射回退腿（运行时反射路径的真承载）。
    /// </summary>
    private static Assembly CompileWithoutGenerators(string source)
    {
        var syntaxTree = CSharpSyntaxTree.ParseText(source, CSharpParseOptions.Default);
        var references = AppDomain.CurrentDomain.GetAssemblies()
            .Where(a => !a.IsDynamic && !string.IsNullOrWhiteSpace(a.Location))
            .Select(a => (MetadataReference)MetadataReference.CreateFromFile(a.Location))
            .ToList();
        var compilation = CSharpCompilation.Create(
            "F0NoGenConvertBack",
            new[] { syntaxTree },
            references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary,
                nullableContextOptions: NullableContextOptions.Enable));
        using var ms = new MemoryStream();
        var emitResult = compilation.Emit(ms);
        Assert.True(emitResult.Success, "无生成器编译失败: " + string.Join("; ",
            emitResult.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Take(5).Select(d => d.ToString())));
        return Assembly.Load(ms.ToArray());
    }

    /// <summary>反射调用 Mapper.Map&lt;TSource, TTarget&gt;(source, action)（DualEngineConsistencyLockTests 同款）。</summary>
    private static object InvokeMap(Type srcType, Type dstType, object source)
    {
        var openMap = typeof(NCMapper.Mapper).GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Single(m => m.Name == "Map" && m.IsGenericMethodDefinition
                && m.GetGenericArguments().Length == 2
                && m.GetParameters().Length == 2
                && m.GetParameters()[0].ParameterType == m.GetGenericArguments()[0]
                && m.GetParameters()[1].ParameterType.IsGenericType
                && m.GetParameters()[1].ParameterType.GetGenericTypeDefinition() == typeof(Action<,>));
        var closed = openMap.MakeGenericMethod(srcType, dstType);
        return closed.Invoke(null, new[] { source, null })!;
    }
}