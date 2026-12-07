// TB-20261207-01 / t4（W-2）—— 八点转精确对：内存 4 用例（⑥ 扁平化叶豁免 / ⑦ 反向写回叶豁免 / ⑧ 双向全局豁免）
//
// 缺陷形态（REQ-20261206-06）：8 处 fail-closed 豁免判定点曾在用旧并集重载 HasOverrideIgnore(prop)
// （无源上下文，快照腿 TryGetTargetSlotOverrideIgnoreAnySource 按「prop.DeclaringType + 属性名」查
// 任一源条目）。多源共用 DTO、仅一源声明豁免时并集口径 fail-open。
// 本文件在内存引擎（Mapper.Map）锁定修复后的精确对口径。
//
// 【判别形态——共用单 DTO】（红测归因 + 机制核实，回退演练 1 的教训）：
//   并集回退键 = (prop.DeclaringType, 属性名)。**双 DTO 分族夹具对并集回退无判别力**
//   （A DTO 的豁免位查不到 B DTO 的属性），回退演练 1（⑧ 还原单参数 → 测试仍绿）实证。
//   → 全部 4 用例改**共用同一 DTO**，两条快照对 (源A, 共用DTO) / (源B, 共用DTO) 各持独立豁免位。
//   先验锚双向断言：精确对 A=true / B=false（按源分立）∧ AnySource=true（并集键可命中）——
//   保证并集回退一旦发生必命中（判别力自证）。
//
// 【执行路径约束】（红测归因 2）：本工程引用 NCMapper.SourceGen——[MapFrom] DTO 的映射委托
// 在编译期生成并经 [ModuleInitializer] 注册进 Mapper.GeneratedCache，Mapper.Map 优先命中
// 生成委托（编译时代码，豁免按程序集级配置物化），运行时 BuildMapBody/AssignmentPlanner
// 的精确对判定整段被绕过 → 每用例必须 DisableGenerated 逐对 null 覆盖
// （先例 SourceGenConsistencyTests / MapFormatRuntimeTests）打回运行时回退路径。
//
// 【通道形态】（D1 通道互斥）：正向对（isToDto = targetIsDefine）要求目标侧 [MapFrom]，
// 同对「[MapFrom] 锚 + Fluent 明细」被 D1 双声明门拒绝 → 豁免位走手工注册 MapFrom 通道条目
// （Channel=MapFrom；D1 臂一只拦 Channel==Fluent）。
//
// 各用例现场与判别设计：
//   ⑥ BuildFlattenedAssignmentFromPath :122——共用 FlatDto（[MapFrom(FlatSrcA)]，正向扁平化
//      守卫只需 targetIsDefine，:215 门），A 对豁免 / B 对不豁免；判别 = B 侧 InnerSecret
//      是否被 A 条目豁免位误放行。
//   ⑦ BuildReversePathWriteBackFromPath :582——反向写回入口守卫（:362）要求 DTO 标
//      [MapFrom] 且 FromSource == 目标实体，共用 RevDto 只能标 [MapFrom(RevEntityA)]，
//      写回路径仅在 Map<RevDto, RevEntityA> 构建。判别设计（方向不对称）：豁免位**只挂 B 对**
//      (RevEntityB, RevDto)，A 对不豁免——正确行为 = A 对写回被拦（A 精确对 false + B 不应外溢）；
//      并集回退 = A 对查 AnySource(RevDto, InnerSecret) 命中 B 条目豁免位 → 敏感值写回（fail-open）。
//   ⑧ 正向 PlanCore :127 / 反向 PlanCore :128——共用 PlanDto（[MapFrom(PlanEntityA)]），
//      A 对豁免 / B 对不豁免；正向判别 = B 侧 Secret 占位；反向判别 = B→实体写回被拦
//      （DTO→实体方向反向精确对 = (PlanEntityB, PlanDto)，判定 prop=DTO 属性 Secret）。
//
// 断言纪律（D5）：断言映射结果本身；先验锚含双向豁免位断言（精确对 + AnySource）。
//
// 隔离范式：构造/Dispose 双 Mapper.ClearCache() + GlobalMapConfig.ResetForTests() +
// RuntimeSnapshotStore.Clear()（FluentOverrideIgnoreDegradationTests 口径）；
// 程序集已全局串行。
using NCMapper;
using NCMapper.Attributes;
using NCMapper.Runtime;
using Xunit;

namespace NCMapper.Tests.Runtime;

