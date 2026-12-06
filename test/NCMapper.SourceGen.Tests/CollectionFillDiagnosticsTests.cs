// W-9（TB-20261206-01）：集合漏配三分支诊断 NCMAP010a/b/c——
//   触发前置（三条同时成立）：目标集合属性元素类型带 [MapFrom] + 属性名在源类型无同名项 +
//   属性无 [MapProperty] 声明。
//   010a（Warning）：源类型存在未被占用的同元素类型导航 → 消息含可照抄
//     [MapProperty(typeof(S), nameof(S.Z))] 写法；
//   010b（Warning）：同元素类型导航全部被其他属性的显式 [MapProperty] 占用 → 消息不含
//     [MapProperty 建议（照抄会触发 NCMAP009 重复映射警告——正向 Warning 级、反向同型冲突才提级
//     Error，本分支所述场景非编译失败）；
//   010c（Info）：源类型不存在同元素类型导航 → 框架无法自动填充 + 当前 SQL 仅主表 + 两条出路。
// 修复前形态：7 用例全红（010a/b/c 三码不存在，正例取空、负向恒真不构成防线——
//   以"正例断言取空失败"红 + 回退变体实测补齐判别力证明）。
using System.Xml.Linq;
using Microsoft.CodeAnalysis;
using NCMapper.SourceGen.Tests.Helpers;
using Xunit;

namespace NCMapper.SourceGen.Tests;

public class CollectionFillDiagnosticsTests
{
    /// <summary>T1 形态：源类型存在未被占用的同元素类型导航（Items）→ 010a</summary>
    private const string NavAvailableSource = """
        using NCMapper.Attributes;
        using System.Collections.Generic;
        public class FillItem { public int Id { get; set; } }
        [MapFrom(typeof(FillItem))]
        public class FillItemDto { public int Id { get; set; } }
        public class FillOrder
        {
            public int Id { get; set; }
            public List<FillItem> Items { get; set; } = new();
        }
        [MapFrom(typeof(FillOrder))]
        public class FillOrderDto
        {
            public int Id { get; set; }
            public List<FillItemDto> RecentItems { get; set; } = new();
        }
        """;

    /// <summary>T2 形态：唯一同元素类型导航已被其他属性显式声明占用 → 010b</summary>
    private const string NavOccupiedSource = """
        using NCMapper.Attributes;
        using System.Collections.Generic;
        public class Fill2Item { public int Id { get; set; } }
        [MapFrom(typeof(Fill2Item))]
        public class Fill2ItemDto { public int Id { get; set; } }
        public class Fill2Order
        {
            public int Id { get; set; }
            public List<Fill2Item> Items { get; set; } = new();
        }
        [MapFrom(typeof(Fill2Order))]
        public class Fill2OrderDto
        {
            public int Id { get; set; }
            [MapProperty(typeof(Fill2Order), nameof(Fill2Order.Items))]
            public List<Fill2ItemDto> MainItems { get; set; } = new();
            public List<Fill2ItemDto> RecentItems { get; set; } = new();
        }
        """;

    /// <summary>T3 形态：源类型不存在同元素类型导航 → 010c</summary>
    private const string NoNavSource = """
        using NCMapper.Attributes;
        using System.Collections.Generic;
        public class Fill3Item { public int Id { get; set; } }
        [MapFrom(typeof(Fill3Item))]
        public class Fill3ItemDto { public int Id { get; set; } }
        public class Fill3Order { public int Id { get; set; } public string Note { get; set; } = ""; }
        [MapFrom(typeof(Fill3Order))]
        public class Fill3OrderDto
        {
            public int Id { get; set; }
            public string Note { get; set; } = "";
            public List<Fill3ItemDto> RecentItems { get; set; } = new();
        }
        """;

    /// <summary>负向 A：目标属性名与实体导航同名 → 同名自动匹配，不得产出任何 010 分支</summary>
    private const string SameNameSource = """
        using NCMapper.Attributes;
        using System.Collections.Generic;
        public class FillAItem { public int Id { get; set; } }
        [MapFrom(typeof(FillAItem))]
        public class FillAItemDto { public int Id { get; set; } }
        public class FillAOrder
        {
            public int Id { get; set; }
            public List<FillAItem> Items { get; set; } = new();
        }
        [MapFrom(typeof(FillAOrder))]
        public class FillAOrderDto
        {
            public int Id { get; set; }
            public List<FillAItemDto> Items { get; set; } = new();
        }
        """;

