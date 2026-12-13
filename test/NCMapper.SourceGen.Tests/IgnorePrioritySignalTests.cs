using System.Linq;
using Microsoft.CodeAnalysis;
using NCMapper.SourceGen.Tests.Helpers;
using Xunit;

namespace NCMapper.SourceGen.Tests;

/// <summary>
/// 值类声明与 [MapIgnore] 同标的死声明信号锁定（U-1 MapWhen 族 / U-2 Convert 族，NCMAP057 Info）。
/// <para>判据口径：Ignore 使属性不入候选集或不赋值，附着其上的值类声明永不执行——
/// 死声明必须有信号（Info），且方向性命中才报、不命中与无 Ignore 形态不误报。</para>
/// <para>两落点分工：Both 形态走采集侧（属性不建 pm，生成侧到达不了）；方向性形态走生成侧
/// 赋值流跳过点（与 <c>ShouldSkipForDirectionPair</c> 同源）。</para>
/// </summary>
public class IgnorePrioritySignalTests
{
    private const string Ncmap057 = "NCMAP057";

    /// <summary>
    /// 断言 NCMAP057 的条数与严重级（Info）。
    /// </summary>
    /// <param name="result">生成结果</param>
    /// <param name="expected">期望条数</param>
    private static void AssertNcmap057Count(MapperGenerationResult result, int expected)
    {
        var actual = result.DiagnosticsByDescriptorId.TryGetValue(Ncmap057, out var list) ? list.Count : 0;
        Assert.True(actual == expected,
            $"NCMAP057 期望 {expected} 条，实际 {actual} 条。全部诊断: [{string.Join(", ", result.Diagnostics.Select(d => d.Id).Distinct())}]");
        if (expected > 0)
        {
            Assert.All(result.DiagnosticsByDescriptorId[Ncmap057],
                d => Assert.Equal(DiagnosticSeverity.Info, d.Severity));
        }
    }

    // ================================================================
    // U-2：值类声明 × [MapIgnore]（Both 形态 → 采集侧发射）
    // ================================================================

    /// <summary>
    /// `[MapIgnore]` + `[Convert]` 同标 → 报 NCMAP057，且 Convert 不生效（属性不被赋值）。
    /// </summary>
    [Fact]
    public void mapignore_convert_together_reports_ncmap057()
    {
        const string source = """
            using NCMapper;
            using NCMapper.Attributes;
            public static class IpS1Conv
            {
                public static string Run(string v) => v + "!";
            }
            public class IpS1Entity
            {
                public int Id { get; set; }
                public string Name { get; set; } = "";
            }
            [MapFrom(typeof(IpS1Entity))]
            public class IpS1Dto
            {
                public int Id { get; set; }
                [MapIgnore]
                [Convert(typeof(IpS1Conv), nameof(IpS1Conv.Run))]
                public string Name { get; set; } = "";
            }
            """;

        var result = TestHelper.GenerateMapper(source);

        AssertNcmap057Count(result, 1);
        var body = result.Methods["Map_IpS1Entity_To_IpS1Dto"][0].Body;
        // Convert 不生效：属性完全不被赋值（Ignore 使属性不入候选集）
        Assert.DoesNotContain("dst.Name", body);
    }

    /// <summary>
    /// `[MapIgnore]` + `[Mask]` 同标 → 报 NCMAP057。
    /// </summary>
    [Fact]
    public void mapignore_mask_together_reports_ncmap057()
    {
        const string source = """
            using NCMapper;
            using NCMapper.Attributes;
            public class IpS2Mask { }
            public class IpS2Entity
            {
                public int Id { get; set; }
                public string Phone { get; set; } = "";
            }
            [MapFrom(typeof(IpS2Entity))]
            public class IpS2Dto
            {
                public int Id { get; set; }
                [MapIgnore]
                [Mask(typeof(IpS2Mask))]
                public string Phone { get; set; } = "";
            }
            """;

        var result = TestHelper.GenerateMapper(source);

        AssertNcmap057Count(result, 1);
        var body = result.Methods["Map_IpS2Entity_To_IpS2Dto"][0].Body;
        Assert.DoesNotContain("dst.Phone", body);
    }

