// C1 Default 终端——Attribute 通道测试（TB-20261212-01 §3 C1）。
// 加载纪律（经验库 #1255/#1209，任务书硬性要求①）：入口以 [ModuleInitializer] 加载且用
// typeof(X).Assembly 触发程序集加载——裸 typeof 不加载程序集 → 初始化器不跑 →
// 生成的 GeneratedCache 注册行缺席 → 映射静默退化为运行时反射路径（--filter 绿、全量红）。
using System.Runtime.CompilerServices;
using NCMapper;
using NCMapper.Attributes;
using Xunit;

namespace NCMapper.SourceGen.Tests;

// ============================================================
// 模块初始化器（早于 xUnit 任何调度）
// ============================================================
internal static class MapDefaultAttributeAssemblyLoader
{
    /// <summary>
    /// 触发本程序集加载（含生成的 ModuleInitializer 缓存注册行）。
    /// <para>必须 <c>typeof(X).Assembly</c>：裸 <c>typeof(X)</c> 不触发程序集加载。</para>
    /// </summary>
    [ModuleInitializer]
    internal static void Load()
    {
        _ = typeof(MapDefaultAttributeAssemblyLoader).Assembly;
    }
}

/// <summary>
/// <c>[MapDefault]</c> Attribute 通道测试——与 Fluent 通道填同一组快照字段，
/// 走同一条发射内核（<c>GenerateDefaultAssignment</c>／init-only 三元／构造器三元）。
/// <para>覆盖：源 null 落常量、源非 null 取源值、与 <c>[MapIgnore]</c> 的否决关系、
/// <c>OverrideIgnore</c> 不解除否决、源非可空 Info、反向不回填。</para>
/// </summary>
public class MapDefaultAttributeTests
{
    // ============================================================
    // fixture 1：基元（int? → int，常量 18）
    // ============================================================
    public class MdPrimEntity { public int? Age { get; set; } }

    [MapFrom(typeof(MdPrimEntity))]
    public class MdPrimDto
    {
        [MapDefault(18)]
        public int Age { get; set; }
    }

    /// <summary>条1（正常·第一半）：源 null → 落常量（区别于 int 默认 0）。</summary>
    [Fact]
    public void attribute_null_source_falls_back_to_constant()
    {
        var dst = Mapper.Map<MdPrimEntity, MdPrimDto>(new MdPrimEntity { Age = null });

        Assert.Equal(18, dst.Age);
        Assert.NotEqual(0, dst.Age);
    }

    /// <summary>条1（正常·第二半）：源非 null → 取源值（常量不覆盖真实值）。</summary>
    [Fact]
    public void attribute_non_null_source_takes_source_value()
    {
        var dst = Mapper.Map<MdPrimEntity, MdPrimDto>(new MdPrimEntity { Age = 42 });

        Assert.Equal(42, dst.Age);
        Assert.NotEqual(18, dst.Age);
    }

    // ============================================================
    // fixture 2：string + EmptyAsNull（空串亦回退）
    // ============================================================
    public class MdStrEntity { public string? Nick { get; set; } }

    [MapFrom(typeof(MdStrEntity))]
    public class MdStrDto
    {
        [MapDefault("anon", EmptyAsNull = true)]
        public string Nick { get; set; } = "";
    }

    /// <summary>条4（异常·边界）：<c>EmptyAsNull=true</c> 时空串与 null 均回退，非空取源值。</summary>
    [Fact]
    public void attribute_empty_as_null_string_falls_back()
    {
        var fromEmpty = Mapper.Map<MdStrEntity, MdStrDto>(new MdStrEntity { Nick = "" });
        var fromNull = Mapper.Map<MdStrEntity, MdStrDto>(new MdStrEntity { Nick = null });
        var passthrough = Mapper.Map<MdStrEntity, MdStrDto>(new MdStrEntity { Nick = "bob" });

        Assert.Equal("anon", fromEmpty.Nick);
        Assert.Equal("anon", fromNull.Nick);
        Assert.Equal("bob", passthrough.Nick);
    }

    // ============================================================
    // fixture 3：string 默认形态（空串不回退）
    // ============================================================
    public class MdStrBareEntity { public string? Nick { get; set; } }

    [MapFrom(typeof(MdStrBareEntity))]
    public class MdStrBareDto
    {
        [MapDefault("anon")]
        public string Nick { get; set; } = "";
    }

