// W-7（TB-20261206-01）：收口闸的反例替身验证。
//
// 目的：不修改任何生产代码（src/ 冻结——评审结论已绑定被审文件哈希），
// 用**测试内私有替身**构造「应当被判出来」与「不应当被判出来」的成对反例，
// 断言判定器在两个方向上都给出正确结论。这证明判定器不是恒真/恒假的空壳，
// 而是真的按输入形态区分。
//
// 三个反例族：
//   A. 投影列裁剪（FreeSqlProjectionBuilder.Build 的 MemberInit 绑定形态）
//      A-1 正例：DTO 上标了 [MapIgnore] 的属性 —— 绑定必须是**占位常量**（不读源实体字段）。
//      A-2 **反例对象**：同一形状、仅去掉 [MapIgnore] 豁免标记的测试内私有 DTO ——
//          绑定必须变成源实体字段（src.Secret），即该反例被**正确报出**为「读源列」。
//          A-1 与 A-2 是同一夹具的成对形态，唯一差别就是那个豁免标记：
//          去掉它结论就翻转，证明判据真的挂在标记上，不是恒真/恒假的空壳。
//      A-3 降级判定正向锚：含集合导航的 DTO —— FreeSqlDegradationDetector 必须**降级**且
//          reason 命中集合文案，证明降级判定器同样能报出真·必降形态。
//      说明（如实记录当前交付态）：降级层面 [MapIgnore] 与全局忽略清单**都不再**触发降级
//          （W-1 剥离标注 / W-3 退役清单检查），故该标记的实际作用点已下移到投影列裁剪——
//          本族因此按投影绑定形态设判据。
//   B. 豁免位精确对（PropertyIgnoreChecker.HasOverrideIgnore）
//      B-1 反例：无 [MapFrom] 锚的 Fluent DTO，豁免位只在快照里 —— 带源类型时必须读到 true。
//      B-2 反例：同一目标属性，但换成**另一个**源类型（该源未声明豁免）—— 必须读到 false。
//          B-1 + B-2 一起把「精确对」与「按属性名全局并集」区分开：并集口径会把 B-2 也读成 true。
//   C. 跨 ORM 体检出口（Mapper.Validate().OrmVerdicts）
//      C-1 反例：把 ORM 探测面置空 —— 期望结论字典为空 + 出现「未检测到 ORM 扩展包」提示。
//      C-2 对照：恢复默认探测面 —— 期望结论字典非空、提示消失。
//          C-1 证明 enrich 真的在跑（不是恒给结论），C-2 证明 C-1 的「空」来自探测面被置空。
//
// 隔离范式：本仓 AssemblyInfo 已全局禁并行（[assembly: Parallelization(Mode = ParallelMode.None)]），
// 故不加 [Collection]（NCMapper.Tests 无 "PipelineGlobalState" 的定义，加了会编译失败）。
// 构造与 Dispose 各调一次 Mapper.ClearCache() + GlobalMapConfig.ResetForTests()。
using System.Globalization;
using System.Linq.Expressions;
using System.Reflection;
using NCMapper.Attributes;
using NCMapper.FreeSql;
using NCMapper.Runtime;
using Xunit;

namespace NCMapper.Tests.Runtime;

/// <summary>
/// W-7 收口闸：用测试内替身做反例验证（不改生产代码）。
/// <para><b>为什么必须是替身而不是改 src</b>：本卡排在统一评审之后，
/// 评审结论已绑定被审文件的哈希；改任何 <c>src/</c> 文件都会让那份结论作废。
/// 因此反例一律在本文件内以私有类型 + 手工快照注册的方式构造。</para>
/// <para><b>判据方向</b>：每条反例都成对出现（应当命中的 / 不应当命中的），
/// 单条恒真或恒假的实现无法同时通过一对。</para>
/// </summary>
public class ReverseCaseProbeTests : IDisposable
{
    /// <summary>
    /// 构造时复位进程级状态：运行时快照注册表、降级判定缓存、全局映射配置冻结单例、ORM 探测面。
    /// <para>GlobalMapConfig 是进程级单实例，首次冻结后注册不同内容会抛
    /// <see cref="MapConfigurationException"/>，故每个用例前后都要 ResetForTests。</para>
    /// </summary>
    public ReverseCaseProbeTests()
    {
        ResetAll();
    }

