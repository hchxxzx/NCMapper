using NCMapper.SourceGen.Tests.Helpers;
using Xunit;

namespace NCMapper.SourceGen.Tests.Equivalence;

/// <summary>
/// Default 终端诊断族（NCMAP050~NCMAP055）的<b>邻界反例</b>锚点集合，兼 NCMAP051 的正例锚点。
/// <para>每条用例锁定「相邻合法形态不得误报该码」：正例由各特性的误配用例承载（生成器直跑），
/// 本类只回答「合法时该码不出现」——两侧合起来才是「既不漏报也不误报」的完整判据。</para>
/// <para>本类方法名被 Check7 台账（<c>DiagnosticCoverageMatrixTests</c>）的反例列直接引用，
/// 改名须同步登记，否则台账反例锚点失效即红。</para>
/// </summary>
public class DefaultDiagnosticBoundaryTests
{
    // ============================================================
    // NCMAP050（特性侧常量归一失败）——反例：常量与目标类型同类，归一成功
    // ============================================================

    /// <summary>
    /// 反例：<c>[MapDefault(18)]</c> 用于 <c>int</c> 目标、源为 <c>int?</c>——
    /// 装箱类型即目标类型，归一成功，不得报 NCMAP050。
    /// </summary>
    [Fact]
    public void boundary_no_ncmap050_when_constant_type_matches_target()
    {
        const string source = """
            using NCMapper;
            using NCMapper.Attributes;
            public class D50OkSrc { public int? Age { get; set; } }
            [MapFrom(typeof(D50OkSrc))]
            public class D50OkTgt
            {
                [MapDefault(18)]
                public int Age { get; set; }
            }
            """;

        var result = TestHelper.GenerateMapper(source);

        Assert.False(result.DiagnosticsByDescriptorId.ContainsKey("NCMAP050"),
            "常量与目标类型同类的合法形态不得报 NCMAP050（归一失败只针对类型不同类）。"
            + $"实际诊断: [{string.Join(", ", result.DiagnosticsByDescriptorId.Keys)}]");
    }

    // ============================================================
    // NCMAP051（[MapIgnore] 否决 [MapDefault]）——正例 + 反例
    // ============================================================

    /// <summary>
    /// 正例：<c>[MapIgnore]</c> 与 <c>[MapDefault]</c> 同标于同一属性 →
    /// Ignore 优先否决，报 NCMAP051 Info（「标注了却不生效」可见化）。
    /// </summary>
    [Fact]
    public void veto_positive_ncmap051_reported_when_mapignore_coexists()
    {
        const string source = """
            using NCMapper;
            using NCMapper.Attributes;
            public class D51Src { public int? Age { get; set; } }
            [MapFrom(typeof(D51Src))]
            public class D51Tgt
            {
                [MapIgnore(Direction.ToEntity)]
                [MapDefault(18)]
                public int Age { get; set; }
            }
            """;

        var result = TestHelper.GenerateMapper(source);

        Assert.True(result.DiagnosticsByDescriptorId.ContainsKey("NCMAP051"),
            "[MapIgnore] 与 [MapDefault] 同标应报 NCMAP051 Info（Ignore 否决 Default）。"
            + $"实际诊断: [{string.Join(", ", result.DiagnosticsByDescriptorId.Keys)}]");
    }

    /// <summary>
    /// 反例：<c>[MapDefault]</c> 单独标注（无 <c>[MapIgnore]</c>）→ Default 正常生效，不得报 NCMAP051。
    /// </summary>
    [Fact]
    public void boundary_no_ncmap051_without_mapignore()
    {
        const string source = """
            using NCMapper;
            using NCMapper.Attributes;
            public class D51OkSrc { public int? Age { get; set; } }
            [MapFrom(typeof(D51OkSrc))]
            public class D51OkTgt
            {
                [MapDefault(18)]
                public int Age { get; set; }
            }
            """;

        var result = TestHelper.GenerateMapper(source);

        Assert.False(result.DiagnosticsByDescriptorId.ContainsKey("NCMAP051"),
            "无 [MapIgnore] 时不得报 NCMAP051（否决提示只针对同标形态）。"
            + $"实际诊断: [{string.Join(", ", result.DiagnosticsByDescriptorId.Keys)}]");
    }

    // ============================================================
    // NCMAP052（源不可达）——反例：源同名成员可达
    // ============================================================

