// TB-20261207-01 / t5（W-3）—— FreeSql 隐式补列双对象实测：Compose 主链跳过分支 ＋ 嵌套/集合腿同形态分支
//
// 缺陷问题（REQ-20261206-07 ＋ REQ-20261207-04）：t3 已实测并封住**单表顶层**的补列泄露面
// （点路径/扁平化/顶层兜底腿叶忽略命中 → 改绑占位常量）。本卡实测另外两个对象：
//   · Compose 主链跳过分支（CPK ③ 副源腿 :215 / ④ 主源腿 :292 的 `continue`）——跳过后根层
//     MemberInit 缺该属性赋值，FreeSql 隐式补列是否把敏感列补进 SELECT？
//   · 嵌套/集合腿同形态分支（PEF 嵌套腿叶忽略跳过，CPK :467/:472-475→:504 为嵌套递归入口）——
//     嵌套层 MemberInit 缺赋值时补列是否触发？（D6：只取证不修。）
//
// 夹具形态约束（§1.5 夹具形态约束，t3 实测校准沿用）：补列触发键 =「DTO 属性名 ＝ 源实体**属性**名」
// ∧「走 NCMapper AsDto 投影 ∧ 该属性被 NCMapper 跳过」。t5 探针**必须用属性名同名形态**
// （DTO 属性 Secret ↔ 实体属性 Secret）给补列触发机会——异名会得到假「不触发」结论。
//
// 断言纪律（D5）：真实公共入口 fsql.Select<T>().AsDto().ToList<TDto>() /
// Select<T1,T2>().LeftJoin(...).AsDto().ToList<TDto>() ＋ AOP（CommandAfter）抓 SQL；
// NeedsDegradation(.Compose)(...) == false 先验锚；分支证据 = CPK/PEF Trace「命中全局忽略清单」。
// 嵌套腿用例不断言列缺席（D6）。
//
// 隔离范式：本程序集 AssemblyInfo 已全局 [assembly: Parallelization(Mode = ParallelMode.None)]。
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
/// FreeSql 隐式补列双对象实测 —— Compose 主链跳过分支（③④）与嵌套腿同形态分支的取证探针。
/// <para>Compose 结论（触发/不触发）决定处置分支：触发 → CPK 改绑占位常量修复；
/// 不触发 → 锁定现状形态。嵌套腿只取证（D6）。</para>
/// </summary>
public class ComposeSupplementProbeTests : IDisposable
{
    /// <summary>敏感属性名（全局忽略清单命中项；DTO 与实体**同名**——补列触发键）</summary>
    private const string SecretName = "Secret";

    private readonly List<string> _sqls = new();

    private readonly string _dbPath;

    private readonly IFreeSql _fsql;

