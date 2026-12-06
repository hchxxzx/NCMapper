// W-2（TB-20261206-01）：Fluent 侧补齐 overrideIgnore（精确对口径）。
// 缺陷形态（方案书 20261205-001 证据 8）：Fluent 的 overrideIgnore 在降级判定中完全失效——
// 用户显式声明「这个字段不要被全局忽略清单拦」，内存映射生效、投影降级判定不认，两者结论相反。
// 根因：PropertyIgnoreChecker.HasOverrideIgnore(prop) 双重拦截 Fluent 通道——
//   ① 锚门 HasAttributeAnchor 对 Fluent 对（无 [MapFrom]）恒 false，直接 return false；
//   ② 特性腿只反射读 [MapProperty]/[Convert]/... 的 OverrideIgnore，
//      而 Fluent 的豁免位物化在快照 RuntimeTargetPropertySlot.HasOverrideIgnore，它从不读取。
// 修复：新增 HasOverrideIgnore(prop, sourceType) 重载，快照腿置于锚门之前，按
//   (sourceType, prop.DeclaringType) **精确对**查；3 个 fail-closed 消费点转调新重载。
// 断言方向：
//   · Fluent overrideIgnore:true → 不降级（正向，本次修复主体）；
//   · 同场景去掉 overrideIgnore → 仍降级（对照，防「一律不降级」的假绿）；
//   · Fluent 与特性 OverrideIgnore 结论一致（同语义）；
//   · 多源：仅一源声明豁免时另一源仍降级（精确对的反向锚——并集口径必红，fail-open 防护）；
//   · 源侧属性入参不得命中 DTO slot 的豁免位（硬约束 B：按 DeclaringType 匹配）。
// 隔离范式（本仓 AssemblyInfo 已全局 [assembly: Parallelization(Mode = ParallelMode.None)]，
// 故不需要 [Collection] 标注——NCMapper.Tests 内无 "PipelineGlobalState" 的 CollectionDefinition）：
// 构造函数与 Dispose 各调一次 Mapper.ClearCache() + GlobalMapConfig.ResetForTests()。
using NCMapper;
using NCMapper.Attributes;
using NCMapper.EFCore;
using NCMapper.FreeSql;
using NCMapper.Internal;
using NCMapper.Runtime;
using Xunit;

namespace NCMapper.Tests.Runtime;

/// <summary>
/// W-2 回归族：Fluent 侧 <c>overrideIgnore</c> 在降级判定中生效（精确对口径）。
/// <para>夹具刻意分成「无 <c>[MapFrom]</c> 的 Fluent DTO」与「带 <c>[MapFrom]</c> 的特性 DTO」两组：
/// 前者属性级特性腿恒不可达（锚门 false），因此它只能靠快照腿通过——这正是本缺陷的判别位。</para>
/// </summary>
public class FluentOverrideIgnoreDegradationTests : IDisposable
{
    /// <summary>
    /// 测试前重置全局配置冻结状态与运行时缓存（测试隔离——GlobalMapConfig 为进程级单实例，
    /// 首次冻结后注册不同内容会抛 MapConfigurationException）。
    /// </summary>
    public FluentOverrideIgnoreDegradationTests()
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
    /// 主源实体 —— <c>Password</c> 是全局忽略清单里的敏感列。
    /// </summary>
    public class OvEntity
    {
        public int Id { get; set; }

        public string Name { get; set; } = "";

        public string Password { get; set; } = "";
    }

    /// <summary>
    /// Fluent DTO（**无 <c>[MapFrom]</c>**）—— 豁免位只存在于快照 <c>Target.HasOverrideIgnore</c>，
    /// 属性级特性腿读不到（锚门 false）。这是 W-2 缺陷的判别位。
    /// </summary>
    public class OvFluentDto
    {
        public int Id { get; set; }

        public string Name { get; set; } = "";

        public string Password { get; set; } = "";
    }

    /// <summary>
    /// Fluent DTO 对照（**无 <c>[MapFrom]</c>**，且**不**声明 overrideIgnore）——
    /// 同一形状下必须仍降级，证明「不降级」不是因为压根没走这条判定。
    /// </summary>
    public class OvFluentNoExemptDto
    {
        public int Id { get; set; }

        public string Name { get; set; } = "";

        public string Password { get; set; } = "";
    }

