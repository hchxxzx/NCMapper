// TB-20261207-01 / t4（W-2）—— 八点转精确对：嵌套腿（①②）与 Compose（③④⑤）SQL 判别
//
// 缺陷形态（REQ-20261206-06）：8 处 fail-closed 豁免判定点曾在用旧并集重载
// HasOverrideIgnore(prop)（= HasOverrideIgnore(prop, null)，按「目标类型+属性名」查**任一**源条目）。
// 多源共用一 DTO、仅一源声明 overrideIgnore 时，并集口径让「A 源声明豁免」放行「B 源同名敏感列」
// ——未豁免源的敏感列照常进 SELECT 并回填（fail-open）。本文件锁定修复后的精确对口径。
//
// 实测校准（t3 验证，本文件沿用）：FreeSql 隐式补列判据 =「DTO 属性名 ＝ 源实体**属性**名」∧
// 「走 NCMapper AsDto 投影 ∧ 该属性被 NCMapper 跳过」。本文件夹具刻意用**属性名异名形态**
// （DTO 属性 Password / OwnerSecret / EditorSecret，实体敏感属性 Secret）控制补列变量：
// 未豁免源侧属性被 NCMapper 跳过后，因「DTO 属性名与实体属性不同名」**不触发补列**，
// SQL 断言只受精确对判别影响，与补列正交。（同名形态的补列触发面由 t5 探针卡实测取证。）
//
// 主源门校准（本卡实现期核实，ComparePrimary 语义）：嵌套投影入口按
// RuntimeSnapshotStore.TryGetMappingMeta(nestedDto).PrimarySource == 嵌套源类型 校验主源，
// PrimarySource = GetPrimaryMeta 按「Channel 序 + SourceTypeFqn 序」取**首条目**——
// 同一嵌套 DTO 被两源声明时，只有主源侧的嵌套投影会构建绑定，次源侧被主源门跳过（结构性行为，
// 非本卡改动）。因此嵌套用例按**两族嵌套对、主源取向分立**设计：
//   · 正族 MseOwnerDtoP：主源 = 豁免源 MseOwnerAlpha（Fqn 序在前）→ 豁免腿可达（SQL 含 Secret、值回填）；
//   · 负族 MseOwnerDtoN：主源 = 未豁免源 MseOwnerDelta（Fqn 序在前）→ 判定可达且**判别力真实**：
//     精确对 = 未豁免 → 跳过；旧并集口径会命中次源 MseOwnerEcho 的豁免位 → 绑定 → 泄露（fail-open）。
// 每族两源均注册（多源形态成立），可达侧承载断言，次源侧由主源门天然隔离。
//
// 豁免位物化形态（D1 通道互斥约束）：特性通道豁免（[MapProperty(OverrideIgnore=true)]）经
// 特性腿对**所有**源可见（无源上下文）→ 不构成多源判别。判别性豁免必须走快照腿：
// 与 [MapFrom] 同对的豁免用**手工注册 MapFrom 通道条目**（D1 臂一只拦 Channel==Fluent，
// 手工模拟 MapFrom 通道为既定先例）；异源对走 Fluent 通道注册。
//
// 断言纪律（D5）：真实公共入口 fsql.Select<T>().AsDto().ToList<TDto>() /
// Select<T1,T2>().LeftJoin(...).AsDto().ToList<TDto>() ＋ AOP（CommandAfter）抓 SQL；
// NeedsDegradation(.Compose)(...) == false 先验锚；未豁免侧断言 SQL 不含敏感列且结果为占位；
// 豁免侧断言 SQL 含该列且结果有值。
//
// 隔离范式：本程序集 AssemblyInfo 已全局 [assembly: Parallelization(Mode = ParallelMode.None)]，
// 故不加 [Collection]（与 FreeSqlColumnTrimTests / FreeSqlProjectionIgnoreTrimTests 同口径）。
using System;
using System.Collections.Generic;
using System.IO;
using FreeSql;
using NCMapper;
using NCMapper.Attributes;
using NCMapper.FreeSql;
using NCMapper.Runtime;
using Xunit;

namespace NCMapper.IntegrationTests;