    /// <summary>负向 B：元素类型不带 [MapFrom]（List&lt;string&gt;）→ 前置①不成立，不得产出</summary>
    private const string NonMapperElementSource = """
        using NCMapper.Attributes;
        using System.Collections.Generic;
        public class FillBOrder { public int Id { get; set; } }
        [MapFrom(typeof(FillBOrder))]
        public class FillBOrderDto
        {
            public int Id { get; set; }
            public List<string> RecentTags { get; set; } = new();
        }
        """;

    /// <summary>负向 C：属性已带 [MapProperty] 显式声明 → 前置③不成立，不得产出</summary>
    private const string WithMapPropertySource = """
        using NCMapper.Attributes;
        using System.Collections.Generic;
        public class FillCItem { public int Id { get; set; } }
        [MapFrom(typeof(FillCItem))]
        public class FillCItemDto { public int Id { get; set; } }
        public class FillCOrder
        {
            public int Id { get; set; }
            public List<FillCItem> Items { get; set; } = new();
        }
        [MapFrom(typeof(FillCOrder))]
        public class FillCOrderDto
        {
            public int Id { get; set; }
            [MapProperty(typeof(FillCOrder), nameof(FillCOrder.Items))]
            public List<FillCItemDto> RecentItems { get; set; } = new();
        }
        """;

    /// <summary>
    /// W-9 AC-1：010a 正向——T1 形态产出 Warning 且消息含可照抄的 [MapProperty] 写法
    /// </summary>
    [Fact]
    public void NavAvailable_Emits010a_WithMapPropertySnippet()
    {
        var result = TestHelper.GenerateMapper(NavAvailableSource);

        Assert.True(result.DiagnosticsByDescriptorId.TryGetValue("NCMAP010a", out var diags) && diags.Count == 1,
            $"T1 形态应产出恰好 1 条 NCMAP010a，实际: [{string.Join(", ", result.DiagnosticsByDescriptorId.Keys)}]");
        var diag = diags![0];
        Assert.Equal(DiagnosticSeverity.Warning, diag.Severity);
        var msg = diag.GetMessage();
        // 可照抄写法（Z = 实际导航名）+ 目标属性名出现
        Assert.Contains("[MapProperty(typeof(FillOrder), nameof(FillOrder.Items))]", msg);
        Assert.Contains("RecentItems", msg);
    }

    /// <summary>
    /// W-9 AC-2：010b 正向——T2 形态产出 Warning，消息不含 [MapProperty 建议
    /// <para>导航已被占用时照抄建议会触发 NCMAP009 冲突——建议不得出现；消息应含
    /// NCMAP009 提示与真实出路（拆独立查询 / PostMap 回调）。</para>
    /// </summary>
    [Fact]
    public void NavOccupied_Emits010b_NoMapPropertyAdvice()
    {
        var result = TestHelper.GenerateMapper(NavOccupiedSource);

        Assert.True(result.DiagnosticsByDescriptorId.TryGetValue("NCMAP010b", out var diags) && diags.Count == 1,
            $"T2 形态应产出恰好 1 条 NCMAP010b，实际: [{string.Join(", ", result.DiagnosticsByDescriptorId.Keys)}]");
        var diag = diags![0];
        Assert.Equal(DiagnosticSeverity.Warning, diag.Severity);
        var msg = diag.GetMessage();
        // 禁止照抄建议（否则用户照抄即触发 NCMAP009）
        Assert.DoesNotContain("[MapProperty", msg);
        // 指明冲突码与真实出路
        Assert.Contains("NCMAP009", msg);
        Assert.Contains("AddPostMap", msg);
    }

    /// <summary>
    /// W-9 AC-3：010c 正向——T3 形态产出 Info，消息提及当前 SQL 仅主表
    /// </summary>
    [Fact]
    public void NoNav_Emits010c_MentionsSingleTableSql()
    {
        var result = TestHelper.GenerateMapper(NoNavSource);

        Assert.True(result.DiagnosticsByDescriptorId.TryGetValue("NCMAP010c", out var diags) && diags.Count == 1,
            $"T3 形态应产出恰好 1 条 NCMAP010c，实际: [{string.Join(", ", result.DiagnosticsByDescriptorId.Keys)}]");
        var diag = diags![0];
        Assert.Equal(DiagnosticSeverity.Info, diag.Severity);
        var msg = diag.GetMessage();
        // 明确「框架无法自动填充」+ 当前 SQL 仅主表 + 两条出路
        Assert.Contains("SQL", msg);
        Assert.Contains("RecentItems", msg);
    }

