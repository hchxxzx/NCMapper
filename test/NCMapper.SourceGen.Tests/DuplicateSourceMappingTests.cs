// W-8（TB-20261206-01）：CS0128 变量名冲突红测 + NCMAP009 提级 Error 断言——
//   TwoPropsSameSource_NoCS0128：两个 DTO 属性显式映射同一实体集合属性 → 反向方法体
//     生成两个 var _list_XXX 局部变量（原名 = _list_{Target}，反向 Target 同名）→ CS0128
//     重复定义；修复后 tmpVar 加源属性名后缀（pm.Source?.Name ?? "src"），同方法内唯一。
//   ThreePropsSameSource_NoCS0128：三属性扩展（回退验证行载体）——后缀必须取自源属性名，
//     固定串后缀（如 _dup）在三属性冲突时仍重复 → 红。
//   TwoPropsSameSource_EmitsNCMAP009：NCMAP009 级别断言 —— TB-20261206-02 W-1 提级后为 Error
//     （同型反向冲突：DupDto 的 A/B 同为 List<DupItem>，写同一实体属性）。
//   SingleProp_NoNewWarning：单属性单源回归——生成语义不变（var 声明与赋值引用同一局部名、
//     可编译）、无新增 Warning/Error 诊断。
// 修复前形态：TwoProps/ThreeProps 编译失败（CS0128）、severity 断言红；修复后全绿。
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using NCMapper.SourceGen.Tests.Helpers;
using Xunit;

namespace NCMapper.SourceGen.Tests;

public class DuplicateSourceMappingTests
{
    /// <summary>
    /// 两属性显式映射同一源（集合形态）— CS0128 复现场景
    /// <para>反向映射（Dto → Entity）两条反向 pm 的 Target 同为 Entity.Items，
    /// 原 tmpVar = _list_Items 在 Map_DupDto_To_DupEntity 方法体重复定义两次。</para>
    /// </summary>
    private const string TwoPropsSource = """
        using NCMapper.Attributes;
        using System.Collections.Generic;
        public class DupItem { public int Id { get; set; } }
        public class DupEntity { public List<DupItem> Items { get; set; } = new(); }
        [MapFrom(typeof(DupEntity))]
        public class DupDto
        {
            [MapProperty(typeof(DupEntity), nameof(DupEntity.Items))]
            public List<DupItem> A { get; set; } = new();
            [MapProperty(typeof(DupEntity), nameof(DupEntity.Items))]
            public List<DupItem> B { get; set; } = new();
        }
        """;

    /// <summary>
    /// 三属性显式映射同一源（集合形态）— 后缀唯一性强化场景
    /// <para>回退验证行「后缀用固定串（如 _dup）→ 三属性冲突时仍重复」的实测载体：
    /// 源名后缀下三属性各得唯一局部名；固定串后缀下三个声明同名为 _list_Items_dup → CS0128。</para>
    /// </summary>
    private const string ThreePropsSource = """
        using NCMapper.Attributes;
        using System.Collections.Generic;
        public class TriItem { public int Id { get; set; } }
        public class TriEntity { public List<TriItem> Items { get; set; } = new(); }
        [MapFrom(typeof(TriEntity))]
        public class TriDto
        {
            [MapProperty(typeof(TriEntity), nameof(TriEntity.Items))]
            public List<TriItem> A { get; set; } = new();
            [MapProperty(typeof(TriEntity), nameof(TriEntity.Items))]
            public List<TriItem> B { get; set; } = new();
            [MapProperty(typeof(TriEntity), nameof(TriEntity.Items))]
            public List<TriItem> C { get; set; } = new();
        }
        """;

    /// <summary>
    /// 单属性映射单源（集合形态）— 回归基线场景
    /// <para>正向/反向各一条集合映射，tmpVar 改名后须保持 var 声明与赋值引用一致、
    /// 无新增诊断、生成代码可编译。</para>
    /// </summary>
    private const string SinglePropSource = """
        using NCMapper.Attributes;
        using System.Collections.Generic;
        public class SingleItem { public int Id { get; set; } }
        public class SingleEntity { public List<SingleItem> Items { get; set; } = new(); }
        [MapFrom(typeof(SingleEntity))]
        public class SingleDto { public List<SingleItem> Items { get; set; } = new(); }
        """;

    /// <summary>
    /// 提取方法体内 <c>var _list_*</c> 局部变量声明名列表（去重判定用）
    /// </summary>
    /// <param name="body">生成方法体文本</param>
    /// <returns>按出现序排列的声明名列表</returns>
    private static List<string> ExtractListVarNames(string body)
        => Regex.Matches(body, @"var (_list_\w+) =")
            .Select(m => m.Groups[1].Value)
            .ToList();

    /// <summary>
    /// W-8 AC-1：两属性显式映射同一源时不再出现 CS0128
    /// <para>断言①生成代码整体可编译（修复前 CS0128 重复定义 → Emit 失败红）；
    /// 断言②反向方法体 _list_* 声明数为 2 且名两两不同（排除「未生成 → 恒真」假绿）。</para>
    /// </summary>
    [Fact]
    public void TwoPropsSameSource_NoCS0128()
    {
        // 断言①：生成代码可编译（CS0128 面——修复前重复定义 → 编译失败红）
        TestHelper.CompileWithGeneratorsAndLoad(TwoPropsSource, emitRuntimeSnapshot: false);

        // 断言②：反向方法体局部变量声明唯一（两属性各一，名字不得重复）
        var result = TestHelper.GenerateMapper(TwoPropsSource);
        var body = result.GetMethod("Map_DupDto_To_DupEntity")!.Body;
        var names = ExtractListVarNames(body);
        Assert.True(names.Count == 2,
            $"反向方法体应生成 2 个集合局部变量（两属性各一，排除未生成假绿），实际 {names.Count} 个: [{string.Join(", ", names)}]\n方法体:\n{body}");
        Assert.True(names.Count == names.Distinct().Count(),
            $"集合局部变量名应两两不同（CS0128 面），实际: [{string.Join(", ", names)}]");
    }

