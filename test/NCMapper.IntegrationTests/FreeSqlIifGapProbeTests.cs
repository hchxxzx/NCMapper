// C2 前置闸：FreeSql 条件表达式（IIF / CASE WHEN）翻译缺口探针（TB-20261212-01 §3 C2 验收 1）。
//
// 为什么必须先探这一枪：Default 终端走「积极路线」——不降级为二步映射，而是把
// 「源为 null[ 或空串] → 落常量」翻译成 SQL 侧 CASE WHEN。整条积极路线成立的前提，
// 是 FreeSql 的翻译器支持该形态。历史上 FreeSql 曾在相近形态上翻不动
// （IIF 内嵌 MemberInit → "null.Id cannot be null"，见 FreeSqlNullGuardStripVisitor），
// 所以「以为能翻」不作数，必须先实测两形态都能翻、且取値正确。
//
// 判据分两层，缺一不可：
//   · SQL 层：实际执行的语句里出现 CASE WHEN（证明翻译发生了，而不是退化成内存求值）；
//   · 取值层：源 null / 源空串 / 源有值 三种输入下结果各自正确（证明翻译语义正确，
//     null-only 形态不得把空串也吞成常量）。
//
// 纪律（卡面写死）：本探针任一形态失败 → 停批升级用户重裁路线，不得静默改保守路线交付。
// 故本文件断言一律「硬失败」，不做 try/catch 软降级包装。
//
// 本文件是纯 FreeSql 能力探针：不经过 NCMapper 的投影工厂，直接用自由构造的表达式
// 走 FreeSql 的 ToList(expr)，把「FreeSql 能不能翻」与「NCMapper 翻得对不对」分开，
// 避免后者的实现缺陷被误读成前者的能力缺口。
//
// 隔离范式：本程序集 AssemblyInfo 已全局 [assembly: Parallelization(Mode = ParallelMode.None)]，
// 故不加 [Collection]（本程序集无该 CollectionDefinition，加了会编译失败）。
using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using FreeSql;
using Xunit;

namespace NCMapper.IntegrationTests;

/// <summary>
/// FreeSql 条件表达式翻译能力探针 —— Default 积极路线（CASE WHEN）的前置闸。
/// <para>两形态各一条：null-only（<c>src IS NOT NULL THEN src ELSE 常量</c>）与
/// emptyAsNull（<c>src IS NOT NULL AND src &lt;&gt; '' THEN src ELSE 常量</c>）。</para>
/// </summary>
public class FreeSqlIifGapProbeTests : IDisposable
{
    /// <summary>探针实体 —— 一个可空字符串列，足够暴露 null 与空串两种输入。</summary>
    public class IifProbeEntity
    {
        /// <summary>主键</summary>
        public int Id { get; set; }

        /// <summary>可空昵称列（null / 空串 / 有值 三种输入都要覆盖）</summary>
        public string? Nick { get; set; }
    }

    /// <summary>探针 DTO —— 目标属性非空声明，模拟 Default 回退后的形态。</summary>
    public class IifProbeDto
    {
        /// <summary>主键</summary>
        public int Id { get; set; }

        /// <summary>回退后的昵称（源 null/空串时落常量）</summary>
        public string Nick { get; set; } = "";
    }

    private readonly IFreeSql _fsql;
    private readonly string _dbPath;
    private readonly List<string> _sqls = new();

    /// <summary>
    /// 构造 —— 建临时 SQLite 库、灌三行（null / 空串 / 有值）、挂 AOP 抓实际执行语句。
    /// </summary>
    public FreeSqlIifGapProbeTests()
    {
        _dbPath = System.IO.Path.Combine(
            System.IO.Path.GetTempPath(), $"ncmapper_iifprobe_{Guid.NewGuid():N}.db");
        _fsql = new FreeSqlBuilder()
            .UseConnectionString(DataType.Sqlite, $"DataSource={_dbPath}")
            .UseAutoSyncStructure(true)
            .Build();

        _fsql.Insert(new List<IifProbeEntity>
        {
            new() { Id = 1, Nick = null },
            new() { Id = 2, Nick = "bob" },
            new() { Id = 3, Nick = "" },
        }).ExecuteAffrows();

        _fsql.Aop.CommandAfter += (_, e) =>
        {
            lock (_sqls) _sqls.Add(e.Command.CommandText);
        };
    }