/// <summary>
/// 多源精确对内存判别 —— 扁平化叶豁免（⑥）、反向写回叶豁免（⑦）、双向全局豁免（⑧）。
/// <para>共用单 DTO 判别形态 + 运行时回退路径约束，详见文件头。</para>
/// </summary>
public class MultiSourceIgnoreExemptMemoryTests : IDisposable
{
    /// <summary>敏感属性名（全局忽略清单命中项）</summary>
    private const string SecretName = "Secret";

    /// <summary>
    /// 测试前重置全局配置冻结状态、运行时缓存与注册表（测试隔离）。
    /// </summary>
    public MultiSourceIgnoreExemptMemoryTests()
    {
        Mapper.ClearCache();
        GlobalMapConfig.ResetForTests();
        RuntimeSnapshotStore.Clear();
        Mapper.RegisterGeneratedConfig(
            new GeneratedMapConfig { IgnoreNames = [SecretName] },
            "MultiSourceIgnoreExemptMemory");
    }

    /// <summary>
    /// 测试后同样清理 —— 防止冻结配置与注册表残留污染其他测试类。
    /// </summary>
    public void Dispose()
    {
        Mapper.ClearCache();
        GlobalMapConfig.ResetForTests();
        RuntimeSnapshotStore.Clear();
    }

    // ══════════════════════════ 注册辅助 ══════════════════════════

    /// <summary>
    /// 注销一个类型对（含反向）的源生成器委托 —— 把 Mapper.Map 打回运行时回退路径
    /// （泛型静态字段无法批量清除，逐对 null 覆盖，先例 SourceGenConsistencyTests）。
    /// </summary>
    private static void DisableGenerated<TSource, TTarget>()
        where TSource : class where TTarget : class
    {
        Mapper.RegisterGeneratedCore<TSource, TTarget>(null);
        Mapper.RegisterGenerated<TSource, TTarget>(null);
        Mapper.RegisterGeneratedUpdate<TSource, TTarget>(null);
        Mapper.RegisterGeneratedList<TSource, TTarget>(null);
        Mapper.RegisterGeneratedCore<TTarget, TSource>(null);
        Mapper.RegisterGenerated<TTarget, TSource>(null);
        Mapper.RegisterGeneratedUpdate<TTarget, TSource>(null);
        Mapper.RegisterGeneratedList<TTarget, TSource>(null);
    }

    /// <summary>
    /// 构造一条属性映射明细（目标属性 ← 指定源属性，可带豁免位）。
    /// </summary>
    private static RuntimePropertyMapping Pm(string targetName, string sourceName, Type type, bool hasOverrideIgnore = false)
        => new()
        {
            Target = new RuntimeTargetPropertySlot
            {
                Name = targetName,
                TypeName = type.FullName ?? targetName,
                TypeRef = type,
                HasOverrideIgnore = hasOverrideIgnore,
            },
            SourceName = sourceName,
            SourcePathNames = [sourceName],
            SourcePropertyTypeName = type.FullName ?? sourceName,
            SourcePropertyTypeRef = type,
        };

    /// <summary>
    /// 注册一条 MapFrom 通道映射对（豁免承载通道，见文件头「通道形态」）。
    /// </summary>
    private static void RegisterPair(Type source, Type target, RuntimePropertyMapping[] props)
        => RuntimeSnapshotStore.Register(new RuntimeMapperMetadata
        {
            SourceType = source,
            TargetType = target,
            SourceTypeFqn = source.FullName!,
            TargetTypeFqn = target.FullName!,
            Channel = RuntimeMappingChannel.MapFrom,
            Properties = props,
            AllTargetSlots = props.Select(p => p.Target!).ToArray(),
        });

    /// <summary>
    /// 先验锚：精确对豁免位按源分立（A=true / B=false）∧ 并集键可命中（AnySource=true）——
    /// 并集回退一旦发生必命中（判别力自证）。
    /// </summary>
    private static void AssertExemptSplit(Type srcA, Type srcB, Type dto, string propName)
    {
        Assert.True(RuntimeSnapshotStore.TryGetTargetSlotOverrideIgnore(srcA, dto, propName),
            $"先验锚失败：({srcA.Name},{dto.Name},{propName}) 应有豁免位");
        Assert.False(RuntimeSnapshotStore.TryGetTargetSlotOverrideIgnore(srcB, dto, propName),
            $"先验锚失败：({srcB.Name},{dto.Name},{propName}) 不应有豁免位");
        Assert.True(RuntimeSnapshotStore.TryGetTargetSlotOverrideIgnoreAnySource(dto, propName),
            "先验锚失败：AnySource（并集键）应命中 A 条目豁免位——判别力前提");
    }