/// <summary>
/// 多源精确对 SQL 判别 —— 嵌套腿（①②）与 Compose（③④⑤）的 fail-closed 豁免判定。
/// <para>形态与 <see cref="FreeSqlColumnTrimTests.MultiSource_OnlyOneExempt_ProjectionSqlExactPair"/>
/// 同构（两源共用一 DTO、仅一源声明豁免），现场从顶层快照腿移到嵌套腿与 Compose。
/// 实体敏感属性名 Secret 与各 DTO 属性名异名（控制 FreeSql 隐式补列变量，见文件头）。</para>
/// </summary>
public class MultiSourceExactPairTests : IDisposable
{
    /// <summary>敏感属性名（全局忽略清单命中项；实体侧属性名）</summary>
    private const string SecretName = "Secret";

    private readonly List<string> _sqls = new();

    private readonly string _dbPath;

    private readonly IFreeSql _fsql;

    /// <summary>
    /// 构造 —— 建临时 SQLite 库、挂 SQL 捕获钩子，并登记全局忽略清单（命中 Secret）。
    /// </summary>
    public MultiSourceExactPairTests()
    {
        Mapper.ClearCache();
        GlobalMapConfig.ResetForTests();
        RuntimeSnapshotStore.Clear();

        Mapper.RegisterGeneratedConfig(
            new GeneratedMapConfig { IgnoreNames = [SecretName] },
            "MultiSourceExactPair");

        _dbPath = Path.Combine(Path.GetTempPath(), $"ncmapper_msep_{Guid.NewGuid():N}.db");
        _fsql = new FreeSqlBuilder()
            .UseConnectionString(DataType.Sqlite, $"DataSource={_dbPath}")
            .UseAutoSyncStructure(true)
            .Build();

        _fsql.Aop.CommandAfter += (_, e) =>
        {
            lock (_sqls) _sqls.Add(e.Command.CommandText);
        };
    }

    /// <summary>
    /// 释放 —— 清全局状态、释放 FreeSql 实例、删除临时库文件。
    /// </summary>
    public void Dispose()
    {
        Mapper.ClearCache();
        GlobalMapConfig.ResetForTests();
        RuntimeSnapshotStore.Clear();
        _fsql.Dispose();
        try
        {
            if (File.Exists(_dbPath)) File.Delete(_dbPath);
        }
        catch
        {
            // 临时文件删除失败不影响测试结论（下次运行会建新文件）
        }
    }

    // ══════════════════════════ 辅助 ══════════════════════════

    /// <summary>
    /// 取捕获到的 SQL 文本（加锁快照，避免与 AOP 回调竞争）。
    /// </summary>
    /// <returns>本次用例期间执行的 SQL 列表</returns>
    private List<string> SnapshotSqls()
    {
        lock (_sqls) return new List<string>(_sqls);
    }

    /// <summary>
    /// 清空捕获缓冲 —— 多段查询的用例在每段前调用，避免跨段串味。
    /// </summary>
    private void ClearSqls()
    {
        lock (_sqls) _sqls.Clear();
    }

    /// <summary>
    /// 断言所有捕获到的 SQL 都不含指定列名（带双引号形态，避免误伤同名前缀）。
    /// </summary>
    /// <param name="columnName">列名</param>
    /// <param name="because">失败时的场景说明</param>
    private void AssertColumnAbsent(string columnName, string because)
    {
        var sqls = SnapshotSqls();
        Assert.NotEmpty(sqls);
        foreach (var sql in sqls)
        {
            Assert.False(
                sql.Contains($"\"{columnName}\"", StringComparison.Ordinal),
                $"{because}：SQL 里仍出现被忽略的列 \"{columnName}\"，敏感值会被读进内存。实际 SQL：{sql}");
        }
    }

