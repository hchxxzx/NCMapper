using System.Globalization;
using NCMapper.Attributes;
using Xunit;

namespace NCMapper.Tests.Runtime;

/// <summary>
/// 跨 ORM 体检统一入口测试 —— <see cref="Mapper.Validate()"/> 一次调用即覆盖所有已装 ORM 的降级判定。
/// <para>被测契约：核心库不引用任何 ORM 扩展包，各扩展包在静态构造里向核心登记判定器；
/// 核心在 <see cref="Mapper.Validate()"/> 的<b>两条返回腿</b>（源生成注册腿 / 运行时反射腿）
/// 出口统一 enrich，故两条腿都带 <see cref="MapValidationResult.OrmVerdicts"/>。</para>
/// <para>本类不加 [Collection]：NCMapper.Tests 已在 AssemblyInfo 里全局禁并行，只在构造与 Dispose
/// 各清一次缓存即可（Mapper.ClearCache 会清生成器注册表，故依赖生成器注册的用例显式重注册）。</para>
/// <para>报告级提示按解析时点的 UI 文化成文并随探测结果缓存，故断言中文措辞的用例先切文化再首次触发解析。</para>
/// </summary>
public class OrmValidationProbeTests : IDisposable
{
    /// <summary>
    /// 构造与 Dispose 均复位进程级状态：生成器注册表（层 1 结果来源）、全局映射配置（冻结单例）、
    /// ORM 探测面与探测缓存
    /// </summary>
    public OrmValidationProbeTests()
    {
        Mapper.ClearCache();
        GlobalMapConfig.ResetForTests();
        Mapper.OverrideOrmProbeAssemblies(null);
    }

    /// <summary>
    /// 用例结束复位，避免探测面或生成器注册被后续用例继承
    /// </summary>
    public void Dispose()
    {
        Mapper.OverrideOrmProbeAssemblies(null);
        Mapper.ClearCache();
        GlobalMapConfig.ResetForTests();
    }

    /// <summary>
    /// 文化作用域 — 提示文案随 <see cref="CultureInfo.CurrentUICulture"/> 切换语言，
    /// 断言中文措辞时固定文化，用后复原（防跨用例串扰）
    /// </summary>
    private sealed class CultureScope : IDisposable
    {
        /// <summary>原 CurrentCulture</summary>
        private readonly CultureInfo _originalCurrent = CultureInfo.CurrentCulture;

        /// <summary>原 CurrentUICulture</summary>
        private readonly CultureInfo _originalUi = CultureInfo.CurrentUICulture;

        /// <summary>
        /// 切到指定文化
        /// </summary>
        /// <param name="name">文化名（如 zh-CN / en-US）</param>
        public CultureScope(string name)
        {
            var culture = new CultureInfo(name);
            CultureInfo.CurrentCulture = culture;
            CultureInfo.CurrentUICulture = culture;
        }

        /// <summary>复原文化</summary>
        public void Dispose()
        {
            CultureInfo.CurrentCulture = _originalCurrent;
            CultureInfo.CurrentUICulture = _originalUi;
        }
    }

    /// <summary>
    /// 载体：源实体（无 [MapFrom]，仅作扫描目标）
    /// </summary>
    public sealed class ProbeEntity
    {
        /// <summary>主键</summary>
        public int Id { get; set; }

        /// <summary>名称</summary>
        public string Name { get; set; } = "";
    }

    /// <summary>
    /// 载体：DTO（带 [MapFrom]，供反射腿扫到）
    /// </summary>
    [MapFrom(typeof(ProbeEntity))]
    public sealed class ProbeDto
    {
        /// <summary>主键</summary>
        public int Id { get; set; }

        /// <summary>名称</summary>
        public string Name { get; set; } = "";
    }

    /// <summary>
    /// 层 1：源生成注册腿的每一行都带 ORM 结论，且含 FreeSql 键
    /// <para>本用例专测层 1——只在 <c>MapValidator.Validate()</c> 内 enrich 的写法会让本用例变红
    /// （层 1 在 <see cref="Mapper.Validate()"/> 里直接短路返回，不经过 MapValidator）。</para>
    /// </summary>
    [Fact]
    public void Layer1_SourceGenPath_HasOrmVerdicts()
    {
        // 层 1 生效前提：生成器注册表非空（构造里刚 ClearCache 过，须显式重注册真产物非模拟）
        Mapper.RegisterGeneratedValidate(NCMapper.Generated.GeneratedMapper.ValidateGenerated);

        var results = Mapper.Validate();

        Assert.True(results.Count > 0, "层 1 应返回生成器产出的验证行（注册表为空则说明走了层 2）");
        Assert.All(results, r => Assert.True(r.OrmVerdicts.ContainsKey("FreeSql"),
            $"每行都应带 FreeSql 的判定结论，实际键: [{string.Join(", ", r.OrmVerdicts.Keys)}]"));

        // 结论必须来自真实判定器而非占位：需要降级的行必然带非空原因
        var downgraded = results.Where(r => r.OrmVerdicts["FreeSql"].NeedsDowngrade).ToList();
        Assert.All(downgraded, r => Assert.False(string.IsNullOrWhiteSpace(r.OrmVerdicts["FreeSql"].Reason),
            "NeedsDowngrade 为 true 时原因不得为空"));
    }