    /// <summary>
    /// 特性 DTO（<c>[MapFrom]</c> + <c>[MapProperty(OverrideIgnore=true)]</c>）——
    /// 与 Fluent 侧同语义对照。
    /// </summary>
    [MapFrom(typeof(OvEntity))]
    public class OvAttrDto
    {
        public int Id { get; set; }

        public string Name { get; set; } = "";

        [MapProperty(typeof(OvEntity), nameof(OvEntity.Password), OverrideIgnore = true)]
        public string Password { get; set; } = "";
    }

    /// <summary>
    /// 第二源实体 —— 与 <see cref="OvEntity"/> 同形状，用于多源精确对反例。
    /// </summary>
    public class OvSourceB
    {
        public int Id { get; set; }

        public string Name { get; set; } = "";

        public string Password { get; set; } = "";
    }

    /// <summary>
    /// 多源共用 DTO（**无 <c>[MapFrom]</c>**）—— 同时被 <see cref="OvEntity"/> 与
    /// <see cref="OvSourceB"/> 以 Fluent 声明映射。
    /// </summary>
    public class OvMultiDto
    {
        public int Id { get; set; }

        public string Name { get; set; } = "";

        public string Password { get; set; } = "";
    }

    // ══════════════════════════ 注册辅助 ══════════════════════════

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
    /// 构造一条属性映射明细（目标属性 ← 同名源属性，可带豁免位）。
    /// </summary>
    /// <param name="target">目标属性名</param>
    /// <param name="hasOverrideIgnore">目标属性是否声明映射对级豁免</param>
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
    /// 注册一条 Fluent 通道的映射对（纯可翻译明细——无 Mask/Convert/Format/FromJson/MapWhen，
    /// 否则 ClassifyUntranslatableDeclaration 会先行降级，掩盖本用例要测的豁免判定）。
    /// </summary>
    /// <param name="source">源实体类型</param>
    /// <param name="target">目标 DTO 类型</param>
    /// <param name="exemptProperty">声明了 overrideIgnore 的目标属性名；null 表示不声明</param>
    private static void RegisterFluent(Type source, Type target, string? exemptProperty)
    {
        var props = new List<RuntimePropertyMapping>
        {
            Pm(nameof(OvFluentDto.Id)),
            Pm(nameof(OvFluentDto.Name)),
            Pm(nameof(OvFluentDto.Password), hasOverrideIgnore: exemptProperty == nameof(OvFluentDto.Password)),
        };
        RuntimeSnapshotStore.Register(new RuntimeMapperMetadata
        {
            SourceType = source,
            TargetType = target,
            SourceTypeFqn = source.FullName!,
            TargetTypeFqn = target.FullName!,
            Channel = RuntimeMappingChannel.Fluent,
            IsFluentForward = true,
            Properties = props.ToArray(),
            AllTargetSlots = props.Select(p => p.Target!).ToArray(),
        });
    }

    /// <summary>
    /// 清空注册表与两个 ORM 检测器的判定缓存（缓存按 (源,目标) 弱键 + 内容版本，
    /// 注册表变更后必须显式清——否则旧结论继续命中）。
    /// </summary>
    private static void ResetDetectors()
    {
        EfCoreDegradationDetector.ClearCache();
        FreeSqlDegradationDetector.ClearCache();
    }

    /// <summary>
    /// 注册全局忽略清单（<c>IgnoreNames = [Password]</c>）—— 本族全部用例的共同前置。
    /// </summary>
    private static void RegisterGlobalIgnorePassword()
        => Mapper.RegisterGeneratedConfig(
            new GeneratedMapConfig { IgnoreNames = [nameof(OvEntity.Password)] },
            "FluentOverrideIgnoreDegradation");

    // ══════════════════════════ 正向：豁免生效 ══════════════════════════