    /// <summary>
    /// `[MapIgnore]` + `[MapFormat]` 同标 → 报 NCMAP057。
    /// </summary>
    [Fact]
    public void mapignore_format_together_reports_ncmap057()
    {
        const string source = """
            using NCMapper;
            using NCMapper.Attributes;
            public class IpS3Entity
            {
                public int Id { get; set; }
                public decimal Amount { get; set; }
            }
            [MapFrom(typeof(IpS3Entity))]
            public class IpS3Dto
            {
                public int Id { get; set; }
                [MapIgnore]
                [MapFormat("N2")]
                public decimal Amount { get; set; }
            }
            """;

        var result = TestHelper.GenerateMapper(source);

        AssertNcmap057Count(result, 1);
        var body = result.Methods["Map_IpS3Entity_To_IpS3Dto"][0].Body;
        Assert.DoesNotContain("dst.Amount", body);
    }

    /// <summary>
    /// `[MapIgnore]` + `[ConvertBack]`（无 OverrideIgnore）→ 报 NCMAP057，且 ConvertBack 不生效（反向不被写入）。
    /// <para>本形态不触发 NCMAP022（该码需 OverrideIgnore=true），故判据唯一、无二选一。</para>
    /// <para>双向忽略下属性两个方向都不映射，[ConvertBack] 在反向也死——采集侧统一发射。</para>
    /// </summary>
    [Fact]
    public void mapignore_convertback_together_reports_ncmap057()
    {
        const string source = """
            using NCMapper;
            using NCMapper.Attributes;
            public static class IpS4Back
            {
                public static string Run(string v) => v + "?";
            }
            public class IpS4Entity
            {
                public int Id { get; set; }
                public string Name { get; set; } = "";
            }
            [MapFrom(typeof(IpS4Entity))]
            public class IpS4Dto
            {
                public int Id { get; set; }
                [MapIgnore]
                [ConvertBack(typeof(IpS4Back), nameof(IpS4Back.Run))]
                public string Name { get; set; } = "";
            }
            """;

        var result = TestHelper.GenerateMapper(source);

        AssertNcmap057Count(result, 1);
        // 不重复报 NCMAP022（无 OverrideIgnore）
        Assert.False(result.DiagnosticsByDescriptorId.ContainsKey("NCMAP022"));
        // 反向不被写入：反向方法体内不含对被忽略属性的赋值
        var reverse = result.Methods["Map_IpS4Dto_To_IpS4Entity"][0].Body;
        Assert.DoesNotContain("dst.Name", reverse);
    }

    /// <summary>
    /// 方向性 `[MapIgnore(ToEntity)]` + `[ConvertBack]` → 反向命中报 NCMAP057
    /// （acceptance 4 的方向性补充面：由 <c>ReversePlanner</c> 反向腿发射）。
    /// </summary>
    [Fact]
    public void directional_ignore_convertback_hit_reports_ncmap057()
    {
        const string source = """
            using NCMapper;
            using NCMapper.Attributes;
            public static class IpS4bBack
            {
                public static string Run(string v) => v + "?";
            }
            public class IpS4bEntity
            {
                public int Id { get; set; }
                public string Name { get; set; } = "";
            }
            [MapFrom(typeof(IpS4bEntity))]
            public class IpS4bDto
            {
                public int Id { get; set; }
                [MapIgnore(Direction.ToEntity)]
                [ConvertBack(typeof(IpS4bBack), nameof(IpS4bBack.Run))]
                public string Name { get; set; } = "";
            }
            """;

        var result = TestHelper.GenerateMapper(source);

        // 反向命中 → 报（恰好 1 条：正向不报、反向报）
        AssertNcmap057Count(result, 1);
        // 反向不被写入
        var reverse = result.Methods["Map_IpS4bDto_To_IpS4bEntity"][0].Body;
        Assert.DoesNotContain("dst.Name", reverse);
    }

    // ================================================================
    // U-1：MapWhen 守卫 × [MapIgnore]
    // ================================================================

    /// <summary>
    /// `[MapIgnore(Both)]` + `[MapWhen]` 同标 → 报 NCMAP057（守卫声明被否决）。
    /// </summary>
    [Fact]
    public void mapignore_both_mapwhen_together_reports_ncmap057()
    {
        const string source = """
            using NCMapper;
            using NCMapper.Attributes;
            public class IpS5Entity
            {
                public int Id { get; set; }
                public string Name { get; set; } = "";
            }
            [MapFrom(typeof(IpS5Entity))]
            public class IpS5Dto
            {
                public int Id { get; set; }
                [MapIgnore]
                [MapWhen(nameof(ShouldMap))]
                public string Name { get; set; } = "";
                public static bool ShouldMap(string v) => !string.IsNullOrEmpty(v);
            }
            """;

        var result = TestHelper.GenerateMapper(source);

        AssertNcmap057Count(result, 1);
        var body = result.Methods["Map_IpS5Entity_To_IpS5Dto"][0].Body;
        Assert.DoesNotContain("dst.Name", body);
    }

