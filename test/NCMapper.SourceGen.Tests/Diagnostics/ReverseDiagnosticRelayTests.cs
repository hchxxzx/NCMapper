// W-4（REQ-20261207-12）反向键增量诊断统一转接 — 机制级用例。
//
// 缺陷面（方案书 §2.4）：EmitDiagnostics 按 mappings（正向快照）键 flush；反向快照是输出期
// 独立构造的值对象，生成期以它为键追加的诊断永远取不到 → 反向腿增量诊断整体漏发。
// 历史发射面之所以"看起来正常"，靠的是「反向腿不产生追加诊断」的构造巧合，外加
// CodeGenerator.cs 原有的一处 NCMAP048 单点重挂（只覆盖一个描述符）。
//
// 本组用例三层：
//   ① 白盒（主体，验收 1）：直接对收集器构造「任意描述符」的反向键追加诊断，断言按正向键
//      取出恰一条——把「不漏发、不重复」钉在机制上，与具体描述符解耦（不冒充 NCMAP048 单点）；
//   ② 端到端正向（机制覆盖面）：反向腿真实产生的另一个描述符（NCMAP032 init-only 更新跳过）
//      经转接后可见，且计数 = 1 —— 证明转接不是只对 NCMAP048 生效的特例；
//   ③ 负向（验收 2）：NCMAP048 反向腿端到端计数 = 1 —— 与旧单点重挂并存会变 2，故它是
//      「统一转接与重挂不得并存」的守门用例（与 ① 互补，不冒充 ①）。
//
// 断言基准：TestHelper.GenerateMapper（与 DiagnosticTests / RequiredMemberGenerationTests 同口径）。
using System.Linq;
using NCMapper.SourceGen;
using NCMapper.SourceGen.Tests.Helpers;
using Xunit;

namespace NCMapper.SourceGen.Tests.Diagnostics;

/// <summary>
/// 反向键增量诊断统一转接用例（REQ-20261207-12 / W-4）
/// </summary>
public class ReverseDiagnosticRelayTests
{
    // ----------------------------------------------------------------
    // 白盒夹具：最小 TypeRef / MappingSnapshot 构造（值语义——与生产同类型）
    // ----------------------------------------------------------------

    private static TypeRef MakeType(string fullName) => new()
    {
        FullName = fullName,
        EqualityKey = fullName,
        MinimallyQualifiedName = fullName,
        SimpleName = fullName[(fullName.LastIndexOf('.') + 1)..],
        Kind = Microsoft.CodeAnalysis.TypeKind.Class,
        IsReferenceType = true,
        Accessibility = Microsoft.CodeAnalysis.Accessibility.Public,
    };

    private static MappingSnapshot MakeSnapshot(TypeRef source, TypeRef target, string sourceClassName, string targetClassName) => new()
    {
        SourceType = source,
        TargetType = target,
        SourceClassName = sourceClassName,
        TargetClassName = targetClassName,
    };

    // ================================================================
    // ① 主体（验收 1）· 白盒：任意描述符的反向键追加诊断 → 按正向键恰发射一次
    // ================================================================

    /// <summary>
    /// 对收集器以「任意描述符」（此处 NCMAP032，显式断言不是 NCMAP048）直接构造反向键追加诊断，
    /// 断言按正向键取出恰一条。
    /// <para>业务含义：反向腿产生什么告警不重要，机制必须保证它不漏发也不重复发——
    /// 计数 0 = 旧形态（只 flush 正向键）的漏发面；计数 2 = 转接与重挂并存的重复发面。</para>
    /// </summary>
    [Fact]
    public void ReverseKeyAppendedDiagnostic_EmittedExactlyOnce()
    {
        var forward = MakeSnapshot(MakeType("RelayW4.Src"), MakeType("RelayW4.Dto"), "Src", "Dto");
        var reverse = MakeSnapshot(MakeType("RelayW4.Dto"), MakeType("RelayW4.Src"), "Dto", "Src");

        var collector = new DiagnosticCollector();
        collector.RegisterReverseKey(forward, reverse);

        // 任意描述符：故意不用 NCMAP048（单点重挂的历史覆盖面），证机制与描述符解耦
        var diag = new DiagnosticSnapshot
        {
            DescriptorId = DiagnosticDescriptors.InitOnlyUpdateSkipRule.Id,
            Args = new[] { "Name", forward.SourceType.FullName, forward.TargetType.FullName },
        };
        Assert.NotEqual(DiagnosticDescriptors.RequiredPlaceholderTerminalRule.Id, diag.DescriptorId);
        collector.Add(reverse, diag);

        // 主断言：按正向键取出恰一条（不漏发、不重复）
        var relayed = collector.GetAppended(forward);
        Assert.Single(relayed);
        Assert.Equal(DiagnosticDescriptors.InitOnlyUpdateSkipRule.Id, relayed[0].DescriptorId);

        // 单点消费（不搬移）：反向键自身读取仍是同一条，转接发生在取值侧而非生成侧搬运
        Assert.Single(collector.GetAppended(reverse));

        // 幂等登记：重复登记不得产生第二条（双重发射的第一道防线）
        collector.RegisterReverseKey(forward, reverse);
        Assert.Single(collector.GetAppended(forward));
    }

