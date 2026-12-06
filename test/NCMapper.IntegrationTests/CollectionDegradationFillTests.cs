// W-4（TB-20261206-01）：集合降级文案诚实化 + 异名失配 Trace。
// 缺陷形态（方案书 20261205-001 证据 6/11，R-4 判定点修正）：
//   DTO 带 List<子Dto> 时，FreeSql 降级走「实体查询 + Include + 内存映射」——
//   而内存映射按 **DTO 属性名 == 实体导航名** 匹配填充。于是三种失败形态全部静默：
//     ① 属性名与实体导航不一致 → 查了子表却填不进（2 条 SQL 换 0 条结果）；
//     ② 实体根本没这个导航     → 压根不查（仅 1 条主表 SQL）；
//     ③ 旧降级文案只说「不支持集合子查询投影」，用户读到后仍不知道降级之后填不填得上、
//        填不上该怎么办。
// 本卡只做两件事：文案如实化 + 异名/无导航两种形态留痕（**不修填充行为**，那是 nonGoal）。
// 断言方向：
//   · 降级 reason 含「按 DTO 属性名与实体导航名匹配」与「异名」（文案如实性）；
//   · 三处文案点（顶层 / 嵌套集合元素 / 嵌套集合导航）共用同一单点，文本一致；
//   · 异名场景 Trace 含 DTO 属性名与实体导航名（R-4：判定点必须是 navKey 之后的失配判定，
//     不是 navProp == null 分支——异名场景导航是按类型找到的，走不到 null）；
//   · 同名场景不产生该 Trace（防刷屏）；
//   · 实体无导航场景仍有 Trace（null 分支并用）。
// 隔离范式：本程序集 AssemblyInfo 已全局 [assembly: Parallelization(Mode = ParallelMode.None)]，
// 故**不加** [Collection]（"PipelineGlobalState" 的 CollectionDefinition 不在本程序集内，
// 加了会编译失败）；构造函数与 Dispose 各调 Mapper.ClearCache() + GlobalMapConfig.ResetForTests()。
using System.IO;
using NCMapper;
using NCMapper.Attributes;
using NCMapper.FreeSql;
using NCMapper.Internal;
using NCMapper.Runtime;
using Xunit;

namespace NCMapper.IntegrationTests;

/// <summary>
/// W-4 回归族：集合降级文案如实性 + 异名失配 / 无导航留痕。
/// <para>Trace 断言走 <c>NavigationTreeCollector.Collect</c> 直调（不经 ORM 查询）——
/// 本卡改的就是收集器内部的判定点，直调是最短的判别路径；ORM 端到端行为由既有
/// FreeSql 集成测试族覆盖。</para>
/// </summary>
public class CollectionDegradationFillTests : IDisposable
{
    /// <summary>
    /// 测试前重置全局配置冻结状态与运行时缓存（GlobalMapConfig 为进程级单实例）。
    /// </summary>
    public CollectionDegradationFillTests()
    {
        Mapper.ClearCache();
        GlobalMapConfig.ResetForTests();
    }

    /// <summary>
    /// 测试后同样清理 —— 防止冻结配置与导航树/降级缓存残留污染其他测试类。
    /// </summary>
    public void Dispose()
    {
        Mapper.ClearCache();
        GlobalMapConfig.ResetForTests();
    }

    // ══════════════════════════ fixture ══════════════════════════

    /// <summary>子表实体（日志行）。</summary>
    public class LogEntity
    {
        public int Id { get; set; }

        public string Content { get; set; } = "";
    }

    /// <summary>主表实体 —— 导航属性名为 <c>Logs</c>。</summary>
    public class TaskEntity
    {
        public int Id { get; set; }

        public string Title { get; set; } = "";

        public List<LogEntity> Logs { get; set; } = new();
    }

    /// <summary>无任何导航的实体 —— 用于「实体完全没有该类型导航」形态（证据 6 形态 D）。</summary>
    public class LonelyTaskEntity
    {
        public int Id { get; set; }

        public string Title { get; set; } = "";
    }

