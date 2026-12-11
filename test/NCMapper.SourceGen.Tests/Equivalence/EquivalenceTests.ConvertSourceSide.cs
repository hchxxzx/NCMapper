using NCMapper;
using Xunit;

namespace NCMapper.SourceGen.Tests.Equivalence;

/// <summary>
/// A-26 ConvertSourceSide — 源侧 [Convert] 兜底双通道等价（原则 1：标注位置不影响结果）。
/// <para>四对场景：①直接匹配 × 源属性 [Convert]（特性侧 X1-1b 源侧消费 ↔ Fluent 侧
/// BuildAutoMatch 直接分支源侧承载）；②自动扁平化 × 路径叶 [Convert]（特性侧
/// ExtractMaskAndConverterForPath 锚点优先 + 叶兜底 ↔ Fluent 侧扁平化分支叶承载）；
/// ③双标注并存（目标 + 源同带 [Convert]，锚点优先——D1 收敛锁定用例）；
/// ④锚点解析失败 × 源侧成功（O1 敞口：内核窄口径「锚点无 [Convert] 才读源侧」——
/// 锚点带 [Convert] 但方法解析失败时不回退源侧，D1 收敛锁定用例）。
/// ①②断言目标属性无标注、转换器仍被消费（生成体含转换器调用），L1 快照字段级 + L2
/// 指定方法体文本级双承载；③④在等价对之外附生成体内容断言（③含锚点转换器、
/// 不含源侧转换器；④不含源侧转换器），锁定优先级/窄口径本身——两通道共用内核后
/// 仅等价断言无法检出双侧同步翻转，内容断言承载该维。</para>
/// <para>Fluent 侧必须标 [MapperConfig]（经验 1209：[MapperConfig] 静默失效坑）。</para>
/// </summary>
public class EquivalenceTestsConvertSourceSide : EquivalenceFixtureBase
{
    // ----------------------------------------------------------------
    // 场景 ①：直接匹配 × 源属性 [Convert]
    // 目标 Age（string）无标注；源 Age（int）带 [Convert] → 两侧均消费转换器
    // ----------------------------------------------------------------

    private const string AttrSourceDirect = """
        using NCMapper;
        using NCMapper.Attributes;
        namespace EqPairs.A26
        {
            public static class A26Conv
            {
                public static string Age(int value) => "CONV:" + value;
            }

            public class A26Source
            {
                [Convert(typeof(A26Conv), nameof(A26Conv.Age))]
                public int Age { get; set; }
                public string Name { get; set; } = "";
            }

            [MapFrom(typeof(A26Source))]
            public class A26TargetDto
            {
                public string Age { get; set; } = "";
                public string Name { get; set; } = "";
            }
        }
        """;

    private const string FluentSourceDirect = """
        using NCMapper;
        using NCMapper.Attributes;
        namespace EqPairs.A26
        {
            public static class A26Conv
            {
                public static string Age(int value) => "CONV:" + value;
            }

            public class A26Source
            {
                [Convert(typeof(A26Conv), nameof(A26Conv.Age))]
                public int Age { get; set; }
                public string Name { get; set; } = "";
            }

            public class A26TargetDto
            {
                public string Age { get; set; } = "";
                public string Name { get; set; } = "";
            }

            [MapperConfig]
            public class A26Mapper
            {
                public static void Configure(FluentMappingConfig cfg)
                    => cfg.For<A26Source, A26TargetDto>();
            }
        }
        """;

    // ----------------------------------------------------------------
    // 场景 ②：自动扁平化 × 路径叶 [Convert]
    // 目标 AddressCity 无标注；源 Address.City（int）带 [Convert] → 两侧均消费转换器
    // ----------------------------------------------------------------

    private const string AttrSourceFlatten = """
        using NCMapper;
        using NCMapper.Attributes;
        namespace EqPairs.A26F
        {
            public static class A26FConv
            {
                public static string City(int? value) => "FLAT:" + value;
            }

            public class A26FAddress
            {
                [Convert(typeof(A26FConv), nameof(A26FConv.City))]
                public int City { get; set; }
            }

            public class A26FSource
            {
                public A26FAddress Address { get; set; } = new();
                public int Other { get; set; }
            }

            [MapFrom(typeof(A26FSource))]
            public class A26FTargetDto
            {
                public string AddressCity { get; set; } = "";
                public int Other { get; set; }
            }
        }
        """;