    /// <summary>
    /// 用例结束后同样复位 —— 防止手工快照与冻结配置泄漏到后续用例。
    /// </summary>
    public void Dispose()
    {
        ResetAll();
    }

    /// <summary>
    /// 统一的复位动作：全部缓存 + 全局配置 + ORM 探测面（探测面被 C-1 改过）。
    /// </summary>
    private static void ResetAll()
    {
        Mapper.OverrideOrmProbeAssemblies(null);
        Mapper.ClearCache();
        GlobalMapConfig.ResetForTests();
    }

    // ══════════════════════════ 替身夹具 ══════════════════════════

    /// <summary>
    /// 反例实体 —— 含一个敏感列 <c>Secret</c>（将进入全局忽略清单）。
    /// </summary>
    private class ProbeStaff
    {
        /// <summary>
        /// 主键
        /// </summary>
        public int Id { get; set; }

        /// <summary>

        /// 名称

        /// </summary>
        public string Name { get; set; } = "";

        /// <summary>

        /// 敏感列（全局忽略清单的目标）

        /// </summary>
        public string Secret { get; set; } = "";
    }

    /// <summary>
    /// 反例 DTO（正确形态）：<c>Secret</c> 标注 <c>[MapIgnore]</c> ——
    /// 投影构建器会自行剔列，因此**不构成**降级依据。
    /// </summary>
    [MapFrom(typeof(ProbeStaff))]
    private class ProbeDtoWithIgnore
    {
        /// <summary>
        /// 主键
        /// </summary>
        public int Id { get; set; }

        /// <summary>

        /// 名称

        /// </summary>
        public string Name { get; set; } = "";

        /// <summary>

        /// 敏感列（属性级忽略）

        /// </summary>
        [MapIgnore]
        public string Secret { get; set; } = "";
    }

    /// <summary>
    /// 反例 DTO（故意做错的对照形态）：把 <c>[MapIgnore]</c> 去掉，
    /// 同一属性变成普通属性。形状与 <see cref="ProbeDtoWithIgnore"/> 完全一致，
    /// 唯一的差别就是那个豁免标记 —— 用于证明判定结论不由该标记驱动。
    /// </summary>
    [MapFrom(typeof(ProbeStaff))]
    private class ProbeDtoWithoutIgnore
    {
        /// <summary>
        /// 主键
        /// </summary>
        public int Id { get; set; }

        /// <summary>

        /// 名称

        /// </summary>
        public string Name { get; set; } = "";

        /// <summary>

        /// 敏感列（无属性级忽略）

        /// </summary>
        public string Secret { get; set; } = "";
    }

    /// <summary>
    /// 集合元素 DTO（带 <c>[MapFrom]</c>）—— 用于构造「真·必降形态」的正向锚。
    /// </summary>
    [MapFrom(typeof(ProbeLine))]
    private class ProbeLineDto
    {
        /// <summary>
        /// 行号
        /// </summary>
        public int No { get; set; }
    }

    /// <summary>
    /// 集合元素实体。
    /// </summary>
    private class ProbeLine
    {
        /// <summary>
        /// 行号
        /// </summary>
        public int No { get; set; }
    }

    /// <summary>
    /// 含集合导航的 DTO —— FreeSql 无法在单条 SQL 内翻译集合子查询，**必须**降级。
    /// 这是 A 族的正向锚：证明 A-1/A-2 的 false 不是判定器恒 false。
    /// </summary>
    [MapFrom(typeof(ProbeStaff))]
    private class ProbeCollectionDto
    {
        /// <summary>
        /// 主键
        /// </summary>
        public int Id { get; set; }

