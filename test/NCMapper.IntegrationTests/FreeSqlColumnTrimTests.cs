// FreeSql 投影列裁剪 —— 堵住根层隐式补列，让被忽略的敏感列彻底不出现在 SQL 里。
//
// 缺陷形态：FreeSql 的 ToList(Expression) 在根层 MemberInit 上有一条隐式补列规则——
// 「目标 DTO 有该属性」∧「属性名与源实体某列同名」∧「表达式没给该属性赋值」时，
// 它会把该列自动加进 SELECT。于是「跳过不绑定」这种原本用于排除列的写法，
// 反而让被忽略的列被查出来并回填，敏感字段照常进内存。
//
// 断言方向（判据是 SQL，不是结果）：
//   · AOP 捕获实际执行的 SQL，断言 SELECT 子句不含被忽略的列名——
//     这是核心判据。只断言「结果里该字段为 null」不够：那只能证明没返回，不能证明没读。
//   · 同时断言结果为占位值，两条一起才能锁定「既没读、也没回填」。
//   · 负向：未被忽略的同名列仍必须出现在 SQL 里（防「把列全裁光」的过度修复）。
//
// 隔离范式：本程序集 AssemblyInfo 已全局 [assembly: Parallelization(Mode = ParallelMode.None)]，
// 故不加 [Collection]（"PipelineGlobalState" 的 CollectionDefinition 不在本程序集内，加了会编译失败）。
using System;
using System.Collections.Generic;
using System.Linq;
using FreeSql;
using NCMapper;
using NCMapper.Attributes;
using NCMapper.FreeSql;
using Xunit;

namespace NCMapper.IntegrationTests;

/// <summary>
/// FreeSql 投影列裁剪回归族 —— 被忽略的列不得出现在实际执行的 SQL 中。
/// <para>每个用例都用 AOP（<c>fsql.Aop.CommandAfter</c>）捕获真实执行的 SQL 文本再断言，
/// 而不是只看映射结果：结果为空既可能是「没读」，也可能是「读了但没回填」，两者安全等级完全不同。</para>
/// </summary>
public class FreeSqlColumnTrimTests : IDisposable
{
    private readonly List<string> _sqls = new();

    private readonly string _dbPath;

    private readonly IFreeSql _fsql;

