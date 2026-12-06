// EF Core 的投影 SQL 形态 —— 锁定「被忽略的列不出现、也不用占位列顶替」。
//
// 两库对「被忽略列」的 SQL 形态**有意不同**，原因是根层行为不同：
//   · EF Core 走 LINQ Select 投影，按表达式严格裁剪 SELECT 列。表达式里不出现的属性
//     根本不会进 SELECT，无需任何补列手段 —— SQL 里干净地少一列。
//   · FreeSql 的 ToList(Expression) 在根层有一条隐式补列规则：「目标 DTO 有该属性」
//     「与源实体某列同名」「表达式没给它赋值」三者同时成立时会把该列自动加进 SELECT。
//     因此它必须显式绑一条占位常量，把该列在 SELECT 里换成字面量，才能让列名消失。
//
// 这个差异由投影策略上的一个开关承载，两库取值相反。开关没有自动用例锁定时，
// 把 EF Core 侧误设成「绑定占位」不会让任何用例变红 —— SQL 只是多出占位列，
// 语义不变、结果不变，但形态悄悄劣化。本文件就是补上这道锁定。
//
// 断言方向（判据一律是 SQL 文本，不是映射结果）：
//   · EF Core 侧：列名**不出现**，且**不以占位列形式出现**。后者必须单独断言 ——
//     只看列名不够严谨的写法会被 "NULL AS \"X\"" 里的引号绕过去。
//   · 占位字面量有两种形态（引用类型无初值 → NULL；声明了 = "" → 空串），
//     故两种 DTO 形态都要覆盖：只断言 NULL 会漏掉空串那种。
//   · 负向对照：未被忽略的列必须照常出现，防「把列全裁光」的过度修复。
//   · 反向对照：同一 DTO 交给 FreeSql 必须**确实**产出占位列 —— 证明上面那条
//     「EF Core 不含占位列」不是因为占位机制整个失效了。
//
// 隔离范式：本程序集 AssemblyInfo 已全局 [assembly: Parallelization(Mode = ParallelMode.None)]，
// 故不加 [Collection]（加了会因本程序集无该 CollectionDefinition 而编译失败）。
using System.Data.Common;
using FreeSql;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using NCMapper;
using NCMapper.Attributes;
using NCMapper.EFCore;
using NCMapper.FreeSql;
using Xunit;

namespace NCMapper.IntegrationTests;

/// <summary>
/// EF Core 投影 SQL 形态族 —— 被忽略的列既不出现在 SELECT 里，也不以占位列顶替。
/// <para><b>为什么判据是 SQL 文本</b>：映射结果无法区分「没读这一列」与「读了但没回填」。
/// 只有实际执行的语句能证明列没被读出来。EF Core 侧用语句拦截器捕获真正下发到数据库的
/// 命令文本（而不是只调用 <c>ToQueryString()</c> 预览），这样连终端方法内部的查询构造
/// 差异也能覆盖到。</para>
/// <para><b>为什么要与 FreeSql 对照</b>：「EF Core 的 SQL 里没有占位列」这句话单看是
/// 弱断言——万一投影构建整体坏掉、占位机制从未生效，它同样成立。加上「同一 DTO 在
/// FreeSql 侧确实产出占位列」这条反向对照，才能证明两库差异是<b>被正确区分</b>的，
/// 而不是两边一起失灵。</para>
/// </summary>
public class EfCoreSqlShapeTests : IDisposable
{
    /// <summary>
    /// EF Core 语句拦截器 —— 记录真正下发到数据库的命令文本。
    /// <para>与 <c>ToQueryString()</c> 的区别：后者只是把查询翻译成 SQL 供预览，
    /// 不保证终端方法真的按这条语句执行（例如走了降级路径时预览与实执行完全不同）。
    /// 拦截器抓的是实执行，能证明「投影路径真的被走到了」。</para>
    /// </summary>
    private sealed class CaptureInterceptor : DbCommandInterceptor
    {
        /// <summary>
        /// 捕获到的命令文本（加锁保护，拦截器可能与测试线程不同）。
        /// </summary>
        private readonly List<string> _sqls = new();

        /// <summary>
        /// 取当前捕获快照。
        /// </summary>
        /// <returns>已执行命令文本的副本</returns>
        public List<string> Snapshot()
        {
            lock (_sqls) return new List<string>(_sqls);
        }

        /// <summary>
        /// 清空捕获缓冲，供同一用例内的多段查询分段断言。
        /// </summary>
        public void Clear()
        {
            lock (_sqls) _sqls.Clear();
        }