        /// <summary>

        /// 集合导航（元素为映射 DTO）

        /// </summary>
        public List<ProbeLineDto> Lines { get; set; } = new();
    }

    /// <summary>
    /// 无 <c>[MapFrom]</c> 锚的 Fluent DTO —— 属性级特性腿恒不可达（锚门 false），
    /// 豁免位只能靠快照腿读出。这是 B 族「精确对」的判别位。
    /// </summary>
    private class ProbeFluentDto
    {
        /// <summary>
        /// 主键
        /// </summary>
        public int Id { get; set; }

        /// <summary>

        /// 敏感列（豁免位只在快照里）

        /// </summary>
        public string Secret { get; set; } = "";
    }

    /// <summary>
    /// 第二源实体 —— 与 <see cref="ProbeStaff"/> 同形状，但**不**声明豁免。
    /// 用于 B-2 反例：同一目标属性、不同源，精确对口径必须给 false。
    /// </summary>
    private class ProbeStaffB
    {
        /// <summary>
        /// 主键
        /// </summary>
        public int Id { get; set; }

        /// <summary>

        /// 敏感列

        /// </summary>
        public string Secret { get; set; } = "";
    }

    // ══════════════════════════ 辅助 ══════════════════════════

    /// <summary>
    /// 构造一条目标属性信号槽（Fluent 声明物化形态）。
    /// </summary>
    /// <param name="name">目标属性名</param>
    /// <param name="hasOverrideIgnore">是否声明映射对级豁免（Fluent <c>overrideIgnore: true</c>）</param>
    /// <returns>目标属性信号槽</returns>
    private static RuntimeTargetPropertySlot Slot(string name, bool hasOverrideIgnore = false)
        => new()
        {
            Name = name,
            TypeName = "string",
            TypeRef = typeof(string),
            HasOverrideIgnore = hasOverrideIgnore,
        };

    /// <summary>
    /// 构造一条属性映射明细（目标属性 ← 同名源属性）。
    /// </summary>
    /// <param name="target">目标属性名</param>
    /// <param name="hasOverrideIgnore">目标属性是否带映射对级豁免</param>
    /// <returns>属性映射明细</returns>
    private static RuntimePropertyMapping Pm(string target, bool hasOverrideIgnore = false)
        => new()
        {
            Target = Slot(target, hasOverrideIgnore),
            SourceName = target,
            SourcePathNames = new[] { target },
            SourcePropertyTypeName = "string",
            SourcePropertyTypeRef = typeof(string),
        };

    /// <summary>
    /// 以 Fluent 通道注册一条映射对（可指定某属性是否带 <c>overrideIgnore</c>）。
    /// </summary>
    /// <param name="source">源实体类型</param>
    /// <param name="target">目标 DTO 类型</param>
    /// <param name="targetTypeName">目标 DTO 名（诊断用）</param>
    /// <param name="exemptProperty">声明豁免的目标属性名；null 表示不声明</param>
    private static void RegisterFluent(Type source, Type target, string targetTypeName, string? exemptProperty)
    {
        var props = new List<RuntimePropertyMapping>
        {
            Pm(nameof(ProbeFluentDto.Id)),
            Pm(nameof(ProbeFluentDto.Secret), hasOverrideIgnore: exemptProperty == nameof(ProbeFluentDto.Secret)),
        };
        RuntimeSnapshotStore.Register(new RuntimeMapperMetadata
        {
            SourceType = source,
            TargetType = target,
            SourceTypeFqn = source.FullName ?? source.Name,
            TargetTypeFqn = target.FullName ?? targetTypeName,
            Channel = RuntimeMappingChannel.Fluent,
            IsFluentForward = true,
            Properties = props.ToArray(),
            AllTargetSlots = props.Select(p => p.Target!).ToArray(),
        });
    }

