// TB-20261207-01 / t3（W-1）—— 投影豁免残余面：点路径与扁平化形态的叶节点忽略命中
//
// 缺陷形态（REQ-20261206-05）：叶节点命中全局忽略清单时，TryBuildDotPathExpression（:1107-1112）与
// TryBuildFlattenedExpression（:1060-1065）各自 Trace 后 return null——该 null 与「路径无匹配」的 null
// 不可区分，调用方因此走「跳过不绑定」分支。而 FreeSql 根层 MemberInit 有隐式补列规则：
// 「目标 DTO 有该属性」∧「属性名与源实体某个**属性**同名」∧「表达式没给它赋值」→ 把该列加进 SELECT。
// 于是被忽略的敏感列重新进 SELECT 并回填进 DTO。
//
// 实测校准（2026-12-07，HEAD 8b0d39e，本文件配套探针）：
//   · 补列触发键是**源实体属性名**，不是列名：实体属性 LegacyMirror 映射到列 PlatformPassword 时，
//     DTO 属性 PlatformPassword 不会被补列；实体属性 MirrorName（列 LegacyCol）则会被补列成 a."LegacyCol"。
//   · 调用方不给该属性赋值的手写 MemberInit 同样触发（本例的表达式树就是手写 MemberInit 形态）。
//   · 推论：扁平化形态要能泄露，DTO 属性名必须同时（a）等于层实体某属性名（触发补列），
//     且（b）不等于该属性对应的源字段名（否则 Resolve 先命中根属性，走不到扁平化）。
//     本文件 Flattened 用例即按此构造（DTO.OwnerPassword 对根源属性 OwnerPassword，声明源名 OwnerSecret）。
//
// 断言方向（判据是 SQL，不是结果）：AOP 捕获真实执行的 SQL，断言 SELECT 里没有敏感列名；
// 同时断言不降级（NeedsDegradation==false，证明真的走了投影而不是整表查后内存映射），
// 并以 Trace 文本作为「走了占位绑定分支」的分支证据。
//
// 隔离范式：本程序集 AssemblyInfo 全局 [assembly: Parallelization(Mode = ParallelMode.None)]，
// 故不加 [Collection]（"PipelineGlobalState" 的 CollectionDefinition 不在本程序集内）。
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
/// 投影豁免残余面（点路径 / 扁平化 / 顶层兜底腿）—— 被忽略的叶节点列不得出现在实际执行的 SQL 中。
/// <para>与 <see cref="FreeSqlColumnTrimTests"/> 同一判据体系：只看结果字段为空不够（那可能只是没回填），
/// 必须证明列没进 SELECT；同时证明没降级，否则「没读」的结论不成立。</para>
/// </summary>
public class FreeSqlProjectionIgnoreTrimTests : IDisposable
{
    /// <summary>敏感叶节点名（全局忽略清单命中项）</summary>
    private const string LeafName = "Secret";

    /// <summary>被忽略的叶节点所在的嵌套类型</summary>
    private static readonly Type OwnerType = typeof(PitOwner);

    private readonly List<string> _sqls = new();

    private readonly string _dbPath;

    private readonly IFreeSql _fsql;

