using System.Linq;
using Microsoft.CodeAnalysis;
using NCMapper;
using NCMapper.Attributes;
using NCMapper.SourceGen.Tests.Helpers;
using Xunit;

namespace NCMapper.SourceGen.Tests;

/// <summary>
/// 构造器路径的 MapIgnore 否决优先级锁定（构参绑定 V-1 / record 深拷贝 V-2）。
/// <para>判据口径：被忽略属性不得经任何构参路径收到源值——双向忽略读快照记录名集，
/// 方向性忽略读同名映射的方向位；record 深拷贝的构参实参与 required 初始化器同口径跳过。</para>
/// <para>生成产物断言走 <see cref="TestHelper.GenerateMapper"/>（内联源码，同
/// <c>FluentCtorParamTests</c> 既定模式）；深拷贝语义断言走本程序集真实模型的运行时
/// <see cref="Mapper.DeepCopy{T}(T)"/>（生成器为本程序集产出并注册委托）。</para>
/// </summary>
[Collection("DeepCopyGlobalState")]
public class IgnorePriorityCtorTests
{
    // ================================================================
    // V-1：构造器形参显式绑定被否决
    // ================================================================

    /// <summary>
    /// Fluent <c>.Ignore()</c>（双向）命中绑定目标 → 构参落类型默认值，不接收源值。
    /// <para>双向忽略使属性不入候选集、不建属性映射，否决事实只存在于快照记录名集——
    /// 本用例锁定该承载面被构参绑定路径读取。</para>
    /// </summary>
    [Fact]
    public void fluent_ctorparam_ignore_emits_default()
    {
        const string source = """
            using NCMapper;
            public class IpR1Entity
            {
                public int Id { get; set; }
                public string Secret { get; set; } = "";
            }
            public class IpR1Dto
            {
                public int Id { get; set; }
                public string Secret { get; set; } = "";
                public IpR1Dto(string secret) { Secret = secret; }
            }

            [MapperConfig]
            public class IpR1Mapper
            {
                public static void Configure(FluentMappingConfig cfg)
                {
                    cfg.For<IpR1Entity, IpR1Dto>()
                       .MapCtorParam("secret", s => s.Secret)
                       .Member(d => d.Secret).Ignore();
                }
            }
            """;

        var result = TestHelper.GenerateMapper(source);
        var body = result.Methods["Map_IpR1Entity_To_IpR1Dto"][0].Body;

        Assert.Contains("new IpR1Dto(", body);
        // 否决生效：构参不接收被忽略属性的源值
        Assert.DoesNotContain("src.Secret", body);
        // 落类型默认值（引用类型 → null）
        Assert.Contains("new IpR1Dto(null)", body);
        // 被忽略属性也不得经属性赋值路径写入
        Assert.DoesNotContain("dst.Secret =", body);
    }

    /// <summary>
    /// 特性侧 <c>[MapIgnore]</c>（双向）与绑定同对共存 → 构参落类型默认值。
    /// <para>特性级忽略不阻止 Fluent 通道建属性映射，故否决事实由映射的目标属性
    /// （忽略标志 + 方向位）承载——本用例锁定该承载面同样被读取。</para>
    /// </summary>
    [Fact]
    public void attribute_mapignore_ctorparam_emits_default()
    {
        const string source = """
            using NCMapper;
            using NCMapper.Attributes;
            public class IpR2Entity
            {
                public int Id { get; set; }
                public string Secret { get; set; } = "";
            }
            public class IpR2Dto
            {
                public int Id { get; set; }

                [MapIgnore]
                public string Secret { get; set; } = "";

                public IpR2Dto(string secret) { Secret = secret; }
            }

            [MapperConfig]
            public class IpR2Mapper
            {
                public static void Configure(FluentMappingConfig cfg)
                {
                    cfg.For<IpR2Entity, IpR2Dto>()
                       .MapCtorParam("secret", s => s.Secret);
                }
            }
            """;

        var result = TestHelper.GenerateMapper(source);
        var body = result.Methods["Map_IpR2Entity_To_IpR2Dto"][0].Body;

        Assert.Contains("new IpR2Dto(", body);
        Assert.DoesNotContain("src.Secret", body);
        Assert.Contains("new IpR2Dto(null)", body);
    }