    /// <summary>
    /// 取目标 DTO 上的指定属性（断言里用来喂 <see cref="PropertyIgnoreChecker.HasOverrideIgnore(PropertyInfo, Type?)"/>）。
    /// </summary>
    /// <param name="target">目标 DTO 类型</param>
    /// <param name="name">属性名</param>
    /// <returns>属性反射信息</returns>
    private static PropertyInfo Prop(Type target, string name)
        => target.GetProperty(name, BindingFlags.Public | BindingFlags.Instance)!;

    // ══════════════════════════ A. 投影列裁剪的成对反例 ══════════════════════════

    /// <summary>
    /// 取投影表达式 <c>MemberInit</c> 里指定目标属性的绑定表达式。
    /// </summary>
    /// <param name="expr">投影表达式</param>
    /// <param name="member">目标属性名</param>
    /// <returns>该属性的绑定右侧表达式</returns>
    private static Expression BindingOf<TSource, TTarget>(
        Expression<Func<TSource, TTarget>> expr, string member)
        where TSource : class
        where TTarget : class
    {
        var init = Assert.IsType<MemberInitExpression>(expr.Body);
        var assignment = Assert.IsType<MemberAssignment>(
            Assert.Single(init.Bindings, b => b.Member.Name == member));
        return assignment.Expression;
    }

    /// <summary>
    /// A-1（正例）：<c>[MapIgnore]</c> 标注的属性在投影里绑**占位常量**，不读源实体字段。
    /// <para>安全含义：该列不会从源实体取值，故不降级（走投影）也是安全的——
    /// 这正是 W-1 剥离属性级标注的前提。</para>
    /// </summary>
    [Fact]
    public void A1_MapIgnore_ProjectedAsPlaceholder_NotSourceColumn()
    {
        var expr = FreeSqlProjectionBuilder.Build<ProbeStaff, ProbeDtoWithIgnore>();

        // 正常列照常读源字段（对照锚——证明本表达式确实是「读源实体」的形态）
        Assert.IsAssignableFrom<MemberExpression>(
            BindingOf<ProbeStaff, ProbeDtoWithIgnore>(expr, nameof(ProbeDtoWithIgnore.Name)));

        // 忽略列不得读源字段——必须是占位常量
        var ignored = BindingOf<ProbeStaff, ProbeDtoWithIgnore>(expr, nameof(ProbeDtoWithIgnore.Secret));
        Assert.IsNotAssignableFrom<MemberExpression>(ignored);
        Assert.IsAssignableFrom<ConstantExpression>(ignored);
    }

    /// <summary>
    /// A-2（**反例对象**）：同一形状、仅去掉 <c>[MapIgnore]</c> 豁免标记的测试内私有 DTO ——
    /// 该属性必须被**报出**为「读源列」（绑定回 <c>src.Secret</c>）。
    /// <para>这是把 A-1 从「恒真断言」变成有判别力判据的那一半：唯一变量就是这个标记，
    /// 去掉它结论立刻翻转。若判定器对标注是盲的（恒给占位或恒给源字段），
    /// A-1 与 A-2 必有一条变红。</para>
    /// <para><b>本反例完全在测试内构造</b>——没有改动任何 <c>src/</c> 文件，
    /// 因此评审结论绑定的被审文件哈希不受影响。</para>
    /// </summary>
    [Fact]
    public void A2_WithoutIgnoreMarker_ProjectedFromSourceColumn_ReverseCaseReported()
    {
        var expr = FreeSqlProjectionBuilder.Build<ProbeStaff, ProbeDtoWithoutIgnore>();
        var bound = BindingOf<ProbeStaff, ProbeDtoWithoutIgnore>(expr, nameof(ProbeDtoWithoutIgnore.Secret));

        // 反例必须被报出：去掉豁免标记后，该属性就是一条普通的源列读取
        var member = Assert.IsAssignableFrom<MemberExpression>(bound);
        Assert.True(member.Member.Name == nameof(ProbeStaff.Secret),
            "去掉 [MapIgnore] 后该属性应直接读源实体的 Secret 列（反例被正确报出），"
            + $"实际读的是 {member.Member.Name}");
    }

