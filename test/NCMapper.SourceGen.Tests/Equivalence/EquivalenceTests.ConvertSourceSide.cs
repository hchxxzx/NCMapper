using NCMapper;
using Xunit;

namespace NCMapper.SourceGen.Tests.Equivalence;

/// <summary>
/// A-26 ConvertSourceSide — 源侧 [Convert] 兜底双通道等价（原则 1：标注位置不影响结果）。
/// <para>两对场景：①直接匹配 × 源属性 [Convert]（特性侧 X1-1b 源侧消费 ↔ Fluent 侧
/// BuildAutoMatch 直接分支源侧承载）；②自动扁平化 × 路径叶 [Convert]（特性侧
/// ExtractMaskAndConverterForPath 锚点优先 + 叶兜底 ↔ Fluent 侧扁平化分支叶承载）。
/// 两对均断言目标属性无标注、转换器仍被消费（生成体含转换器调用），L1 快照字段级 + L2
/// 指定方法体文本级双承载。</para>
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
}