    /// <summary>
    /// 白盒补充（正向行为零变化锚）：无登记时 GetAppended 语义与旧形态逐位一致——
    /// 未登记的正向键返回空列表，未登记的反向键只返回自身条目。
    /// </summary>
    [Fact]
    public void UnregisteredKeys_KeepLegacySemantics()
    {
        var forward = MakeSnapshot(MakeType("RelayW4b.Src"), MakeType("RelayW4b.Dto"), "Src", "Dto");
        var reverse = MakeSnapshot(MakeType("RelayW4b.Dto"), MakeType("RelayW4b.Src"), "Dto", "Src");
        var unrelated = MakeSnapshot(MakeType("RelayW4c.Src"), MakeType("RelayW4c.Dto"), "Src", "Dto");

        var collector = new DiagnosticCollector();
        collector.Add(reverse, new DiagnosticSnapshot
        {
            DescriptorId = DiagnosticDescriptors.InitOnlyUpdateSkipRule.Id,
            Args = new[] { "Name", "S", "T" },
        });

        // 未登记 → 正向键取不到反向键的条目（旧形态语义；登记才是转接的开关）
        Assert.Empty(collector.GetAppended(forward));
        Assert.Empty(collector.GetAppended(unrelated));
        // 反向键自身（未登记归属）按原语义返回自身列表
        Assert.Single(collector.GetAppended(reverse));
    }

    // ================================================================
    // ② 端到端正向（机制覆盖面）：反向腿真实产生的非 NCMAP048 描述符 → 可见且计数 = 1
    // ================================================================

    /// <summary>
    /// 反向腿真实产生的 NCMAP032（init-only 更新跳过）——正向源属性 init-only ⇒ 反向目标
    /// 即 init-only，反向 Update 方法跳过后登记诊断。转接上线前该诊断整体不可见（漏发），
    /// 上线后恰一条（AddDistinct 去重 + 转接幂等）。
    /// </summary>
    [Fact]
    public void ReverseLegInitOnlyUpdateSkip_RelayedAndEmittedOnce()
    {
        var source = """
            using NCMapper.Attributes;
            public class RelayRvEntity
            {
                public int Id { get; set; }
                public string Token { get; init; } = "";
            }
            [MapFrom(typeof(RelayRvEntity))]
            public class RelayRvDto
            {
                public int Id { get; set; }
                public string Token { get; set; } = "";
            }
            """;

        var gen = TestHelper.GenerateMapper(source);

        // 反向腿（Dto → Entity）目标 Token 为 init-only → Update 跳过并登记 NCMAP032
        var hits = gen.Diagnostics.Where(d => d.Id == "NCMAP032").ToList();
        Assert.Single(hits);
        // 归属口径：Args[1]/[2] 为「源类型、目标类型」——反向腿即 Dto → Entity
        Assert.Contains("RelayRvDto", hits[0].GetMessage(), System.StringComparison.Ordinal);
    }

    // ================================================================
    // ③ 负向（验收 2）：NCMAP048 反向腿端到端计数 = 1（与旧单点重挂并存即变 2）
    // ================================================================

    /// <summary>
    /// NCMAP048 反向腿端到端场景：DTO 属性 [MapIgnore(ToEntity)] + 实体 required + init-only
    /// ⇒ 反向腿（Dto → Entity）该 required 成员方向跳过被剔出 PropertyMappings，占位即终值。
    /// <para>计数必须恰为 1：统一转接（生成点登记 + 消费点展开）已替代 CodeGenerator.cs 原
    /// NCMAP048 单点重挂块；若两者并存 → 计数 2，本用例变红。</para>
    /// <para>与 ① 互补而非冒充：① 是任意描述符的白盒机制锚，本用例守「NCMAP048 单点形态
    /// 迁移到统一机制后零回归、零重复」。</para>
    /// </summary>
    [Fact]
    public void NcmMap048ReverseLeg_EmittedExactlyOnce()
    {
        var source = """
            using NCMapper.Attributes;
            public class RelayN48Entity
            {
                public required int Id { get; init; }
                public required string Secret { get; init; }
            }
            [MapFrom(typeof(RelayN48Entity))]
            public class RelayN48Dto
            {
                public int Id { get; set; }
                [MapIgnore(Direction.ToEntity)]
                public string Secret { get; set; } = "";
            }
            """;

        var gen = TestHelper.GenerateMapper(source);

        var hits = gen.Diagnostics.Where(d => d.Id == "NCMAP048").ToList();
        // 计数 = 1：漏发（0）与重复发射（2，转接与重挂并存）双向守门
        Assert.Single(hits);
        // 该诊断由反向腿（占位终值）产生——Args[1] 为反向腿目标类型（= 正向源类型实体）
        Assert.Contains("RelayN48Entity", hits[0].GetMessage(), System.StringComparison.Ordinal);
    }
}