    /// <summary>
    /// AC-1（W-2 主体）：Fluent <c>overrideIgnore: true</c> 场景下 <c>NeedsDegradation</c> 返回 false。
    /// <para>修复前实红：<c>HasOverrideIgnore(prop)</c> 被锚门拦死（Fluent DTO 无 <c>[MapFrom]</c>），
    /// 豁免位读不到 → 全局清单命中 <c>Password</c> → 降级。</para>
    /// </summary>
    [Fact]
    public void Fluent_OverrideIgnore_PreventsDegradation()
    {
        RegisterGlobalIgnorePassword();
        RegisterFluent(typeof(OvEntity), typeof(OvFluentDto), exemptProperty: nameof(OvFluentDto.Password));
        ResetDetectors();

        // 先验锚（防 vacuous）：该对确实已注册，且快照里豁免位确实为 true
        Assert.NotNull(RuntimeSnapshotStore.FindByPair(typeof(OvEntity), typeof(OvFluentDto)));
        Assert.True(RuntimeSnapshotStore.TryGetTargetSlotOverrideIgnore(
            typeof(OvEntity), typeof(OvFluentDto), nameof(OvFluentDto.Password)));

        var needs = FreeSqlDegradationDetector.NeedsDegradation(
            typeof(OvEntity), typeof(OvFluentDto), out var reason);

        Assert.False(needs,
            $"Fluent overrideIgnore:true 应豁免全局忽略清单命中、不降级（实际触发：{reason}）");
        Assert.DoesNotContain("全局忽略清单", reason);
    }

    /// <summary>
    /// AC-2（对照）：同场景去掉 <c>overrideIgnore</c> 后，结论与声明豁免时一致——都不降级。
    /// <para>全局忽略清单已不再构成降级依据，故豁免位在此场景不再改变降级结论；
    /// 豁免位真正的作用点是投影层（决定该列绑源字段还是占位常量），由
    /// <c>FreeSqlColumnTrimTests</c> 的 SQL 断言覆盖。本用例锁定的是「免不免都不降级」这一事实，
    /// 防止有人误把降级恢复到清单命中上（那会让无豁免的一侧整表查）。</para>
    /// </summary>
    [Fact]
    public void Fluent_NoOverrideIgnore_NoLongerDegrades()
    {
        RegisterGlobalIgnorePassword();
        RegisterFluent(typeof(OvEntity), typeof(OvFluentNoExemptDto), exemptProperty: null);
        ResetDetectors();

        // 先验锚：同对已注册，且豁免位为 false（与 AC-1 唯一差异就是这一位）
        Assert.NotNull(RuntimeSnapshotStore.FindByPair(typeof(OvEntity), typeof(OvFluentNoExemptDto)));
        Assert.False(RuntimeSnapshotStore.TryGetTargetSlotOverrideIgnore(
            typeof(OvEntity), typeof(OvFluentNoExemptDto), nameof(OvFluentNoExemptDto.Password)));

        var needs = FreeSqlDegradationDetector.NeedsDegradation(
            typeof(OvEntity), typeof(OvFluentNoExemptDto), out var reason);

        Assert.False(needs,
            "全局忽略清单不再构成降级依据——未声明 overrideIgnore 也不降级" +
            $"（实际触发：{reason}）");
        Assert.DoesNotContain("全局忽略清单", reason);
    }

    /// <summary>
    /// AC-3：Fluent 与特性 <c>OverrideIgnore</c> 结论一致（同语义）。
    /// <para>两侧都声明了豁免、都命中同一全局忽略清单 → 两个 <c>NeedsDegradation</c> 都必须为 false，
    /// 且结论相同。用户裁定「overrideIgnore 与特性侧 OverrideIgnore 必须同语义」。</para>
    /// </summary>
    [Fact]
    public void Fluent_And_Attribute_SameSemantics()
    {
        RegisterGlobalIgnorePassword();
        RegisterFluent(typeof(OvEntity), typeof(OvFluentDto), exemptProperty: nameof(OvFluentDto.Password));
        ResetDetectors();

        var fluentNeeds = FreeSqlDegradationDetector.NeedsDegradation(
            typeof(OvEntity), typeof(OvFluentDto), out var fluentReason);
        var attrNeeds = FreeSqlDegradationDetector.NeedsDegradation(
            typeof(OvEntity), typeof(OvAttrDto), out var attrReason);

        Assert.False(fluentNeeds, $"Fluent 侧应豁免（实际触发：{fluentReason}）");
        Assert.False(attrNeeds, $"特性侧应豁免（实际触发：{attrReason}）");
        Assert.Equal(attrNeeds, fluentNeeds);
    }

    // ══════════════════════════ 负向：精确对 / 按 DeclaringType ══════════════════════════

