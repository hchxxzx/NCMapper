// TB-20261206-02 W-1：NCMAP009 方向感知判据 —— 反向同源写目标冲突提级 Error。
//   正向（提取期）维持 Warning；反向同型覆盖冲突提级 Error；跨型扇出维持 Warning。
//   落点：ReversePlanner.BuildReverseSnapshotTable 内（ApplyReverseGlobalIgnoreFilter 之后，D1）——
//   对「全局忽略过滤后的最终反向快照」判定，避免把全局忽略清单本要剔除的写入误判为冲突。
//   严重度承载：DiagnosticSnapshot.SeverityOverride（D4），发射端派生仅 defaultSeverity 不同的
//   描述符实例，出厂 NCMAP009 = Warning 静态描述符零改动。
using Microsoft.CodeAnalysis;
using NCMapper.SourceGen.Tests.Helpers;
using Xunit;

namespace NCMapper.SourceGen.Tests;

/// <summary>
/// NCMAP009 方向感知判据测试类 —— 反向同源写目标冲突提级 Error（TB-20261206-02 W-1）。
/// <para>四个用例覆盖：同型冲突提级、跨型扇出维持 Warning、[MapIgnore(Direction.ToEntity)] 全逃逸、
/// 部分忽略无冲突。后两者带方法体鉴别断言（A12）——仅断「无 Error」恒真（MapIgnore 在构造期已
/// 跳过，检测未实现也通过），须以「反向方法体是否生成该属性赋值」证明判据真的走到分岔。</para>
/// </summary>
public class ReverseConflictDiagnosticsTests
{
    /// <summary>
    /// NCMAP009 诊断码（断言取值用；生产代码侧一律走 DescriptorId 常量，禁字面量）。
    /// </summary>
    private const string DuplicateMappingCode = "NCMAP009";

    /// <summary>
    /// 同型反向冲突夹具：两属性（均 int）显式映射同一源 int 属性。
    /// <para>正向两条 pm 的 Target 是不同 DTO 属性（A / B）、Source 同为 Entity.Value；
    /// 反向两条 pm 的 Source 是 A / B（均 int）、Target 同为 Entity.Value → 同源同型覆盖冲突。</para>
    /// </summary>
    private const string SameTypeSource = """
        using NCMapper.Attributes;
        public class RcSameEntity { public int Value { get; set; } }
        [MapFrom(typeof(RcSameEntity))]
        public class RcSameDto
        {
            [MapProperty(typeof(RcSameEntity), nameof(RcSameEntity.Value))]
            public int A { get; set; }
            [MapProperty(typeof(RcSameEntity), nameof(RcSameEntity.Value))]
            public int B { get; set; }
        }
        """;

    /// <summary>
    /// 跨型反向冲突夹具：int ＋ long 两属性映射同一源属性。
    /// <para>反向侧两条 pm 的 Source 类型不同（int / long）→ 组内无同型对 → 不提级，
    /// 维持提取期 Warning（D3② 的反向判据，与 D6 夹具零改动口径一致）。</para>
    /// </summary>
    private const string CrossTypeSource = """
        using NCMapper.Attributes;
        public class RcCrossEntity { public string Text { get; set; } = ""; }
        [MapFrom(typeof(RcCrossEntity))]
        public class RcCrossDto
        {
            [MapProperty(typeof(RcCrossEntity), nameof(RcCrossEntity.Text))]
            public int IntValue { get; set; }
            [MapProperty(typeof(RcCrossEntity), nameof(RcCrossEntity.Text))]
            public long LongValue { get; set; }
        }
        """;

    /// <summary>
    /// 全逃逸夹具：同型扇出但两成员均标 [MapIgnore(Direction.ToEntity)]。
    /// <para>反向构造期即按方向门跳过（ReversePlanner 的 ShouldIgnoreInDirectionValue 守卫），
    /// 两条都不会进反向快照 → 无冲突组 → 无 Error；反向方法体也不含该两属性的赋值。</para>
    /// </summary>
    private const string AllIgnoredSource = """
        using NCMapper.Attributes;
        public class RcIgnoreEntity { public int Value { get; set; } }
        [MapFrom(typeof(RcIgnoreEntity))]
        public class RcIgnoreDto
        {
            [MapIgnore(Direction.ToEntity)]
            [MapProperty(typeof(RcIgnoreEntity), nameof(RcIgnoreEntity.Value))]
            public int A { get; set; }
            [MapIgnore(Direction.ToEntity)]
            [MapProperty(typeof(RcIgnoreEntity), nameof(RcIgnoreEntity.Value))]
            public int B { get; set; }
        }
        """;

    /// <summary>
    /// 部分忽略夹具：同型扇出仅一成员标 [MapIgnore(Direction.ToEntity)]。
    /// <para>被忽略的一条不进反向快照，组内只剩 1 条 → 无同型对 → 无 Error；
    /// 剩余一条照常生成写回（方法体含 dst.Value = src.B），证明判据不是「见同源即报」。</para>
    /// </summary>
    private const string PartialIgnoredSource = """
        using NCMapper.Attributes;
        public class RcPartialEntity { public int Value { get; set; } }
        [MapFrom(typeof(RcPartialEntity))]
        public class RcPartialDto
        {
            [MapIgnore(Direction.ToEntity)]
            [MapProperty(typeof(RcPartialEntity), nameof(RcPartialEntity.Value))]
            public int A { get; set; }
            [MapProperty(typeof(RcPartialEntity), nameof(RcPartialEntity.Value))]
            public int B { get; set; }
        }
        """;