    /// <summary>
    /// 构造一条嵌套属性映射明细（目标属性 ← 指定源属性，可带豁免位；形态同 FreeSqlColumnTrimTests.ExemptPm）。
    /// </summary>
    /// <param name="targetName">目标属性名</param>
    /// <param name="sourceName">源属性名</param>
    /// <param name="type">属性类型</param>
    /// <param name="hasOverrideIgnore">是否声明映射对级豁免（Fluent overrideIgnore 物化位）</param>
    /// <returns>属性映射明细</returns>
    private static RuntimePropertyMapping OwnerPm(string targetName, string sourceName, Type type, bool hasOverrideIgnore)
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
    /// 构造一条目标信号槽（不携带源方向的豁免位载体，供 ComposeMappings 跨表属性豁免判定兜底）。
    /// </summary>
    /// <param name="name">属性名</param>
    /// <param name="type">属性类型</param>
    /// <param name="hasOverrideIgnore">是否声明豁免位</param>
    /// <returns>目标属性信号槽</returns>
    private static RuntimeTargetPropertySlot Slot(string name, Type type, bool hasOverrideIgnore)
        => new()
        {
            Name = name,
            TypeName = type.FullName ?? name,
            TypeRef = type,
            HasOverrideIgnore = hasOverrideIgnore,
        };

    // ══════════════════════════ 嵌套腿夹具（①②） ══════════════════════════

    /// <summary>正族嵌套实体（豁免源，**主源**——Fqn 序在 MseOwnerBeta 前）。</summary>
    public class MseOwnerAlpha
    {
        /// <summary>主键</summary>
        public int Id { get; set; }

        /// <summary>敏感口令（清单命中）</summary>
        public string? Secret { get; set; }
    }

    /// <summary>正族嵌套实体（未豁免源，次源）。</summary>
    public class MseOwnerBeta
    {
        /// <summary>主键</summary>
        public int Id { get; set; }

        /// <summary>敏感口令（清单命中）</summary>
        public string? Secret { get; set; }
    }

    /// <summary>
    /// 正族共享嵌套 DTO（Fluent 注册，无 [MapFrom]）—— 被 MseOwnerAlpha（豁免，主源）与
    /// MseOwnerBeta（未豁免，次源）双源声明；豁免位物化在快照 Target.HasOverrideIgnore。
    /// <para>DTO 属性 Password 与实体属性 Secret **异名**（控制隐式补列变量）。</para>
    /// </summary>
    public class MseOwnerDtoP
    {
        /// <summary>主键</summary>
        public int Id { get; set; }

        /// <summary>敏感口令（读不读由源侧豁免位定）</summary>
        public string? Password { get; set; }
    }

    /// <summary>负族嵌套实体（未豁免源，**主源**——Fqn 序在 MseOwnerEcho 前）。</summary>
    public class MseOwnerDelta
    {
        /// <summary>主键</summary>
        public int Id { get; set; }

        /// <summary>敏感口令（清单命中）</summary>
        public string? Secret { get; set; }
    }

    /// <summary>负族嵌套实体（豁免源，次源）。</summary>
    public class MseOwnerEcho
    {
        /// <summary>主键</summary>
        public int Id { get; set; }

        /// <summary>敏感口令（清单命中）</summary>
        public string? Secret { get; set; }
    }

    /// <summary>负族共享嵌套 DTO（Fluent 注册）—— 被 MseOwnerDelta（未豁免，主源）与 MseOwnerEcho（豁免，次源）双源声明。</summary>
    public class MseOwnerDtoN
    {
        /// <summary>主键</summary>
        public int Id { get; set; }

        /// <summary>敏感口令（读不读由源侧豁免位定）</summary>
        public string? Password { get; set; }
    }

    /// <summary>顶层实体 A —— 导航属性指向正族豁免源。</summary>
    public class MseStaffA
    {
        /// <summary>主键</summary>
        public int Id { get; set; }

        /// <summary>姓名（正常列，正向对照）</summary>
        public string? Name { get; set; }

        /// <summary>外键</summary>
        public int? OwnerId { get; set; }

        /// <summary>嵌套导航（[Navigate] 显式声明，FreeSql 按此建 JOIN，同 FsTopic.Category 形态）</summary>
        [global::FreeSql.DataAnnotations.Navigate(nameof(OwnerId))]
        public MseOwnerAlpha? Owner { get; set; }
    }

    /// <summary>顶层实体 C —— 导航属性指向负族未豁免主源。</summary>
    public class MseStaffC
    {
        /// <summary>主键</summary>
        public int Id { get; set; }

        /// <summary>姓名（正常列，正向对照）</summary>
        public string? Name { get; set; }

