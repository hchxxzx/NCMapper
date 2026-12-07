using Microsoft.CodeAnalysis;
using NCMapper.SourceGen.Tests.Helpers;
using Xunit;

namespace NCMapper.SourceGen.Tests;

/// <summary>
/// REQ-20261207-07（W-1）——「init-only 全跳过」发射形态测试（AC-1）。
/// <para>缺陷态：目标 DTO 的 init-only 成员全部被跳过（四种跳过原因各一形态）时，
/// 无参构造形态发射点（CodeGenerator.Mapping.cs GenerateConstructorMapping 无参分支）
/// 经 BuildInitializerSuffix 空成员返回空串，产出 <c>var dst = new T;</c> → 编译 CS1526。</para>
/// <para>修复态：无参形态发射点统一为「无条件 <c>new T()</c> + 初始化器非空才追加 <c>{ ... }</c>」——
/// 生成代码断言含 <c>new &lt;Dst&gt;()</c>、不含 <c>new &lt;Dst&gt;;</c>，且生成码编译零错误。</para>
/// <para>禁止补占位成员（用户裁决①）：本组用例目标类均无 required 成员，
/// 初始化器成员为空是合法终态——空成员后缀 <c>()</c> 承载，不得以占位成员填充。</para>
/// <para>注：[MapIgnore] 用 Direction.ToDto 形态——裸 [MapIgnore]（Both）在提取期即被
/// MappingExtractor 双向 continue（不入 PropertyMappings → 落分支③，不命中本缺陷发射点）；
/// ToDto 方向属性保留入快照、代码生成期按方向跳过，才命中 BuildInitOnlyInitializerMembers 的
/// 方向跳过点。</para>
/// </summary>
public class InitOnlyAllSkippedEmissionTests
{
    /// <summary>
    /// 跳过原因①：[MapIgnore(Direction.ToDto)]——init-only 全跳过 → 无参形态 <c>new Dto()</c>。
    /// </summary>
    [Fact]
    public void MapIgnore_EmitsParameterlessCtor()
    {
        var source = """
            using NCMapper.Attributes;
            public class IasMiSrc { public string Secret { get; set; } = ""; }
            [MapFrom(typeof(IasMiSrc))]
            public class IasMiDto
            {
                [MapIgnore(Direction.ToDto)]
                public string Secret { get; init; } = "";
            }
            """;

        var result = TestHelper.GenerateMapper(source);

        // 修复形态：无条件 new T()（空成员后缀 = ()）
        result.Should().HaveMethodBodyContaining("Map_IasMiSrc_To_IasMiDto", "var dst = new IasMiDto();");
        Assert.Contains("new IasMiDto()", result.GeneratedCode);
        // 旧形态（new T + 空后缀 → CS1526）不得再现
        Assert.DoesNotContain("new IasMiDto;", result.GeneratedCode);
        // 生成码编译零错误（缺陷态 CS1526）
        AssertNoEmitErrors(source);
    }

    /// <summary>
    /// 跳过原因②：类型完全不相容（int 源 → Guid init-only 目标，自动匹配无显式映射）→ 无参形态。
    /// </summary>
    [Fact]
    public void TypeIncompatible_EmitsParameterlessCtor()
    {
        var source = """
            public class IasTiSrc { public int Id { get; set; } }
            [NCMapper.Attributes.MapFrom(typeof(IasTiSrc))]
            public class IasTiDto
            {
                public System.Guid Id { get; init; }
            }
            """;

        var result = TestHelper.GenerateMapper(source);

        result.Should().HaveMethodBodyContaining("Map_IasTiSrc_To_IasTiDto", "var dst = new IasTiDto();");
        Assert.Contains("new IasTiDto()", result.GeneratedCode);
        Assert.DoesNotContain("new IasTiDto;", result.GeneratedCode);
        AssertNoEmitErrors(source);
    }

    /// <summary>
    /// 跳过原因③：NotExpressible——[Convert]（int 源 → string init-only 目标，
    /// Plan 无表达式化分支）→ 保持默认值 + NCMAP027 Info → 无参形态。
    /// <para>须用无隐式转换的类型对触发 NotExpressible（string→string + ConvertUsing 会走
    /// SameTypeDirect，与 IncompatibleMemberSkipTests B4-03 同口径）。</para>
    /// </summary>
    [Fact]
    public void NotExpressible_EmitsParameterlessCtor()
    {
        var source = """
            using NCMapper.Attributes;
            public class IasNeSrc { public int Token { get; set; } }
            public static class IasNeConv { public static string Conv(int v) => v.ToString(); }
            [MapFrom(typeof(IasNeSrc))]
            public class IasNeDto
            {
                [Convert(typeof(IasNeConv), nameof(IasNeConv.Conv))]
                public string Token { get; init; } = "";
            }
            """;

        var result = TestHelper.GenerateMapper(source);

        result.Should().HaveMethodBodyContaining("Map_IasNeSrc_To_IasNeDto", "var dst = new IasNeDto();");
        Assert.Contains("new IasNeDto()", result.GeneratedCode);
        Assert.DoesNotContain("new IasNeDto;", result.GeneratedCode);
        AssertNoEmitErrors(source);
    }

    /// <summary>
    /// 跳过原因④：非 public 源属性（private 源同名属性 → init-only 目标，可访问性守卫跳过）→ 无参形态。
    /// </summary>
    [Fact]
    public void NonPublicSource_EmitsParameterlessCtor()
    {
        var source = """
            using NCMapper.Attributes;
            public class IasNpSrc { private string Name { get; set; } = ""; }
            [MapFrom(typeof(IasNpSrc))]
            public class IasNpDto
            {
                public string Name { get; init; } = "";
            }
            """;

        var result = TestHelper.GenerateMapper(source);

        result.Should().HaveMethodBodyContaining("Map_IasNpSrc_To_IasNpDto", "var dst = new IasNpDto();");
        Assert.Contains("new IasNpDto()", result.GeneratedCode);
        Assert.DoesNotContain("new IasNpDto;", result.GeneratedCode);
        AssertNoEmitErrors(source);
    }

    /// <summary>
    /// 生成码编译零错误断言（含生成代码的 output 诊断——缺陷态 CS1526 红绿对照）。
    /// </summary>
    private static void AssertNoEmitErrors(string source)
    {
        var compilation = TestHelper.BuildCompilation(source);
        var driver = Microsoft.CodeAnalysis.CSharp.CSharpGeneratorDriver.Create(new NCMapperSourceGenerator().AsSourceGenerator());
        driver.RunGeneratorsAndUpdateCompilation(compilation, out var output, out _);
        var errors = output.GetDiagnostics()
            .Where(d => d.Severity == DiagnosticSeverity.Error)
            .Select(d => $"{d.Id}: {d.GetMessage()}")
            .ToList();
        Assert.True(errors.Count == 0,
            "生成代码应编译零错误，实际错误: " + string.Join(" | ", errors));
    }
}