    /// <summary>
    /// 方向性 `[MapIgnore(ToDto)]` + `[MapWhen]`，ToDto 方向命中（守卫声明在当前方向失效）→ 报 NCMAP057。
    /// <para>方向判据来源：正向 = 目标 <c>[MapFrom]</c>（<c>IsToDtoMapping</c>）。</para>
    /// </summary>
    [Fact]
    public void directional_ignore_mapwhen_hit_reports_ncmap057()
    {
        const string source = """
            using NCMapper;
            using NCMapper.Attributes;
            public class IpS6Entity
            {
                public int Id { get; set; }
                public string Name { get; set; } = "";
            }
            [MapFrom(typeof(IpS6Entity))]
            public class IpS6Dto
            {
                public int Id { get; set; }
                [MapIgnore(Direction.ToDto)]
                [MapWhen(nameof(ShouldMap))]
                public string Name { get; set; } = "";
                public static bool ShouldMap(string v) => !string.IsNullOrEmpty(v);
            }
            """;

        var result = TestHelper.GenerateMapper(source);

        // 正向命中即报（至少 1 条；反向方向不命中不报）
        AssertNcmap057Count(result, 1);
        var body = result.Methods["Map_IpS6Entity_To_IpS6Dto"][0].Body;
        Assert.DoesNotContain("dst.Name", body);
    }

    /// <summary>
    /// 方向性 `[MapIgnore(ToEntity)]` + `[MapWhen]`，正向不命中（守卫声明在正向生效）→ 不报 NCMAP057。
    /// <para>必须为 ToEntity：ToDto 在正向必然命中，会报 057，「不报」断言必红。</para>
    /// </summary>
    [Fact]
    public void directional_ignore_toentity_mapwhen_no_report()
    {
        const string source = """
            using NCMapper;
            using NCMapper.Attributes;
            public class IpS7Entity
            {
                public int Id { get; set; }
                public string Name { get; set; } = "";
            }
            [MapFrom(typeof(IpS7Entity))]
            public class IpS7Dto
            {
                public int Id { get; set; }
                [MapIgnore(Direction.ToEntity)]
                [MapWhen(nameof(ShouldMap))]
                public string Name { get; set; } = "";
                public static bool ShouldMap(string v) => !string.IsNullOrEmpty(v);
            }
            """;

        var result = TestHelper.GenerateMapper(source);

        AssertNcmap057Count(result, 0);
        // 正向生效：守卫正常发射（属性被赋值）
        var body = result.Methods["Map_IpS7Entity_To_IpS7Dto"][0].Body;
        Assert.Contains("dst.Name", body);
    }

    // ================================================================
    // 负向：防误报与边界
    // ================================================================

    /// <summary>
    /// 无 `[MapIgnore]` 同标 → 不报 NCMAP057（防误报）。
    /// </summary>
    [Fact]
    public void no_ignore_no_report()
    {
        const string source = """
            using NCMapper;
            using NCMapper.Attributes;
            public static class IpS8Conv
            {
                public static string Run(string v) => v + "!";
            }
            public class IpS8Entity
            {
                public int Id { get; set; }
                public string Name { get; set; } = "";
            }
            [MapFrom(typeof(IpS8Entity))]
            public class IpS8Dto
            {
                public int Id { get; set; }
                [Convert(typeof(IpS8Conv), nameof(IpS8Conv.Run))]
                public string Name { get; set; } = "";
            }
            """;

        var result = TestHelper.GenerateMapper(source);

        AssertNcmap057Count(result, 0);
        // 声明正常生效
        var body = result.Methods["Map_IpS8Entity_To_IpS8Dto"][0].Body;
        Assert.Contains("dst.Name", body);
    }

