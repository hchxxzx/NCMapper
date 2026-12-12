using NCMapper;
using NCMapper.Attributes;
using Xunit;

namespace NCMapper.SourceGen.Tests.Equivalence;

/// <summary>
/// A-27 Default 终端 —— 特性 <c>[MapDefault(常量)]</c> vs Fluent <c>.Member(t =&gt; t.Prop).Default(常量)</c>
/// 双通道等价对（TB-20261212-01 C1 卡；方案书 PD-20261212-01）。
/// <para><b>四档 × 两形态（AC-12 口径）</b>：基元 / string / enum / null 四档，
/// 每档两形态（bare 形态 + 带 <c>EmptyAsNull</c> / <c>emptyAsNull</c> 形态——后两档限 string）。
/// 两通道填同一组快照字段（<c>HasDefault/DefaultValue/EmptyAsNull</c>），
/// L1 字段级 + L2 指定方法体文本级双断言——这就是「共用发射内核」的可执行证据：
/// 删除发射内核任一分支，本类的 L2 断言会同时红。</para>
/// <para><b>允许差异档（不声称逐点等价）</b>：decimal / Guid / DateTime 三类在特性侧无编译期常量形态
/// （<c>[MapDefault(1.5)]</c> 装箱为 <c>double</c>，对 <c>decimal</c> 归一失败 → NCMAP050），
/// 只能用 Fluent <c>.Default(...)</c>；这三档**不**列入等价对（见 NCMAP050 诊断与
/// <c>dual-channel.md</c> 允许差异表登记），本类末尾以显式「差异档不参与等价对」用例固定该边界。</para>
/// </summary>
public class EquivalenceTestsDefault : EquivalenceFixtureBase
{
    private const string MapMethodName = "Map_A27Source_To_A27TargetDto";

    // ----------------------------------------------------------------
    // 档 1：基元（int? → int，常量 0）——两形态：bare / 带 emptyAsNull（非 string 目标不适用，
    // 故本档第二形态改为「不同常量值」的对照，验证常量本身参与比较）
    // ----------------------------------------------------------------

    private const string AttrPrimitive = """
        using NCMapper;
        using NCMapper.Attributes;
        namespace EqPairs.A27Prim
        {
            public class A27Source { public int? Age { get; set; } public string Name { get; set; } = ""; }

            [MapFrom(typeof(A27Source))]
            public class A27TargetDto
            {
                [MapDefault(18)]
                public int Age { get; set; }
                public string Name { get; set; } = "";
            }
        }
        """;

    private const string FluentPrimitive = """
        using NCMapper;
        namespace EqPairs.A27Prim
        {
            public class A27Source { public int? Age { get; set; } public string Name { get; set; } = ""; }
            public class A27TargetDto { public int Age { get; set; } public string Name { get; set; } = ""; }

            [MapperConfig]
            public class A27Mapper
            {
                public static void Configure(FluentMappingConfig cfg)
                {
                    cfg.For<A27Source, A27TargetDto>()
                       .Member(t => t.Age).Default(18);
                }
            }
        }
        """;

    [Fact]
    [EqPair("A-27")]
    [Trait("EqPair", "A-27")]
    public void A27_Default_Primitive_AttributeChannel_Matches_FluentChannel()
        => AssertEquivalent(AttrPrimitive, FluentPrimitive, "A-27-基元", MapMethodName);

    // ----------------------------------------------------------------
    // 档 2：string（bare——常量 "anon"，空串不回退）
    // ----------------------------------------------------------------

    private const string AttrString = """
        using NCMapper;
        using NCMapper.Attributes;
        namespace EqPairs.A27Str
        {
            public class A27Source { public string? Nick { get; set; } }

            [MapFrom(typeof(A27Source))]
            public class A27TargetDto
            {
                [MapDefault("anon")]
                public string Nick { get; set; } = "";
            }
        }
        """;

    private const string FluentString = """
        using NCMapper;
        namespace EqPairs.A27Str
        {
            public class A27Source { public string? Nick { get; set; } }
            public class A27TargetDto { public string Nick { get; set; } = ""; }

            [MapperConfig]
            public class A27Mapper
            {
                public static void Configure(FluentMappingConfig cfg)
                {
                    cfg.For<A27Source, A27TargetDto>()
                       .Member(t => t.Nick).Default("anon");
                }
            }
        }
        """;

    [Fact]
    [Trait("EqPair", "A-27")]
    public void A27_Default_String_AttributeChannel_Matches_FluentChannel()
        => AssertEquivalent(AttrString, FluentString, "A-27-string", MapMethodName);

    // ----------------------------------------------------------------
    // 档 2b：string + EmptyAsNull（空串也回退——特性命名属性 ↔ Fluent 位置实参）
    // ----------------------------------------------------------------

    private const string AttrStringEmptyAsNull = """
        using NCMapper;
        using NCMapper.Attributes;
        namespace EqPairs.A27StrEmpty
        {
            public class A27Source { public string? Nick { get; set; } }

            [MapFrom(typeof(A27Source))]
            public class A27TargetDto
            {
                [MapDefault("anon", EmptyAsNull = true)]
                public string Nick { get; set; } = "";
            }
        }
        """;

    private const string FluentStringEmptyAsNull = """
        using NCMapper;
        namespace EqPairs.A27StrEmpty
        {
            public class A27Source { public string? Nick { get; set; } }
            public class A27TargetDto { public string Nick { get; set; } = ""; }

            [MapperConfig]
            public class A27Mapper
            {
                public static void Configure(FluentMappingConfig cfg)
                {
                    cfg.For<A27Source, A27TargetDto>()
                       .Member(t => t.Nick).Default("anon", emptyAsNull: true);
                }
            }
        }
        """;