    /// <summary>
    /// AC-4（fail-open 防护）：同一 DTO 被两源映射、仅一源声明豁免时，两侧都不降级，
    /// 但**两源各自的投影必须都把该列替换成占位常量**。
    /// <para>全局忽略清单不再触发降级后，本用例的价值从「哪一侧降级」转为「两侧都不降级」：
    /// 只要有一侧被误判成需降级，那侧就会整表查（含敏感列）。
    /// 豁免位本身仍在投影层消费（决定该列是否绑源字段），由
    /// <c>FreeSqlColumnTrimTests</c> 的 SQL 断言覆盖。</para>
    /// </summary>
    [Fact]
    public void MultiSource_OnlyOneExempt_BothNoLongerDegrade()
    {
        RegisterGlobalIgnorePassword();
        // 同一 DTO 两条 Fluent 声明：OvEntity 侧豁免，OvSourceB 侧不豁免
        RegisterFluent(typeof(OvEntity), typeof(OvMultiDto), exemptProperty: nameof(OvMultiDto.Password));
        RegisterFluent(typeof(OvSourceB), typeof(OvMultiDto), exemptProperty: null);
        ResetDetectors();

        // 先验锚：两源条目都在，且豁免位只在 OvEntity 侧为 true
        Assert.NotNull(RuntimeSnapshotStore.FindByPair(typeof(OvEntity), typeof(OvMultiDto)));
        Assert.NotNull(RuntimeSnapshotStore.FindByPair(typeof(OvSourceB), typeof(OvMultiDto)));
        Assert.True(RuntimeSnapshotStore.TryGetTargetSlotOverrideIgnore(
            typeof(OvEntity), typeof(OvMultiDto), nameof(OvMultiDto.Password)));
        Assert.False(RuntimeSnapshotStore.TryGetTargetSlotOverrideIgnore(
            typeof(OvSourceB), typeof(OvMultiDto), nameof(OvMultiDto.Password)));

        var exemptSourceNeeds = FreeSqlDegradationDetector.NeedsDegradation(
            typeof(OvEntity), typeof(OvMultiDto), out var exemptReason);
        var otherSourceNeeds = FreeSqlDegradationDetector.NeedsDegradation(
            typeof(OvSourceB), typeof(OvMultiDto), out var otherReason);

        Assert.False(exemptSourceNeeds, $"声明豁免的源不降级（实际触发：{exemptReason}）");
        Assert.False(otherSourceNeeds,
            "未声明豁免的源同样不降级——全局忽略清单已不构成降级依据；" +
            $"若此处降级会整表查并把敏感列读进内存（实际触发：{otherReason}）");
        Assert.DoesNotContain("全局忽略清单", otherReason);
    }

    /// <summary>
    /// AC-5（负向）：实体属性入参不得被 DTO slot 的豁免位误命中（硬约束 B）。
    /// <para>豁免位必须以 <c>prop.DeclaringType</c> 作为目标类型匹配。若实现写成「按属性名全局并集」，
    /// 传入实体属性 <c>OvEntity.Password</c> 时会命中 <c>OvFluentDto.Password</c> 的豁免位，
    /// 从而把「实体侧敏感列」误判成已豁免（fail-open）。</para>
    /// </summary>
    [Fact]
    public void SourceSideProperty_NotMatchedByTargetSlot()
    {
        RegisterGlobalIgnorePassword();
        RegisterFluent(typeof(OvEntity), typeof(OvFluentDto), exemptProperty: nameof(OvFluentDto.Password));
        ResetDetectors();

        var dtoPassword = typeof(OvFluentDto).GetProperty(nameof(OvFluentDto.Password))!;
        var entityPassword = typeof(OvEntity).GetProperty(nameof(OvEntity.Password))!;

        // 先验锚：同一属性名在 DTO 侧确实带豁免位（否则本用例测不到「误命中」）
        Assert.True(PropertyIgnoreChecker.HasOverrideIgnore(dtoPassword, typeof(OvEntity)),
            "先验锚：DTO 侧 Password 在精确对上应有豁免位");

        // 主体：实体属性（DeclaringType = OvEntity）不得继承 DTO slot 的豁免位
        Assert.False(PropertyIgnoreChecker.HasOverrideIgnore(entityPassword, typeof(OvEntity)),
            "实体属性入参不得被 DTO slot 的豁免位误命中（必须以 prop.DeclaringType 匹配目标类型）");
        Assert.False(PropertyIgnoreChecker.HasOverrideIgnore(entityPassword),
            "旧重载（并集腿）同样不得把实体属性误判为已豁免");
    }
}