    /// <summary>
    /// 多 ORM 并列：同一行的结论字典里同时出现 EFCore 与 FreeSql 两个键
    /// </summary>
    [Fact]
    public void MultiOrm_EFCore_FreeSql_BothPresent()
    {
        Mapper.RegisterGeneratedValidate(NCMapper.Generated.GeneratedMapper.ValidateGenerated);

        var results = Mapper.Validate();

        Assert.True(results.Count > 0, "前提：层 1 有验证行");
        Assert.All(results, r =>
        {
            Assert.True(r.OrmVerdicts.ContainsKey("EFCore"),
                $"缺 EFCore 键，实际: [{string.Join(", ", r.OrmVerdicts.Keys)}]");
            Assert.True(r.OrmVerdicts.ContainsKey("FreeSql"),
                $"缺 FreeSql 键，实际: [{string.Join(", ", r.OrmVerdicts.Keys)}]");
        });
    }

    /// <summary>
    /// 负向：探测面置空时不崩，且用提示区分「没装 ORM」与「装了但无需降级」
    /// </summary>
    [Fact]
    public void ProbeEmpty_NoThrow_NoticeEmitted()
    {
        using var scope = new CultureScope("zh-CN");
        Mapper.OverrideOrmProbeAssemblies(Array.Empty<string>());

        // 反射腿（显式指定程序集）：探测面为空时不得抛
        var results = Mapper.Validate(typeof(ProbeEntity).Assembly);

        Assert.True(results.Count > 0, "前提：指定程序集里能扫到 [MapFrom] 对");
        Assert.All(results, r => Assert.Empty(r.OrmVerdicts));
        Assert.All(results, r => Assert.Contains(r.Notices, n => n.Contains("未检测到 ORM 扩展包")));
    }

    /// <summary>
    /// 正向对照：恢复默认探测面后，同一工程的结论字典必须非空
    /// <para>与上一条成对：证明上一条的「空」来自探测面被置空，而不是 enrich 从未生效。</para>
    /// </summary>
    [Fact]
    public void ProbeRestored_VerdictsNonEmpty()
    {
        Mapper.OverrideOrmProbeAssemblies(Array.Empty<string>());
        var emptied = Mapper.Validate(typeof(ProbeEntity).Assembly);
        Assert.All(emptied, r => Assert.Empty(r.OrmVerdicts));

        // 换新探测面同时重置探测缓存——否则仍命中上一步的空结果
        Mapper.OverrideOrmProbeAssemblies(null);
        var restored = Mapper.Validate(typeof(ProbeEntity).Assembly);

        Assert.True(restored.Count > 0, "前提：指定程序集里能扫到 [MapFrom] 对");
        Assert.All(restored, r => Assert.NotEmpty(r.OrmVerdicts));
    }

    /// <summary>
    /// Dapper 呈现：Dapper 无表达式树投影，结论恒为需要降级且带原因
    /// </summary>
    [Fact]
    public void Dapper_AlwaysMemoryMapping()
    {
        var results = Mapper.Validate(typeof(ProbeEntity).Assembly);

        Assert.True(results.Count > 0, "前提：指定程序集里能扫到 [MapFrom] 对");
        Assert.All(results, r =>
        {
            Assert.True(r.OrmVerdicts.ContainsKey("Dapper"),
                $"缺 Dapper 键，实际: [{string.Join(", ", r.OrmVerdicts.Keys)}]");
            var verdict = r.OrmVerdicts["Dapper"];
            Assert.True(verdict.NeedsDowngrade, "Dapper 恒走内存映射，NeedsDowngrade 应为 true");
            Assert.False(string.IsNullOrWhiteSpace(verdict.Reason), "Dapper 降级应带原因");
        });
    }

    /// <summary>
    /// 层 2：反射腿（无生成器注册 / 显式指定程序集）同样带 ORM 结论
    /// </summary>
    [Fact]
    public void Layer2_ReflectionPath_HasOrmVerdicts()
    {
        // 清空层 1 注册表，强制走反射腿
        Mapper.RegisterGeneratedValidate(null);

        var results = Mapper.Validate(typeof(ProbeEntity).Assembly);

        Assert.True(results.Count > 0, "反射腿应扫到本程序集的 [MapFrom] 对");
        Assert.All(results, r =>
        {
            Assert.True(r.OrmVerdicts.ContainsKey("FreeSql"),
                $"反射腿每行都应带 FreeSql 键，实际: [{string.Join(", ", r.OrmVerdicts.Keys)}]");
            Assert.True(r.OrmVerdicts.ContainsKey("EFCore"),
                $"反射腿每行都应带 EFCore 键，实际: [{string.Join(", ", r.OrmVerdicts.Keys)}]");
        });
    }

    /// <summary>
    /// 提示与结论的一致性：装了 ORM 时不得同时给出「未检测到」提示
    /// <para>防「有结论也说没装」的自相矛盾报告，与 AC-3 的判据互补。</para>
    /// </summary>
    [Fact]
    public void VerdictsPresent_NoNotDetectedNotice()
    {
        using var scope = new CultureScope("zh-CN");
        var results = Mapper.Validate(typeof(ProbeEntity).Assembly);

        Assert.True(results.Count > 0, "前提：指定程序集里能扫到 [MapFrom] 对");
        Assert.All(results, r =>
        {
            Assert.NotEmpty(r.OrmVerdicts);
            Assert.DoesNotContain(r.Notices, n => n.Contains("未检测到 ORM 扩展包"));
        });
    }
}