    /// <summary>子表 DTO（同名形态）。</summary>
    [MapFrom(typeof(LogEntity))]
    public class LogDto
    {
        public int Id { get; set; }

        public string Content { get; set; } = "";
    }

    /// <summary>主表 DTO —— 集合属性名与实体导航**同名**（<c>Logs</c>）。</summary>
    [MapFrom(typeof(TaskEntity))]
    public class TaskSameNameDto
    {
        public int Id { get; set; }

        public string Title { get; set; } = "";

        public List<LogDto> Logs { get; set; } = new();
    }

    /// <summary>主表 DTO —— 集合属性名与实体导航**异名**（<c>RecentLogs</c> ← <c>Logs</c>）。</summary>
    [MapFrom(typeof(TaskEntity))]
    public class TaskRenamedDto
    {
        public int Id { get; set; }

        public string Title { get; set; } = "";

        public List<LogDto> RecentLogs { get; set; } = new();
    }

    /// <summary>主表 DTO —— 指向一个**没有任何导航**的实体（形态 D）。</summary>
    [MapFrom(typeof(LonelyTaskEntity))]
    public class LonelyTaskDto
    {
        public int Id { get; set; }

        public string Title { get; set; } = "";

        public List<LogDto> Logs { get; set; } = new();
    }

    // ══════════════════════════ 辅助 ══════════════════════════

    /// <summary>
    /// Trace 捕获夹具 —— 打开 <see cref="MapTracer.GloballyEnabled"/> 并把输出重定向到内存流，
    /// 释放时恢复原值（照 C10ActionLabelTraceTests / EFCoreSingleDowngradeContractTests 先例）。
    /// </summary>
    private sealed class TraceScope : IDisposable
    {
        /// <summary>捕获到的 Trace 文本。</summary>
        public StringWriter Writer { get; } = new();

        private readonly bool _prevEnabled;

        private readonly TextWriter _prevOutput;

        /// <summary>打开 Trace 并接管输出。</summary>
        public TraceScope()
        {
            _prevEnabled = MapTracer.GloballyEnabled;
            _prevOutput = MapTracer.GlobalOutput;
            MapTracer.GloballyEnabled = true;
            MapTracer.GlobalOutput = Writer;
        }

        /// <summary>恢复 Trace 原状态。</summary>
        public void Dispose()
        {
            MapTracer.GloballyEnabled = _prevEnabled;
            MapTracer.GlobalOutput = _prevOutput;
        }
    }

    /// <summary>
    /// 清空导航树收集器缓存 —— 收集结果按 (源,目标) 缓存，
    /// 同名/异名/无导航三个夹具共用同一 (TaskEntity, ...) 源，必须逐用例清。
    /// </summary>
    private static void ClearCollectorCaches()
    {
        NavigationTreeCollector.ClearCache();
        FreeSqlDegradationDetector.ClearCache();
    }

    // ══════════════════════════ 文案如实性 ══════════════════════════

    /// <summary>
    /// AC-1：集合降级 reason 含「按 DTO 属性名与实体导航名匹配」与「异名」——
    /// 用户读到后能知道「降级之后子表怎么填、填不上该配什么」。
    /// </summary>
    [Fact]
    public void Reason_MentionsNameMatching()
    {
        ClearCollectorCaches();

        var needs = FreeSqlDegradationDetector.NeedsDegradation(
            typeof(TaskEntity), typeof(TaskSameNameDto), out var reason);

        Assert.True(needs, "含集合导航属性 → FreeSql 必须降级（本卡不改降级判定，只改文案）");
        Assert.Contains("按 DTO 属性名与实体导航名匹配", reason);
        Assert.Contains("异名", reason);
        // 旧文案残留判据：不得再只说「不支持集合子查询投影」而无任何填充说明
        Assert.DoesNotContain("FreeSql 不支持集合子查询投影", reason);
    }