    /// <summary>
    /// A-3（降级判定正向锚）：含集合导航的 DTO **必须**降级，且 reason 命中集合导航文案。
    /// <para>没有这条，「不降级」的结论可能只是判定器死了——它把「不该降」与「该降」区分开。</para>
    /// </summary>
    [Fact]
    public void A3_CollectionNavigation_StillDegrades_PositiveAnchor()
    {
        var needs = FreeSqlDegradationDetector.NeedsDegradation(
            typeof(ProbeStaff), typeof(ProbeCollectionDto), out var reason);

        Assert.True(needs,
            "含集合导航的 DTO 必须降级（FreeSql 无法在单条 SQL 内翻译集合子查询）");
        Assert.Contains("集合导航", reason);
    }

    // ══════════════════════════ B. 豁免位精确对的成对反例 ══════════════════════════

    /// <summary>
    /// B-1（反例）：Fluent DTO（**无** <c>[MapFrom]</c> 锚）的快照里 <c>Secret</c> 带
    /// <c>overrideIgnore</c> —— 带源类型查豁免必须读到 <c>true</c>。
    /// <para>缺陷形态（W-2 修复前）：旧重载把快照腿放在锚门之后，而锚门对 Fluent 对恒 false，
    /// 于是 Fluent 侧的 <c>overrideIgnore</c> 在降级判定里完全失效。</para>
    /// </summary>
    [Fact]
    public void B1_FluentOverrideIgnore_ExactPair_ReadsTrue()
    {
        RegisterFluent(typeof(ProbeStaff), typeof(ProbeFluentDto), nameof(ProbeFluentDto),
            exemptProperty: nameof(ProbeFluentDto.Secret));

        // 先验锚（防 vacuous）：该对确实注册了，且快照豁免位确实为 true
        Assert.NotNull(RuntimeSnapshotStore.FindByPair(typeof(ProbeStaff), typeof(ProbeFluentDto)));
        Assert.True(RuntimeSnapshotStore.TryGetTargetSlotOverrideIgnore(
            typeof(ProbeStaff), typeof(ProbeFluentDto), nameof(ProbeFluentDto.Secret)));

        var exempt = PropertyIgnoreChecker.HasOverrideIgnore(
            Prop(typeof(ProbeFluentDto), nameof(ProbeFluentDto.Secret)), typeof(ProbeStaff));

        Assert.True(exempt,
            "带源类型查豁免：该源确实声明了 overrideIgnore，必须读到 true（锚门对 Fluent 对恒 false，只能靠快照腿）");
    }

    /// <summary>
    /// B-2（反例，精确对 vs 并集）：同一目标属性，换成**另一个未声明豁免的源**查询 —— 必须读到 <c>false</c>。
    /// <para>这是把「精确对」与「按属性名全局并集」区分开的唯一形态：
    /// 并集口径下只要任一源声明了豁免就整对放行，于是 <see cref="ProbeStaffB"/> 这条敏感列
    /// 会被错误豁免（fail-open，直接进 SQL）。</para>
    /// </summary>
    [Fact]
    public void B2_SameTargetOtherSource_ExactPair_ReadsFalse()
    {
        // 两个源注册到同一目标 DTO，只有 ProbeStaff 侧声明豁免
        RegisterFluent(typeof(ProbeStaff), typeof(ProbeFluentDto), nameof(ProbeFluentDto),
            exemptProperty: nameof(ProbeFluentDto.Secret));
        RegisterFluent(typeof(ProbeStaffB), typeof(ProbeFluentDto), nameof(ProbeFluentDto),
            exemptProperty: null);

        var prop = Prop(typeof(ProbeFluentDto), nameof(ProbeFluentDto.Secret));

        // 对照腿：声明豁免的源读到 true（否则下面那条的 false 可能是「压根读不到」）
        Assert.True(PropertyIgnoreChecker.HasOverrideIgnore(prop, typeof(ProbeStaff)),
            "声明豁免的源应读到 true（对照锚）");

        // 反例腿：未声明豁免的源必须读到 false
        var otherSourceExempt = PropertyIgnoreChecker.HasOverrideIgnore(prop, typeof(ProbeStaffB));
        Assert.False(otherSourceExempt,
            "未声明豁免的源必须读到 false —— 并集口径会 fail-open 把该源的敏感列放行进 SQL");
    }