    /// <summary>条3（异常·边界）：未设 <c>EmptyAsNull</c> 时空串不回退（空串是合法值）。</summary>
    [Fact]
    public void attribute_empty_string_not_fallback_by_default()
    {
        var dst = Mapper.Map<MdStrBareEntity, MdStrBareDto>(new MdStrBareEntity { Nick = "" });

        Assert.Equal("", dst.Nick);
        Assert.NotEqual("anon", dst.Nick);
    }

    // ============================================================
    // fixture 4：[MapIgnore] 否决 [MapDefault] → NCMAP051 Info，Default 不生效
    // ============================================================
    public class MdVetoEntity { public int? Age { get; set; } }

    [MapFrom(typeof(MdVetoEntity))]
    public class MdVetoDto
    {
        [MapIgnore]
        [MapDefault(18)]
        public int Age { get; set; }
    }

    /// <summary>
    /// 条9（异常·规则冲突）：<c>[MapIgnore]</c> 否决 <c>[MapDefault]</c>——
    /// 属性完全不赋值（保持初始值），回退常量绝不生效。
    /// <para>该 fixture 触发 NCMAP051 Info（编译期可见），此处断言的是**行为极性**：
    /// Ignore 优先，Default 不生效。若 Default 越过 Ignore 生效，断言红。</para>
    /// </summary>
    [Fact]
    public void mapignore_vetoes_mapdefault_info()
    {
        var dst = Mapper.Map<MdVetoEntity, MdVetoDto>(new MdVetoEntity { Age = null });

        Assert.Equal(0, dst.Age);      // 未赋值 → int 默认
        Assert.NotEqual(18, dst.Age);  // 回退常量不生效
    }

    // ============================================================
    // fixture 5：OverrideIgnore=true 也不解除 [MapIgnore] 的否决
    // ============================================================
    public class MdVetoOvEntity { public int? Age { get; set; } }

    [MapFrom(typeof(MdVetoOvEntity))]
    public class MdVetoOvDto
    {
        [MapIgnore]
        [MapDefault(18, OverrideIgnore = true)]
        public int Age { get; set; }
    }

    /// <summary>
    /// 条9（异常·反向断言）：<c>OverrideIgnore=true</c> **不**解除 <c>[MapIgnore]</c> 否决——
    /// 两通道口径一致（否决权在 Ignore 一侧，Default 无权自解除）。
    /// </summary>
    [Fact]
    public void override_ignore_does_not_lift_mapignore_veto()
    {
        var dst = Mapper.Map<MdVetoOvEntity, MdVetoOvDto>(new MdVetoOvEntity { Age = null });

        Assert.Equal(0, dst.Age);
        Assert.NotEqual(18, dst.Age);
    }

    // ============================================================
    // fixture 6：init-only / 构造器路径同内核
    // ============================================================
    public class MdInitEntity { public string? Nick { get; set; } }

    [MapFrom(typeof(MdInitEntity))]
    public class MdInitDto
    {
        [MapDefault("anon")]
        public string Nick { get; init; } = "";
    }

    /// <summary>条15（正常）：init-only 目标 Attribute 通道同样落回退值（初始化器三元承载）。</summary>
    [Fact]
    public void attribute_init_only_fallback_emitted()
    {
        var fromNull = Mapper.Map<MdInitEntity, MdInitDto>(new MdInitEntity { Nick = null });
        var fromValue = Mapper.Map<MdInitEntity, MdInitDto>(new MdInitEntity { Nick = "bob" });

        Assert.Equal("anon", fromNull.Nick);
        Assert.Equal("bob", fromValue.Nick);
    }

    // ============================================================
    // 误配用例（生成器直跑取证；不编进程序集——会是编译期 Error）
    // ============================================================

    /// <summary>
    /// 条6（异常·误配）：<c>[MapDefault(1.5)]</c> 用于 <c>decimal</c> 目标 → NCMAP050
    /// （常量归一失败——<c>double</c> 不隐式收敛到 <c>decimal</c>，避免精度静默丢失）。
    /// </summary>
    [Fact]
    public void attribute_normalization_failure_reports()
    {
        const string source = """
            using NCMapper;
            using NCMapper.Attributes;
            public class MdNormSrc { public decimal? Amount { get; set; } }
            [MapFrom(typeof(MdNormSrc))]
            public class MdNormTgt
            {
                [MapDefault(1.5)]
                public decimal Amount { get; set; }
            }
            """;

        var result = Tests.Helpers.TestHelper.GenerateMapper(source);

        Assert.True(result.DiagnosticsByDescriptorId.ContainsKey("NCMAP050"),
            "decimal 目标 + double 常量应报 NCMAP050（归一失败）。"
            + $"实际诊断: [{string.Join(", ", result.DiagnosticsByDescriptorId.Keys)}]");
    }