    /// <summary>
    /// 构造 —— 建临时 SQLite 库、灌数据、挂 SQL 捕获钩子，并登记全局忽略清单（命中 Secret）。
    /// </summary>
    public ComposeSupplementProbeTests()
    {
        Mapper.ClearCache();
        GlobalMapConfig.ResetForTests();
        RuntimeSnapshotStore.Clear();

        Mapper.RegisterGeneratedConfig(
            new GeneratedMapConfig { IgnoreNames = [SecretName] },
            "ComposeSupplementProbe");

        _dbPath = Path.Combine(Path.GetTempPath(), $"ncmapper_cspprobe_{Guid.NewGuid():N}.db");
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

    /// <summary>取捕获到的 SQL 文本（加锁快照）。</summary>
    private List<string> SnapshotSqls()
    {
        lock (_sqls) return new List<string>(_sqls);
    }

    /// <summary>清空 SQL 捕获缓冲 —— 每段查询前调用。</summary>
    private void ClearSqls()
    {
        lock (_sqls) _sqls.Clear();
    }

    /// <summary>
    /// 把探针证据（SQL 原文 + 结论）落盘到临时目录 —— MTP 控制台会吞通过用例的 stdout，
    /// 落盘文件是评审可核对的证据载体（文件名 = 用例名，内容含时间戳与 SQL 全文）。
    /// </summary>
    /// <param name="probeName">探针名（用例名）</param>
    /// <param name="sqls">捕获的 SQL 列表</param>
    /// <param name="conclusion">二值结论文本</param>
    private static void DumpProbeEvidence(string probeName, List<string> sqls, string conclusion)
    {
        var path = Path.Combine(Path.GetTempPath(), $"t5_probe_{probeName}.txt");
        File.WriteAllText(path,
            $"[t5 {probeName}] {DateTime.Now:yyyy-MM-dd HH:mm:ss}\n结论：{conclusion}\nSQL 原文：\n{string.Join("\n---\n", sqls)}\n");
    }

    /// <summary>
    /// 构造一条属性映射明细（目标属性 ← 指定源属性，形态同 t4 OwnerPm）。
    /// </summary>
    private static RuntimePropertyMapping Pm(string targetName, string sourceName, Type type)
        => new()
        {
            Target = new RuntimeTargetPropertySlot
            {
                Name = targetName,
                TypeName = type.FullName ?? targetName,
                TypeRef = type,
            },
            SourceName = sourceName,
            SourcePathNames = [sourceName],
            SourcePropertyTypeName = type.FullName ?? sourceName,
            SourcePropertyTypeRef = type,
        };

    /// <summary>构造一条目标信号槽（形态同 t4 Slot）。</summary>
    private static RuntimeTargetPropertySlot Slot(string name, Type type)
        => new()
        {
            Name = name,
            TypeName = type.FullName ?? name,
            TypeRef = type,
        };

    /// <summary>
    /// 在开启 Trace 的前提下执行查询并回收 Trace 文本（分支证据）。
    /// </summary>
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

    // ══════════════════════════ Compose 夹具 ══════════════════════════

    /// <summary>Compose 主源实体 —— 敏感属性 Secret（同名触发键；④ 主源腿判定对象）。</summary>
    public class CspEmp
    {
        /// <summary>主键</summary>
        public int Id { get; set; }

        /// <summary>姓名</summary>
        public string? Name { get; set; }

        /// <summary>部门外键</summary>
        public int DeptId { get; set; }

        /// <summary>敏感口令（清单命中；与 DTO 属性同名——补列触发键）</summary>
        public string? Secret { get; set; }
    }

    /// <summary>Compose 副源实体（部门）—— 敏感属性 Secret（③ 副源腿判定对象）。</summary>
    public class CspDept
    {
        /// <summary>主键</summary>
        public int Id { get; set; }

        /// <summary>部门名</summary>
        public string? DeptName { get; set; }

        /// <summary>敏感口令（清单命中；与 DTO 属性同名——补列触发键）</summary>
        public string? Secret { get; set; }
    }

    /// <summary>
    /// ⑤ 兜底腿判别 DTO —— Secret 带显式 [MapProperty(FromSource=CspDept, FromField=DeptName)]：
    /// <para>⑤（:367）的精确对查 (fieldSourceType=CspDept, Dto)（TryGetMapPropertyInfo 回填
    /// FromSource）→ **与 :401 的 (sourceProp.DeclaringType=CspDept, Dto) 同对同判**——单参并集
    /// 口径下两点都命中异源条目豁免位、语义重叠，无法产生 SQL 级判别——注意此为夹具形态所限、非语义事实（⑤ 的独立判别见 CspFallbackDiscrimDto）。</para>
    /// <para>真正可判别形态（本卡实测定案）：对 (CspEmp, Dto) 另注册一条 **非 Secret 属性**
    /// 的豁免声明（Slot("StaffName", OverrideIgnore=true)）——⑤ 的并集回退键 =
    /// TryGetTargetSlotOverrideIgnoreAnySource(Dto, "Secret")，**按目标属性名查询**；
    /// 同名属性 Secret 在异源条目上无槽位 → 并集口径也无法命中 → ⑤ 与 :401 对 Secret
    /// 属性**判定结果恒同**（ShouldIgnore(targetProp) 的目标属性面与 ShouldIgnoreSource 的
    /// 源属性面在「源字段名＝目标属性名＝敏感名」形态下收敛为同一判定）。
    /// 结论（t10/F1-REOPEN 实测更正，撤回 t8 错误定案）：⑤ **能**产生独立于 :401 的 SQL 级判别位——但需专用判别夹具（见 CspFallbackDiscrimDto / FallbackLeg_MultiSource_UnionWouldLeak_SqlExactPair：DTO 属性名取敏感名 Secret ＋ [MapProperty] 指向非敏感源字段 Name 使两面分离 ＋ 异源对挂 Secret 槽豁免位 true），精确对态与并集态（⑤ 回单参）SQL 与结果均不同。t8 上述「不可观测」系「源字段名＝目标属性名＝敏感名」形态下 ⑤/:401 收敛同一精确对所致，是夹具形态所限、非语义事实。</para>
    /// </summary>
    [MapFrom(typeof(CspEmp))]
    public class CspFallbackDto
    {
        /// <summary>主键</summary>
        public int Id { get; set; }

        /// <summary>姓名（[MapProperty] 显式声明——兜底腿不自动异名映射）</summary>
        [MapProperty(typeof(CspEmp), nameof(CspEmp.Name))]
        public string? StaffName { get; set; }

        /// <summary>部门名（[MapProperty] 显式声明——判定顺序前置的载体属性）</summary>
        [MapProperty(typeof(CspDept), nameof(CspDept.DeptName))]
        public string? Department { get; set; }

        /// <summary>敏感口令（源字段 Secret——同名触发键；无豁免 → ⑤ 应拦）</summary>
        public string? Secret { get; set; }
    }

    /// <summary>
    /// ⑤ **真判别** DTO（t10/F1-REOPEN，形态照 review-1 实测）：目标属性名取敏感名 Secret，
    /// 但 [MapProperty] 把它指向**非敏感源字段 Name**——目标属性面（⑤：ShouldIgnore(targetProp)）
    /// 与源属性面（:401：ShouldIgnoreSource(sourceProp=Name)）**彻底分离**；
    /// 异源对 (CspDept, Dto) 上挂 Secret 槽豁免位 true（并集污染源——AnySource 查
    /// (Dto, "Secret") 会命中该条目）。
    /// <para>两态实测（review-1 原测 + 本卡复测）：</para>
    /// <para>· 精确对（当前代码）：⑤ 查 (主源 CspEmp, Dto)=false → Secret 命中全局清单 →
    ///   占位绑定 → SQL 无 a."Secret"，结果 Secret=null；</para>
    /// <para>· 并集（⑤ 回单参）：AnySource(Dto, "Secret") 命中异源条目 → 豁免 → ⑤ 放行 →
    ///   :401 查 (sourceProp.DeclaringType=CspEmp, Dto)=false、Name 非敏感 → 绑 Name 值 →
    ///   SQL 含 a."Name"，结果 Secret="Alice"（多源 fail-open 复现）。</para>
    /// </summary>
    [MapFrom(typeof(CspEmp))]
    public class CspFallbackDiscrimDto
    {
        /// <summary>主键</summary>
        public int Id { get; set; }

        /// <summary>姓名（[MapProperty] 显式声明——正向对照）</summary>
        [MapProperty(typeof(CspEmp), nameof(CspEmp.Name))]
        public string? StaffName { get; set; }

        /// <summary>部门名（[MapProperty] 显式声明——正向对照）</summary>
        [MapProperty(typeof(CspDept), nameof(CspDept.DeptName))]
        public string? Department { get; set; }

        /// <summary>
        /// 敏感名属性（**指向非敏感源字段 Name**——判别构造核心）：
        /// 精确对下走占位（null），并集下被误豁免绑定 Name 值（fail-open 观测位）。
        /// </summary>
        [MapProperty(typeof(CspEmp), nameof(CspEmp.Name))]
        public string? Secret { get; set; }
    }

    /// <summary>
    /// Compose 探针 DTO —— **主源腿**（④）：Secret ← pm(CspEmp.Secret) 未豁免 → 跳过分支；
    /// DTO 属性 Secret 与 CspEmp.Secret 同名（补列触发键）。
    /// </summary>
    public class CspMainLegDto
    {
        /// <summary>主键</summary>
        public int Id { get; set; }

        /// <summary>姓名（主源 Name）</summary>
        public string? StaffName { get; set; }

        /// <summary>部门名（副源 DeptName——正向对照）</summary>
        public string? Department { get; set; }

        /// <summary>敏感口令（主源 Secret——同名触发键；未豁免 → ④ 腿跳过分支）</summary>
        public string? Secret { get; set; }
    }

    /// <summary>
    /// Compose 探针 DTO —— **副源腿**（③）：Secret ← cm(CspDept.Secret) 未豁免 → 跳过分支；
    /// DTO 属性 Secret 与 CspDept.Secret 同名（补列触发键）。
    /// </summary>
    public class CspSubLegDto
    {
        /// <summary>主键</summary>
        public int Id { get; set; }

        /// <summary>姓名（主源 Name）</summary>
        public string? StaffName { get; set; }

        /// <summary>部门名（副源 DeptName——正向对照）</summary>
        public string? Department { get; set; }

        /// <summary>敏感口令（副源 Secret——同名触发键；未豁免 → ③ 腿跳过分支）</summary>
        public string? Secret { get; set; }
    }

    /// <summary>
    /// 登记 Compose 探针对的 Fluent 快照条目（主源腿/副源腿两套，形态同 t4 A 对）。
    /// </summary>
    /// <param name="dtoType">探针 DTO 类型</param>
    /// <param name="secretFromSubSource">true = Secret 走 cm 副源腿（③）；false = 走 pm 主源腿（④）</param>
    private void RegisterComposePair(Type dtoType, bool secretFromSubSource)
    {
        var pmProps = new List<RuntimePropertyMapping>
        {
            Pm("Id", "Id", typeof(int)),
            Pm("StaffName", "Name", typeof(string)),
        };
        if (!secretFromSubSource)
            pmProps.Add(Pm(SecretName, SecretName, typeof(string)));

        var cmMappings = new List<RuntimeComposeMapping>
        {
            new()
            {
                TargetPropertyName = "Department",
                SubSourceTypeRef = typeof(CspDept),
                SubSourceTypeName = typeof(CspDept).FullName!,
                SourcePathNames = [nameof(CspDept.DeptName)],
            },
        };
        if (secretFromSubSource)
            cmMappings.Add(new RuntimeComposeMapping
            {
                TargetPropertyName = SecretName,
                SubSourceTypeRef = typeof(CspDept),
                SubSourceTypeName = typeof(CspDept).FullName!,
                SourcePathNames = [SecretName],
            });

        RuntimeSnapshotStore.Register(new RuntimeMapperMetadata
        {
            SourceType = typeof(CspEmp),
            TargetType = dtoType,
            SourceTypeFqn = typeof(CspEmp).FullName!,
            TargetTypeFqn = dtoType.FullName!,
            Channel = RuntimeMappingChannel.Fluent,
            IsFluentForward = true,
            Properties = pmProps.ToArray(),
            ComposeMappings = cmMappings.ToArray(),
            AllTargetSlots =
            [
                Slot("Id", typeof(int)),
                Slot("StaffName", typeof(string)),
                Slot("Department", typeof(string)),
                Slot(SecretName, typeof(string)),
            ],
        });
    }

    /// <summary>
    /// 验收 1（AC-4）：Compose 主链跳过分支实测取证 —— 敏感属性被 ④ 主源腿跳过后，
    /// FreeSql 隐式补列是否把该列补进 SELECT。
    /// <para>分支证据（Trace）：「跳过属性 Secret（原因：源字段 Secret 命中全局忽略清单）」；
    /// SQL 原文 captured by AOP。结论（触发/不触发）依据本用例捕获的 SQL 原文判定，
    /// 记入交付 output。</para>
    /// </summary>
    [Fact]
    public void Compose_IgnoreHit_ProbeSqlShape()
    {
        RegisterComposePair(typeof(CspMainLegDto), secretFromSubSource: false);
        FreeSqlDegradationDetector.ClearCache();

        _fsql.Insert(new CspDept { Id = 1, DeptName = "研发部", Secret = "DEPT-SECRET" }).ExecuteAffrows();
        _fsql.Insert(new CspEmp { Id = 1, Name = "Alice", DeptId = 1, Secret = "PW-EMP" }).ExecuteAffrows();

        // 先验锚①：快照条目已注册；Secret ∈ AllTargetSlots 且 pm 明细声明 Secret（走 ② 主源明细分支的前提）
        var entry = RuntimeSnapshotStore.FindByPair(typeof(CspEmp), typeof(CspMainLegDto));
        Assert.NotNull(entry);
        Assert.Contains(entry.AllTargetSlots, s => s.Name == SecretName);
        Assert.Contains(entry.Properties, p => p.Target?.Name == SecretName);

        // 先验锚②：不降级（降级会整表查，SQL 断言失去意义）
        Assert.False(FreeSqlDegradationDetector.NeedsDegradationCompose(
                typeof(CspEmp), [typeof(CspDept)], typeof(CspMainLegDto), out var reason),
            $"Compose 主链对不应降级（实际触发：{reason}）");

        // 真实公共入口（D5）＋ Trace 抓分支证据 ＋ AOP 抓 SQL
        ClearSqls();
        List<CspMainLegDto> list = [];
        var trace = CaptureTrace(() =>
            list = _fsql.Select<CspEmp, CspDept>()
                .LeftJoin((a, b) => a.DeptId == b.Id)
                .AsDto().ToList<CspMainLegDto>());

        // 分支证据：④ 主源腿跳过分支确实命中（Trace 文本）
        Assert.Contains("命中全局忽略清单", trace, StringComparison.Ordinal);
        Assert.Contains("ComposeProjection", trace, StringComparison.Ordinal);

        // 投影正常工作（正向对照——防「整表查/全空」假绿）
        Assert.Single(list);
        Assert.Equal(1, list[0].Id);
        Assert.Equal("Alice", list[0].StaffName);
        Assert.Equal("研发部", list[0].Department);

        // SQL 原文取证（落盘留档 + 结论记入交付 output）
        var sqls = SnapshotSqls();
        Assert.True(sqls.Count > 0, "Compose 主链查询应产生 SQL（AOP 捕获为空＝纪律判据失败）");
        var secretInSql = sqls.Exists(s => s.Contains($"\"{SecretName}\"", StringComparison.Ordinal));
        DumpProbeEvidence(nameof(Compose_IgnoreHit_ProbeSqlShape), sqls,
            secretInSql ? "触发（SQL 含敏感列）" : "不触发（SQL 不含敏感列）");
    }

    /// <summary>
    /// 验收 2（AC-4）：Compose 列缺席断言 —— 敏感列不得出现在实际执行的 SQL 中。
    /// <para>结论＝触发 → CPK 修复（改绑占位常量）后本用例锁修复形态；
    /// 结论＝不触发 → 本用例锁现状形态（不触发即通过）。</para>
    /// </summary>
    [Fact]
    public void Compose_IgnoreHit_ColumnNotInSql()
    {
        RegisterComposePair(typeof(CspMainLegDto), secretFromSubSource: false);
        FreeSqlDegradationDetector.ClearCache();

        _fsql.Insert(new CspDept { Id = 1, DeptName = "研发部", Secret = "DEPT-SECRET" }).ExecuteAffrows();
        _fsql.Insert(new CspEmp { Id = 1, Name = "Alice", DeptId = 1, Secret = "PW-EMP" }).ExecuteAffrows();

        Assert.False(FreeSqlDegradationDetector.NeedsDegradationCompose(
                typeof(CspEmp), [typeof(CspDept)], typeof(CspMainLegDto), out var reason),
            $"Compose 主链对不应降级（实际触发：{reason}）");

        ClearSqls();
        var list = _fsql.Select<CspEmp, CspDept>()
            .LeftJoin((a, b) => a.DeptId == b.Id)
            .AsDto().ToList<CspMainLegDto>();

        var sqls = SnapshotSqls();
        Assert.NotEmpty(sqls);
        foreach (var sql in sqls)
        {
            Assert.False(
                sql.Contains($"\"{SecretName}\"", StringComparison.Ordinal),
                $"Compose 主链跳过分支：SQL 里仍出现被忽略的列 \"{SecretName}\"，敏感值会被读进内存。实际 SQL：{sql}");
        }
        Assert.Single(list);
        Assert.Equal("Alice", list[0].StaffName);
        Assert.Equal("研发部", list[0].Department);
        Assert.Null(list[0].Secret);
    }

    /// <summary>
    /// 验收 1（副源腿补测）：Compose 副源腿（③）跳过分支同形态实测 —— Secret ← cm(CspDept.Secret)。
    /// <para>结论记入交付 output（与主源腿结论合并为 Compose 对象结论）。</para>
    /// </summary>
    [Fact]
    public void Compose_SubLeg_IgnoreHit_ProbeSqlShape()
    {
        RegisterComposePair(typeof(CspSubLegDto), secretFromSubSource: true);
        FreeSqlDegradationDetector.ClearCache();

        _fsql.Insert(new CspDept { Id = 1, DeptName = "研发部", Secret = "DEPT-SECRET" }).ExecuteAffrows();
        _fsql.Insert(new CspEmp { Id = 1, Name = "Alice", DeptId = 1, Secret = "PW-EMP" }).ExecuteAffrows();

        // 先验锚①：Secret ∈ AllTargetSlots 且 cm 明细声明 Secret（走 ① 副源明细分支的前提）
        var entry = RuntimeSnapshotStore.FindByPair(typeof(CspEmp), typeof(CspSubLegDto));
        Assert.NotNull(entry);
        Assert.Contains(entry.AllTargetSlots, s => s.Name == SecretName);
        Assert.Contains(entry.ComposeMappings, cm => cm.TargetPropertyName == SecretName);

        Assert.False(FreeSqlDegradationDetector.NeedsDegradationCompose(
                typeof(CspEmp), [typeof(CspDept)], typeof(CspSubLegDto), out var reason),
            $"Compose 副源腿对不应降级（实际触发：{reason}）");

        ClearSqls();
        List<CspSubLegDto> list = [];
        var trace = CaptureTrace(() =>
            list = _fsql.Select<CspEmp, CspDept>()
                .LeftJoin((a, b) => a.DeptId == b.Id)
                .AsDto().ToList<CspSubLegDto>());

        // 分支证据：③ 副源腿跳过分支确实命中（Trace 文本）
        Assert.Contains("命中全局忽略清单", trace, StringComparison.Ordinal);
        Assert.Contains("ComposeProjection", trace, StringComparison.Ordinal);

        Assert.Single(list);
        Assert.Equal(1, list[0].Id);
        Assert.Equal("Alice", list[0].StaffName);
        Assert.Equal("研发部", list[0].Department);
        Assert.Null(list[0].Secret);

        // 核心判据（回归锁，t8/F2）：③ 副源腿忽略命中改绑占位后，敏感列不得出现在实际执行的 SQL 中。
        // （t6 review-1 指出：本用例原先只把结论写 %TEMP%、不断言列缺席——还原成「跳过不绑定」仍全绿。
        //  本断言把判据钉死在 SQL 形态上；回退验证见文件尾演练记录。）
        var sqls = SnapshotSqls();
        Assert.True(sqls.Count > 0, "Compose 副源腿查询应产生 SQL（AOP 捕获为空＝纪律判据失败）");
        foreach (var sql in sqls)
        {
            Assert.False(
                sql.Contains($"\"{SecretName}\"", StringComparison.Ordinal),
                $"③ 副源腿忽略命中：SQL 里仍出现被忽略的列 \"{SecretName}\"，敏感值会被读进内存。实际 SQL：{sql}");
        }
        // 落盘证据保留为业务取证（不替代上面的断言）
        DumpProbeEvidence(nameof(Compose_SubLeg_IgnoreHit_ProbeSqlShape), sqls, "断言判据：SQL 不含敏感列（列缺席断言已钉死）");
    }

    /// <summary>
    /// ⑤ 兜底腿判别实测（t8/F1）：⑤（:367，目标属性面 ShouldIgnore）的独立判别力取证。
    /// <para><b>机制推演 + 实测定案</b>：⑤ 查 (targetProp, fieldSourceType) 精确对（目标属性面）；
    /// :401 ShouldIgnoreSource 查 (sourceProp.DeclaringType, targetProp)（源属性面）。
    /// 「无 [MapProperty] + 源字段名＝目标属性名＝敏感名」形态下 fieldSourceType＝主源、
    /// sourceProp.DeclaringType＝主源——**两点同查 (主源, Dto) 同一精确对，判定结果恒同**；
    /// 并集回退键 TryGetTargetSlotOverrideIgnoreAnySource 按（目标类型, 目标属性名）查询——
    /// 异源条目上 Secret 槽位与 StaffName 槽位各自独立，「另注册非 Secret 属性豁免」无法让
    /// Secret 属性的并集查询命中（跨属性名不并）。故该夹具形态下 ⑤ 与 :401 判定收敛——**注意：此为夹具形态所限、非语义事实；t10/F1-REOPEN 已实测证明 ⑤ 可独立观测（专用判别夹具见 CspFallbackDiscrimDto / FallbackLeg_MultiSource_UnionWouldLeak_SqlExactPair），t8「不可单独观测」定案撤回**——
    /// 本用例按诚实出口如实记录：⑤ 的覆盖由「⑤ 改回单参 → 全部 Compose 用例不变绿差异」+
    /// 「⑤ 改「永不忽略」→ 结果面可观测（见演练记录）」承载，——此口径已被 t10/F1-REOPEN 取代：⑤ 已有 SQL 级独立判别（见 CspFallbackDiscrimDto / FallbackLeg_MultiSource_UnionWouldLeak_SqlExactPair）。</para>
    /// <para>本用例锁定的实测判据：⑤ 兜底腿忽略命中 → 占位绑定 → SQL 不含 a."Secret"
    /// （修复前实跑：SQL 为 SELECT a."Secret" as1, ... 且结果回填敏感值——兜底腿补列泄露实证）。</para>
    /// </summary>
    [Fact]
    public void FallbackLeg_IgnoreHit_ColumnNotInSql()
    {
        // ⑤ 兜底腿前提：DTO 无注册条目（特性对直达兜底腿）
        Assert.Null(RuntimeSnapshotStore.FindByPair(typeof(CspEmp), typeof(CspFallbackDto)));
        FreeSqlDegradationDetector.ClearCache();

        _fsql.Insert(new CspDept { Id = 1, DeptName = "研发部", Secret = "DEPT-SECRET" }).ExecuteAffrows();
        _fsql.Insert(new CspEmp { Id = 1, Name = "Alice", DeptId = 1, Secret = "PW-EMP" }).ExecuteAffrows();

        Assert.False(FreeSqlDegradationDetector.NeedsDegradationCompose(
                typeof(CspEmp), [typeof(CspDept)], typeof(CspFallbackDto), out var reason),
            $"⑤ 兜底腿对不应降级（实际触发：{reason}）");

        ClearSqls();
        List<CspFallbackDto> list = [];
        var trace = CaptureTrace(() =>
            list = _fsql.Select<CspEmp, CspDept>()
                .LeftJoin((a, b) => a.DeptId == b.Id)
                .AsDto().ToList<CspFallbackDto>());

        // 分支证据：⑤ 兜底腿忽略命中（占位绑定 Trace）
        Assert.Contains("命中全局忽略清单", trace, StringComparison.Ordinal);
        Assert.Contains("ComposeProjection", trace, StringComparison.Ordinal);

        // 核心判据：SQL 不含敏感列（修复前实跑此断言红——兜底腿补列泄露实证）
        var sqls = SnapshotSqls();
        Assert.True(sqls.Count > 0, "⑤ 兜底腿查询应产生 SQL（AOP 捕获为空＝纪律判据失败）");
        foreach (var sql in sqls)
        {
            Assert.False(
                sql.Contains($"\"{SecretName}\"", StringComparison.Ordinal),
                $"⑤ 兜底腿忽略命中：SQL 里仍出现被忽略的列 \"{SecretName}\"。实际 SQL：{sql}");
        }

        Assert.Single(list);
        Assert.Equal(1, list[0].Id);
        Assert.Equal("Alice", list[0].StaffName);
        Assert.Null(list[0].Secret);

        DumpProbeEvidence(nameof(FallbackLeg_IgnoreHit_ColumnNotInSql), sqls, "断言判据：SQL 不含敏感列");
    }

    /// <summary>
    /// ⑤ **真判别**用例（t10/F1-REOPEN）：锁「⑤ 回单参（并集口径）→ 必红」——W-2 要修的
    /// 多源 fail-open 本体（现有 FallbackLeg_IgnoreHit_ColumnNotInSql 只锁「永不忽略→红」，
    /// 锁不住回单参）。
    /// <para>判别构造（review-1 实测形态）：DTO 属性名取敏感名 Secret + [MapProperty] 指向
    /// **非敏感源字段 Name**（目标属性面与源属性面分离）+ 异源对 (CspDept, Dto) 挂 Secret 槽
    /// 豁免位 true（并集污染源）。两态断言：</para>
    /// <para>· 精确对（当前代码）：SQL 不含 a."Secret"、结果 Secret=null（占位）；</para>
    /// <para>· 并集（⑤ 回单参，演练态）：SQL 含 a."Name"、结果 Secret="Alice"（fail-open）。</para>
    /// <para>回退自证：⑤ 改回单参 → 本用例红（结果面断言先红：Expected null, Actual "Alice"）
    /// → 还原双参 → 绿。</para>
    /// </summary>
    [Fact]
    public void FallbackLeg_MultiSource_UnionWouldLeak_SqlExactPair()
    {
        // 异源对 (CspDept, Dto)：Secret 槽豁免 true（并集污染源——本卡判别键）
        RuntimeSnapshotStore.Register(new RuntimeMapperMetadata
        {
            SourceType = typeof(CspDept),
            TargetType = typeof(CspFallbackDiscrimDto),
            SourceTypeFqn = typeof(CspDept).FullName!,
            TargetTypeFqn = typeof(CspFallbackDiscrimDto).FullName!,
            Channel = RuntimeMappingChannel.Fluent,
            IsFluentForward = true,
            Properties =
            [
                new RuntimePropertyMapping
                {
                    Target = new RuntimeTargetPropertySlot
                    {
                        Name = nameof(CspFallbackDiscrimDto.Secret),
                        TypeName = typeof(string).FullName!,
                        TypeRef = typeof(string),
                        HasOverrideIgnore = true,
                    },
                    SourceName = SecretName,
                    SourcePathNames = [SecretName],
                    SourcePropertyTypeName = typeof(string).FullName!,
                    SourcePropertyTypeRef = typeof(string),
                },
            ],
            AllTargetSlots =
            [
                Slot(nameof(CspFallbackDiscrimDto.Secret), typeof(string)),
            ],
        });
        // 主源对 (CspEmp, Dto) 无注册条目（特性对直达兜底腿 ⑤）——判别前提
        Assert.Null(RuntimeSnapshotStore.FindByPair(typeof(CspEmp), typeof(CspFallbackDiscrimDto)));
        FreeSqlDegradationDetector.ClearCache();

        _fsql.Insert(new CspDept { Id = 1, DeptName = "研发部", Secret = "DEPT-SECRET" }).ExecuteAffrows();
        _fsql.Insert(new CspEmp { Id = 1, Name = "Alice", DeptId = 1, Secret = "PW-EMP" }).ExecuteAffrows();

        Assert.False(FreeSqlDegradationDetector.NeedsDegradationCompose(
                typeof(CspEmp), [typeof(CspDept)], typeof(CspFallbackDiscrimDto), out var reason),
            $"⑤ 判别对不应降级（实际触发：{reason}）");

        // 先验锚：异源条目 Secret 槽豁免位在案——并集回退键 (Dto, "Secret") 必命中
        Assert.True(RuntimeSnapshotStore.TryGetTargetSlotOverrideIgnoreAnySource(
                typeof(CspFallbackDiscrimDto), SecretName),
            "先验锚失败：AnySource 应命中异源条目 Secret 槽豁免位（并集态 fail-open 的前提）");

        ClearSqls();
        List<CspFallbackDiscrimDto> list = [];
        var trace = CaptureTrace(() =>
            list = _fsql.Select<CspEmp, CspDept>()
                .LeftJoin((a, b) => a.DeptId == b.Id)
                .AsDto().ToList<CspFallbackDiscrimDto>());

        Assert.Single(list);
        Assert.Equal(1, list[0].Id);
        Assert.Equal("Alice", list[0].StaffName);
        Assert.Equal("研发部", list[0].Department);

        // 核心判据①（结果面，前置——并集态先红在此，红测消息与 review-1 两态读数直接对应）：
        // 精确对态 Secret=占位 null；并集态（⑤ 回单参）下被误豁免绑成 Name 值 → Actual "Alice"。
        Assert.Null(list[0].Secret);

        // 分支证据（精确对专属）：⑤ 兜底腿占位绑定命中——并集态走绑定路径、无此 Trace，
        // 故置结果断言之后（并集态先红在上方，不到这里）。
        Assert.Contains("命中全局忽略清单", trace, StringComparison.Ordinal);

        // 核心判据②（SQL 面）：SQL 不含 a."Secret"——并集态下走 Name 绑定，SQL 也不含
        // a."Secret"（判别位在绑定值差异），故本断言两态都绿、作防泄露回归锁。
        var sqls = SnapshotSqls();
        Assert.True(sqls.Count > 0, "⑤ 判别查询应产生 SQL（AOP 捕获为空＝纪律判据失败）");
        foreach (var sql in sqls)
        {
            Assert.False(
                sql.Contains($"\"{SecretName}\"", StringComparison.Ordinal),
                $"⑤ 判别对：SQL 里仍出现被忽略的列 \"{SecretName}\"。实际 SQL：{sql}");
        }

        DumpProbeEvidence(nameof(FallbackLeg_MultiSource_UnionWouldLeak_SqlExactPair), sqls, "断言判据：精确对态 Secret=占位 null（并集态演练为 Name 值 fail-open）");
    }

    // ══════════════════════════ 嵌套腿夹具（D6：只取证不修） ══════════════════════════

    /// <summary>嵌套源实体 —— 敏感属性 Secret（与嵌套 DTO 属性**同名**——补列触发键）。</summary>
    public class CspNest
    {
        /// <summary>主键</summary>
        public int Id { get; set; }

        /// <summary>敏感口令（清单命中；同名触发键）</summary>
        public string? Secret { get; set; }
    }

    /// <summary>嵌套 DTO —— 属性 Secret 与实体属性同名（补列触发键）；未豁免 → 嵌套腿跳过分支。</summary>
    public class CspNestDto
    {
        /// <summary>主键</summary>
        public int Id { get; set; }

        /// <summary>敏感口令（与实体同名；未豁免 → 嵌套腿跳过分支）</summary>
        public string? Secret { get; set; }
    }

    /// <summary>顶层实体 —— 导航属性指向嵌套源。</summary>
    public class CspStaff
    {
        /// <summary>主键</summary>
        public int Id { get; set; }

        /// <summary>姓名</summary>
        public string? Name { get; set; }

        /// <summary>嵌套外键</summary>
        public int? NestId { get; set; }

        /// <summary>嵌套导航（[Navigate] 显式声明，FreeSql 按此建 JOIN）</summary>
        [global::FreeSql.DataAnnotations.Navigate(nameof(NestId))]
        public CspNest? Nest { get; set; }
    }

    /// <summary>顶层 DTO（特性对，无注册表条目）—— 嵌套属性承载嵌套 DTO。</summary>
    [MapFrom(typeof(CspStaff))]
    public class CspStaffDto
    {
        /// <summary>主键</summary>
        public int Id { get; set; }

        /// <summary>姓名</summary>
        public string? Name { get; set; }

        /// <summary>嵌套（嵌套腿判定对象）</summary>
        public CspNestDto? Nest { get; set; }
    }

    /// <summary>
    /// 验收 3（AC-4，D6 只取证）：嵌套腿同形态分支实测 —— 嵌套 DTO 属性被嵌套腿跳过后，
    /// 补列（或任何列回读机制）是否把敏感值带进 SQL/结果。
    /// <para><b>本用例不断言列缺席</b>（嵌套腿修复不在本批，D6）；SQL 原文由断言消息携带，
    /// 结论记入交付 output；触发时 captain 收口时更新 REQ-20261207-04。</para>
    /// </summary>
    [Fact]
    public void Nested_IgnoreHit_ProbeSqlShape()
    {
        // 嵌套对 Fluent 注册（Id←Id、Secret←Secret 未豁免——跳过分支前提）
        RuntimeSnapshotStore.Register(new RuntimeMapperMetadata
        {
            SourceType = typeof(CspNest),
            TargetType = typeof(CspNestDto),
            SourceTypeFqn = typeof(CspNest).FullName!,
            TargetTypeFqn = typeof(CspNestDto).FullName!,
            Channel = RuntimeMappingChannel.Fluent,
            IsFluentForward = true,
            Properties =
            [
                Pm(nameof(CspNestDto.Id), nameof(CspNest.Id), typeof(int)),
                Pm(nameof(CspNestDto.Secret), SecretName, typeof(string)),
            ],
            AllTargetSlots =
            [
                Slot(nameof(CspNestDto.Id), typeof(int)),
                Slot(nameof(CspNestDto.Secret), typeof(string)),
            ],
        });
        FreeSqlDegradationDetector.ClearCache();

        _fsql.Insert(new CspNest { Id = 1, Secret = "PW-NEST" }).ExecuteAffrows();
        _fsql.Insert(new CspStaff { Id = 1, Name = "Alice", NestId = 1 }).ExecuteAffrows();

        // 先验锚①：嵌套对已注册、Secret 槽在案（嵌套腿可达前提）
        var entry = RuntimeSnapshotStore.FindByPair(typeof(CspNest), typeof(CspNestDto));
        Assert.NotNull(entry);
        Assert.Contains(entry.AllTargetSlots, s => s.Name == SecretName);

        // 先验锚②：顶层对不降级
        Assert.False(FreeSqlDegradationDetector.NeedsDegradation(
                typeof(CspStaff), typeof(CspStaffDto), out var reason),
            $"嵌套腿顶层对不应降级（实际触发：{reason}）");

        // 真实公共入口（D5）＋ Trace 抓分支证据 ＋ AOP 抓 SQL
        ClearSqls();
        List<CspStaffDto> list = [];
        var trace = CaptureTrace(() =>
            list = _fsql.Select<CspStaff>().AsDto().ToList<CspStaffDto>());

        // 分支证据：嵌套腿跳过分支命中（PEF 嵌套明细腿 Trace 文本）
        Assert.Contains("命中全局忽略清单", trace, StringComparison.Ordinal);

        // 投影正常工作（防 vacuous：嵌套确实构建、非整段跳过）
        Assert.Single(list);
        Assert.Equal(1, list[0].Id);
        Assert.Equal("Alice", list[0].Name);
        Assert.NotNull(list[0].Nest);
        Assert.Equal(1, list[0].Nest!.Id);

        // SQL 原文取证（不断言列缺席——D6）；结论记入交付 output
        var sqls = SnapshotSqls();
        Assert.True(sqls.Count > 0, "嵌套腿查询应产生 SQL（AOP 捕获为空＝纪律判据失败）");
        var secretInSql = sqls.Exists(s => s.Contains($"\"{SecretName}\"", StringComparison.Ordinal));
        var secretValue = list[0].Nest!.Secret;
        DumpProbeEvidence(nameof(Nested_IgnoreHit_ProbeSqlShape), sqls,
            secretInSql
                ? $"触发（SQL 含敏感列）；结果回填：{(secretValue == null ? "未回填（null）" : $"已回填（{secretValue}）")}"
                : "不触发（SQL 不含敏感列）");
    }
}