    // ══════════════════════════ ⑥ 正向扁平化 ══════════════════════════

    /// <summary>⑥ 嵌套类型 —— <c>Secret</c> 敏感叶节点。</summary>
    public class FlatInner
    {
        /// <summary>主键</summary>
        public int Id { get; set; }

        /// <summary>敏感口令（清单命中）</summary>
        public string? Secret { get; set; }
    }

    /// <summary>⑥ 根源实体 A（豁免源）—— 嵌套导航 Inner。</summary>
    public class FlatSrcA
    {
        /// <summary>主键</summary>
        public int Id { get; set; }

        /// <summary>姓名</summary>
        public string? Name { get; set; }

        /// <summary>嵌套导航</summary>
        public FlatInner? Inner { get; set; }
    }

    /// <summary>⑥ 根源实体 B（未豁免源，形状同 A）。</summary>
    public class FlatSrcB
    {
        /// <summary>主键</summary>
        public int Id { get; set; }

        /// <summary>姓名</summary>
        public string? Name { get; set; }

        /// <summary>嵌套导航</summary>
        public FlatInner? Inner { get; set; }
    }

    /// <summary>
    /// ⑥ **共用 DTO** —— [MapFrom(FlatSrcA)]（正向扁平化守卫只需目标侧锚，源 A/B 均可）；
    /// InnerSecret 命名折叠到 Inner.Secret。两条快照对共用本 DTO（判别键）。
    /// </summary>
    [MapFrom(typeof(FlatSrcA))]
    public class FlatDto
    {
        /// <summary>主键</summary>
        public int Id { get; set; }

        /// <summary>姓名</summary>
        public string? Name { get; set; }

        /// <summary>扁平化目标（InnerSecret → Inner.Secret，叶节点 Secret 清单命中）</summary>
        public string? InnerSecret { get; set; }
    }

    /// <summary>
    /// 验收 3（AC-2，⑥）：正向扁平化多源精确对 —— B 源（未豁免）敏感叶被拦、A 源正常赋值。
    /// <para>现场 = BuildFlattenedAssignmentFromPath 叶节点豁免判定
    /// （<c>HasOverrideIgnore(targetItem, rootSourceType)</c>，rootSourceType = 当前源实体）：
    /// A 源精确对豁免 → 叶节点不拦 → InnerSecret 值回填；B 源精确对 false →
    /// 叶节点命中全局清单 → 跳过。并集回退（旧重载）下 B 源也查 AnySource(FlatDto, InnerSecret)
    /// → 命中 A 条目豁免位 → PW-B 回填（fail-open）。</para>
    /// </summary>
    [Fact]
    public void FlattenedPath_LeafIgnore_MultiSourceExactPair()
    {
        DisableGenerated<FlatSrcA, FlatDto>();
        DisableGenerated<FlatSrcB, FlatDto>();

        RegisterPair(typeof(FlatSrcA), typeof(FlatDto),
        [
            Pm(nameof(FlatDto.Id), nameof(FlatSrcA.Id), typeof(int)),
            Pm(nameof(FlatDto.Name), nameof(FlatSrcA.Name), typeof(string)),
            Pm(nameof(FlatDto.InnerSecret), $"Inner.{SecretName}", typeof(string), hasOverrideIgnore: true),
        ]);
        RegisterPair(typeof(FlatSrcB), typeof(FlatDto),
        [
            Pm(nameof(FlatDto.Id), nameof(FlatSrcB.Id), typeof(int)),
            Pm(nameof(FlatDto.Name), nameof(FlatSrcB.Name), typeof(string)),
            Pm(nameof(FlatDto.InnerSecret), $"Inner.{SecretName}", typeof(string), hasOverrideIgnore: false),
        ]);

        AssertExemptSplit(typeof(FlatSrcA), typeof(FlatSrcB), typeof(FlatDto), nameof(FlatDto.InnerSecret));

        var srcA = new FlatSrcA { Id = 1, Name = "A-Owner", Inner = new FlatInner { Id = 11, Secret = "PW-A" } };
        var srcB = new FlatSrcB { Id = 2, Name = "B-Owner", Inner = new FlatInner { Id = 22, Secret = "PW-B" } };

        // ── A 源（豁免）：叶节点不拦 → 值回填 ──
        var dtoA = Mapper.Map<FlatSrcA, FlatDto>(srcA);
        Assert.NotNull(dtoA);
        Assert.Equal(1, dtoA.Id);
        Assert.Equal("A-Owner", dtoA.Name);
        Assert.Equal("PW-A", dtoA.InnerSecret);

        // ── B 源（未豁免）：精确对 false → 叶节点命中全局清单 → 占位 null（并集回退则 fail-open）──
        var dtoB = Mapper.Map<FlatSrcB, FlatDto>(srcB);
        Assert.NotNull(dtoB);
        Assert.Equal(2, dtoB.Id);
        Assert.Equal("B-Owner", dtoB.Name);
        Assert.Null(dtoB.InnerSecret);
    }