        /// <summary>外键</summary>
        public int? OwnerId { get; set; }

        /// <summary>嵌套导航（[Navigate] 显式声明，FreeSql 按此建 JOIN）</summary>
        [global::FreeSql.DataAnnotations.Navigate(nameof(OwnerId))]
        public MseOwnerDelta? Owner { get; set; }
    }

    /// <summary>顶层 DTO A（特性对，无注册表条目）—— 嵌套属性承载正族共享 DTO。</summary>
    [MapFrom(typeof(MseStaffA))]
    public class MseStaffDtoA
    {
        /// <summary>主键</summary>
        public int Id { get; set; }

        /// <summary>姓名</summary>
        public string? Name { get; set; }

        /// <summary>嵌套（正族）</summary>
        public MseOwnerDtoP? Owner { get; set; }
    }

    /// <summary>顶层 DTO C（特性对，无注册表条目）—— 嵌套属性承载负族共享 DTO。</summary>
    [MapFrom(typeof(MseStaffC))]
    public class MseStaffDtoC
    {
        /// <summary>主键</summary>
        public int Id { get; set; }

        /// <summary>姓名</summary>
        public string? Name { get; set; }

        /// <summary>嵌套（负族）</summary>
        public MseOwnerDtoN? Owner { get; set; }
    }