    // ══════════════════════════ C. 跨 ORM 体检出口的成对反例 ══════════════════════════

    /// <summary>
    /// C-1（反例）：把 ORM 探测面置空 —— 验证行必须带**空**结论字典，并给出「未检测到 ORM 扩展包」提示。
    /// <para>证明 enrich 真的在按实际装了哪些 ORM 给结论，而不是恒塞一份结论。</para>
    /// </summary>
    [Fact]
    public void C1_ProbeSurfaceEmptied_NoVerdicts_NoticeEmitted()
    {
        using var scope = new CultureScope("zh-CN");
        Mapper.OverrideOrmProbeAssemblies(Array.Empty<string>());

        var results = Mapper.Validate(typeof(ProbeStaff).Assembly);

        Assert.True(results.Count > 0, "前提：本程序集里能扫到 [MapFrom] 对");
        Assert.All(results, r => Assert.Empty(r.OrmVerdicts));
        Assert.All(results, r => Assert.Contains(r.Notices, n => n.Contains("未检测到 ORM 扩展包")));
    }

    /// <summary>
    /// C-2（对照）：恢复默认探测面 —— 结论字典必须非空、且不再出现「未检测到」提示。
    /// <para>与 C-1 成对：证明 C-1 的「空」来自探测面被置空，而不是 enrich 从未生效。</para>
    /// </summary>
    [Fact]
    public void C2_ProbeSurfaceRestored_VerdictsPresent_NoNotDetectedNotice()
    {
        using var scope = new CultureScope("zh-CN");

        // 先置空再恢复 —— 同时验证探测缓存会随探测面切换失效
        Mapper.OverrideOrmProbeAssemblies(Array.Empty<string>());
        var emptied = Mapper.Validate(typeof(ProbeStaff).Assembly);
        Assert.All(emptied, r => Assert.Empty(r.OrmVerdicts));

        Mapper.OverrideOrmProbeAssemblies(null);
        var restored = Mapper.Validate(typeof(ProbeStaff).Assembly);

        Assert.True(restored.Count > 0, "前提：本程序集里能扫到 [MapFrom] 对");
        Assert.All(restored, r => Assert.NotEmpty(r.OrmVerdicts));
        Assert.All(restored, r => Assert.DoesNotContain(r.Notices, n => n.Contains("未检测到 ORM 扩展包")));
    }

    /// <summary>
    /// 文化作用域 —— 提示文案随 <see cref="CultureInfo.CurrentUICulture"/> 成文，
    /// 断言中文措辞时固定文化，用后复原（防跨用例串扰）。
    /// </summary>
    private sealed class CultureScope : IDisposable
    {
        /// <summary>
        /// 原 CurrentCulture
        /// </summary>
        private readonly CultureInfo _originalCurrent = CultureInfo.CurrentCulture;

        /// <summary>

        /// 原 CurrentUICulture

        /// </summary>
        private readonly CultureInfo _originalUi = CultureInfo.CurrentUICulture;

        /// <summary>
        /// 切到指定文化。
        /// </summary>
        /// <param name="name">文化名（如 zh-CN / en-US）</param>
        public CultureScope(string name)
        {
            var culture = new CultureInfo(name);
            CultureInfo.CurrentCulture = culture;
            CultureInfo.CurrentUICulture = culture;
        }

        /// <summary>
        /// 复原文化。
        /// </summary>
        public void Dispose()
        {
            CultureInfo.CurrentCulture = _originalCurrent;
            CultureInfo.CurrentUICulture = _originalUi;
        }
    }
}
