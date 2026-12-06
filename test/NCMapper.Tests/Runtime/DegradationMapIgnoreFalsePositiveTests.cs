// W-1（TB-20261206-01）：特性侧剥离 [MapIgnore] —— 属性级忽略不再触发 FreeSql 降级。
// 缺陷形态（方案书 20261205-001 证据 1/2/4）：FreeSqlDegradationDetector.HasGlobalIgnoredProperty
// 名为「全局忽略清单命中」，内部却调双层合并判定 PropertyMatcher.ShouldIgnore（含属性级 [MapIgnore]），
// 于是「投影已自行剔除该列」的正常声明被判成「投影无法排除忽略列」→ 降级为内存映射 →
// 实体整行读进内存（含 PlatformPassword / IdentityCard 等敏感列），比投影更不安全。
// 断言方向：
//     · [MapIgnore]（Both）/ [MapIgnore(ToDto)]：NeedsDegradation=false（正向——本次修复的主体）；
//     · [MapIgnore(ToEntity)]：不降级，且该属性仍在投影列内（方向不命中正向，应照常映射）；
//     · 负向：无 [MapIgnore] 但命中 IgnoreNames 清单 → 仍降级（锁定 W-3 落地前的行为）；
//     · 投影列不回归：Build<Student, StudentListDto> 恰好绑定 1 列且为 Name。
// 隔离范式（本仓 AssemblyInfo 已全局 [assembly: Parallelization(Mode = ParallelMode.None)]，
// 故不需要 [Collection] 标注——照抄 ProjectionGlobalConfigConsistencyTests 的 [Collection("PipelineGlobalState")
// 会因 NCMapper.Tests 内无该 CollectionDefinition 而编译/运行失败）：构造函数与 Dispose 各调一次
// Mapper.ClearCache() + GlobalMapConfig.ResetForTests()，清掉进程级冻结配置与全部运行时缓存。
using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using NCMapper;
using NCMapper.Attributes;
using NCMapper.FreeSql;
using NCMapper.Internal;
using NCMapper.Runtime;
using Xunit;

namespace NCMapper.Tests.Runtime;

/// <summary>
/// W-1 回归族：属性级 <c>[MapIgnore]</c> 不再触发 FreeSql 投影降级（误判修复锁定）。
/// <para>夹具全部为 private 嵌套类型——源生成器按 NCMAP011 跳过 non-public 类型，
/// 因此这些对**没有**编译期快照条目，降级判定走「三态③ miss → 特性扫描腿 + RunExtraChecks」
/// 的真实路径（正是本缺陷的触发面）。唯一例外是 ToEntity 用例：它需要「三态① 快照明细命中」
/// 路径来验证投影列不被剔除（兜底腿 <c>IsMapIgnoreDefined</c> 对方向是盲的，属既有不一致，
/// 方案书 AC-2 R-11 明确禁止用兜底腿断言方向语义），故该用例手工注册明细条目。</para>
/// </summary>
public class DegradationMapIgnoreFalsePositiveTests : IDisposable
{
    /// <summary>
    /// 测试前重置全局配置冻结状态与运行时缓存（测试隔离——GlobalMapConfig 为进程级单实例，
    /// 首次冻结后注册不同内容会抛 MapConfigurationException）。
    /// </summary>
    public DegradationMapIgnoreFalsePositiveTests()
    {
        Mapper.ClearCache();
        GlobalMapConfig.ResetForTests();
    }

    /// <summary>
    /// 测试后同样清理 —— 防止冻结配置与降级/投影缓存残留污染其他测试类。
    /// </summary>
    public void Dispose()
    {
        Mapper.ClearCache();
        GlobalMapConfig.ResetForTests();
    }

    // ══════════════════════════ fixture ══════════════════════════

    /// <summary>
    /// 学生实体 —— 含敏感列（PlatformPassword / IdentityCard），
    /// 用于验证「误降级会把整行读进内存」这一缺陷后果面。
    /// </summary>
    private class Student
    {
        public int Id { get; set; }

        public string Name { get; set; } = "";

        public string PlatformPassword { get; set; } = "";

        public string IdentityCard { get; set; } = "";

        public DateTime CreateTime { get; set; }
    }