    /// <summary>
    /// 释放 —— 释放 FreeSql 实例并删除临时库文件。
    /// </summary>
    public void Dispose()
    {
        _fsql.Dispose();
        try
        {
            if (System.IO.File.Exists(_dbPath)) System.IO.File.Delete(_dbPath);
        }
        catch
        {
            // 临时文件删除失败不影响探针结论（每次运行建新文件）
        }
    }

    /// <summary>
    /// 取最近一次捕获的 SQL 文本（加锁快照，避免与 AOP 回调竞争）。
    /// </summary>
    /// <returns>最近一条命令文本；未捕获到时为空串</returns>
    private string LastSql()
    {
        lock (_sqls) return _sqls.Count == 0 ? "" : _sqls[^1];
    }

    /// <summary>
    /// 探针形态一（null-only）—— <c>src IS NOT NULL THEN src ELSE 常量</c> 能否翻译并执行。
    /// <para>取值断言同时锁死边界：源空串在 null-only 形态下**不得**被吞成常量。</para>
    /// </summary>
    [Fact]
    public void probe_null_only_form_translates_and_evaluates()
    {
        Expression<Func<IifProbeEntity, IifProbeDto>> expr =
            e => new IifProbeDto { Id = e.Id, Nick = e.Nick == null ? "anon" : e.Nick };
        // 注意：三元写作 Condition(Equal(e.Nick, null), "anon", e.Nick)，SQL 侧应落
        // CASE WHEN ... IS NULL THEN 'anon' ELSE ... END（等价于 IS NOT NULL 正向形态）。

        var rows = _fsql.Select<IifProbeEntity>().OrderBy(e => e.Id).ToList(expr);

        var sql = LastSql();
        Assert.True(sql.Length > 0, "探针形态一未捕获到 SQL（AOP 未触发＝纪律判据失败）");
        Assert.Contains("CASE WHEN", sql, StringComparison.OrdinalIgnoreCase);

        Assert.Equal(3, rows.Count);
        Assert.Equal("anon", rows[0].Nick);  // 源 null → 常量
        Assert.Equal("bob", rows[1].Nick);   // 源有值 → 源值
        Assert.Equal("", rows[2].Nick);      // 源空串 → 空串（null-only 不吞空串）
    }

    /// <summary>
    /// 探针形态二（emptyAsNull）—— <c>src IS NOT NULL AND src &lt;&gt; '' THEN src ELSE 常量</c>
    /// 能否翻译并执行。
    /// </summary>
    [Fact]
    public void probe_empty_as_null_form_translates_and_evaluates()
    {
        Expression<Func<IifProbeEntity, IifProbeDto>> expr =
            e => new IifProbeDto
            {
                Id = e.Id,
                Nick = e.Nick == null || e.Nick == "" ? "anon" : e.Nick,
            };

        var rows = _fsql.Select<IifProbeEntity>().OrderBy(e => e.Id).ToList(expr);

        var sql = LastSql();
        Assert.True(sql.Length > 0, "探针形态二未捕获到 SQL（AOP 未触发＝纪律判据失败）");
        Assert.Contains("CASE WHEN", sql, StringComparison.OrdinalIgnoreCase);

        Assert.Equal(3, rows.Count);
        Assert.Equal("anon", rows[0].Nick);  // 源 null → 常量
        Assert.Equal("bob", rows[1].Nick);   // 源有值 → 源值
        Assert.Equal("anon", rows[2].Nick);  // 源空串 → 常量（emptyAsNull 语义）
    }
}