    // ══════════════════════════ ⑦ 反向写回 ══════════════════════════

    /// <summary>⑦ 实体嵌套类型 —— <c>Secret</c> 敏感叶节点（写回目标）。</summary>
    public class RevInner
    {
        /// <summary>主键</summary>
        public int Id { get; set; }

        /// <summary>敏感口令（清单命中；写回叶节点）</summary>
        public string? Secret { get; set; }
    }

    /// <summary>⑦ 实体 A（写回目标，[MapFrom] 锚指向它）。</summary>
    public class RevEntityA
    {
        /// <summary>主键</summary>
        public int Id { get; set; }

        /// <summary>姓名</summary>
        public string? Name { get; set; }

        /// <summary>嵌套导航</summary>
        public RevInner? Inner { get; set; }
    }

    /// <summary>⑦ 实体 B（对照实体，形状同 A；豁免位挂 B 对）。</summary>
    public class RevEntityB
    {
        /// <summary>主键</summary>
        public int Id { get; set; }

        /// <summary>姓名</summary>
        public string? Name { get; set; }

        /// <summary>嵌套导航</summary>
        public RevInner? Inner { get; set; }
    }

    /// <summary>
    /// ⑦ **共用 DTO** —— [MapFrom(RevEntityA)]（反向写回入口守卫 :362 要求 FromSource == 目标实体，
    /// 写回路径仅在 Map&lt;RevDto, RevEntityA&gt; 构建）。豁免位挂 B 对（判别设计见文件头）。
    /// </summary>
    [MapFrom(typeof(RevEntityA))]
    public class RevDto
    {
        /// <summary>主键</summary>
        public int Id { get; set; }

        /// <summary>姓名</summary>
        public string? Name { get; set; }

        /// <summary>命名折叠目标（InnerSecret → Inner.Secret）；豁免位走快照精确对</summary>
        public string? InnerSecret { get; set; }
    }