    /// <summary>
    /// AC-2：三处文案点（顶层 <c>RunExtraChecks</c> / 嵌套集合元素 / 嵌套集合导航）已统一到同一单点 ——
    /// 三处产出的文案必须逐字一致，且都含新增说明。
    /// <para><b>为什么嵌套两臂要用反射直调</b>：<c>isCollectionElement=true</c> 这一臂在
    /// <c>NeedsDegradation</c> 的公开路径上不可达——任何「目标类型自身含集合导航」的形态都会先被
    /// 顶层 <c>HasCollectionNavigation</c>（站点 1）拦截返回，根本走不到嵌套臂。要独立验证该臂的
    /// 文案，只能直调受保护方法 <c>RunNestedCollectionChecks</c>（经 InternalsVisibleTo 可见，
    /// 但它是 protected，故用反射取实例 + Invoke）。这与「AC-2 要求三处均已改」的意图一致：
    /// 逐站点验证文案，而不是只验最外层。</para>
    /// </summary>
    [Fact]
    public void AllThreeReasonSitesUpdated()
    {
        ClearCollectorCaches();

        // 期望后缀（三处共用 CollectionNavigationReason 的正文部分）
        const string expectedSuffix =
            " 含集合导航属性：FreeSql 无法在单条 SQL 内翻译集合子查询，"
            + "改走「实体查询 + Include + 内存映射」；子表按 DTO 属性名与实体导航名匹配填充，"
            + "异名集合属性需配 [MapProperty] 否则留空";

        // ── 站点 1：顶层 RunExtraChecks（目标类型自身含集合导航）──
        var topNeeds = FreeSqlDegradationDetector.NeedsDegradation(
            typeof(TaskEntity), typeof(TaskSameNameDto), out var topReason);
        Assert.True(topNeeds);
        Assert.StartsWith($"目标类型 {nameof(TaskSameNameDto)}", topReason);
        Assert.EndsWith(expectedSuffix, topReason);

        // ── 站点 2 / 3：嵌套两臂，反射直调 RunNestedCollectionChecks ──
        var instanceField = typeof(FreeSqlDegradationDetector).GetField(
            "Instance", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
        Assert.NotNull(instanceField);
        var instance = instanceField!.GetValue(null);
        Assert.NotNull(instance);

        var nestedMethod = typeof(FreeSqlDegradationDetector).GetMethod(
            "RunNestedCollectionChecks",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        Assert.NotNull(nestedMethod);

        // 站点 2（isCollectionElement=true）：集合元素即降级
        var elementArgs = new object?[] { typeof(LeafDto), typeof(LeafEntity), true, null };
        var elementHit = (bool)nestedMethod!.Invoke(instance, elementArgs)!;
        var elementReason = (string)elementArgs[3]!;
        Assert.True(elementHit, "集合元素即降级（站点 2 可达性先验）");
        Assert.StartsWith($"嵌套 DTO {nameof(LeafDto)}", elementReason);
        Assert.EndsWith(expectedSuffix, elementReason);

        // 站点 3（isCollectionElement=false + HasCollectionNavigation）：嵌套 DTO 含集合导航
        var navArgs = new object?[] { typeof(MidDto), typeof(MidEntity), false, null };
        var navHit = (bool)nestedMethod.Invoke(instance, navArgs)!;
        var navReason = (string)navArgs[3]!;
        Assert.True(navHit, "嵌套 DTO 含集合导航 → 必须降级（站点 3 可达性先验）");
        Assert.StartsWith($"嵌套 DTO {nameof(MidDto)}", navReason);
        Assert.EndsWith(expectedSuffix, navReason);

        // 三处正文逐字一致（同一单点，仅 owner 前缀不同）
        Assert.Equal(
            topReason.Replace($"目标类型 {nameof(TaskSameNameDto)}", "<OWNER>"),
            elementReason.Replace($"嵌套 DTO {nameof(LeafDto)}", "<OWNER>"));
        Assert.Equal(
            elementReason.Replace($"嵌套 DTO {nameof(LeafDto)}", "<OWNER>"),
            navReason.Replace($"嵌套 DTO {nameof(MidDto)}", "<OWNER>"));
    }

    // ══════════════════════════ 嵌套站点 fixture ══════════════════════════

    /// <summary>嵌套子实体的子实体（第三层）。</summary>
    public class LeafEntity
    {
        public int Id { get; set; }

        public string Tag { get; set; } = "";
    }

    /// <summary>嵌套子实体 —— 自身含集合导航（站点 3 载体）。</summary>
    public class MidEntity
    {
        public int Id { get; set; }

        public string Name { get; set; } = "";

        public List<LeafEntity> Leaves { get; set; } = new();
    }

    /// <summary>外层实体 —— 引用 MidEntity。</summary>
    public class OuterEntity
    {
        public int Id { get; set; }

        public MidEntity Mid { get; set; } = new();

        public List<MidEntity> Mids { get; set; } = new();
    }

    /// <summary>叶子 DTO。</summary>
    [MapFrom(typeof(LeafEntity))]
    public class LeafDto
    {
        public int Id { get; set; }

        public string Tag { get; set; } = "";
    }

    /// <summary>中间 DTO —— 自身含集合导航（站点 3：嵌套 DTO 含集合导航）。</summary>
    [MapFrom(typeof(MidEntity))]
    public class MidDto
    {
        public int Id { get; set; }

        public string Name { get; set; } = "";

        public List<LeafDto> Leaves { get; set; } = new();
    }

    /// <summary>外层 DTO（引用形态）—— 经 MidDto 命中站点 3。</summary>
    [MapFrom(typeof(OuterEntity))]
    public class OuterDto
    {
        public int Id { get; set; }

        public MidDto Mid { get; set; } = new();
    }

    /// <summary>外层 DTO（集合形态）—— 经集合元素 MidDto 命中站点 2。</summary>
    [MapFrom(typeof(OuterEntity))]
    public class OuterListDto
    {
        public int Id { get; set; }

        public List<MidDto> Mids { get; set; } = new();
    }

    // ══════════════════════════ Trace 留痕 ══════════════════════════

    /// <summary>
    /// AC-3：异名场景 Trace 可见，且含 DTO 属性名与实体导航名两侧。
    /// <para>这是 R-4 修正的核心判定点：<c>ResolveNavigationProperty</c> 按**元素类型**解析，
    /// 异名场景下导航照样能被找到（Include 成功、子表能查到数据），失败发生在内存映射按属性名
    /// 匹配那一步——所以判定点必须在 <c>navKey = navProp.Name</c> 之后，不能在
    /// <c>navProp == null</c> 分支（那里走不到）。</para>
    /// </summary>
    [Fact]
    public void RenamedCollection_EmitsTraceWithBothNames()
    {
        ClearCollectorCaches();

        using var scope = new TraceScope();
        _ = NavigationTreeCollector.Collect(typeof(TaskEntity), typeof(TaskRenamedDto));
        var trace = scope.Writer.ToString();

        Assert.Contains(nameof(TaskRenamedDto.RecentLogs), trace);
        Assert.Contains("Logs", trace);
        Assert.Contains("名称不一致", trace);
    }

    /// <summary>
    /// AC-4（负向）：同名场景**不**产生该失配 Trace（防刷屏）。
    /// </summary>
    [Fact]
    public void SameName_NoMismatchTrace()
    {
        ClearCollectorCaches();

        using var scope = new TraceScope();
        _ = NavigationTreeCollector.Collect(typeof(TaskEntity), typeof(TaskSameNameDto));
        var trace = scope.Writer.ToString();

        Assert.DoesNotContain("名称不一致", trace);
    }

    /// <summary>
    /// AC-5：实体完全没有该类型导航时仍有 Trace（null 分支并用，证据 6 形态 D）。
    /// <para>此形态下 Include 无从生成、子表压根不会被查——与异名形态（查了填不进）
    /// 是两个不同的失败面，文案也不同，两者都要留痕。</para>
    /// </summary>
    [Fact]
    public void NoNavigation_EmitsTrace()
    {
        ClearCollectorCaches();

        using var scope = new TraceScope();
        _ = NavigationTreeCollector.Collect(typeof(LonelyTaskEntity), typeof(LonelyTaskDto));
        var trace = scope.Writer.ToString();

        Assert.Contains(nameof(LonelyTaskDto.Logs), trace);
        Assert.Contains("未找到对应导航属性", trace);
    }
}