    /// <summary>
    /// 列表 DTO（双向忽略形态）—— <c>[MapIgnore]</c> 默认 Direction.Both，
    /// 投影方向应剔除该列、且不构成降级依据。
    /// </summary>
    [MapFrom(typeof(Student))]
    private class StudentListDto
    {
        public string Name { get; set; } = "";

        [MapIgnore]
        public string PlatformPassword { get; set; } = "";
    }

    /// <summary>
    /// 列表 DTO（仅 ToDto 方向忽略）—— 投影方向（ToDto）命中忽略，同样不应降级。
    /// </summary>
    [MapFrom(typeof(Student))]
    private class StudentToDtoIgnoreDto
    {
        public string Name { get; set; } = "";

        [MapIgnore(Direction.ToDto)]
        public string PlatformPassword { get; set; } = "";
    }

    /// <summary>
    /// 列表 DTO（仅 ToEntity 方向忽略）—— 投影方向（ToDto）**不**命中忽略，
    /// 该属性应照常进入投影列，且不构成降级依据。
    /// </summary>
    [MapFrom(typeof(Student))]
    private class StudentToEntityIgnoreDto
    {
        public string Name { get; set; } = "";

        [MapIgnore(Direction.ToEntity)]
        public string PlatformPassword { get; set; } = "";
    }

    /// <summary>
    /// 列表 DTO（无 <c>[MapIgnore]</c>）—— 用于负向用例：仅靠 IgnoreNames 清单命中时
    /// 仍必须降级（锁定 W-3 落地前的行为）。
    /// </summary>
    [MapFrom(typeof(Student))]
    private class StudentGlobalIgnoreDto
    {
        public string Name { get; set; } = "";

        public string PlatformPassword { get; set; } = "";
    }

    // ══════════════════════════ 辅助 ══════════════════════════

    /// <summary>
    /// 构造一个目标属性信号槽（手工注册明细用）。
    /// </summary>
    /// <param name="name">目标属性名</param>
    /// <param name="hasIgnore">是否声明忽略</param>
    /// <param name="ignoreDirection">忽略方向（0=Both,1=ToDto,2=ToEntity）</param>
    /// <returns>目标属性信号槽</returns>
    private static RuntimeTargetPropertySlot Slot(string name, bool hasIgnore = false, int ignoreDirection = 0)
        => new()
        {
            Name = name,
            TypeName = "string",
            TypeRef = typeof(string),
            HasMapIgnore = hasIgnore,
            MapIgnoreDirection = ignoreDirection,
        };

    /// <summary>
    /// 构造一条属性映射明细（目标属性 ← 同名源属性）。
    /// </summary>
    /// <param name="target">目标属性名</param>
    /// <param name="hasIgnore">目标属性是否声明忽略</param>
    /// <param name="ignoreDirection">忽略方向（0=Both,1=ToDto,2=ToEntity）</param>
    /// <returns>属性映射明细</returns>
    private static RuntimePropertyMapping Pm(string target, bool hasIgnore = false, int ignoreDirection = 0)
        => new()
        {
            Target = Slot(target, hasIgnore, ignoreDirection),
            SourceName = target,
            SourcePathNames = new[] { target },
            SourcePropertyTypeName = "string",
            SourcePropertyTypeRef = typeof(string),
        };

    /// <summary>
    /// 提取投影表达式 <c>MemberInit</c> 的目标属性名序列（投影列清单）。
    /// </summary>
    /// <param name="expr">投影表达式</param>
    /// <returns>目标属性名列表（保持绑定顺序）</returns>
    private static List<string> BoundTargetNames<TSource, TTarget>(Expression<Func<TSource, TTarget>> expr)
        where TSource : class
        where TTarget : class
        => ((MemberInitExpression)expr.Body).Bindings.Select(b => b.Member.Name).ToList();

    // ══════════════════════════ 正向：三类方向都不降级 ══════════════════════════