    /// <summary>
    /// W-9 AC-4：负向（防误报）——属性名与实体导航同名（同名自动匹配）不得产出任何 010 分支
    /// </summary>
    [Fact]
    public void SameName_NoDiagnostic()
    {
        var result = TestHelper.GenerateMapper(SameNameSource);
        Assert.False(result.DiagnosticsByDescriptorId.ContainsKey("NCMAP010a"),
            "同名自动匹配不应产出 NCMAP010a");
        Assert.False(result.DiagnosticsByDescriptorId.ContainsKey("NCMAP010b"),
            "同名自动匹配不应产出 NCMAP010b");
        Assert.False(result.DiagnosticsByDescriptorId.ContainsKey("NCMAP010c"),
            "同名自动匹配不应产出 NCMAP010c");
    }

    /// <summary>
    /// W-9 AC-5：负向——元素类型不带 [MapFrom]（List&lt;string&gt;）不得产出
    /// </summary>
    [Fact]
    public void NonMapperElement_NoDiagnostic()
    {
        var result = TestHelper.GenerateMapper(NonMapperElementSource);
        Assert.False(result.DiagnosticsByDescriptorId.ContainsKey("NCMAP010a"),
            "元素类型无 [MapFrom] 不应产出 NCMAP010a");
        Assert.False(result.DiagnosticsByDescriptorId.ContainsKey("NCMAP010b"),
            "元素类型无 [MapFrom] 不应产出 NCMAP010b");
        Assert.False(result.DiagnosticsByDescriptorId.ContainsKey("NCMAP010c"),
            "元素类型无 [MapFrom] 不应产出 NCMAP010c");
    }

    /// <summary>
    /// W-9 AC-6：负向——属性已带 [MapProperty] 显式声明不得产出
    /// </summary>
    [Fact]
    public void WithMapProperty_NoDiagnostic()
    {
        var result = TestHelper.GenerateMapper(WithMapPropertySource);
        Assert.False(result.DiagnosticsByDescriptorId.ContainsKey("NCMAP010a"),
            "已带 [MapProperty] 声明不应产出 NCMAP010a");
        Assert.False(result.DiagnosticsByDescriptorId.ContainsKey("NCMAP010b"),
            "已带 [MapProperty] 声明不应产出 NCMAP010b");
        Assert.False(result.DiagnosticsByDescriptorId.ContainsKey("NCMAP010c"),
            "已带 [MapProperty] 声明不应产出 NCMAP010c");
    }

    /// <summary>
    /// W-9 AC-7：010b 文案措辞准确——NCMAP009 出厂级别为 Warning（反向同型冲突才提级 Error），
    /// 文案不得声称「会编译失败」或带 error 字样；同时扫描双语 resx 的 NCMAP010b_Message 逐字核对
    /// </summary>
    [Fact]
    public void Wording_010b_NoCompileFailureClaims()
    {
        // 运行时消息（测试宿主读 neutral/EN 资源）三重否定断言
        var result = TestHelper.GenerateMapper(NavOccupiedSource);
        Assert.True(result.DiagnosticsByDescriptorId.TryGetValue("NCMAP010b", out var diags) && diags.Count > 0,
            "T2 形态应产出 NCMAP010b（文案核对前置）");
        var msg = diags![0].GetMessage();
        Assert.DoesNotContain("[MapProperty", msg);
        Assert.DoesNotContain("编译失败", msg);
        Assert.False(msg.Contains("error", StringComparison.OrdinalIgnoreCase),
            $"010b 消息不得含 error 字样（NCMAP009 出厂级别为 Warning，反向提级不改变该文案指向），实际: {msg}");

        // 双语 resx 静态扫描（zh-CN 卫星文案同口径——测试宿主读不到中文资源，落盘核对兜底）
        foreach (var resxFile in new[] { "DiagnosticResources.resx", "DiagnosticResources.zh-CN.resx" })
        {
            var path = Path.Combine(FindRepoRoot(), "src", "NCMapper.SourceGen", "Resources", resxFile);
            Assert.True(File.Exists(path), $"resx 缺失: {path}");
            var value = XDocument.Load(path).Descendants("data")
                .Where(e => (string?)e.Attribute("name") == "NCMAP010b_Message")
                .Select(e => (string?)e.Value)
                .FirstOrDefault();
            Assert.False(string.IsNullOrEmpty(value), $"{resxFile} 缺 NCMAP010b_Message");
            Assert.DoesNotContain("编译失败", value);
            Assert.False(value.Contains("error", StringComparison.OrdinalIgnoreCase),
                $"{resxFile} NCMAP010b_Message 不得含 error 字样，实际: {value}");
            Assert.DoesNotContain("[MapProperty", value);
            Assert.Contains("NCMAP009", value);
        }
    }

    /// <summary>仓库根定位（DiagnosticConsistencyTests 同模式）</summary>
    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "NCMapper.slnx"))) return dir.FullName;
            dir = dir.Parent;
        }
        throw new InvalidOperationException("无法定位仓库根（未找到 NCMapper.slnx）");
    }
}