    /// <summary>
    /// 绑定被否决时报 NCMAP056，且严重级为 Warning（「绑定了却不生效」可见化）。
    /// </summary>
    [Fact]
    public void ctorparam_ignore_veto_reports_ncmap056()
    {
        const string source = """
            using NCMapper;
            public class IpR3Entity
            {
                public int Id { get; set; }
                public string Secret { get; set; } = "";
            }
            public class IpR3Dto
            {
                public int Id { get; set; }
                public string Secret { get; set; } = "";
                public IpR3Dto(string secret) { Secret = secret; }
            }

            [MapperConfig]
            public class IpR3Mapper
            {
                public static void Configure(FluentMappingConfig cfg)
                {
                    cfg.For<IpR3Entity, IpR3Dto>()
                       .MapCtorParam("secret", s => s.Secret)
                       .Member(d => d.Secret).Ignore();
                }
            }
            """;

        var result = TestHelper.GenerateMapper(source);

        Assert.True(result.DiagnosticsByDescriptorId.ContainsKey("NCMAP056"),
            "构参绑定被 Ignore 否决应报 NCMAP056。"
            + $"实际诊断: [{string.Join(", ", result.DiagnosticsByDescriptorId.Keys)}]");

        var diagnostic = result.DiagnosticsByDescriptorId["NCMAP056"].Single();
        Assert.Equal(DiagnosticSeverity.Warning, diagnostic.Severity);
        // 消息含形参名与源属性名（可定位）
        Assert.Contains("secret", diagnostic.GetMessage());
        Assert.Contains("Secret", diagnostic.GetMessage());
    }

    /// <summary>
    /// 方向性忽略按当前映射方向判定：正向（ToDto）否决绑定，反向（ToEntity）照常绑定。
    /// <para>反向观测载体为反向生成方法 <c>Map_&lt;Dto&gt;_To_&lt;Entity&gt;</c>——只断言正向被否决
    /// 会把「方向位读成双向」的错误实现放过。</para>
    /// </summary>
    [Fact]
    public void directional_ignore_ctorparam_direction_aware()
    {
        const string source = """
            using NCMapper;
            using NCMapper.Attributes;
            public class IpR4Entity
            {
                public int Id { get; set; }
                public string Secret { get; set; } = "";
                public IpR4Entity(string secret) { Secret = secret; }
            }
            public class IpR4Dto
            {
                public int Id { get; set; }

                [MapIgnore(Direction.ToDto)]
                public string Secret { get; set; } = "";

                public IpR4Dto(string secret) { Secret = secret; }
            }

            [MapperConfig]
            public class IpR4Mapper
            {
                public static void Configure(FluentMappingConfig cfg)
                {
                    cfg.For<IpR4Entity, IpR4Dto>()
                       .MapCtorParam("secret", s => s.Secret);
                }
            }
            """;

        var result = TestHelper.GenerateMapper(source);

        // 正向（ToDto 方向命中忽略）→ 绑定被否决
        var forward = result.Methods["Map_IpR4Entity_To_IpR4Dto"][0].Body;
        Assert.DoesNotContain("src.Secret", forward);
        Assert.Contains("new IpR4Dto(null)", forward);

        // 反向（ToEntity 方向不命中）→ 绑定照常生效（防把方向性忽略误判为双向）
        Assert.True(result.Methods.ContainsKey("Map_IpR4Dto_To_IpR4Entity"),
            "应生成反向映射方法 Map_IpR4Dto_To_IpR4Entity（方向性忽略的反向观测载体）");
        var reverse = result.Methods["Map_IpR4Dto_To_IpR4Entity"][0].Body;
        Assert.Contains("src.Secret", reverse);
    }

    /// <summary>
    /// 无忽略标注 → 绑定照常生效（回归：否决判定不得误伤正常绑定）。
    /// </summary>
    [Fact]
    public void ctorparam_without_ignore_unaffected()
    {
        const string source = """
            using NCMapper;
            public class IpR5Entity
            {
                public int Id { get; set; }
                public string Secret { get; set; } = "";
            }
            public class IpR5Dto
            {
                public int Id { get; set; }
                public string Secret { get; set; } = "";
                public IpR5Dto(string secret) { Secret = secret; }
            }

            [MapperConfig]
            public class IpR5Mapper
            {
                public static void Configure(FluentMappingConfig cfg)
                {
                    cfg.For<IpR5Entity, IpR5Dto>()
                       .MapCtorParam("secret", s => s.Secret);
                }
            }
            """;

        var result = TestHelper.GenerateMapper(source);
        var body = result.Methods["Map_IpR5Entity_To_IpR5Dto"][0].Body;

        Assert.Contains("new IpR5Dto(src.Secret)", body);
        Assert.False(result.DiagnosticsByDescriptorId.ContainsKey("NCMAP056"),
            "无忽略标注的绑定不得报 NCMAP056。"
            + $"实际诊断: [{string.Join(", ", result.DiagnosticsByDescriptorId.Keys)}]");
    }