    /// <summary>
    /// 构造 —— 建临时 SQLite 库、灌数据、挂 SQL 捕获钩子，并登记全局忽略清单。
    /// </summary>
    public FreeSqlProjectionIgnoreTrimTests()
    {
        Mapper.ClearCache();
        GlobalMapConfig.ResetForTests();
        RuntimeSnapshotStore.Clear();

        // 只忽略嵌套叶节点 Secret：根源实体上没有同名属性，确保命中的是「叶节点忽略」而非根属性忽略
        Mapper.RegisterGeneratedConfig(new GeneratedMapConfig { IgnoreNames = [LeafName] }, "ProjIgnoreTrim");

        _dbPath = Path.Combine(Path.GetTempPath(), $"ncmapper_projignoretrim_{Guid.NewGuid():N}.db");
        _fsql = new FreeSqlBuilder()
            .UseConnectionString(DataType.Sqlite, $"DataSource={_dbPath}")
            .UseAutoSyncStructure(true)
            .Build();

        _fsql.Insert(new PitOwner { Id = 1, Secret = "LEAF-SECRET" }).ExecuteAffrows();
        _fsql.Insert(new PitStaff
        {
            Id = 1,
            Name = "Alice",
            OwnerPassword = "ROOT-MIRROR-SECRET",
            OwnerId = 1,
        }).ExecuteAffrows();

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
            // 删除失败不影响结论（下次运行会建新文件）
        }
    }

    // ══════════════════════════ fixture ══════════════════════════

    /// <summary>
    /// 嵌套类型 —— <c>Secret</c> 是敏感叶节点，被全局忽略清单命中。
    /// </summary>
    public class PitOwner
    {
        /// <summary>主键</summary>
        public int Id { get; set; }

        /// <summary>敏感口令（叶节点，应被裁掉）</summary>
        public string? Secret { get; set; }
    }

    /// <summary>
    /// 根源实体 —— <c>OwnerPassword</c> 与各 DTO 的同名属性构成「属性名同名」，
    /// 是 FreeSql 隐式补列的触发条件（补列键 = 源实体属性名，已实测）。
    /// </summary>
    public class PitStaff
    {
        /// <summary>主键</summary>
        public int Id { get; set; }

        /// <summary>姓名（正常列，正向对照）</summary>
        public string? Name { get; set; }

        /// <summary>遗留镜像敏感列 —— 名字与 DTO 属性同名，补列即泄露此列</summary>
        public string? OwnerPassword { get; set; }

        /// <summary>外键</summary>
        public int? OwnerId { get; set; }

        /// <summary>导航属性</summary>
        public PitOwner? Owner { get; set; }
    }

    /// <summary>点路径形态 DTO（快照明细腿多段分支）—— 目标属性名刻意与根源属性 OwnerPassword 同名。</summary>
    public class PitDotPathDto
    {
        /// <summary>主键</summary>
        public int Id { get; set; }

        /// <summary>取值来自 Owner.Secret（叶节点被忽略）</summary>
        public string? OwnerPassword { get; set; }
    }

    /// <summary>扁平化形态 DTO（快照明细腿单段分支 → 命名约定扁平化）—— 声明源名 OwnerSecret 需拆成 Owner.Secret。</summary>
    public class PitFlattenedDto
    {
        /// <summary>主键</summary>
        public int Id { get; set; }

        /// <summary>取值来自命名约定扁平化 OwnerSecret → Owner.Secret（叶节点被忽略）</summary>
        public string? OwnerPassword { get; set; }
    }

    /// <summary>顶层兜底腿 DTO（无快照，走特性解析 BuildProjectionValueExpression → BuildSingleSourceProjection）。</summary>
    [MapFrom(typeof(PitStaff))]
    public class PitFallbackDto
    {
        /// <summary>主键</summary>
        public int Id { get; set; }

        /// <summary>取值来自 [MapProperty] 声明的点路径 Owner.Secret（叶节点被忽略）</summary>
        [MapProperty(typeof(PitStaff), "Owner.Secret")]
        public string? OwnerPassword { get; set; }
    }

    /// <summary>负向对照 DTO —— 点路径指向不存在的成员，叶节点判定不成立，必须保持「跳过不绑占位」。</summary>
    [MapFrom(typeof(PitStaff))]
    public class PitNoMatchDto
    {
        /// <summary>主键</summary>
        public int Id { get; set; }

        /// <summary>点路径无匹配（Owner 上没有 Missing 成员），不应被绑占位</summary>
        [MapProperty(typeof(PitStaff), "Owner.Missing")]
        public string? OwnerPassword { get; set; }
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
    /// 清空 SQL 捕获缓冲 —— 每段查询前调用，避免跨段串味。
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
    /// 断言该映射对不降级 —— 证明下面「SQL 里没有该列」的结论确实来自 SQL 投影，
    /// 而不是「整表查 + 内存映射后字段为空」这种安全等级更低的兜底路径。
    /// </summary>
    /// <param name="targetType">目标 DTO 类型</param>
    /// <param name="because">失败时的场景说明</param>
    private static void AssertProjectionPath(Type targetType, string because)
    {
        Assert.False(
            FreeSqlDegradationDetector.NeedsDegradation(typeof(PitStaff), targetType, out var reason),
            $"{because}：该对不应降级，否则走整表查（实际触发：{reason}）");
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

    /// <summary>
    /// 登记点路径形态的运行时快照（明细腿多段分支：SourcePathNames 两段）。
    /// </summary>
    private static void RegisterDotPathSnapshot()
    {
        RuntimeSnapshotStore.Register(new RuntimeMapperMetadata
        {
            SourceType = typeof(PitStaff),
            TargetType = typeof(PitDotPathDto),
            SourceTypeFqn = typeof(PitStaff).FullName!,
            TargetTypeFqn = typeof(PitDotPathDto).FullName!,
            Channel = RuntimeMappingChannel.Fluent,
            IsFluentForward = true,
            Properties =
            [
                new RuntimePropertyMapping
                {
                    Target = new RuntimeTargetPropertySlot { Name = "Id", TypeName = "Int32" },
                    SourceName = "Id",
                },
                // 多段：走 TryBuildDotPathExpression 精确路径（明细腿 :490-495）
                new RuntimePropertyMapping
                {
                    Target = new RuntimeTargetPropertySlot { Name = "OwnerPassword", TypeName = "String" },
                    SourcePathNames = ["Owner", LeafName],
                    SourceName = $"Owner.{LeafName}",
                },
            ],
            AllTargetSlots =
            [
                new RuntimeTargetPropertySlot { Name = "Id", TypeName = "Int32" },
                new RuntimeTargetPropertySlot { Name = "OwnerPassword", TypeName = "String" },
            ],
        });
    }

    /// <summary>
    /// 登记扁平化形态的运行时快照（明细腿单段分支 → 命名约定扁平化：声明源名 OwnerSecret）。
    /// </summary>
    private static void RegisterFlattenedSnapshot()
    {
        RuntimeSnapshotStore.Register(new RuntimeMapperMetadata
        {
            SourceType = typeof(PitStaff),
            TargetType = typeof(PitFlattenedDto),
            SourceTypeFqn = typeof(PitStaff).FullName!,
            TargetTypeFqn = typeof(PitFlattenedDto).FullName!,
            Channel = RuntimeMappingChannel.Fluent,
            IsFluentForward = true,
            Properties =
            [
                new RuntimePropertyMapping
                {
                    Target = new RuntimeTargetPropertySlot { Name = "Id", TypeName = "Int32" },
                    SourceName = "Id",
                },
                // 单段源名 OwnerSecret：根源实体无此属性 → 走 BuildSingleSourceProjection 的扁平化分支
                new RuntimePropertyMapping
                {
                    Target = new RuntimeTargetPropertySlot { Name = "OwnerPassword", TypeName = "String" },
                    SourcePathNames = ["OwnerSecret"],
                    SourceName = "OwnerSecret",
                },
            ],
            AllTargetSlots =
            [
                new RuntimeTargetPropertySlot { Name = "Id", TypeName = "Int32" },
                new RuntimeTargetPropertySlot { Name = "OwnerPassword", TypeName = "String" },
            ],
        });
    }

    // ══════════════════════════ 核心判据 ══════════════════════════

    /// <summary>
    /// 验收 1（AC-1）：点路径形态叶节点忽略命中 → 改绑占位常量，敏感列不进 SELECT。
    /// <para>现场 = 快照明细腿多段分支（<c>ProjectionExpressionFactory.cs:490-495</c>）：
    /// 修复前 <c>pmExpr == null → continue</c> 跳过不绑定，FreeSql 按 DTO 属性名
    /// <c>OwnerPassword</c> 与根源属性同名补列 → <c>a."OwnerPassword"</c> 进 SELECT。</para>
    /// </summary>
    [Fact]
    public void DotPath_IgnoreHit_SensitiveColumnNotInSql()
    {
        RegisterDotPathSnapshot();
        Mapper.ClearCache();
        AssertProjectionPath(typeof(PitDotPathDto), "点路径叶节点忽略命中");

        ClearSqls();
        List<PitDotPathDto> list = [];
        var trace = CaptureTrace(() =>
            list = _fsql.Select<PitStaff>().AsDto().ToList<PitDotPathDto>());

        // 锚①：核心判据 —— 实际执行的 SQL 里没有被忽略的列（放首位：修复前此处即红，红的正是泄露本身）
        AssertColumnAbsent(nameof(PitStaff.OwnerPassword), "点路径叶节点忽略命中");
        // 锚②：分支证据 —— 走了占位绑定分支（而非「无匹配跳过」）
        Assert.Contains("绑定占位常量", trace, StringComparison.Ordinal);
        // 锚③：既不读也不回填
        Assert.Single(list);
        Assert.Null(list[0].OwnerPassword);
        Assert.Equal(1, list[0].Id);
    }

    /// <summary>
    /// 验收 2（AC-1）：扁平化形态叶节点忽略命中 → 改绑占位常量，敏感列不进 SELECT。
    /// <para>现场 = 快照明细腿单段分支（<c>:502</c>）→ <c>BuildSingleSourceProjection</c> →
    /// <c>TryBuildFlattenedExpression</c>（<c>:863</c>）叶节点忽略 → null → 调用方复核（<c>:512-517</c>）
    /// 只解析单段同名，对 <c>OwnerSecret</c> 必失败 → 跳过不绑定。</para>
    /// </summary>
    [Fact]
    public void Flattened_IgnoreHit_SensitiveColumnNotInSql()
    {
        RegisterFlattenedSnapshot();
        Mapper.ClearCache();
        AssertProjectionPath(typeof(PitFlattenedDto), "扁平化叶节点忽略命中");

        ClearSqls();
        List<PitFlattenedDto> list = [];
        var trace = CaptureTrace(() =>
            list = _fsql.Select<PitStaff>().AsDto().ToList<PitFlattenedDto>());

        AssertColumnAbsent(nameof(PitStaff.OwnerPassword), "扁平化叶节点忽略命中");
        Assert.Contains("绑定占位常量", trace, StringComparison.Ordinal);
        Assert.Single(list);
        Assert.Null(list[0].OwnerPassword);
        Assert.Equal(1, list[0].Id);
    }

    /// <summary>
    /// 验收 3（AC-1）：顶层兜底腿叶节点忽略命中 → 改绑占位常量，敏感列不进 SELECT。
    /// <para>活路径：<c>:576</c> → <c>:788 BuildSingleSourceProjection</c> →
    /// <c>:858 TryBuildDotPathExpression</c> 叶节点忽略返 null → <c>:867</c> → <c>:789 return null</c>
    /// → <c>:577</c> 跳过不绑定。</para>
    /// </summary>
    [Fact]
    public void FallbackLeg_IgnoreHit_SensitiveColumnNotInSql()
    {
        Mapper.ClearCache();
        AssertProjectionPath(typeof(PitFallbackDto), "顶层兜底腿叶节点忽略命中");

        ClearSqls();
        List<PitFallbackDto> list = [];
        var trace = CaptureTrace(() =>
            list = _fsql.Select<PitStaff>().AsDto().ToList<PitFallbackDto>());

        AssertColumnAbsent(nameof(PitStaff.OwnerPassword), "顶层兜底腿叶节点忽略命中");
        Assert.Contains("绑定占位常量", trace, StringComparison.Ordinal);
        Assert.Single(list);
        Assert.Null(list[0].OwnerPassword);
        Assert.Equal(1, list[0].Id);
    }

    /// <summary>
    /// 验收 4（负向）：点路径**无匹配**不得误绑占位 —— 叶节点不在忽略清单时必须保持「跳过不绑定」。
    /// <para>判据分两半：<b>Trace 里没有占位绑定行</b>（分支没被走到）＋ <b>该列仍在 SQL 里且值被原样读出</b>
    /// （证明未绑常量：一旦误绑占位，这一列会被常量顶掉、值变为 null）。
    /// 这条防的是「把所有构建失败的属性一律绑占位」的过度修复——那会改变无匹配属性的 SQL 形态。</para>
    /// </summary>
    [Fact]
    public void DotPath_NoMatch_StillSkips()
    {
        Mapper.ClearCache();
        AssertProjectionPath(typeof(PitNoMatchDto), "点路径无匹配（负向）");

        ClearSqls();
        List<PitNoMatchDto> list = [];
        var trace = CaptureTrace(() =>
            list = _fsql.Select<PitStaff>().AsDto().ToList<PitNoMatchDto>());

        // 分支未走占位绑定（负向核心判据）
        Assert.DoesNotContain("绑定占位常量", trace, StringComparison.Ordinal);
        // 未绑占位 → 该列照常进 SELECT 且值原样读出（与「绑了常量」形态可区分）
        var sqls = SnapshotSqls();
        Assert.NotEmpty(sqls);
        Assert.Contains(sqls, s => s.Contains($"\"{nameof(PitStaff.OwnerPassword)}\"", StringComparison.Ordinal));
        Assert.Single(list);
        Assert.Equal("ROOT-MIRROR-SECRET", list[0].OwnerPassword);
        Assert.Equal(1, list[0].Id);
    }
}