    /// <summary>
    /// AC-1（W-1 主体）：<c>[MapIgnore]</c>（Direction.Both）的 DTO 在 FreeSql 下不降级。
    /// <para>修复前实红：HasGlobalIgnoredProperty 调双层判定 ShouldIgnore，属性级 [MapIgnore] 命中即
    /// return true → reason「目标类型 … 存在命中全局忽略清单的属性」→ 整行读进内存。</para>
    /// </summary>
    [Fact]
    public void FreeSql_MapIgnore_DoesNotDegrade()
    {
        var needs = FreeSqlDegradationDetector.NeedsDegradation(
            typeof(Student), typeof(StudentListDto), out var reason);

        Assert.False(needs,
            $"[MapIgnore]（Both）不构成降级依据——投影构建器自身已剔除该列（实际触发：{reason}）");
        Assert.DoesNotContain("全局忽略清单", reason);
    }

    /// <summary>
    /// AC-2a：<c>[MapIgnore(Direction.ToDto)]</c> 在投影方向（ToDto）命中忽略，同样不降级。
    /// </summary>
    [Fact]
    public void FreeSql_MapIgnore_ToDto_DoesNotDegrade()
    {
        var needs = FreeSqlDegradationDetector.NeedsDegradation(
            typeof(Student), typeof(StudentToDtoIgnoreDto), out var reason);

        Assert.False(needs,
            $"[MapIgnore(ToDto)] 在投影方向命中忽略，不构成降级依据（实际触发：{reason}）");
        Assert.DoesNotContain("全局忽略清单", reason);
    }

    /// <summary>
    /// AC-2b（方向感知的反向锚）：<c>[MapIgnore(Direction.ToEntity)]</c> 不降级，
    /// 且该属性**仍在投影列内**（方向不命中正向，应照常映射）。
    /// </summary>
    [Fact]
    public void FreeSql_MapIgnore_ToEntity_StillProjected()
    {
        // 三态① 明细命中路径（方案书 AC-2 R-11：不得用兜底腿断言方向语义——
        // ProjectionExpressionFactory.IsMapIgnoreDefined 对 Direction 是盲的）
        RuntimeSnapshotStore.Register(new RuntimeMapperMetadata
        {
            SourceType = typeof(Student),
            TargetType = typeof(StudentToEntityIgnoreDto),
            SourceTypeFqn = typeof(Student).FullName!,
            TargetTypeFqn = typeof(StudentToEntityIgnoreDto).FullName!,
            Channel = RuntimeMappingChannel.MapFrom,
            Properties = new[]
            {
                Pm(nameof(StudentToEntityIgnoreDto.Name)),
                Pm(nameof(StudentToEntityIgnoreDto.PlatformPassword), hasIgnore: true, ignoreDirection: 2),
            },
            AllTargetSlots = new[]
            {
                Slot(nameof(StudentToEntityIgnoreDto.Name)),
                Slot(nameof(StudentToEntityIgnoreDto.PlatformPassword), hasIgnore: true, ignoreDirection: 2),
            },
        });
        FreeSqlDegradationDetector.ClearCache();
        ProjectionExpressionFactory.ClearCache();

        var needs = FreeSqlDegradationDetector.NeedsDegradation(
            typeof(Student), typeof(StudentToEntityIgnoreDto), out var reason);
        Assert.False(needs,
            $"[MapIgnore(ToEntity)] 在投影方向不生效，不构成降级依据（实际触发：{reason}）");

        var bound = BoundTargetNames(FreeSqlProjectionBuilder.Build<Student, StudentToEntityIgnoreDto>());
        Assert.Contains(nameof(StudentToEntityIgnoreDto.PlatformPassword), bound);
        Assert.Contains(nameof(StudentToEntityIgnoreDto.Name), bound);
    }

    /// <summary>
    /// AC-2c（方向感知的判别位，防「有标注即跳过」的方向盲写法）：
    /// <c>[MapIgnore(Direction.ToEntity)]</c> 属性在投影方向不生效，因此它**仍然参与全局忽略判定**——
    /// 一旦它命中 <c>IgnoreNames</c> 清单，必须照旧降级。
    /// <para>为什么必须有这一条：前两条（AC-1/AC-2a）用 Both/ToDto 标注，方向盲的写法（只查
    /// 「有没有 [MapIgnore] 标注」而不查 Direction）同样会通过；本用例是该写法唯一会红的形态——
    /// 方向盲会把 ToEntity 标注也当成「投影已剔除该列」，从而对命中全局清单的敏感列放行（fail-open）。</para>
    /// </summary>
    [Fact]
    public void FreeSql_MapIgnore_ToEntity_GlobalIgnoreHit_StillDegrades()
    {
        Mapper.RegisterGeneratedConfig(
            new GeneratedMapConfig { IgnoreNames = [nameof(Student.PlatformPassword)] },
            "DegradationMapIgnoreFalsePositive");
        FreeSqlDegradationDetector.ClearCache();

        var needs = FreeSqlDegradationDetector.NeedsDegradation(
            typeof(Student), typeof(StudentToEntityIgnoreDto), out var reason);

        Assert.True(needs,
            "[MapIgnore(ToEntity)] 在投影方向不生效 → 该列仍在投影内 → 命中全局清单时仍须降级" +
            $"（方向盲写法会错误放行，实际触发：{reason}）");
        Assert.Contains("全局忽略清单", reason);
    }