    /// <summary>
    /// 登记正族/负族共享嵌套 DTO 的一条源声明（Fluent 通道，明细形态）。
    /// </summary>
    /// <param name="source">嵌套源实体类型</param>
    /// <param name="target">共享嵌套 DTO 类型</param>
    /// <param name="passwordExempt">Password 属性是否声明豁免位</param>
    private static void RegisterOwnerPair(Type source, Type target, bool passwordExempt)
    {
        var props = new List<RuntimePropertyMapping>
        {
            OwnerPm(nameof(MseOwnerDtoP.Id), nameof(MseOwnerAlpha.Id), typeof(int), hasOverrideIgnore: false),
            OwnerPm(nameof(MseOwnerDtoP.Password), SecretName, typeof(string), hasOverrideIgnore: passwordExempt),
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
    /// 验收 1（AC-2，①②）：嵌套腿多源精确对 —— 未豁免主源 SQL 不含敏感列，豁免主源 SQL 含该列且结果有值。
    /// <para>两族共享嵌套 DTO、主源取向分立（见文件头「主源门校准」）：</para>
    /// <para>· 负族（主源 = 未豁免 MseOwnerDelta）——**判别力核心**：精确对口径下嵌套明细腿
    ///   <c>HasOverrideIgnore(Password, Delta) == false</c> → 源字段 Secret 命中全局清单 → 跳过绑定；
    ///   旧并集口径会命中次源 MseOwnerEcho 的豁免位 → 绑定 → SQL 含 <c>"Secret"</c>（fail-open）。</para>
    /// <para>· 正族（主源 = 豁免 MseOwnerAlpha）——豁免生效正向：SQL 含 <c>"Secret"</c> 且值回填。</para>
    /// </summary>
    [Fact]
    public void Nested_MultiSource_OnlyOneExempt_SqlExactPair()
    {
        // 多源注册：每族嵌套 DTO 两条源声明（豁免位按源分立）
        RegisterOwnerPair(typeof(MseOwnerAlpha), typeof(MseOwnerDtoP), passwordExempt: true);
        RegisterOwnerPair(typeof(MseOwnerBeta), typeof(MseOwnerDtoP), passwordExempt: false);
        RegisterOwnerPair(typeof(MseOwnerDelta), typeof(MseOwnerDtoN), passwordExempt: false);
        RegisterOwnerPair(typeof(MseOwnerEcho), typeof(MseOwnerDtoN), passwordExempt: true);
        FreeSqlDegradationDetector.ClearCache();

        // 灌种子数据（口令异值——结果落谁的值可区分）
        _fsql.Insert(new MseOwnerAlpha { Id = 1, Secret = "PW-A" }).ExecuteAffrows();
        _fsql.Insert(new MseOwnerDelta { Id = 1, Secret = "PW-C" }).ExecuteAffrows();
        _fsql.Insert(new MseStaffA { Id = 1, Name = "Alice", OwnerId = 1 }).ExecuteAffrows();
        _fsql.Insert(new MseStaffC { Id = 1, Name = "Carol", OwnerId = 1 }).ExecuteAffrows();

        // 先验锚①：四条源声明都已注册，豁免位按源分立（防 vacuous）
        Assert.NotNull(RuntimeSnapshotStore.FindByPair(typeof(MseOwnerAlpha), typeof(MseOwnerDtoP)));
        Assert.NotNull(RuntimeSnapshotStore.FindByPair(typeof(MseOwnerBeta), typeof(MseOwnerDtoP)));
        Assert.NotNull(RuntimeSnapshotStore.FindByPair(typeof(MseOwnerDelta), typeof(MseOwnerDtoN)));
        Assert.NotNull(RuntimeSnapshotStore.FindByPair(typeof(MseOwnerEcho), typeof(MseOwnerDtoN)));
        Assert.True(RuntimeSnapshotStore.TryGetTargetSlotOverrideIgnore(
            typeof(MseOwnerAlpha), typeof(MseOwnerDtoP), nameof(MseOwnerDtoP.Password)));
        Assert.False(RuntimeSnapshotStore.TryGetTargetSlotOverrideIgnore(
            typeof(MseOwnerBeta), typeof(MseOwnerDtoP), nameof(MseOwnerDtoP.Password)));
        Assert.False(RuntimeSnapshotStore.TryGetTargetSlotOverrideIgnore(
            typeof(MseOwnerDelta), typeof(MseOwnerDtoN), nameof(MseOwnerDtoN.Password)));
        Assert.True(RuntimeSnapshotStore.TryGetTargetSlotOverrideIgnore(
            typeof(MseOwnerEcho), typeof(MseOwnerDtoN), nameof(MseOwnerDtoN.Password)));

        // 先验锚②：两条顶层对都不降级（降级会整表查，SQL 断言失去意义）
        Assert.False(FreeSqlDegradationDetector.NeedsDegradation(
                typeof(MseStaffA), typeof(MseStaffDtoA), out var reasonA),
            $"正族顶层对不应降级（实际触发：{reasonA}）");
        Assert.False(FreeSqlDegradationDetector.NeedsDegradation(
                typeof(MseStaffC), typeof(MseStaffDtoC), out var reasonC),
            $"负族顶层对不应降级（实际触发：{reasonC}）");

        // ── 负族：主源 = 未豁免源（判别力核心）——SQL 不含敏感列、结果占位 ──
        ClearSqls();
        List<MseStaffDtoC> listC = [];
        var traceC = CaptureTrace(() =>
            listC = _fsql.Select<MseStaffC>().AsDto().ToList<MseStaffDtoC>());

        AssertColumnAbsent(SecretName, "负族未豁免主源（精确对：本源未声明豁免，次源豁免位不得放行）");
        Assert.Contains("命中全局忽略清单", traceC, StringComparison.Ordinal);
        Assert.Single(listC);
        Assert.Equal("Carol", listC[0].Name);
        var ownerC = listC[0].Owner;
        Assert.NotNull(ownerC); // 嵌套投影确实构建（非主源门跳过）——防 vacuous
        Assert.Equal(1, ownerC!.Id);
        Assert.Null(ownerC.Password);

        // ── 正族：主源 = 豁免源 —— SQL 含该列、结果有值 ──
        ClearSqls();
        var listA = _fsql.Select<MseStaffA>().AsDto().ToList<MseStaffDtoA>();
        var sqlsA = SnapshotSqls();
        Assert.NotEmpty(sqlsA);
        Assert.Contains(sqlsA, s => s.Contains($"\"{SecretName}\"", StringComparison.Ordinal));
        Assert.Single(listA);
        Assert.Equal("Alice", listA[0].Name);
        var ownerA = listA[0].Owner;
        Assert.NotNull(ownerA);
        Assert.Equal("PW-A", ownerA!.Password);
    }

    /// <summary>
    /// 在开启 Trace 的前提下执行查询并回收 Trace 文本（分支证据）。
    /// <para>始终在 finally 里还原全局开关，避免 Trace 状态泄漏到其他用例。</para>
    /// </summary>
    /// <param name="query">要执行的查询</param>
    /// <returns>本次查询产生的 Trace 文本</returns>
    private static string CaptureTrace(Action query)
    {
        var writer = new StringWriter();
        var previousEnabled = MapTracer.GloballyEnabled;
        var previousOutput = MapTracer.GlobalOutput;
        MapTracer.GloballyEnabled = true;
        MapTracer.GlobalOutput = writer;
        try
        {
            query();
        }
        finally
        {
            MapTracer.GloballyEnabled = previousEnabled;
            MapTracer.GlobalOutput = previousOutput;
        }
        return writer.ToString();
    }

    // ══════════════════════════ Compose 夹具（③④⑤） ══════════════════════════

    /// <summary>Compose 主源实体 A（快照腿对，Fluent 通道——豁免位按本卡判别设计走快照）。</summary>
    public class MseEmpA
    {
        /// <summary>主键</summary>
        public int Id { get; set; }

        /// <summary>姓名</summary>
        public string? Name { get; set; }

        /// <summary>部门外键</summary>
        public int DeptId { get; set; }

        /// <summary>敏感口令（清单命中；④ 主源腿判定对象）</summary>
        public string? Secret { get; set; }
    }

    /// <summary>Compose 主源实体 B（兜底腿对，特性通道 [MapFrom]）。</summary>
    public class MseEmpB
    {
        /// <summary>主键</summary>
        public int Id { get; set; }

        /// <summary>姓名</summary>
        public string? Name { get; set; }

        /// <summary>部门外键</summary>
        public int DeptId { get; set; }

        /// <summary>敏感口令（清单命中；⑤ 兜底腿判定对象）</summary>
        public string? Secret { get; set; }
    }

    /// <summary>Compose 副源实体（部门）—— EditorSecret 经 ③ 副源腿跨表判定。</summary>
    public class MseDept
    {
        /// <summary>主键</summary>
        public int Id { get; set; }

        /// <summary>部门名</summary>
        public string? DeptName { get; set; }

        /// <summary>敏感口令（清单命中；③ 副源腿判定对象）</summary>
        public string? Secret { get; set; }
    }

    /// <summary>
    /// Compose DTO A（**Fluent 通道**，无 [MapFrom]——与 Fluent 快照条目同通道，D1 互斥不冲突）。
    /// <para>OwnerSecret（④ 主源 pm 腿）与 EditorSecret（③ 副源 cm 腿）声明豁免位；
    /// 快照腿构建后两列照常绑定（豁免生效正向）。</para>
    /// </summary>
    public class MseComposeDtoA
    {
        /// <summary>主键</summary>
        public int Id { get; set; }

        /// <summary>姓名（主源 Name）</summary>
        public string? StaffName { get; set; }

        /// <summary>部门名（副源 DeptName——③ cm 腿正向对照）</summary>
        public string? Department { get; set; }

        /// <summary>敏感口令（主源 Secret——④ 腿豁免对象）</summary>
        public string? OwnerSecret { get; set; }

        /// <summary>敏感口令（副源 Secret——③ 腿豁免对象）</summary>
        public string? EditorSecret { get; set; }
    }

    /// <summary>
    /// Compose DTO B（**特性通道** [MapFrom(MseEmpB)]，无注册表条目 → 内核走兜底腿 ⑤）。
    /// <para>OwnerSecret 与 EditorSecret 均未声明豁免：精确对口径下主源/副源 Secret 均被
    /// 忽略判定拦下；旧并集口径会在 A 侧 DTO 豁免位存在时放行（fail-open）。</para>
    /// </summary>
    [MapFrom(typeof(MseEmpB))]
    public class MseComposeDtoB
    {
        /// <summary>主键</summary>
        public int Id { get; set; }

        /// <summary>姓名</summary>
        [MapProperty(typeof(MseEmpB), nameof(MseEmpB.Name))]
        public string? StaffName { get; set; }

        /// <summary>部门名</summary>
        [MapProperty(typeof(MseDept), nameof(MseDept.DeptName))]
        public string? Department { get; set; }

        /// <summary>敏感口令（主源 Secret——未豁免，⑤ 腿应拦）</summary>
        [MapProperty(typeof(MseEmpB), nameof(MseEmpB.Secret))]
        public string? OwnerSecret { get; set; }

        /// <summary>敏感口令（副源 Secret——未豁免，⑤ 腿应拦）</summary>
        [MapProperty(typeof(MseDept), nameof(MseDept.Secret))]
        public string? EditorSecret { get; set; }
    }

    /// <summary>
    /// 验收 2（AC-2，③④⑤）：Compose 多源精确对 —— 未豁免对 SQL 不含敏感列，豁免对 SQL 含该列且结果有值。
    /// <para>A 对（Fluent 快照腿）：③ 副源腿（EditorSecret ← MseDept.Secret，豁免 → b."Secret"）
    /// 与 ④ 主源腿（OwnerSecret ← MseEmpA.Secret，豁免 → a."Secret"）均照常绑定；</para>
    /// <para>B 对（特性兜底腿 ⑤，D4 前置解析形态）：OwnerSecret/EditorSecret 未豁免 →
    /// 精确对口径下源字段 Secret 命中全局清单 → 跳过绑定；并集口径（A 对豁免位存在时）
    /// 会放行 → a."Secret"/b."Secret" 进 SELECT（fail-open 判别位）。</para>
    /// </summary>
    [Fact]
    public void Compose_MultiSource_OnlyOneExempt_SqlExactPair()
    {
        // A 对：Fluent 快照条目（pm 主源明细 + cm 跨表明细，豁免位按属性分立）
        var pmProps = new List<RuntimePropertyMapping>
        {
            OwnerPm(nameof(MseComposeDtoA.Id), nameof(MseEmpA.Id), typeof(int), hasOverrideIgnore: false),
            OwnerPm(nameof(MseComposeDtoA.StaffName), nameof(MseEmpA.Name), typeof(string), hasOverrideIgnore: false),
            OwnerPm(nameof(MseComposeDtoA.OwnerSecret), SecretName, typeof(string), hasOverrideIgnore: true),
        };
        var cmMappings = new[]
        {
            new RuntimeComposeMapping
            {
                TargetPropertyName = nameof(MseComposeDtoA.Department),
                SubSourceTypeRef = typeof(MseDept),
                SubSourceTypeName = typeof(MseDept).FullName!,
                SourcePathNames = [nameof(MseDept.DeptName)],
            },
            new RuntimeComposeMapping
            {
                TargetPropertyName = nameof(MseComposeDtoA.EditorSecret),
                SubSourceTypeRef = typeof(MseDept),
                SubSourceTypeName = typeof(MseDept).FullName!,
                SourcePathNames = [SecretName],
            },
        };
        RuntimeSnapshotStore.Register(new RuntimeMapperMetadata
        {
            SourceType = typeof(MseEmpA),
            TargetType = typeof(MseComposeDtoA),
            SourceTypeFqn = typeof(MseEmpA).FullName!,
            TargetTypeFqn = typeof(MseComposeDtoA).FullName!,
            Channel = RuntimeMappingChannel.Fluent,
            IsFluentForward = true,
            Properties = pmProps.ToArray(),
            ComposeMappings = cmMappings,
            AllTargetSlots =
            [
                Slot(nameof(MseComposeDtoA.Id), typeof(int), hasOverrideIgnore: false),
                Slot(nameof(MseComposeDtoA.StaffName), typeof(string), hasOverrideIgnore: false),
                Slot(nameof(MseComposeDtoA.Department), typeof(string), hasOverrideIgnore: false),
                Slot(nameof(MseComposeDtoA.OwnerSecret), typeof(string), hasOverrideIgnore: true),
                Slot(nameof(MseComposeDtoA.EditorSecret), typeof(string), hasOverrideIgnore: true),
            ],
        });
        // 副源对（③ 副源腿的精确对判别键是 (MseDept, MseComposeDtoA)——豁免位必须挂在这条对上）
        RuntimeSnapshotStore.Register(new RuntimeMapperMetadata
        {
            SourceType = typeof(MseDept),
            TargetType = typeof(MseComposeDtoA),
            SourceTypeFqn = typeof(MseDept).FullName!,
            TargetTypeFqn = typeof(MseComposeDtoA).FullName!,
            Channel = RuntimeMappingChannel.Fluent,
            IsFluentForward = true,
            Properties =
            [
                OwnerPm(nameof(MseComposeDtoA.EditorSecret), SecretName, typeof(string), hasOverrideIgnore: true),
            ],
            AllTargetSlots =
            [
                Slot(nameof(MseComposeDtoA.EditorSecret), typeof(string), hasOverrideIgnore: true),
            ],
        });
        FreeSqlDegradationDetector.ClearCache();

        // 灌种子数据（两主源口令异值；部门口令共用一行）
        _fsql.Insert(new MseDept { Id = 1, DeptName = "研发部", Secret = "DEPT-SECRET" }).ExecuteAffrows();
        _fsql.Insert(new MseEmpA { Id = 1, Name = "Alice", DeptId = 1, Secret = "PW-A" }).ExecuteAffrows();
        _fsql.Insert(new MseEmpB { Id = 1, Name = "Bob", DeptId = 1, Secret = "PW-B" }).ExecuteAffrows();

        // 先验锚①：A 对已注册且两个豁免位均 true；B 对无注册条目（兜底腿前提）
        Assert.NotNull(RuntimeSnapshotStore.FindByPair(typeof(MseEmpA), typeof(MseComposeDtoA)));
        Assert.Null(RuntimeSnapshotStore.FindByPair(typeof(MseEmpB), typeof(MseComposeDtoB)));
        Assert.True(RuntimeSnapshotStore.TryGetTargetSlotOverrideIgnore(
            typeof(MseEmpA), typeof(MseComposeDtoA), nameof(MseComposeDtoA.OwnerSecret)));
        Assert.True(RuntimeSnapshotStore.TryGetTargetSlotOverrideIgnore(
            typeof(MseEmpA), typeof(MseComposeDtoA), nameof(MseComposeDtoA.EditorSecret)));

        // 先验锚②：两对都不降级（任何一侧降级都会实体查 + 内存映射，SQL 断言失去意义）
        Assert.False(FreeSqlDegradationDetector.NeedsDegradationCompose(
                typeof(MseEmpA), [typeof(MseDept)], typeof(MseComposeDtoA), out var reasonA),
            $"A 对（快照腿）不应降级（实际触发：{reasonA}）");
        Assert.False(FreeSqlDegradationDetector.NeedsDegradationCompose(
                typeof(MseEmpB), [typeof(MseDept)], typeof(MseComposeDtoB), out var reasonB),
            $"B 对（兜底腿）不应降级（实际触发：{reasonB}）");

        // ── B 对：未豁免（特性兜底腿 ⑤）——SQL 不含敏感列、结果占位 ──
        ClearSqls();
        var listB = _fsql.Select<MseEmpB, MseDept>()
            .LeftJoin((a, b) => a.DeptId == b.Id)
            .AsDto().ToList<MseComposeDtoB>();

        AssertColumnAbsent(SecretName, "B 对未豁免（精确对：本对未声明豁免，A 对豁免位不得放行）");
        Assert.Single(listB);
        Assert.Equal("Bob", listB[0].StaffName);
        Assert.Equal("研发部", listB[0].Department);
        Assert.Null(listB[0].OwnerSecret);
        Assert.Null(listB[0].EditorSecret);

        // ── A 对：豁免（快照腿 ③④）——SQL 含该列、结果有值 ──
        ClearSqls();
        var listA = _fsql.Select<MseEmpA, MseDept>()
            .LeftJoin((a, b) => a.DeptId == b.Id)
            .AsDto().ToList<MseComposeDtoA>();
        var sqlsA = SnapshotSqls();
        Assert.NotEmpty(sqlsA);
        Assert.Contains(sqlsA, s => s.Contains($"\"{SecretName}\"", StringComparison.Ordinal));
        Assert.Single(listA);
        Assert.Equal("Alice", listA[0].StaffName);
        Assert.Equal("研发部", listA[0].Department);
        Assert.Equal("PW-A", listA[0].OwnerSecret);
        Assert.Equal("DEPT-SECRET", listA[0].EditorSecret);
    }
}