        /// <summary>
        /// 查询类命令执行前记录其文本。
        /// </summary>
        /// <param name="command">即将执行的命令</param>
        /// <param name="eventData">命令事件上下文</param>
        /// <param name="result">默认执行结果</param>
        /// <returns>原样透传的默认结果</returns>
        public override InterceptionResult<DbDataReader> ReaderExecuting(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result)
        {
            lock (_sqls) _sqls.Add(command.CommandText);
            return result;
        }

        /// <summary>
        /// 异步查询类命令执行前记录其文本（与同步版口径一致）。
        /// </summary>
        /// <param name="command">即将执行的命令</param>
        /// <param name="eventData">命令事件上下文</param>
        /// <param name="result">默认执行结果</param>
        /// <param name="cancellationToken">取消令牌</param>
        /// <returns>原样透传的默认结果</returns>
        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            lock (_sqls) _sqls.Add(command.CommandText);
            return new ValueTask<InterceptionResult<DbDataReader>>(result);
        }
    }

    /// <summary>
    /// 探针实体 —— 供 EFCore 与 FreeSql 两侧共用同一形状。
    /// <para><c>Note</c> 是无声明初值的引用类型列，<c>Billed</c> 是带空串初值的列：
    /// 占位字面量在前者渲染成 <c>NULL</c>、在后者渲染成空串，两种形态都要覆盖。</para>
    /// </summary>
    public class ShapeStaff
    {
        /// <summary>
        /// 主键
        /// </summary>
        public int Id { get; set; }

        /// <summary>

        /// 姓名（正常列，两侧都应当照常读出）

        /// </summary>
        public string Name { get; set; } = "";

        /// <summary>

        /// 敏感备注（无声明初值，占位形态为 NULL）

        /// </summary>
        public string? Note { get; set; }

        /// <summary>

        /// 敏感金额文本（声明空串初值，占位形态为空串）

        /// </summary>
        public string Billed { get; set; } = "";
    }

    /// <summary>
    /// 忽略无初值引用类型属性的 DTO —— 用于验证占位不采用 <c>NULL</c> 形态。
    /// </summary>
    [MapFrom(typeof(ShapeStaff))]
    public class ShapeIgnoreNullDto
    {
        /// <summary>
        /// 主键
        /// </summary>
        public int Id { get; set; }

        /// <summary>

        /// 姓名

        /// </summary>
        public string Name { get; set; } = "";

        /// <summary>

        /// 敏感备注（忽略）

        /// </summary>
        [MapIgnore]
        public string? Note { get; set; }
    }

    /// <summary>
    /// 忽略带声明初值属性的 DTO —— 用于验证占位不采用空串形态。
    /// <para>只断言 <c>NULL</c> 的写法会漏掉这一形态：它的占位字面量是空串。</para>
    /// </summary>
    [MapFrom(typeof(ShapeStaff))]
    public class ShapeIgnoreEmptyDto
    {
        /// <summary>
        /// 主键
        /// </summary>
        public int Id { get; set; }

        /// <summary>

        /// 姓名

        /// </summary>
        public string Name { get; set; } = "";

        /// <summary>

        /// 敏感金额文本（忽略，但声明了空串初值）

        /// </summary>
        [MapIgnore]
        public string Billed { get; set; } = "";
    }

    /// <summary>
    /// 不忽略任何属性的 DTO —— 负向对照：所有列都应当出现在 SQL 里。
    /// </summary>
    [MapFrom(typeof(ShapeStaff))]
    public class ShapePlainDto
    {
        /// <summary>
        /// 主键
        /// </summary>
        public int Id { get; set; }

        /// <summary>

        /// 姓名

        /// </summary>
        public string Name { get; set; } = "";

        /// <summary>

        /// 备注（未忽略，应当照常读出）

        /// </summary>
        public string? Note { get; set; }
    }

    /// <summary>
    /// 带拦截器的 EF Core 上下文。
    /// </summary>
    private sealed class ShapeDbContext : DbContext
    {
        /// <summary>
        /// 连接串
        /// </summary>
        private readonly string _connectionString;

        /// <summary>

        /// 语句捕获拦截器

        /// </summary>
        private readonly CaptureInterceptor _interceptor;

        /// <summary>
        /// 构造上下文。
        /// </summary>
        /// <param name="connectionString">SQLite 连接串（内存共享库）</param>
        /// <param name="interceptor">语句捕获拦截器</param>
        public ShapeDbContext(string connectionString, CaptureInterceptor interceptor)
        {
            _connectionString = connectionString;
            _interceptor = interceptor;
        }

        /// <summary>

        /// 员工表

        /// </summary>
        public DbSet<ShapeStaff> Staff => Set<ShapeStaff>();

        /// <summary>
        /// 配置提供程序与拦截器。
        /// </summary>
        /// <param name="optionsBuilder">选项构建器</param>
        protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
            => optionsBuilder
                .UseSqlite(_connectionString)
                .AddInterceptors(_interceptor);
    }

    /// <summary>

    /// EF Core 上下文

    /// </summary>
    private readonly ShapeDbContext _db;

    /// <summary>

    /// EF Core 语句捕获器

    /// </summary>
    private readonly CaptureInterceptor _interceptor = new();

    /// <summary>

    /// FreeSql 实例

    /// </summary>
    private readonly IFreeSql _fsql;

    /// <summary>

    /// FreeSql 临时库路径

    /// </summary>
    private readonly string _freeSqlDbPath;

    /// <summary>

    /// FreeSql 语句捕获缓冲

    /// </summary>
    private readonly List<string> _freeSqlSqls = new();

    /// <summary>
    /// 构造 —— 两侧各建一个库、灌同一行含敏感值的数据，并各自挂上语句捕获。
    /// </summary>
    public EfCoreSqlShapeTests()
    {
        Mapper.ClearCache();
        GlobalMapConfig.ResetForTests();

        var connectionString = $"DataSource=file:shape{Guid.NewGuid():N}?mode=memory&cache=shared";
        _db = new ShapeDbContext(connectionString, _interceptor);
        _db.Database.EnsureCreated();

        _freeSqlDbPath = Path.Combine(Path.GetTempPath(), $"ncmapper_shape_{Guid.NewGuid():N}.db");
        _fsql = new FreeSqlBuilder()
            .UseConnectionString(DataType.Sqlite, $"DataSource={_freeSqlDbPath}")
            .UseAutoSyncStructure(true)
            .Build();

        var seed = new ShapeStaff { Id = 1, Name = "Alice", Note = "SECRET-NOTE", Billed = "SECRET-BILL" };
        _db.Staff.Add(seed);
        _db.SaveChanges();
        _fsql.Insert(seed).ExecuteAffrows();

        _fsql.Aop.CommandAfter += (_, e) =>
        {
            lock (_freeSqlSqls) _freeSqlSqls.Add(e.Command.CommandText);
        };

        // 播种语句本身会命中被忽略的列名，先清掉，否则断言会把播种误判成投影漏列
        _interceptor.Clear();
        lock (_freeSqlSqls) _freeSqlSqls.Clear();
    }

    /// <summary>
    /// 释放 —— 清全局状态、释放两个数据库实例、删除临时库文件。
    /// </summary>
    public void Dispose()
    {
        Mapper.ClearCache();
        GlobalMapConfig.ResetForTests();
        _db.Dispose();
        _fsql.Dispose();
        try
        {
            if (File.Exists(_freeSqlDbPath)) File.Delete(_freeSqlDbPath);
        }
        catch
        {
            // 临时文件删不掉不影响结论（下次运行另建新文件）
        }
    }

    // ══════════════════════════ 辅助 ══════════════════════════

    /// <summary>
    /// 取 EF Core 侧已执行语句的快照。
    /// </summary>
    /// <returns>命令文本列表</returns>
    private List<string> EfSqls() => _interceptor.Snapshot();

    /// <summary>
    /// 取 FreeSql 侧已执行语句的快照。
    /// </summary>
    /// <returns>命令文本列表</returns>
    private List<string> FreeSqlSqls()
    {
        lock (_freeSqlSqls) return new List<string>(_freeSqlSqls);
    }

    /// <summary>
    /// 断言 EF Core 侧没有任何语句把指定列当作源列读出来。
    /// <para>判据是「列名不出现」：EF Core 严格按表达式裁剪，被忽略的属性根本不该进 SELECT，
    /// 因此它的列名连出现都不该出现——既不该作为源列，也不该作为占位列的别名。</para>
    /// </summary>
    /// <param name="columnName">被忽略的列名</param>
    /// <param name="because">失败时的场景说明</param>
    private void AssertEfColumnNeverMentioned(string columnName, string because)
    {
        var sqls = EfSqls();
        Assert.NotEmpty(sqls);
        foreach (var sql in sqls)
        {
            Assert.False(
                sql.Contains($"\"{columnName}\"", StringComparison.Ordinal),
                $"{because}：EF Core 的 SQL 出现了 \"{columnName}\"，该列被读或被占位顶替。实际 SQL：{sql}");
        }
    }

    /// <summary>
    /// 断言 EF Core 侧没有任何语句包含占位列（<c>NULL AS "X"</c> / <c>'' AS "X"</c> 形态）。
    /// <para>与「列名不出现」分开断言的理由：列名断言只覆盖了名字，占位形态本身就是
    /// 不该存在于 EF Core 通道的东西——即使别名取了别的名字，占位列也是形态劣化。</para>
    /// </summary>
    private void AssertEfNoPlaceholderColumn()
    {
        var sqls = EfSqls();
        Assert.NotEmpty(sqls);
        foreach (var sql in sqls)
        {
            Assert.DoesNotMatch(@"(?i)(\bnull|'') +as +\S", sql);
        }
    }

    // ══════════════════════════ 核心判据：EF Core 侧 ══════════════════════════

    /// <summary>
    /// 带 <c>[MapIgnore]</c> 的属性，其列名不出现在 EF Core 实际执行的 SQL 里，也不以占位列形式顶替。
    /// <para>本用例走真实的终端方法（<c>AsDto().ToList()</c>），捕获的是真正下发到数据库的语句，
    /// 因此同时证明「投影路径被走到」与「列没被读」。</para>
    /// </summary>
    [Fact]
    public void MapIgnore_ColumnAbsentFromEfSql()
    {
        var list = _db.Staff.OrderBy(x => x.Id).AsDto().ToList<ShapeIgnoreNullDto>();

        AssertEfColumnNeverMentioned(nameof(ShapeStaff.Note), "[MapIgnore] 属性");
        AssertEfNoPlaceholderColumn();

        Assert.Single(list);
        Assert.Null(list[0].Note);
        // 正向对照：未忽略的列照常取到值，证明裁剪没有波及正常列
        Assert.Equal("Alice", list[0].Name);
    }

    /// <summary>
    /// 被忽略属性带声明初值（<c>= ""</c>）时，占位形态是空串而非 <c>NULL</c> —— 同样不得出现在 EF Core 的 SQL 里。
    /// <para>只断言 <c>NULL</c> 的写法会漏掉这一形态，故两种占位字面量各配一条用例。</para>
    /// </summary>
    [Fact]
    public void MapIgnore_WithDeclaredInitializer_ColumnAbsentFromEfSql()
    {
        var list = _db.Staff.OrderBy(x => x.Id).AsDto().ToList<ShapeIgnoreEmptyDto>();

        AssertEfColumnNeverMentioned(nameof(ShapeStaff.Billed), "[MapIgnore] 属性（带声明初值）");
        AssertEfNoPlaceholderColumn();

        Assert.Single(list);
        // 初值保持空串：EF Core 侧不绑占位，属性留在构造后的初值上
        Assert.Equal("", list[0].Billed);
        Assert.Equal("Alice", list[0].Name);
    }

    /// <summary>
    /// 纯预览通路（<c>ToQueryString()</c>）同样不含占位列。
    /// <para>与上面两条互补：上面走实执行、这条走翻译预览。两条一起覆盖
    /// 「终端方法内部构造的查询」与「对外暴露的翻译结果」两个表面。</para>
    /// </summary>
    [Fact]
    public void MapIgnore_ToQueryString_HasNoPlaceholder()
    {
        var sql = _db.Staff.OrderBy(x => x.Id)
            .Select(EfCoreProjectionBuilder.Build<ShapeStaff, ShapeIgnoreNullDto>())
            .ToQueryString();

        Assert.DoesNotContain($"\"{nameof(ShapeStaff.Note)}\"", sql, StringComparison.Ordinal);
        Assert.DoesNotMatch(@"(?i)(\bnull|'') +as +\S", sql);
    }

    /// <summary>
    /// 负向对照：未被忽略的同名列必须照常出现在 SQL 里，且值读得出来。
    /// <para>防「把列全裁光」的过度修复——没有这条，一个「什么都不选」的坏实现也能让上面的断言通过。</para>
    /// </summary>
    [Fact]
    public void PlainColumn_StillSelectedInEfSql()
    {
        var list = _db.Staff.OrderBy(x => x.Id).AsDto().ToList<ShapePlainDto>();

        var sqls = EfSqls();
        Assert.NotEmpty(sqls);
        Assert.Contains(sqls, s => s.Contains($"\"{nameof(ShapeStaff.Note)}\"", StringComparison.Ordinal));

        Assert.Single(list);
        Assert.Equal("SECRET-NOTE", list[0].Note);
        Assert.Equal("Alice", list[0].Name);
    }

    // ══════════════════════════ 反向对照：FreeSql 侧确实产位占位 ══════════════════════════

    /// <summary>
    /// 同一 DTO 交给 FreeSql 时，被忽略的列在 SQL 里**确实**是占位形态（<c>NULL as3</c>）。
    /// <para>这条是前面几条的<b>非空证明</b>：如果投影构建设置整体失坏、占位机制从未运行，
    /// EF Core 那几条断言依旧会通过（它本来就不该有占位）。只有证明 FreeSql 侧确实产出了占位，
    /// 才能说明「EF Core 没有占位」是两库被正确区分的结果，而不是两边一起没生效。</para>
    /// <para>别名序号随列顺序变化，故用正则匹配 <c>as</c> 后的编号而不写死 <c>as3</c>。</para>
    /// </summary>
    [Fact]
    public void FreeSql_SameDto_RendersPlaceholderColumn()
    {
        var list = _fsql.Select<ShapeStaff>().OrderBy(x => x.Id).AsDto().ToList<ShapeIgnoreNullDto>();

        var sqls = FreeSqlSqls();
        Assert.NotEmpty(sqls);

        // FreeSql 根层需要占位才能让列名消失：列名不出现，但占位列必须出现
        Assert.All(sqls, sql =>
            Assert.DoesNotContain($"\"{nameof(ShapeStaff.Note)}\"", sql, StringComparison.Ordinal));
        Assert.Contains(sqls, s => System.Text.RegularExpressions.Regex.IsMatch(s, @"(?i)\bnull +as\d+"));

        Assert.Single(list);
        Assert.Null(list[0].Note);
        Assert.Equal("Alice", list[0].Name);
    }

    /// <summary>
    /// 带声明初值的属性在 FreeSql 侧的占位形态是空串（<c>'' as3</c>）而非 <c>NULL</c>。
    /// <para>与上一条成对：证明占位字面量取的是「属性在 DTO 构造完成后的初值」，
    /// 与「不绑定」语义等价——否则两库会给出不同结果（一边空串、一边 null）。</para>
    /// </summary>
    [Fact]
    public void FreeSql_SameDtoWithInitializer_RendersEmptyStringPlaceholder()
    {
        var list = _fsql.Select<ShapeStaff>().OrderBy(x => x.Id).AsDto().ToList<ShapeIgnoreEmptyDto>();

        var sqls = FreeSqlSqls();
        Assert.NotEmpty(sqls);

        Assert.All(sqls, sql =>
            Assert.DoesNotContain($"\"{nameof(ShapeStaff.Billed)}\"", sql, StringComparison.Ordinal));
        Assert.Contains(sqls, s => System.Text.RegularExpressions.Regex.IsMatch(s, @"(?i)'' +as\d+"));

        Assert.Single(list);
        Assert.Equal("", list[0].Billed);
        Assert.Equal("Alice", list[0].Name);
    }

    // ══════════════════════════ 两库结果等价 ══════════════════════════

    /// <summary>
    /// 同一 DTO 在两库下结果等价 —— 形态差异是刻意的，映射语义必须一致。
    /// <para>锁住「形态不同但结果必须相同」这条契约：若将来有人为了统一 SQL 形态而改动
    /// 某一侧的占位策略，这条会连同上面的形态断言一起给出提示。</para>
    /// </summary>
    [Fact]
    public void BothEngines_SameOutput_DespiteShapeDifference()
    {
        var ef = _db.Staff.OrderBy(x => x.Id).AsDto().ToList<ShapeIgnoreNullDto>();
        var fs = _fsql.Select<ShapeStaff>().OrderBy(x => x.Id).AsDto().ToList<ShapeIgnoreNullDto>();

        Assert.Single(ef);
        Assert.Single(fs);
        Assert.Equal(ef[0].Id, fs[0].Id);
        Assert.Equal(ef[0].Name, fs[0].Name);
        Assert.Equal(ef[0].Note, fs[0].Note);
        Assert.Null(ef[0].Note);
        Assert.Null(fs[0].Note);
    }
}