    private const string FluentSourceFlatten = """
        using NCMapper;
        using NCMapper.Attributes;
        namespace EqPairs.A26F
        {
            public static class A26FConv
            {
                public static string City(int? value) => "FLAT:" + value;
            }

            public class A26FAddress
            {
                [Convert(typeof(A26FConv), nameof(A26FConv.City))]
                public int City { get; set; }
            }

            public class A26FSource
            {
                public A26FAddress Address { get; set; } = new();
                public int Other { get; set; }
            }

            public class A26FTargetDto
            {
                public string AddressCity { get; set; } = "";
                public int Other { get; set; }
            }

            [MapperConfig]
            public class A26FMapper
            {
                public static void Configure(FluentMappingConfig cfg)
                    => cfg.For<A26FSource, A26FTargetDto>();
            }
        }
        """;

    [Fact]
    [EqPair("A-26")]
    [Trait("EqPair", "A-26")]
    public void A26_ConvertSourceSide_DirectMatch_AttributeMatchesFluent()
    {
        AssertEquivalent(AttrSourceDirect, FluentSourceDirect, "A-26", "Map_A26Source_To_A26TargetDto");
    }

    [Fact]
    [EqPair("A-26")]
    [Trait("EqPair", "A-26")]
    public void A26_ConvertSourceSide_FlattenLeaf_AttributeMatchesFluent()
    {
        AssertEquivalent(AttrSourceFlatten, FluentSourceFlatten, "A-26-flatten", "Map_A26FSource_To_A26FTargetDto");
    }

    // ----------------------------------------------------------------
    // 场景 ③：双标注并存（D1 收敛锁定用例）
    // 目标 Age（string）与源 Age（int）同带 [Convert]（不同方法）→ 锚点优先：
    // 生成体消费目标侧 FromTarget，不消费源侧 FromSource
    // ----------------------------------------------------------------

    private const string AttrSourceDual = """
        using NCMapper;
        using NCMapper.Attributes;
        namespace EqPairs.A26D
        {
            public static class A26DConv
            {
                public static string FromTarget(int value) => "TGT:" + value;
                public static string FromSource(int value) => "SRC:" + value;
            }

            public class A26DSource
            {
                [Convert(typeof(A26DConv), nameof(A26DConv.FromSource))]
                public int Age { get; set; }
                public string Name { get; set; } = "";
            }

            [MapFrom(typeof(A26DSource))]
            public class A26DTargetDto
            {
                [Convert(typeof(A26DConv), nameof(A26DConv.FromTarget))]
                public string Age { get; set; } = "";
                public string Name { get; set; } = "";
            }
        }
        """;

    private const string FluentSourceDual = """
        using NCMapper;
        using NCMapper.Attributes;
        namespace EqPairs.A26D
        {
            public static class A26DConv
            {
                public static string FromTarget(int value) => "TGT:" + value;
                public static string FromSource(int value) => "SRC:" + value;
            }

            public class A26DSource
            {
                [Convert(typeof(A26DConv), nameof(A26DConv.FromSource))]
                public int Age { get; set; }
                public string Name { get; set; } = "";
            }

            public class A26DTargetDto
            {
                [Convert(typeof(A26DConv), nameof(A26DConv.FromTarget))]
                public string Age { get; set; } = "";
                public string Name { get; set; } = "";
            }

            [MapperConfig]
            public class A26DMapper
            {
                public static void Configure(FluentMappingConfig cfg)
                    => cfg.For<A26DSource, A26DTargetDto>();
            }
        }
        """;

    // ----------------------------------------------------------------
    // 场景 ④：锚点解析失败 × 源侧成功（O1 敞口锁定用例）
    // 目标 Age（string）带 [Convert] 但方法不存在（NCMAP035）；源 Age（string）
    // 带有效 [Convert] → 内核窄口径「锚点无 [Convert] 才读源侧」：不回退源侧，
    // 生成体为普通赋值（不含 FromSource）。收敛前特性侧 X1-1b 内联宽口径
    //（pm.ConverterDeclaringType == null 即读源侧）会消费源侧转换器 → 本用例红
    //（O1 敞口在案）；还原内联门口径变异 → 本用例复红。
    // ----------------------------------------------------------------