    /// <summary>
    /// 条7（异常·误配）：<c>[MapDefault]</c> 用在无 <c>[MapFrom]</c> 锚的类型上 → NCMAP019
    /// （无锚类属性级标注由既有 NCMAP019 拦截，双引擎语义对齐）。
    /// <para>这是「无锚不可消费」的守卫：Default 不得在无锚类上静默生效。</para>
    /// </summary>
    [Fact]
    public void unanchored_mapdefault_blocked()
    {
        const string source = """
            using NCMapper;
            using NCMapper.Attributes;
            public class MdUnanchoredSrc { public int? Age { get; set; } }
            public class MdUnanchoredTgt
            {
                [MapDefault(18)]
                public int Age { get; set; }
            }
            """;

        var result = Tests.Helpers.TestHelper.GenerateMapper(source);

        Assert.True(result.DiagnosticsByDescriptorId.ContainsKey("NCMAP019"),
            "无 [MapFrom] 锚的 [MapDefault] 应报 NCMAP019。"
            + $"实际诊断: [{string.Join(", ", result.DiagnosticsByDescriptorId.Keys)}]");
    }

    /// <summary>
    /// 条10（异常·误配）：<c>[MapDefault(…, EmptyAsNull=true)]</c> 用于非 string 目标 → NCMAP055
    /// （string 专属开关，与 Fluent 侧同码同判据）。
    /// </summary>
    [Fact]
    public void attribute_empty_as_null_non_string_reports()
    {
        const string source = """
            using NCMapper;
            using NCMapper.Attributes;
            public class MdEanSrc { public int? Age { get; set; } }
            [MapFrom(typeof(MdEanSrc))]
            public class MdEanTgt
            {
                [MapDefault(1, EmptyAsNull = true)]
                public int Age { get; set; }
            }
            """;

        var result = Tests.Helpers.TestHelper.GenerateMapper(source);

        Assert.True(result.DiagnosticsByDescriptorId.ContainsKey("NCMAP055"),
            "非 string 目标 + EmptyAsNull 应报 NCMAP055。"
            + $"实际诊断: [{string.Join(", ", result.DiagnosticsByDescriptorId.Keys)}]");
    }

    /// <summary>
    /// 条11（异常·提示）：源为非可空值类型 → NCMAP053 Info（Default 恒不触发＝死配置），
    /// 但不阻断生成（仍置位以保持双通道字段同值）。
    /// </summary>
    [Fact]
    public void attribute_source_not_nullable_reports()
    {
        const string source = """
            using NCMapper;
            using NCMapper.Attributes;
            public class MdNotNullSrc { public int Age { get; set; } }
            [MapFrom(typeof(MdNotNullSrc))]
            public class MdNotNullTgt
            {
                [MapDefault(18)]
                public int Age { get; set; }
            }
            """;

        var result = Tests.Helpers.TestHelper.GenerateMapper(source);

        Assert.True(result.DiagnosticsByDescriptorId.ContainsKey("NCMAP053"),
            "源为非可空值类型时应报 NCMAP053 Info（Default 死配置）。"
            + $"实际诊断: [{string.Join(", ", result.DiagnosticsByDescriptorId.Keys)}]");
    }

    /// <summary>
    /// 条12（异常·提示）：<c>[MapDefault]</c> 的反向映射不回填常量 → NCMAP054
    /// （有意设计：反向回填默认值会让「显式清空为 null」不可能）。
    /// <para>fixture 用正常方向（DTO 带 <c>[MapFrom]</c> 锚 + <c>[MapDefault]</c>）——
    /// 反向映射由正向 pm 派生，故 NCMAP054 在反向规划期发射。</para>
    /// </summary>
    [Fact]
    public void attribute_default_not_consumed_in_reverse_reports()
    {
        const string source = """
            using NCMapper;
            using NCMapper.Attributes;
            public class MdRevEntity { public int? Age { get; set; } }

            [MapFrom(typeof(MdRevEntity))]
            public class MdRevDto
            {
                [MapDefault(18)]
                public int Age { get; set; }
            }
            """;

        var result = Tests.Helpers.TestHelper.GenerateMapper(source);

        Assert.True(result.DiagnosticsByDescriptorId.ContainsKey("NCMAP054"),
            "反向映射不消费 Default 时应报 NCMAP054（正向专有语义提示）。"
            + $"实际诊断: [{string.Join(", ", result.DiagnosticsByDescriptorId.Keys)}]");
    }
}
