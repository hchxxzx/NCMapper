using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using NCMapper.SourceGen.Tests.Helpers;
using Xunit;

namespace NCMapper.SourceGen.Tests;

/// <summary>
/// 通道枚举法（#1253）：特性侧 × 值类五种 × 方向三态全组合的「报/不报」矩阵实测。
/// <para>本类不是行为锁定用例（那 9 条在 <c>IgnorePrioritySignalTests</c>），而是
/// <b>覆盖性证据</b>——把发射面的全部 15 个组合逐格实测并打印结论，防漏发射面。</para>
/// <para>期望矩阵（值类 × 方向）：</para>
/// <list type="table">
/// <item><description>Both（双向忽略）→ 属性不建 pm，采集侧发射 → <b>报</b></description></item>
/// <item><description>ToDto（正向命中）→ 生成侧正向跳过 → <b>报</b></description></item>
/// <item><description>ToEntity（正向不命中，声明生效）→ <b>不报</b></description></item>
/// </list>
/// </summary>
public class IgnorePriorityChannelEnumerationTests
{
    private const string Ncmap057 = "NCMAP057";
    private readonly ITestOutputHelper _output;

    /// <summary>
    /// 构造通道枚举用例。
    /// </summary>
    /// <param name="output">测试输出（打印 15 格矩阵）</param>
    public IgnorePriorityChannelEnumerationTests(ITestOutputHelper output) => _output = output;

    /// <summary>
    /// 值类五种 × 方向三态全组合矩阵（15 格），逐格实测并打印「报/不报」。
    /// <para><b>期望按「该值类声明在本方向是否有执行落点」推导</b>（不是一律命中即报）：</para>
    /// <list type="table">
    /// <item><description>[Convert]/[Mask]/[MapFormat]/[MapWhen] = 正向面 →
    /// Both 报（采集侧）、ToDto 报（正向命中）、ToEntity 不报（正向生效，反向本就不执行）</description></item>
    /// <item><description>[ConvertBack] = 反向面 → Both 报（采集侧）、ToDto 不报（反向本就不执行）、
    /// ToEntity 报（反向命中，由 ReversePlanner 发射）</description></item>
    /// </list>
    /// </summary>
    [Fact]
    public void channel_matrix_value_class_by_direction()
    {
        // 值类五种 → (名称, 特性声明, 辅助成员, 是否正向面)
        var kinds = new (string Kind, string AttrDecl, string Helper, bool ForwardSide)[]
        {
            ("Convert", "[Convert(typeof(IpChConv), nameof(IpChConv.Run))]",
                "public static class IpChConv { public static string Run(string v) => v; }", true),
            ("Mask", "[Mask(typeof(IpChMask))]", "public class IpChMask { }", true),
            ("MapFormat", "[MapFormat(\"N2\")]", "", true),
            ("MapWhen", "[MapWhen(nameof(IpChWhen.ShouldMap))]",
                "public static class IpChWhen { public static bool ShouldMap(string v) => true; }", true),
            ("ConvertBack", "[ConvertBack(typeof(IpChBack), nameof(IpChBack.Run))]",
                "public static class IpChBack { public static string Run(string v) => v; }", false),
        };

        var directions = new (string Name, string AttrDecl, int DirIndex)[]
        {
            ("Both", "[MapIgnore]", 0),        // 双向：该属性任何方向都不映射
            ("ToDto", "[MapIgnore(Direction.ToDto)]", 1),   // 正向命中
            ("ToEntity", "[MapIgnore(Direction.ToEntity)]", 2), // 反向命中
        };

        var rows = new List<string>();
        var failures = new List<string>();

        foreach (var (kind, attrDecl, helper, forwardSide) in kinds)
        {
            foreach (var (dirName, dirDecl, dirIndex) in directions)
            {
                // 期望：Both 恒报（属性整体不映射，两个方向都死）；
                // 方向性命中 = 该声明有落点的那个方向被忽略 → 报
                var expected = dirIndex == 0 || (dirIndex == 1) == forwardSide;
                var source = $$"""
                    using NCMapper;
                    using NCMapper.Attributes;
                    {{helper}}
                    public class IpChEntity
                    {
                        public int Id { get; set; }
                        public string Name { get; set; } = "";
                    }
                    [MapFrom(typeof(IpChEntity))]
                    public class IpChDto
                    {
                        public int Id { get; set; }
                        {{dirDecl}}
                        {{attrDecl}}
                        public string Name { get; set; } = "";
                    }
                    """;

                var result = TestHelper.GenerateMapper(source);
                var actual = result.DiagnosticsByDescriptorId.TryGetValue(Ncmap057, out var list) ? list.Count : 0;
                var verdict = actual > 0 ? "报" : "不报";
                var ok = expected == (actual > 0);
                rows.Add($"| {kind,-12} | {dirName,-9} | 期望 {(expected ? "报  " : "不报")} | 实测 {verdict,-4} | {(ok ? "✅" : "❌")} |");
                if (!ok) failures.Add($"{kind} × {dirName}: 期望 {(expected ? "报" : "不报")}，实测 {verdict}（{actual} 条）");
            }
        }

        _output.WriteLine("通道枚举矩阵（特性侧 × 值类五种 × 方向三态，共 15 格）：");
        _output.WriteLine("| 值类         | 方向      | 期望      | 实测      | 结论 |");
        _output.WriteLine("|---|---|---|---|---|");
        foreach (var row in rows) _output.WriteLine(row);

        // 矩阵全文随断言消息回带（ITestOutputHelper 在 MTP 下不透传控制台，
        // 证据须能从失败/通过消息直接读出）
        var matrix = "通道枚举矩阵（15 格）：\n| 值类 | 方向 | 期望 | 实测 | 结论 |\n|---|---|---|---|---|\n"
            + string.Join("\n", rows);
        Assert.True(failures.Count == 0, "矩阵格不符：\n" + string.Join("\n", failures) + "\n\n" + matrix);
        Assert.Equal(15, rows.Count);
    }
}