    /// <summary>
    /// 验收 4（AC-2，⑦）：反向路径写回多源精确对 —— B 对豁免位不外溢：A 对（未豁免）写回被拦。
    /// <para>现场 = BuildReversePathWriteBackFromPath 叶节点豁免判定
    /// （<c>HasOverrideIgnore(sourceProp, targetSourceType)</c>，D2 反向取侧：prop=DTO 侧
    /// InnerSecret、sourceType=实体侧 RevEntityA）。判别设计（方向不对称）：豁免位只挂 B 对
    /// (RevEntityB, RevDto)——A 对精确对 false → 叶节点命中全局清单 → 写回跳过（实体敏感值保持）；
    /// 并集回退（旧重载）下 A 对查 AnySource(RevDto, InnerSecret) 命中 B 条目豁免位 →
    /// 敏感值写入 A 实体（fail-open）。即：**B 源声明豁免不得放行 A 源对的敏感写回**。</para>
    /// </summary>
    [Fact]
    public void ReverseWriteBack_LeafIgnore_MultiSourceExactPair()
    {
        DisableGenerated<RevEntityA, RevDto>();
        DisableGenerated<RevEntityB, RevDto>();

        // A 对：**不豁免**（写回应被全局清单拦截）；B 对：豁免（并集污染源）
        RegisterPair(typeof(RevEntityA), typeof(RevDto),
        [
            Pm(nameof(RevDto.Id), nameof(RevEntityA.Id), typeof(int)),
            Pm(nameof(RevDto.Name), nameof(RevEntityA.Name), typeof(string)),
            Pm(nameof(RevDto.InnerSecret), $"Inner.{SecretName}", typeof(string), hasOverrideIgnore: false),
        ]);
        RegisterPair(typeof(RevEntityB), typeof(RevDto),
        [
            Pm(nameof(RevDto.Id), nameof(RevEntityB.Id), typeof(int)),
            Pm(nameof(RevDto.Name), nameof(RevEntityB.Name), typeof(string)),
            Pm(nameof(RevDto.InnerSecret), $"Inner.{SecretName}", typeof(string), hasOverrideIgnore: true),
        ]);

        // 先验锚：精确对 A=false / B=true（按源分立）∧ AnySource=true（并集键可命中 B 条目——判别力前提）
        Assert.False(RuntimeSnapshotStore.TryGetTargetSlotOverrideIgnore(
            typeof(RevEntityA), typeof(RevDto), nameof(RevDto.InnerSecret)), "A 对不应有豁免位");
        Assert.True(RuntimeSnapshotStore.TryGetTargetSlotOverrideIgnore(
            typeof(RevEntityB), typeof(RevDto), nameof(RevDto.InnerSecret)), "B 对应有豁免位");
        Assert.True(RuntimeSnapshotStore.TryGetTargetSlotOverrideIgnoreAnySource(
            typeof(RevDto), nameof(RevDto.InnerSecret)), "AnySource 应命中 B 条目豁免位——判别力前提");

        // ── A 对反向（ToEntity）：A 精确对 false（B 豁免不外溢）→ 叶节点命中全局清单 → 写回跳过 ──
        var backA = new RevEntityA { Id = 1, Name = "A", Inner = new RevInner { Id = 11, Secret = "ORIG-A" } };
        Mapper.Map<RevDto, RevEntityA>(new RevDto { Id = 1, Name = "A", InnerSecret = "PW-FROM-USER" }, backA);
        Assert.Equal("ORIG-A", backA.Inner!.Secret);

        // ── 对照：B 对豁免位本身有效（直接走 B 对写回——B 对反向写回不经特性守卫，
        //    走注册表腿服务？——B 对 DTO 无 [MapFrom(RevEntityB)]，守卫 :362 不放行，
        //    B 对写回路径不构建；此对照仅验证精确对查询面，写回行为面已由 A 对判定承载）──
        Assert.False(PropertyIgnoreChecker.HasOverrideIgnore(
            typeof(RevDto).GetProperty(nameof(RevDto.InnerSecret))!, typeof(RevEntityA)),
            "判定函数面：A 对精确对应 false");
        Assert.True(PropertyIgnoreChecker.HasOverrideIgnore(
            typeof(RevDto).GetProperty(nameof(RevDto.InnerSecret))!, typeof(RevEntityB)),
            "判定函数面：B 对精确对应 true");
    }

    // ══════════════════════════ ⑧ 双向全局豁免 ══════════════════════════

    /// <summary>⑧ 实体 A —— <c>Secret</c> 命中清单。</summary>
    public class PlanEntityA
    {
        /// <summary>主键</summary>
        public int Id { get; set; }

        /// <summary>敏感口令（清单命中）</summary>
        public string? Secret { get; set; }
    }

    /// <summary>⑧ 实体 B —— 形状同 A。</summary>
    public class PlanEntityB
    {
        /// <summary>主键</summary>
        public int Id { get; set; }

        /// <summary>敏感口令（清单命中）</summary>
        public string? Secret { get; set; }
    }

    /// <summary>
    /// ⑧ **共用 DTO** —— [MapFrom(PlanEntityA)]；A/B 两对快照共用本 DTO（判别键）。
    /// </summary>
    [MapFrom(typeof(PlanEntityA))]
    public class PlanDto
    {
        /// <summary>主键</summary>
        public int Id { get; set; }

        /// <summary>敏感口令（读/写由源侧豁免位定）</summary>
        public string? Secret { get; set; }
    }