    /// <summary>
    /// OverrideIgnore 同标形态 → NCMAP022 照常报、不重复报 NCMAP057（边界）。
    /// </summary>
    [Fact]
    public void override_ignore_form_not_double_reported()
    {
        const string source = """
            using NCMapper;
            using NCMapper.Attributes;
            public static class IpS9Conv
            {
                public static string Run(string v) => v + "!";
            }
            public class IpS9Entity
            {
                public int Id { get; set; }
                public string Name { get; set; } = "";
            }
            [MapFrom(typeof(IpS9Entity))]
            public class IpS9Dto
            {
                public int Id { get; set; }
                [MapIgnore]
                [Convert(typeof(IpS9Conv), nameof(IpS9Conv.Run), OverrideIgnore = true)]
                public string Name { get; set; } = "";
            }
            """;

        var result = TestHelper.GenerateMapper(source);

        // NCMAP022 照常报
        Assert.True(result.DiagnosticsByDescriptorId.ContainsKey("NCMAP022"),
            "OverrideIgnore 同标应报 NCMAP022");
        // 不重复报 NCMAP057
        AssertNcmap057Count(result, 0);
    }

    // ================================================================
    // 方向性 × OverrideIgnore（生成侧 / 反向腿两发射点的排除门）
    // ================================================================

    /// <summary>
    /// 正向 `[MapIgnore(Direction.ToDto)]` + `[Convert(OverrideIgnore=true)]` →
    /// 只报 NCMAP022，不报 NCMAP057（矛盾配置由 NCMAP022 独占可见性）。
    /// <para>与 <see cref="override_ignore_form_not_double_reported"/> 的区别：那条锁双向形态
    /// （采集侧发射点），本条锁方向性形态（生成侧发射点）——两发射点的排除门各自独立，
    /// 前者有门不代表后者有门。</para>
    /// </summary>
    [Fact]
    public void directional_override_ignore_forward_not_double_reported()
    {
        const string source = """
            using NCMapper;
            using NCMapper.Attributes;
            public static class IpS10Conv
            {
                public static string Run(string v) => v + "!";
            }
            public class IpS10Entity
            {
                public int Id { get; set; }
                public string Name { get; set; } = "";
            }
            [MapFrom(typeof(IpS10Entity))]
            public class IpS10Dto
            {
                public int Id { get; set; }
                [MapIgnore(Direction.ToDto)]
                [Convert(typeof(IpS10Conv), nameof(IpS10Conv.Run), OverrideIgnore = true)]
                public string Name { get; set; } = "";
            }
            """;

        var result = TestHelper.GenerateMapper(source);

        Assert.True(result.DiagnosticsByDescriptorId.ContainsKey("NCMAP022"),
            "方向性 OverrideIgnore 同标应报 NCMAP022。"
            + $"实际诊断: [{string.Join(", ", result.DiagnosticsByDescriptorId.Keys)}]");
        AssertNcmap057Count(result, 0);
    }

    /// <summary>
    /// 反向腿 `[MapIgnore(Direction.ToEntity)]` + `[ConvertBack(OverrideIgnore=true)]` →
    /// 只报 NCMAP022，不报 NCMAP057。
    /// <para>锁定反向腿发射点（<c>ReversePlanner</c>）的排除门——该点与正向发射点独立，
    /// 只补正向会漏此形态。</para>
    /// </summary>
    [Fact]
    public void directional_override_ignore_reverse_not_double_reported()
    {
        const string source = """
            using NCMapper;
            using NCMapper.Attributes;
            public static class IpS11Conv
            {
                public static string Run(string v) => v + "!";
            }
            public class IpS11Entity
            {
                public int Id { get; set; }
                public string Name { get; set; } = "";
            }
            [MapFrom(typeof(IpS11Entity))]
            public class IpS11Dto
            {
                public int Id { get; set; }
                [MapIgnore(Direction.ToEntity)]
                [ConvertBack(typeof(IpS11Conv), nameof(IpS11Conv.Run), OverrideIgnore = true)]
                public string Name { get; set; } = "";
            }
            """;

        var result = TestHelper.GenerateMapper(source);

        Assert.True(result.DiagnosticsByDescriptorId.ContainsKey("NCMAP022"),
            "方向性 OverrideIgnore 同标应报 NCMAP022。"
            + $"实际诊断: [{string.Join(", ", result.DiagnosticsByDescriptorId.Keys)}]");
        AssertNcmap057Count(result, 0);
    }
}