    // ================================================================
    // V-2：record 深拷贝构参路径
    // ================================================================

    /// <summary>
    /// record 深拷贝 + 构参同名 + 忽略 → 构参落默认值，产物属性为默认值（不拷贝）。
    /// </summary>
    [Fact]
    public void record_deepcopy_ctor_mapignore_default()
    {
        var src = new IpR6Dto(7, "classified");

        var copy = Mapper.DeepCopy(src)!;

        Assert.NotSame(src, copy);
        // 非忽略属性照常拷贝
        Assert.Equal(7, copy.Id);
        // 忽略属性不拷贝（落默认值，源值不复活）
        Assert.Null(copy.Secret);
    }

    /// <summary>
    /// required + 忽略 → 初始化器占位满足 required 契约，值保持默认（不拷贝）。
    /// </summary>
    [Fact]
    public void record_required_init_mapignore_placeholder()
    {
        var src = new IpR7Dto(11) { Secret = "classified" };

        var copy = Mapper.DeepCopy(src)!;

        Assert.NotSame(src, copy);
        Assert.Equal(11, copy.Id);
        Assert.Null(copy.Secret);
    }

    /// <summary>
    /// 有构参（record）与无构参（class）两条深拷贝路径对被忽略属性结果一致。
    /// <para>分叉修复判据：两条路径都「不拷贝」——任一漏判都会让忽略属性收到源值，
    /// 或让两条路径产出不同结果。</para>
    /// </summary>
    [Fact]
    public void record_deepcopy_ctor_vs_noctor_consistent()
    {
        var src = new IpR8Entity { Id = 21, Secret = "classified" };

        var ctorCopy = Mapper.DeepCopy(new IpR8Dto(21, "classified"))!;
        var noCtorCopy = Mapper.DeepCopy(new IpR8FlatDto { Id = 21, Secret = "classified" })!;

        Assert.Equal(21, ctorCopy.Id);
        Assert.Equal(21, noCtorCopy.Id);
        // 两条路径一致：忽略属性均为默认值（源值 "classified" 不得出现）
        Assert.Null(ctorCopy.Secret);
        Assert.Null(noCtorCopy.Secret);
        Assert.NotEqual(src.Secret, ctorCopy.Secret);
        Assert.NotEqual(src.Secret, noCtorCopy.Secret);
    }

    /// <summary>
    /// 构参表达式复用表不得复活占位：构参覆盖 + required + 忽略的成员，初始化器条目
    /// 仍是默认占位而非源值拷贝。
    /// <para>复用表若登记了被忽略成员的构参表达式，required 初始化器会把它原样重写回
    /// 产物——「构参落占位」被静默撤销，故本用例从产物侧锁定。</para>
    /// </summary>
    [Fact]
    public void ctorarg_reuse_table_excludes_ignored()
    {
        const string source = """
            using NCMapper;
            using NCMapper.Attributes;
            public class IpR9Entity
            {
                public int Id { get; set; }
                public string Secret { get; set; } = "";
            }

            [MapFrom(typeof(IpR9Entity))]
            public class IpR9Dto
            {
                public int Id { get; set; }

                [MapIgnore]
                public required string Secret { get; set; }

                public IpR9Dto(string secret) { Secret = secret; }
            }
            """;

        var result = TestHelper.GenerateMapper(source);

        Assert.True(result.Methods.ContainsKey("DeepCopy_IpR9Dto"),
            "应生成 DeepCopy_IpR9Dto 方法（record 构参路径载体）");
        var body = result.Methods["DeepCopy_IpR9Dto"][0].Body;

        // 构参实参与 required 初始化器均不得取源值（复用表未登记被忽略成员）
        Assert.DoesNotContain("src.Secret", body);
        // required 契约仍由初始化器条目满足（排除会导致 CS9035 复发）
        Assert.Contains("Secret = ", body);
    }