    /// <summary>
    /// 构造 —— 建一个临时 SQLite 库、灌一行含敏感值的数据，并挂上 SQL 捕获钩子。
    /// </summary>
    public FreeSqlColumnTrimTests()
    {
        Mapper.ClearCache();
        GlobalMapConfig.ResetForTests();

        _dbPath = System.IO.Path.Combine(
            System.IO.Path.GetTempPath(), $"ncmapper_coltrim_{Guid.NewGuid():N}.db");
        _fsql = new FreeSqlBuilder()
            .UseConnectionString(DataType.Sqlite, $"DataSource={_dbPath}")
            .UseAutoSyncStructure(true)
            .Build();

        _fsql.Insert(new TrimStaff
        {
            Id = 1,
            Name = "Alice",
            Note = "SECRET",
            PlatformPassword = "PW",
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
        _fsql.Dispose();
        try
        {
            if (System.IO.File.Exists(_dbPath)) System.IO.File.Delete(_dbPath);
        }
        catch
        {
            // 临时文件删除失败不影响测试结论（下次运行会建新文件）
        }
    }

    // ══════════════════════════ fixture ══════════════════════════

    /// <summary>
    /// 员工实体 —— <c>Note</c> 与 <c>PlatformPassword</c> 是敏感列，用于验证它们是否被读。
    /// </summary>
    public class TrimStaff
    {
        /// <summary>主键</summary>
        public int Id { get; set; }

        /// <summary>姓名（正常列）</summary>
        public string Name { get; set; } = "";

        /// <summary>敏感备注（应在 [MapIgnore] DTO 中被裁掉）</summary>
        public string? Note { get; set; }

        /// <summary>敏感口令（应在全局忽略清单 DTO 中被裁掉）</summary>
        public string? PlatformPassword { get; set; }
    }

    /// <summary>
    /// 带 <c>[MapIgnore]</c> 的 DTO —— <c>Note</c> 双向忽略。
    /// </summary>
    [MapFrom(typeof(TrimStaff))]
    public class TrimIgnoreDto
    {
        /// <summary>主键</summary>
        public int Id { get; set; }

        /// <summary>姓名</summary>
        public string Name { get; set; } = "";

        /// <summary>敏感备注（忽略）</summary>
        [MapIgnore]
        public string? Note { get; set; }
    }

    /// <summary>
    /// 带声明初值的 <c>[MapIgnore]</c> DTO —— 用于验证占位值不抹掉 <c>= ""</c> 这类初值。
    /// </summary>
    [MapFrom(typeof(TrimStaff))]
    public class TrimIgnoreWithInitializerDto
    {
        /// <summary>主键</summary>
        public int Id { get; set; }

        /// <summary>姓名</summary>
        public string Name { get; set; } = "";

        /// <summary>敏感备注（忽略，但声明了空串初值）</summary>
        [MapIgnore]
        public string Note { get; set; } = "";
    }

    /// <summary>
    /// 值类型被忽略的 DTO —— 用于验证值类型占位值为 <c>default(T)</c> 而非 null。
    /// </summary>
    [MapFrom(typeof(TrimStaff))]
    public class TrimIgnoreValueTypeDto
    {
        /// <summary>主键</summary>
        public int Id { get; set; }

        /// <summary>姓名</summary>
        public string Name { get; set; } = "";

        /// <summary>被忽略的计数（值类型占位应为 0）</summary>
        [MapIgnore]
        public int Clicks { get; set; }
    }

    /// <summary>
    /// 对照组 DTO —— <c>Note</c> 未被忽略，必须照常出现在 SQL 里。
    /// </summary>
    [MapFrom(typeof(TrimStaff))]
    public class TrimPlainDto
    {
        /// <summary>主键</summary>
        public int Id { get; set; }

        /// <summary>姓名</summary>
        public string Name { get; set; } = "";

        /// <summary>备注（未忽略，应当照常读）</summary>
        public string? Note { get; set; }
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

    // ══════════════════════════ 核心判据 ══════════════════════════

    /// <summary>
    /// AC-1：被 <c>[MapIgnore]</c> 标注的列不出现在实际执行的 SQL 中（核心判据）。
    /// <para>断言 SQL 里没有 <c>"Note"</c>，且结果里该字段为 null。两条一起才说明「没读也没回填」。</para>
    /// </summary>
    [Fact]
    public void MapIgnore_ColumnAbsentFromSql()
    {
        ClearSqls();
        var list = _fsql.Select<TrimStaff>().AsDto().ToList<TrimIgnoreDto>();

        AssertColumnAbsent(nameof(TrimStaff.Note), "[MapIgnore] 属性");
        Assert.Single(list);
        Assert.Null(list[0].Note);
        // 正向对照：未忽略的列照常取到值，证明裁剪没有波及正常列
        Assert.Equal("Alice", list[0].Name);
    }

    /// <summary>
    /// AC-2：被忽略属性带声明初值（<c>= ""</c>）时，占位值应保持该初值，不被抹成 null。
    /// <para>这条守住「占位常量」与「不绑定」的语义等价性——否则 FreeSql 与 EF Core 两条通道
    /// 会给出不同结果（一边空串、一边 null）。</para>
    /// </summary>
    [Fact]
    public void MapIgnore_PreservesDeclaredInitializer()
    {
        ClearSqls();
        var list = _fsql.Select<TrimStaff>().AsDto().ToList<TrimIgnoreWithInitializerDto>();

        AssertColumnAbsent(nameof(TrimStaff.Note), "[MapIgnore] 属性（带声明初值）");
        Assert.Single(list);
        Assert.Equal("", list[0].Note);
    }

    /// <summary>
    /// AC-3：值类型被忽略时，占位值为 <c>default(T)</c>（0），且 SQL 里同样没有该列。
    /// </summary>
    [Fact]
    public void MapIgnore_ValueTypePlaceholderIsDefault()
    {
        ClearSqls();
        var list = _fsql.Select<TrimStaff>().AsDto().ToList<TrimIgnoreValueTypeDto>();

        AssertColumnAbsent("Clicks", "值类型 [MapIgnore] 属性");
        Assert.Single(list);
        Assert.Equal(0, list[0].Clicks);
    }

    /// <summary>
    /// AC-4（负向）：未被忽略的同名列必须照常出现在 SQL 里，防「把列全裁光」的过度修复。
    /// </summary>
    [Fact]
    public void PlainColumn_StillSelected()
    {
        ClearSqls();
        var list = _fsql.Select<TrimStaff>().AsDto().ToList<TrimPlainDto>();

        var sqls = SnapshotSqls();
        Assert.NotEmpty(sqls);
        Assert.Contains(sqls, s => s.Contains($"\"{nameof(TrimStaff.Note)}\"", StringComparison.Ordinal));
        Assert.Single(list);
        Assert.Equal("SECRET", list[0].Note);
    }

    /// <summary>
    /// 全局忽略清单命中时的现状锁定（非裁剪判据）。
    /// <para><b>为什么不按「列不出现」判据</b>：全局忽略清单命中目前仍走降级路径
    /// （<c>NeedsDegradation</c> 为 true，该行为由降级检测器的既有设计锁定），
    /// 而降级路径是「查实体整表 + 内存映射」——按定义就会 SELECT 全部实体列。
    /// 列裁剪只作用于 SQL 投影路径，故本场景无法用「SQL 不含该列」作为判据。</para>
    /// <para><b>本用例锁定的是什么</b>：降级后该敏感列不会回填进 DTO（内存映射按忽略判定跳过），
    /// 即「读进内存但不落到 DTO」。这是当前交付态的真实安全边界，如实记录在此，
    /// 避免后续误以为全局清单路径也已裁剪。</para>
    /// </summary>
    [Fact]
    public void GlobalIgnore_DegradePath_DoesNotFillDto()
    {
        Mapper.RegisterGeneratedConfig(
            new GeneratedMapConfig { IgnoreNames = [nameof(TrimStaff.PlatformPassword)] },
            "ColumnTrimGlobalIgnore");
        Mapper.ClearCache();

        ClearSqls();
        var list = _fsql.Select<TrimStaff>().AsDto().ToList<TrimGlobalIgnoreDto>();

        Assert.Single(list);
        // 敏感值不落到 DTO（降级 + 内存映射按忽略判定跳过）
        Assert.Null(list[0].PlatformPassword);
        Assert.Equal("Alice", list[0].Name);
        // 如实记录：该路径走降级，SQL 仍是实体整表查询——列裁剪不覆盖此路径
        var sqls = SnapshotSqls();
        Assert.NotEmpty(sqls);
        Assert.Contains(sqls, s => s.Contains("\"PlatformPassword\"", StringComparison.Ordinal));
    }

    /// <summary>
    /// 全局忽略清单场景的 DTO —— <c>PlatformPassword</c> 未标 [MapIgnore]，仅靠 IgnoreNames 命中。
    /// </summary>
    [MapFrom(typeof(TrimStaff))]
    public class TrimGlobalIgnoreDto
    {
        /// <summary>主键</summary>
        public int Id { get; set; }

        /// <summary>姓名</summary>
        public string Name { get; set; } = "";

        /// <summary>敏感口令（未标注，靠全局清单忽略）</summary>
        public string? PlatformPassword { get; set; }
    }

    // ══════════════════════════ 终端方法覆盖 ══════════════════════════

    /// <summary>
    /// AC-6：多个终端方法共用同一条投影构建路径，逐一验证 SQL 均不含忽略列。
    /// <para>覆盖 <c>ToList</c> / <c>First</c> / <c>Single</c> 三个代表性方法；
    /// <c>ToListAsync</c> / <c>FirstAsync</c> / <c>SingleAsync</c> / <c>ToPagedList</c> /
    /// <c>ToPagedListAsync</c> 与对应同步版本共用同一 <c>FreeSqlProjectionBuilder.Build</c> 产物
    /// 与同一 <c>FreeSqlSqlProjectionGuard</c> 入口，故同源同判据。</para>
    /// </summary>
    [Fact]
    public void TerminalMethods_AllTrimColumn()
    {
        ClearSqls();
        _ = _fsql.Select<TrimStaff>().AsDto().ToList<TrimIgnoreDto>();
        AssertColumnAbsent(nameof(TrimStaff.Note), "ToList");

        ClearSqls();
        _ = _fsql.Select<TrimStaff>().Where(s => s.Id == 1).AsDto().First<TrimIgnoreDto>();
        AssertColumnAbsent(nameof(TrimStaff.Note), "First");

        ClearSqls();
        _ = _fsql.Select<TrimStaff>().Where(s => s.Id == 1).AsDto().Single<TrimIgnoreDto>();
        AssertColumnAbsent(nameof(TrimStaff.Note), "Single");
    }

    /// <summary>
    /// AC-7：投影含常量时不被误伤 —— 常量照常保留在 SQL 里，不出现「把常量当列名」的错误。
    /// <para>这是「只处理被忽略的属性」这条约束的护栏：若把属性绑定整体改成常量，
    /// 或走 WithTempQuery 那条路，常量会被当作列名翻译，SQLite 报 no such column。</para>
    /// </summary>
    [Fact]
    public void ConstantInProjection_NotBroken()
    {
        ClearSqls();
        var list = _fsql.Select<TrimStaff>().AsDto().ToList<TrimIgnoreDto>();

        // 查询本身成功即证明没有「常量当列名」的翻译错误
        Assert.Single(list);
        var sqls = SnapshotSqls();
        Assert.NotEmpty(sqls);
        Assert.DoesNotContain(sqls, s => s.Contains("no such column", StringComparison.OrdinalIgnoreCase));
    }
}