    // ══════════════════════════ 负向：全局清单仍降级 ══════════════════════════

    /// <summary>
    /// AC-4（负向，锁定 W-3 落地前的行为）：无 <c>[MapIgnore]</c> 但命中 <c>IgnoreNames</c> 清单时
    /// 仍降级——本次修复只剥离属性级标注，不得顺带把全局清单判定也去掉。
    /// </summary>
    [Fact]
    public void FreeSql_GlobalIgnoreName_StillDegrades()
    {
        Mapper.RegisterGeneratedConfig(
            new GeneratedMapConfig { IgnoreNames = [nameof(Student.PlatformPassword)] },
            "DegradationMapIgnoreFalsePositive");
        FreeSqlDegradationDetector.ClearCache();

        var needs = FreeSqlDegradationDetector.NeedsDegradation(
            typeof(Student), typeof(StudentGlobalIgnoreDto), out var reason);

        Assert.True(needs,
            "命中全局忽略清单仍须降级（W-1 只剥离属性级 [MapIgnore]，不得连带剥掉全局清单判定）");
        Assert.Contains("全局忽略清单", reason);
    }

    // ══════════════════════════ 投影列不回归 ══════════════════════════

    /// <summary>
    /// AC-5：投影列不回归 —— <c>Build&lt;Student, StudentListDto&gt;()</c> 不得把忽略列绑成源实体字段。
    /// <para>这是 W-1 的安全前提：不降级之所以安全，是因为投影自己不会从源实体读该列；
    /// 本断言锁定「忽略列不参与源字段读取」，否则「不降级」就变成敏感列直接进 SQL。</para>
    /// <para><b>形态说明</b>：被忽略属性现在会绑一条<b>占位常量</b>（堵 FreeSql 根层隐式补列——
    /// 该规则下「DTO 有该属性且表达式未赋值」会自动把同名列加进 SELECT），故它仍出现在
    /// <c>MemberInit.Bindings</c> 里，但绑定的值不是源实体字段而是常量。判据因此从
    /// 「绑定列表不含该属性」改为「该属性未被绑成源字段」——前者会被占位绑定误伤，
    /// 后者才是真正要守的安全性质。<b>SQL 层的硬判据</b>由
    /// <c>FreeSqlColumnTrimTests</c> 用 AOP 抓实际执行的 SQL 覆盖，本用例只做表达式形态自检。</para>
    /// </summary>
    [Fact]
    public void FreeSql_MapIgnore_ProjectionDropsColumn()
    {
        var expr = FreeSqlProjectionBuilder.Build<Student, StudentListDto>();
        var init = Assert.IsType<MemberInitExpression>(expr.Body);

        // 正常列照常绑定源实体字段
        var nameBinding = Assert.IsType<MemberAssignment>(
            Assert.Single(init.Bindings, b => b.Member.Name == nameof(StudentListDto.Name)));
        Assert.IsAssignableFrom<MemberExpression>(nameBinding.Expression);

        // 忽略列不得绑成源实体字段（占位常量绑定是允许的形态）
        var ignoredBinding = Assert.IsType<MemberAssignment>(
            Assert.Single(init.Bindings, b => b.Member.Name == nameof(StudentListDto.PlatformPassword)));
        Assert.IsNotAssignableFrom<MemberExpression>(ignoredBinding.Expression);
        Assert.IsAssignableFrom<ConstantExpression>(ignoredBinding.Expression);
    }
}