    /// <summary>
    /// 方向性忽略 + 目标属性无同名源 + 显式绑定 → 绑定被否决（形参落默认值）并报 NCMAP056。
    /// <para>该形态的属性因同名源缺失走 NCMAP001 豁免路径直接返回、不建属性映射，
    /// 否决事实只存在于采集期记录的忽略名集——判定面须读名集而非属性映射，
    /// 否则绑定会静默拿到源值（忽略意图被绕过）。</para>
    /// </summary>
    [Fact]
    public void directional_ignore_without_same_name_source_still_vetoes()
    {
        const string source = """
            using NCMapper;
            using NCMapper.Attributes;
            public class IpR10Entity
            {
                public int Id { get; set; }
                public string Other { get; set; } = "";
            }
            public class IpR10Dto
            {
                public int Id { get; set; }
                public string Secret { get; set; } = "";
                public IpR10Dto(string secret) { Secret = secret; }
            }

            [MapperConfig]
            public class IpR10Mapper
            {
                public static void Configure(FluentMappingConfig cfg)
                {
                    // Fluent 通道不读特性级 [MapIgnore]，方向性忽略须用 .Ignore(Direction)
                    cfg.For<IpR10Entity, IpR10Dto>()
                       .MapCtorParam("secret", s => s.Other)
                       .Member(d => d.Secret).Ignore(Direction.ToDto);
                }
            }
            """;

        var result = TestHelper.GenerateMapper(source);
        var body = result.Methods["Map_IpR10Entity_To_IpR10Dto"][0].Body;

        // 否决生效：构参不接收绑定源值，落类型默认值
        Assert.DoesNotContain("src.Other", body);
        Assert.Contains("new IpR10Dto(null)", body);
        // 否决可见化
        Assert.True(result.DiagnosticsByDescriptorId.ContainsKey("NCMAP056"),
            "无同名源的方向性忽略形态，绑定被否决时仍应报 NCMAP056。"
            + $"实际诊断: [{string.Join(", ", result.DiagnosticsByDescriptorId.Keys)}]");
    }
}

// ================================================================
// V-2 深拷贝语义模型（本程序集内真实参与编译，生成腿注册委托）
// ================================================================

/// <summary>V-2 模型源 — record 构参同名属性的映射来源。</summary>
public class IpR6Entity
{
    /// <summary>标识。</summary>
    public int Id { get; set; }

    /// <summary>敏感值（不得出现在拷贝产物中）。</summary>
    public string Secret { get; set; } = "";
}

/// <summary>
/// V-2 深拷贝模型 — record 构参同名属性被双向忽略（构参落默认值）。
/// </summary>
/// <param name="Id">非忽略属性（照常拷贝）</param>
/// <param name="Secret">忽略属性（不拷贝，落默认值）</param>
[MapFrom(typeof(IpR6Entity))]
public record IpR6Dto(int Id, [property: MapIgnore] string? Secret);

/// <summary>V-2 模型源 — required 成员映射来源。</summary>
public class IpR7Entity
{
    /// <summary>标识。</summary>
    public int Id { get; set; }

    /// <summary>敏感值（不得出现在拷贝产物中）。</summary>
    public string Secret { get; set; } = "";
}

/// <summary>
/// V-2 深拷贝模型 — required 成员被双向忽略（构参不覆盖，初始化器占位满足契约）。
/// </summary>
/// <param name="Id">非忽略属性（构参覆盖）</param>
[MapFrom(typeof(IpR7Entity))]
public record IpR7Dto(int Id)
{
    /// <summary>required + 忽略：初始化器占位满足契约，值保持默认。</summary>
    [MapIgnore]
    public required string? Secret { get; init; }
}

/// <summary>V-2 模型源 — 有构参 / 无构参两路径的共同来源。</summary>
public class IpR8Entity
{
    /// <summary>标识。</summary>
    public int Id { get; set; }

    /// <summary>敏感值（不得出现在拷贝产物中）。</summary>
    public string Secret { get; set; } = "";
}

/// <summary>
/// V-2 深拷贝模型 — record 构参路径（无公共无参构造）。
/// </summary>
/// <param name="Id">非忽略属性</param>
/// <param name="Secret">忽略属性</param>
[MapFrom(typeof(IpR8Entity))]
public record IpR8Dto(int Id, [property: MapIgnore] string? Secret);

/// <summary>
/// V-2 深拷贝模型 — 无参构造路径（与 record 路径对照）。
/// </summary>
[MapFrom(typeof(IpR8Entity))]
public class IpR8FlatDto
{
    /// <summary>非忽略属性。</summary>
    public int Id { get; set; }

    /// <summary>忽略属性（不拷贝，落默认值）。</summary>
    [MapIgnore]
    public string? Secret { get; set; }
}