    private const string AttrSourceAnchorFail = """
        using NCMapper;
        using NCMapper.Attributes;
        namespace EqPairs.A26O1
        {
            public static class A26O1Conv
            {
                public static string FromSource(string value) => "SRC:" + value;
                // FromTarget 故意不存在——锚点 [Convert] 解析失败（NCMAP035）
            }

            public class A26O1Source
            {
                [Convert(typeof(A26O1Conv), nameof(A26O1Conv.FromSource))]
                public string Age { get; set; } = "";
                public string Name { get; set; } = "";
            }

            [MapFrom(typeof(A26O1Source))]
            public class A26O1TargetDto
            {
                [Convert(typeof(A26O1Conv), nameof(A26O1Conv.FromTarget))]
                public string Age { get; set; } = "";
                public string Name { get; set; } = "";
            }
        }
        """;

    private const string FluentSourceAnchorFail = """
        using NCMapper;
        using NCMapper.Attributes;
        namespace EqPairs.A26O1
        {
            public static class A26O1Conv
            {
                public static string FromSource(string value) => "SRC:" + value;
                // FromTarget 故意不存在——锚点 [Convert] 解析失败（NCMAP035）
            }

            public class A26O1Source
            {
                [Convert(typeof(A26O1Conv), nameof(A26O1Conv.FromSource))]
                public string Age { get; set; } = "";
                public string Name { get; set; } = "";
            }

            public class A26O1TargetDto
            {
                [Convert(typeof(A26O1Conv), nameof(A26O1Conv.FromTarget))]
                public string Age { get; set; } = "";
                public string Name { get; set; } = "";
            }

            [MapperConfig]
            public class A26O1Mapper
            {
                public static void Configure(FluentMappingConfig cfg)
                    => cfg.For<A26O1Source, A26O1TargetDto>();
            }
        }
        """;

    [Fact]
    [EqPair("A-26")]
    [Trait("EqPair", "A-26")]
    public void A26_ConvertSourceSide_DualAnnotation_AnchorWins_AttributeMatchesFluent()
    {
        AssertEquivalent(AttrSourceDual, FluentSourceDual, "A-26-dual", "Map_A26DSource_To_A26DTargetDto");

        // 内容断言（优先级锁）：双标注并存 → 锚点（目标侧）转换器被消费，源侧不被消费。
        // 等价断言在双通道共用内核后无法检出双侧同步翻转，此断言承载优先级维。
        var body = GenerateMethodBody(AttrSourceDual, "Map_A26DSource_To_A26DTargetDto");
        Assert.Contains("FromTarget", body);
        Assert.DoesNotContain("FromSource", body);
    }

    [Fact]
    [EqPair("A-26")]
    [Trait("EqPair", "A-26")]
    public void A26_ConvertSourceSide_AnchorResolveFailure_NoSourceFallback_AttributeMatchesFluent()
    {
        AssertEquivalent(AttrSourceAnchorFail, FluentSourceAnchorFail, "A-26-o1", "Map_A26O1Source_To_A26O1TargetDto");

        // 内容断言（O1 窄口径锁）：锚点带 [Convert]（解析失败）→ 不回退源侧，
        // 生成体不含源侧转换器 FromSource（普通赋值）。
        var body = GenerateMethodBody(AttrSourceAnchorFail, "Map_A26O1Source_To_A26O1TargetDto");
        Assert.DoesNotContain("FromSource", body);
    }

    /// <summary>生成指定方法体（内容断言用；与 EquivalenceFixtureBase.GetMethodBody 同口径，
    /// 基类私有不可复用——fixture 本地薄壳）。</summary>
    private static string GenerateMethodBody(string source, string methodName)
    {
        var result = NCMapper.SourceGen.Tests.Helpers.TestHelper.GenerateMapper(source);
        Assert.True(result.Methods.TryGetValue(methodName, out var methods) && methods.Count > 0,
            $"Generated method '{methodName}' not found");
        return methods[0].Body;
    }
}