    /// <summary>
    /// W-8 AC-2：两属性显式映射同一源时报 NCMAP009 —— TB-20261206-02 W-1 提级后为 Error 级。
    /// <para>判据：DupDto 的 A/B 同为 <c>List&lt;DupItem&gt;</c>（同型），反向两条 pm 的 Source 均写
    /// 同一实体属性 DupEntity.Items → 反向同源同型覆盖冲突成立 → 提级 Error（正向提取期 Warning 被抑制，
    /// 故恰 1 条）。断言「恰 1 条」即同时锁住提级与抑制两件事。</para>
    /// </summary>
    [Fact]
    public void TwoPropsSameSource_EmitsNCMAP009()
    {
        var result = TestHelper.GenerateMapper(TwoPropsSource);

        Assert.True(result.DiagnosticsByDescriptorId.TryGetValue("NCMAP009", out var diags) && diags.Count > 0,
            $"两属性显式映射同一源应报 NCMAP009，实际诊断: [{string.Join(", ", result.DiagnosticsByDescriptorId.Keys)}]");
        Assert.True(diags!.Count == 1,
            $"NCMAP009 应恰 1 条（提级后提取期 Warning 须被抑制），实际 {diags.Count} 条: " +
            string.Join(" | ", diags.Select(d => $"{d.Id}({d.Severity})")));
        Assert.True(diags[0].Severity == DiagnosticSeverity.Error,
            $"同型反向冲突应提级为 Error，实际 {diags[0].Severity}");
    }

    /// <summary>
    /// W-8 AC-3：单属性映射单源回归——生成语义不变、无新增警告
    /// <para>断言零 NCMAP009、零 Warning/Error 诊断；正向/反向方法体 var 声明与
    /// dst.Items 赋值引用同一局部名（改名不改语义）；生成代码可编译。</para>
    /// </summary>
    [Fact]
    public void SingleProp_NoNewWarning()
    {
        var result = TestHelper.GenerateMapper(SinglePropSource);

        // 无 NCMAP009、无任何 Warning/Error 诊断（单属性单源为合法场景）
        Assert.False(result.DiagnosticsByDescriptorId.ContainsKey("NCMAP009"),
            $"单属性映射单源不应报 NCMAP009，实际: [{string.Join(", ", result.DiagnosticsByDescriptorId.Keys)}]");
        var warnings = result.Diagnostics
            .Where(d => d.Severity is DiagnosticSeverity.Warning or DiagnosticSeverity.Error)
            .Select(d => $"{d.Id}({d.Severity})")
            .ToList();
        Assert.True(warnings.Count == 0,
            "单属性单源场景不应有 Warning/Error 诊断，实际: " + string.Join(", ", warnings));

        // 正向/反向方法体：var 声明与 dst.Items 赋值引用同一局部名（语义保持，不锁具体名）
        foreach (var method in new[] { "Map_SingleEntity_To_SingleDto", "Map_SingleDto_To_SingleEntity" })
        {
            var body = result.GetMethod(method)!.Body;
            var decl = Regex.Match(body, @"var (_list_\w+) =");
            var assign = Regex.Match(body, @"dst\.Items = (\w+);");
            Assert.True(decl.Success, $"{method} 应生成集合局部变量声明。方法体:\n{body}");
            Assert.True(assign.Success, $"{method} 应生成 dst.Items 赋值。方法体:\n{body}");
            Assert.True(decl.Groups[1].Value == assign.Groups[1].Value,
                $"{method} 的 var 声明名 ({decl.Groups[1].Value}) 与赋值引用名 ({assign.Groups[1].Value}) 必须一致");
        }

        // 生成代码可编译
        TestHelper.CompileWithGeneratorsAndLoad(SinglePropSource, emitRuntimeSnapshot: false);
    }

    /// <summary>
    /// W-8 回退验证行 3 载体：三属性映射同一源，源名后缀下局部名恒唯一
    /// <para>后缀取自源属性名（A/B/C 各异）→ 三个声明名互不相同；若后缀退化为
    /// 固定串，三声明同名 → 本用例红。两属性场景（源名各异）无法区分固定串与源名后缀，
    /// 唯三属性形态可实测该回退行。</para>
    /// </summary>
    [Fact]
    public void ThreePropsSameSource_NoCS0128()
    {
        TestHelper.CompileWithGeneratorsAndLoad(ThreePropsSource, emitRuntimeSnapshot: false);

        var result = TestHelper.GenerateMapper(ThreePropsSource);
        var body = result.GetMethod("Map_TriDto_To_TriEntity")!.Body;
        var names = ExtractListVarNames(body);
        Assert.True(names.Count == 3,
            $"反向方法体应生成 3 个集合局部变量（三属性各一），实际 {names.Count} 个: [{string.Join(", ", names)}]\n方法体:\n{body}");
        Assert.True(names.Count == names.Distinct().Count(),
            $"三属性局部变量名应两两不同（固定串后缀回退态在此变红），实际: [{string.Join(", ", names)}]");
    }
}