    /// <summary>
    /// 验收 5（AC-2，⑧ ToDto）：内存正向多源精确对 —— B 源（未豁免）占位、A 源正常赋值。
    /// <para>现场 = AssignmentPlanner.PlanCore D2 正向形态
    /// <c>HasOverrideIgnore(targetItem(DTO 侧), sourceItem.DeclaringType(实体侧))</c>：
    /// A 族豁免 → Secret 不拦；B 族精确对 false → Secret 命中全局清单 → Ignore → 占位。
    /// 并集回退下 B 族也查 AnySource(PlanDto, Secret) → 命中 A 条目 → PW-B 回填（fail-open）。</para>
    /// </summary>
    [Fact]
    public void Memory_Forward_OverrideIgnore_GlobalIgnoreExempt()
    {
        DisableGenerated<PlanEntityA, PlanDto>();
        DisableGenerated<PlanEntityB, PlanDto>();

        RegisterPair(typeof(PlanEntityA), typeof(PlanDto),
        [
            Pm(nameof(PlanDto.Id), nameof(PlanEntityA.Id), typeof(int)),
            Pm(nameof(PlanDto.Secret), nameof(PlanEntityA.Secret), typeof(string), hasOverrideIgnore: true),
        ]);
        RegisterPair(typeof(PlanEntityB), typeof(PlanDto),
        [
            Pm(nameof(PlanDto.Id), nameof(PlanEntityB.Id), typeof(int)),
            Pm(nameof(PlanDto.Secret), nameof(PlanEntityB.Secret), typeof(string), hasOverrideIgnore: false),
        ]);

        AssertExemptSplit(typeof(PlanEntityA), typeof(PlanEntityB), typeof(PlanDto), nameof(PlanDto.Secret));

        // ── A 族（豁免）：Secret 正常赋值 ──
        var dtoA = Mapper.Map<PlanEntityA, PlanDto>(new PlanEntityA { Id = 1, Secret = "PW-A" });
        Assert.NotNull(dtoA);
        Assert.Equal(1, dtoA.Id);
        Assert.Equal("PW-A", dtoA.Secret);

        // ── B 族（未豁免）：命中全局清单 → Ignore → 占位 null（并集回退则 fail-open）──
        var dtoB = Mapper.Map<PlanEntityB, PlanDto>(new PlanEntityB { Id = 2, Secret = "PW-B" });
        Assert.NotNull(dtoB);
        Assert.Equal(2, dtoB.Id);
        Assert.Null(dtoB.Secret);
    }

    /// <summary>
    /// 验收 6（AC-2，⑧ ToEntity 零锚缺口）：内存反向多源精确对 —— B→实体写回被拦、A→实体正常写回。
    /// <para>现场 = AssignmentPlanner.PlanCore D2 反向形态
    /// <c>HasOverrideIgnore(sourceItem(DTO 侧), targetItem.DeclaringType(实体侧))</c>：
    /// Map&lt;PlanDto, PlanEntityB&gt; 反向精确对 = (PlanEntityB, PlanDto)（prop=DTO 侧 Secret）→
    /// false → Secret 命中全局清单 → Ignore → 实体敏感值保持；Map&lt;PlanDto, PlanEntityA&gt;
    /// 精确对 = (PlanEntityA, PlanDto) → true → 豁免 → 写回。并集回退下 B 方向也命中 A 条目 →
    /// 敏感值写入 B 实体（fail-open）。</para>
    /// </summary>
    [Fact]
    public void Memory_Reverse_OverrideIgnore_GlobalIgnoreExempt()
    {
        DisableGenerated<PlanEntityA, PlanDto>();
        DisableGenerated<PlanEntityB, PlanDto>();

        RegisterPair(typeof(PlanEntityA), typeof(PlanDto),
        [
            Pm(nameof(PlanDto.Id), nameof(PlanEntityA.Id), typeof(int)),
            Pm(nameof(PlanDto.Secret), nameof(PlanEntityA.Secret), typeof(string), hasOverrideIgnore: true),
        ]);
        RegisterPair(typeof(PlanEntityB), typeof(PlanDto),
        [
            Pm(nameof(PlanDto.Id), nameof(PlanEntityB.Id), typeof(int)),
            Pm(nameof(PlanDto.Secret), nameof(PlanEntityB.Secret), typeof(string), hasOverrideIgnore: false),
        ]);

        AssertExemptSplit(typeof(PlanEntityA), typeof(PlanEntityB), typeof(PlanDto), nameof(PlanDto.Secret));

        // ── A 方向反向（豁免）：Secret 写回实体 ──
        var backA = new PlanEntityA { Id = 1, Secret = "ORIG-A" };
        Mapper.Map<PlanDto, PlanEntityA>(new PlanDto { Id = 1, Secret = "PW-FROM-DTO-A" }, backA);
        Assert.Equal("PW-FROM-DTO-A", backA.Secret);

        // ── B 方向反向（未豁免）：Secret 命中全局清单 → Ignore → 实体敏感值保持（并集回退则 fail-open）──
        var backB = new PlanEntityB { Id = 2, Secret = "ORIG-B" };
        Mapper.Map<PlanDto, PlanEntityB>(new PlanDto { Id = 2, Secret = "PW-FROM-DTO-B" }, backB);
        Assert.Equal("ORIG-B", backB.Secret);
    }
}