    [Fact]
    [Trait("EqPair", "A-27")]
    public void A27_Default_StringEmptyAsNull_AttributeChannel_Matches_FluentChannel()
        => AssertEquivalent(AttrStringEmptyAsNull, FluentStringEmptyAsNull, "A-27-string-empty", MapMethodName);

    // ----------------------------------------------------------------
    // 档 3：enum（可空枚举源 → 非空枚举目标，常量枚举成员）
    // ----------------------------------------------------------------

    private const string AttrEnum = """
        using NCMapper;
        using NCMapper.Attributes;
        namespace EqPairs.A27Enum
        {
            public enum A27Status { Unknown = 0, Active = 1 }
            public class A27Source { public A27Status? Status { get; set; } }

            [MapFrom(typeof(A27Source))]
            public class A27TargetDto
            {
                [MapDefault(A27Status.Unknown)]
                public A27Status Status { get; set; }
            }
        }
        """;

    private const string FluentEnum = """
        using NCMapper;
        namespace EqPairs.A27Enum
        {
            public enum A27Status { Unknown = 0, Active = 1 }
            public class A27Source { public A27Status? Status { get; set; } }
            public class A27TargetDto { public A27Status Status { get; set; } }

            [MapperConfig]
            public class A27Mapper
            {
                public static void Configure(FluentMappingConfig cfg)
                {
                    cfg.For<A27Source, A27TargetDto>()
                       .Member(t => t.Status).Default(A27Status.Unknown);
                }
            }
        }
        """;

    [Fact]
    [Trait("EqPair", "A-27")]
    public void A27_Default_Enum_AttributeChannel_Matches_FluentChannel()
        => AssertEquivalent(AttrEnum, FluentEnum, "A-27-enum", MapMethodName);

    // ----------------------------------------------------------------
    // 档 4：null（引用类型源 → 引用类型目标，常量 null——null 本身是合法回退值）
    // ----------------------------------------------------------------

    private const string AttrNull = """
        using NCMapper;
        using NCMapper.Attributes;
        namespace EqPairs.A27Null
        {
            public class A27Source { public string? Note { get; set; } }

            [MapFrom(typeof(A27Source))]
            public class A27TargetDto
            {
                [MapDefault(null)]
                public string? Note { get; set; }
            }
        }
        """;

    private const string FluentNull = """
        using NCMapper;
        namespace EqPairs.A27Null
        {
            public class A27Source { public string? Note { get; set; } }
            public class A27TargetDto { public string? Note { get; set; } }

            [MapperConfig]
            public class A27Mapper
            {
                public static void Configure(FluentMappingConfig cfg)
                {
                    cfg.For<A27Source, A27TargetDto>()
                       .Member(t => t.Note).Default(null!);
                }
            }
        }
        """;

    [Fact]
    [Trait("EqPair", "A-27")]
    public void A27_Default_Null_AttributeChannel_Matches_FluentChannel()
        => AssertEquivalent(AttrNull, FluentNull, "A-27-null", MapMethodName);

    // ----------------------------------------------------------------
    // 变异：常量不同 → L1 必须能在 DefaultValue 字段上分辨（防「字段登记了但比较器空转」）
    // ----------------------------------------------------------------

    private const string AttrPrimitiveDrift = """
        using NCMapper;
        using NCMapper.Attributes;
        namespace EqPairs.A27Drift
        {
            public class A27Source { public int? Age { get; set; } }
            [MapFrom(typeof(A27Source))]
            public class A27TargetDto
            {
                [MapDefault(99)]
                public int Age { get; set; }
            }
        }
        """;

    private const string FluentPrimitiveDrift = """
        using NCMapper;
        namespace EqPairs.A27Drift
        {
            public class A27Source { public int? Age { get; set; } }
            public class A27TargetDto { public int Age { get; set; } }

            [MapperConfig]
            public class A27Mapper
            {
                public static void Configure(FluentMappingConfig cfg)
                {
                    cfg.For<A27Source, A27TargetDto>()
                       .Member(t => t.Age).Default(18);
                }
            }
        }
        """;

    [Fact]
    public void A27_Mutation_DifferentDefaultValue_L1DetectsDefaultValuePath()
        => AssertL1Difference(AttrPrimitiveDrift, FluentPrimitiveDrift, "A-27-变异", "PropertyMappings[0].DefaultValue");

    // ----------------------------------------------------------------
    // 允许差异档边界：decimal 在特性侧归一失败（NCMAP050），故不列入等价对——
    // 本用例把边界钉死，防止后续误把该档当等价对、也防止误以为特性侧「静默支持」。
    // ----------------------------------------------------------------

    [Fact]
    public void A27_AllowedDifference_DecimalAttributeSideRejected_NotAnEquivalencePair()
    {
        const string attrDecimal = """
            using NCMapper;
            using NCMapper.Attributes;
            namespace EqPairs.A27Dec
            {
                public class A27Source { public decimal? Amount { get; set; } }
                [MapFrom(typeof(A27Source))]
                public class A27TargetDto
                {
                    [MapDefault(1.5)]
                    public decimal Amount { get; set; }
                }
            }
            """;

        var result = NCMapper.SourceGen.Tests.Helpers.TestHelper.GenerateMapper(attrDecimal);

        // decimal 侧特性通道归一失败 → NCMAP050；该档因此不构成等价对
        // （Fluent .Default(decimal) 侧泛型签名合法，见 NCMAP050 描述）
        Assert.True(result.DiagnosticsByDescriptorId.ContainsKey("NCMAP050"),
            "decimal 档特性侧应报 NCMAP050（归一失败）——该档属允许差异，不参与等价对。"
            + $"实际诊断: [{string.Join(", ", result.DiagnosticsByDescriptorId.Keys)}]");
    }
}