    /// <summary>
    /// 反例：Fluent <c>.Default</c> 绑定的源成员在同名自动匹配下可达 → 回退有判空依据，
    /// 不得报 NCMAP052。
    /// </summary>
    [Fact]
    public void boundary_no_ncmap052_when_source_member_reachable()
    {
        const string source = """
            using NCMapper;
            public class D52OkSrc { public int? Age { get; set; } }
            public class D52OkTgt { public int Age { get; set; } }
            [MapperConfig]
            public class D52OkMapper
            {
                public static void Configure(FluentMappingConfig cfg)
                {
                    cfg.For<D52OkSrc, D52OkTgt>()
                       .Member(t => t.Age).Default(18);
                }
            }
            """;

        var result = TestHelper.GenerateMapper(source);

        Assert.False(result.DiagnosticsByDescriptorId.ContainsKey("NCMAP052"),
            "源成员可达时不得报 NCMAP052（不可达才无判空依据）。"
            + $"实际诊断: [{string.Join(", ", result.DiagnosticsByDescriptorId.Keys)}]");
    }

    // ============================================================
    // NCMAP053（源非可空 → 死配置）——反例：源可空
    // ============================================================

    /// <summary>
    /// 反例：源为 <c>int?</c>（可空）→ null 判定可成立、回退可触发，不得报 NCMAP053。
    /// </summary>
    [Fact]
    public void boundary_no_ncmap053_when_source_nullable()
    {
        const string source = """
            using NCMapper;
            using NCMapper.Attributes;
            public class D53OkSrc { public int? Age { get; set; } }
            [MapFrom(typeof(D53OkSrc))]
            public class D53OkTgt
            {
                [MapDefault(18)]
                public int Age { get; set; }
            }
            """;

        var result = TestHelper.GenerateMapper(source);

        Assert.False(result.DiagnosticsByDescriptorId.ContainsKey("NCMAP053"),
            "源可空时不得报 NCMAP053（死配置只针对非可空值类型源）。"
            + $"实际诊断: [{string.Join(", ", result.DiagnosticsByDescriptorId.Keys)}]");
    }

    // ============================================================
    // NCMAP054（反向不消费 Default）——反例：Default 未生效则无「不消费」可报
    // ============================================================

    /// <summary>
    /// 反例：<c>[MapIgnore]</c> 否决后 Default 未置位 → 反向无「不消费的 Default 声明」，
    /// 不得报 NCMAP054（该形态应报 NCMAP051）。
    /// </summary>
    [Fact]
    public void boundary_no_ncmap054_when_default_not_effective()
    {
        const string source = """
            using NCMapper;
            using NCMapper.Attributes;
            public class D54OkSrc { public int? Age { get; set; } }
            [MapFrom(typeof(D54OkSrc))]
            public class D54OkTgt
            {
                [MapIgnore]
                [MapDefault(18)]
                public int Age { get; set; }
            }
            """;

        var result = TestHelper.GenerateMapper(source);

        Assert.False(result.DiagnosticsByDescriptorId.ContainsKey("NCMAP054"),
            "Default 被 Ignore 否决后不得报 NCMAP054（无生效声明即无反向不消费语义）。"
            + $"实际诊断: [{string.Join(", ", result.DiagnosticsByDescriptorId.Keys)}]");
    }

    // ============================================================
    // NCMAP055（EmptyAsNull 非 string 目标）——反例：string 目标
    // ============================================================

    /// <summary>
    /// 反例：<c>EmptyAsNull=true</c> 用于 <c>string</c> 目标——空串存在于该类型，
    /// 开关有意义，不得报 NCMAP055。
    /// </summary>
    [Fact]
    public void boundary_no_ncmap055_when_target_is_string()
    {
        const string source = """
            using NCMapper;
            using NCMapper.Attributes;
            public class D55OkSrc { public string? Nick { get; set; } }
            [MapFrom(typeof(D55OkSrc))]
            public class D55OkTgt
            {
                [MapDefault("anon", EmptyAsNull = true)]
                public string Nick { get; set; } = "";
            }
            """;

        var result = TestHelper.GenerateMapper(source);

        Assert.False(result.DiagnosticsByDescriptorId.ContainsKey("NCMAP055"),
            "string 目标 + EmptyAsNull 是合法形态，不得报 NCMAP055。"
            + $"实际诊断: [{string.Join(", ", result.DiagnosticsByDescriptorId.Keys)}]");
    }
}