    /// <summary>
    /// AC-1：同型反向冲突 → NCMAP009 提级 Error，且提取期 Warning 被抑制（恰 1 条 Error）。
    /// <para>「恰 1 条」是本用例的核心判据：若只做提级不做 D5 抑制，会出现 Warning ＋ Error 两条
    /// （回退验证行 3 的实测载体）。</para>
    /// </summary>
    [Fact]
    public void SameType_ReverseConflict_EmitsError()
    {
        var result = TestHelper.GenerateMapper(SameTypeSource);

        Assert.True(result.DiagnosticsByDescriptorId.TryGetValue(DuplicateMappingCode, out var diags),
            $"同型反向冲突应报 {DuplicateMappingCode}，实际诊断: [{string.Join(", ", result.DiagnosticsByDescriptorId.Keys)}]");
        Assert.True(diags!.Count == 1,
            $"{DuplicateMappingCode} 应恰 1 条（提级后提取期 Warning 须被抑制），实际 {diags.Count} 条: " +
            string.Join(" | ", diags.Select(d => $"{d.Severity}")));
        Assert.Equal(DiagnosticSeverity.Error, diags[0].Severity);
    }

    /// <summary>
    /// AC-2：跨型反向冲突 → 维持提取期 Warning，且不存在 Error 级 NCMAP009。
    /// <para>反向两条 pm 的源类型 int / long 不同 → 组内无同型对 → 不提级。
    /// 若判据误取 Target.Type（同组内必然相同）或漏掉类型比对，本用例必红。</para>
    /// </summary>
    [Fact]
    public void CrossType_ReverseConflict_KeepsWarning()
    {
        var result = TestHelper.GenerateMapper(CrossTypeSource);

        Assert.True(result.DiagnosticsByDescriptorId.TryGetValue(DuplicateMappingCode, out var diags),
            $"跨型扇出应仍报 {DuplicateMappingCode}（提取期 Warning），实际诊断: [{string.Join(", ", result.DiagnosticsByDescriptorId.Keys)}]");
        Assert.All(diags!, d => Assert.Equal(DiagnosticSeverity.Warning, d.Severity));
        Assert.DoesNotContain(diags!, d => d.Severity == DiagnosticSeverity.Error);
    }

    /// <summary>
    /// AC-3：[MapIgnore(Direction.ToEntity)] 全逃逸 → 无 Error 级 NCMAP009，且反向不写回该两属性。
    /// <para>方法体断言是本用例的鉴别力来源（A12）：仅断「无 Error」是恒真的——MapIgnore 在反向构造期
    /// 就已跳过，即便冲突检测完全没实现也通过。两条属性都被方向门剔除后反向快照为空，
    /// 反向方法整体不生成（而正向方法照常生成，证明映射本身有效、不是"整体没跑"）。</para>
    /// </summary>
    [Fact]
    public void MapIgnoreToEntity_EscapesError()
    {
        var result = TestHelper.GenerateMapper(AllIgnoredSource);

        // 鉴别力断言：两属性均被 ToEntity 方向门剔除 → 反向快照为空 → 反向方法不生成；
        // 正向方法照常生成（排除"整条映射没生效"的假绿）
        result.Should().HaveMethod("Map_RcIgnoreEntity_To_RcIgnoreDto");
        Assert.Null(result.GetMethod("Map_RcIgnoreDto_To_RcIgnoreEntity"));

        // 无 Error 级 NCMAP009（全逃逸 → 反向快照内无该组）
        if (result.DiagnosticsByDescriptorId.TryGetValue(DuplicateMappingCode, out var diags))
        {
            Assert.DoesNotContain(diags, d => d.Severity == DiagnosticSeverity.Error);
        }
    }

    /// <summary>
    /// AC-4：部分忽略无冲突 → 剩余一条正常写回仍生成，且无 Error 级 NCMAP009。
    /// <para>方法体断言「src.B 仍写回」（A12）：证明被忽略的只有 A，判据不是
    /// 「整组一律不报」——组内仅剩 1 条才是无冲突的真实原因。</para>
    /// <para>反向写回形态为构造器初始化器（<c>new Entity { Value = src.B }</c>），
    /// 故按 <c>src.B</c> 的出现与否断言，不锁 dst.X = 的赋值写法。</para>
    /// </summary>
    [Fact]
    public void PartialMapIgnore_NoConflict()
    {
        var result = TestHelper.GenerateMapper(PartialIgnoredSource);

        var reverse = result.GetMethod("Map_RcPartialDto_To_RcPartialEntity");
        Assert.True(reverse != null,
            "反向方法应生成（部分忽略后仍有可反向属性）。已生成方法: [" + string.Join(", ", result.Methods.Keys) + "]");
        // 剩余一条（B）正常写回；被忽略的一条（A）不写回
        Assert.Contains("src.B", reverse!.Body);
        Assert.DoesNotContain("src.A", reverse.Body);

        // 组内只剩 1 条 → 无同型对 → 不提级
        if (result.DiagnosticsByDescriptorId.TryGetValue(DuplicateMappingCode, out var diags))
        {
            Assert.DoesNotContain(diags, d => d.Severity == DiagnosticSeverity.Error);
        }
    }
}
