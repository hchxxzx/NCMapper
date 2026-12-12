// C2 投影积极路线集成测试（TB-20261212-01 §3 C2 验收 2~7）。
//
// 本文件守的是一条**决策链**，不是单个函数：
//   ① Default 声明在降级判定里必须「不降级」（积极路线）——EF Core 与 FreeSql 两引擎各一条；
//   ② 不降级之后，SQL 里必须真的出现 CASE WHEN（两形态隔离验证：只判 null / 空串也算 null）；
//   ③ 反过来，同一对若还带 [Convert] 声明，**必须仍降级**——即便它的表达式里会出现 CASE WHEN。
//      这条是反向断言：禁止把「SQL 里出现 CASE WHEN」当作「没降级」的证据；
//   ④ Compose（跨表块内）的 Default 相反要**走降级**——副源取值无法在单表表达式里判空，
//      强行投影等于让声明静默失效；降级后由内存阶段补上回退，保证声明了不生效不了。
//   ⑤ 源非可空时 Default 恒不触发（死配置）：投影不得凭空造出回退分支，
//      其 NCMAP053 Info 等级在描述符定义处可核。
//
// 判据来源分工（三者互不替代）：
//   · 「降不降级」的唯一权威是降级检测器（NeedsDegradation），**不看 SQL 形态**；
//   · 「翻译对不对」的权威是实际执行的 SQL 文本（拦截器 / AOP 捕获）+ 取值断言；
//   · 「声明生效了吗」的权威是取值断言（源 null → 常量、源有值 → 源值）。
//
// 两形态必须各用一个独立 DTO 隔离：同一语句里同时含 null-only 与 emptyAsNull 两列时，
// 「SQL 里有没有空串比较」无法归因到具体哪条声明，断言就失去判别力。
//
// 隔离范式：本程序集 AssemblyInfo 已全局 [assembly: Parallelization(Mode = ParallelMode.None)]，
// 故不加 [Collection]（本程序集无该 CollectionDefinition，加了会编译失败）。
using System;
using System.Collections.Generic;
using System.Data.Common;
using System.IO;
using System.Linq;
using FreeSql;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using NCMapper;
using NCMapper.Attributes;
using NCMapper.EFCore;
using NCMapper.FreeSql;
using NCMapper.Runtime;
using Xunit;

namespace NCMapper.IntegrationTests;

/// <summary>
/// Default 终端的投影积极路线测试 —— 不降级、SQL 含 CASE WHEN、Compose 侧转降级、死配置不生效。
/// </summary>
public class DefaultProjectionTests : IDisposable
{
    // ================================================================
    // 夹具：同形状源表，两引擎共用；目标 DTO 按形态各一（隔离 SQL 归因）
    // ================================================================

    /// <summary>源实体 —— 三个可空字符串列 + 一个非可空整型列。</summary>
    public class DpEntity
    {
        /// <summary>主键</summary>
        public int Id { get; set; }

        /// <summary>只判 null 的列</summary>
        public string? Nick { get; set; }

        /// <summary>空串也算 null 的列</summary>
        public string? Alias { get; set; }

        /// <summary>普通列（无声明，用于证明未声明的属性不被兜底）</summary>
        public string? Plain { get; set; }

        /// <summary>非可空整型列 —— 死配置形态的源（恒有价值，Default 永不触发）</summary>
        public int Age { get; set; }
    }

    /// <summary>null-only 形态的 DTO（只含 Nick 一条 Default 声明）。</summary>
    public class DpNullOnlyView
    {
        /// <summary>主键</summary>
        public int Id { get; set; }

        /// <summary>null-only 回退列</summary>
        public string Nick { get; set; } = "";
    }

    /// <summary>emptyAsNull 形态的 DTO（只含 Alias 一条 Default 声明）。</summary>
    public class DpEmptyView
    {
        /// <summary>主键</summary>
        public int Id { get; set; }

        /// <summary>emptyAsNull 回退列</summary>
        public string Alias { get; set; } = "";
    }

    /// <summary>两形态共存的 DTO（取值断言用：一条语句里两形态同时生效）。</summary>
    public class DpBothView
    {
        /// <summary>主键</summary>
        public int Id { get; set; }

        /// <summary>null-only 回退列</summary>
        public string Nick { get; set; } = "";

        /// <summary>emptyAsNull 回退列</summary>
        public string Alias { get; set; } = "";

        /// <summary>普通列：未声明 Default，必须原样透传（不得被兜底）</summary>
        public string? Plain { get; set; }
    }

    /// <summary>死配置形态的 DTO（源非可空整型 + Default 声明）。</summary>
    public class DpDeadConfigView
    {
        /// <summary>主键</summary>
        public int Id { get; set; }

        /// <summary>源非可空 → 回退恒不触发</summary>
        public int Age { get; set; }
    }

    // ================================================================
    // 登记表构造（两引擎共用同一份声明载荷）
    // ================================================================

    /// <summary>目标属性槽</summary>
    private static RuntimeTargetPropertySlot Slot(string name, string typeName)
        => new() { Name = name, TypeName = typeName };

    /// <summary>属性映射明细（Default / Convert 承载位按需置位）。</summary>
    private static RuntimePropertyMapping Pm(string name, string typeName,
        bool hasDefault = false, object? defaultValue = null, bool emptyAsNull = false,
        bool hasConverter = false)
        => new()
        {
            Target = Slot(name, typeName),
            SourceName = name,
            HasDefault = hasDefault,
            DefaultValue = defaultValue,
            EmptyAsNull = emptyAsNull,
            HasConverter = hasConverter,
            ConverterDeclaringType = hasConverter ? typeof(DpConverters).FullName : null,
            ConverterMethodName = hasConverter ? nameof(DpConverters.ToUpper) : null,
        };

    /// <summary>登记一个映射对 —— 目标类型与属性载荷由调用方给定。</summary>
    private static void Register(Type target, params RuntimePropertyMapping[] properties)
        => RuntimeSnapshotStore.Register(new RuntimeMapperMetadata
        {
            SourceType = typeof(DpEntity),
            TargetType = target,
            SourceTypeFqn = typeof(DpEntity).FullName!,
            TargetTypeFqn = target.FullName!,
            Channel = RuntimeMappingChannel.Fluent,
            IsFluentForward = true,
            Properties = properties,
            AllTargetSlots = properties.Select(p => p.Target).ToArray(),
        });

    /// <summary>清掉本族测试会污染的进程级全局状态。</summary>
    private static void ClearRegistryState()
    {
        RuntimeSnapshotStore.Clear();
        EfCoreDegradationDetector.ClearCache();
        NCMapper.FreeSql.FreeSqlDegradationDetector.ClearCache();
    }

    // ================================================================
    // 宿：EF Core（SQLite 内存共享库）与 FreeSql（临时文件库）
    // ================================================================

    private sealed class DpDbContext : DbContext
    {
        private readonly string _connStr;
        public DpDbContext(string connStr, DbCommandInterceptor interceptor)
            : base(new DbContextOptionsBuilder<DpDbContext>().AddInterceptors(interceptor).Options)
            => _connStr = connStr;

        /// <summary>实体集</summary>
        public DbSet<DpEntity> Rows => Set<DpEntity>();

        /// <inheritdoc />
        protected override void OnConfiguring(DbContextOptionsBuilder options)
            => options.UseSqlite(_connStr);
    }

    /// <summary>EF Core 命令拦截器 —— 抓真正下发到数据库的语句（而非 ToQueryString 预览）。</summary>
    private sealed class SqlCapture : DbCommandInterceptor
    {
        private readonly List<string> _sqls = new();

        /// <summary>当前捕获快照</summary>
        public List<string> Snapshot()
        {
            lock (_sqls) return new List<string>(_sqls);
        }

        /// <summary>清空缓冲，供同一用例分段断言</summary>
        public void Clear()
        {
            lock (_sqls) _sqls.Clear();
        }

        /// <inheritdoc />
        public override InterceptionResult<DbDataReader> ReaderExecuting(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result)
        {
            lock (_sqls) _sqls.Add(command.CommandText);
            return result;
        }

        /// <inheritdoc />
        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            lock (_sqls) _sqls.Add(command.CommandText);
            return new ValueTask<InterceptionResult<DbDataReader>>(result);
        }
    }

    private readonly DpDbContext _db;
    private readonly SqlCapture _capture = new();

    /// <summary>FreeSql 实例（懒建——EF Core 用例不建它，避免无谓的临时库）。</summary>
    private IFreeSql? _fsql;
    private string? _fsqlPath;
    private readonly List<string> _fsqlSqls = new();

    /// <summary>构造 —— 建 EF Core SQLite 内存共享库并灌三行。</summary>
    public DefaultProjectionTests()
    {
        ClearRegistryState();
        var connStr = $"DataSource=file:dp{Guid.NewGuid():N}?mode=memory&cache=shared";
        _db = new DpDbContext(connStr, _capture);
        _db.Database.EnsureCreated();
        SeedRows();
        _db.SaveChanges();
        _capture.Clear(); // 播种语句不入断言面
    }

    /// <summary>三行输入：null / 有值 / 空串（三种回退判定输入全覆盖）。</summary>
    private void SeedRows()
        => _db.Rows.AddRange(
            new DpEntity { Id = 1, Nick = null, Alias = null, Plain = null, Age = 0 },
            new DpEntity { Id = 2, Nick = "bob", Alias = "B", Plain = "keep", Age = 7 },
            new DpEntity { Id = 3, Nick = "", Alias = "", Plain = "", Age = 9 });

    /// <summary>释放 —— 清全局状态、释放两引擎实例、删临时库文件。</summary>
    public void Dispose()
    {
        ClearRegistryState();
        _db.Dispose();
        _fsql?.Dispose();
        if (_fsqlPath != null)
        {
            try { if (File.Exists(_fsqlPath)) File.Delete(_fsqlPath); }
            catch { /* 临时文件删除失败不影响测试结论 */ }
        }
    }

    /// <summary>懒建 FreeSql 实例（同形状表 + 同三行数据 + AOP 抓 SQL）。</summary>
    private IFreeSql FreeSqlDb()
    {
        if (_fsql != null) return _fsql;

        _fsqlPath = Path.Combine(Path.GetTempPath(), $"ncmapper_dp_{Guid.NewGuid():N}.db");
        _fsql = new FreeSqlBuilder()
            .UseConnectionString(DataType.Sqlite, $"DataSource={_fsqlPath}")
            .UseAutoSyncStructure(true)
            .Build();
        _fsql.Insert(new List<DpEntity>
        {
            new() { Id = 1, Nick = null, Alias = null, Plain = null, Age = 0 },
            new() { Id = 2, Nick = "bob", Alias = "B", Plain = "keep", Age = 7 },
            new() { Id = 3, Nick = "", Alias = "", Plain = "", Age = 9 },
        }).ExecuteAffrows();
        _fsql.Aop.CommandAfter += (_, e) =>
        {
            lock (_fsqlSqls) _fsqlSqls.Add(e.Command.CommandText);
        };
        return _fsql;
    }

    /// <summary>取 FreeSql 最近一条实执行 SQL。</summary>
    private string LastFreeSql()
    {
        lock (_fsqlSqls) return _fsqlSqls.Count == 0 ? "" : _fsqlSqls[^1];
    }

    /// <summary>取 EF Core 最近一条实执行 SQL。</summary>
    private string LastEfCore()
    {
        var all = _capture.Snapshot();
        return all.Count == 0 ? "" : all[^1];
    }

    /// <summary>
    /// 空白归一 —— 各 provider 对 <c>CASE WHEN</c> 的换行缩进不同（EF Core/SQLite 会输出
    /// <c>CASE\r\n    WHEN</c>），形态断言只关心记号顺序，不关心排版。
    /// </summary>
    /// <param name="sql">原始语句文本</param>
    /// <returns>连续空白折叠为单空格后的文本</returns>
    private static string Normalize(string sql)
        => System.Text.RegularExpressions.Regex.Replace(sql, @"\s+", " ").Trim();

    // ================================================================
    // 条2（正常）：EF Core 带 Default 的 DTO AsDto 不降级
    // ================================================================

    /// <summary>
    /// 条2：<c>NeedsDegradation == false</c> —— Default 是可翻译语义，不得把整个 DTO 拖进二步映射。
    /// <para>取值同时断言：源 null 落常量、源有值取源值、空串在两形态下的差异（null-only 保留空串，
    /// emptyAsNull 落常量）、未声明 Default 的属性不被兜底。</para>
    /// </summary>
    [Fact]
    public void efcore_default_no_degradation()
    {
        try
        {
            Register(typeof(DpBothView),
                Pm("Id", "Int32"),
                Pm("Nick", "String", hasDefault: true, defaultValue: "anon"),
                Pm("Alias", "String", hasDefault: true, defaultValue: "anon2", emptyAsNull: true),
                Pm("Plain", "String"));

            var needs = EfCoreDegradationDetector.NeedsDegradation(typeof(DpEntity), typeof(DpBothView), out var reason);
            Assert.False(needs, $"带 Default 的 DTO 应走投影（积极路线 CASE WHEN），不得强制降级。实际原因: {reason}");

            var rows = _db.Rows.OrderBy(e => e.Id).AsDto().ToList<DpBothView>();

            Assert.Equal(3, rows.Count);
            Assert.Equal("anon", rows[0].Nick);   // 源 null → 常量
            Assert.Equal("bob", rows[1].Nick);    // 源有值 → 源值
            Assert.Equal("", rows[2].Nick);       // 源空串 → 空串（null-only 不吞空串）
            Assert.Equal("anon2", rows[0].Alias); // emptyAsNull：null → 常量
            Assert.Equal("anon2", rows[2].Alias); // emptyAsNull：空串 → 常量
            Assert.Equal("B", rows[1].Alias);     // 源有值 → 源值
            Assert.Null(rows[0].Plain);           // 未声明 Default 的属性不得被兜底
        }
        finally
        {
            ClearRegistryState();
        }
    }

    // ================================================================
    // 条3（正常）：FreeSql 同上
    // ================================================================

    /// <summary>
    /// 条3：FreeSql 侧同样不降级 —— 两引擎的降级判定走同一份登记载荷，结论必须同极性。
    /// <para>取值断言独立复跑：翻译器不同，不能由 EF Core 侧代证。</para>
    /// </summary>
    [Fact]
    public void freesql_default_no_degradation()
    {
        try
        {
            Register(typeof(DpBothView),
                Pm("Id", "Int32"),
                Pm("Nick", "String", hasDefault: true, defaultValue: "anon"),
                Pm("Alias", "String", hasDefault: true, defaultValue: "anon2", emptyAsNull: true),
                Pm("Plain", "String"));

            var needs = FreeSqlDegradationDetector.NeedsDegradation(typeof(DpEntity), typeof(DpBothView), out var reason);
            Assert.False(needs, $"带 Default 的 DTO 应走投影（积极路线 CASE WHEN），不得强制降级。实际原因: {reason}");

            var rows = FreeSqlDb().Select<DpEntity>().OrderBy(e => e.Id).AsDto().ToList<DpBothView>();

            Assert.Equal(3, rows.Count);
            Assert.Equal("anon", rows[0].Nick);
            Assert.Equal("bob", rows[1].Nick);
            Assert.Equal("", rows[2].Nick);
            Assert.Equal("anon2", rows[0].Alias);
            Assert.Equal("anon2", rows[2].Alias);
            Assert.Equal("B", rows[1].Alias);
            Assert.Null(rows[0].Plain);
        }
        finally
        {
            ClearRegistryState();
        }
    }

    // ================================================================
    // 条4（正常）：抓 SQL 含 CASE WHEN —— null-only 与 emptyAsNull 各一条
    // ================================================================

    /// <summary>
    /// 条4（第一半）：null-only 形态翻出 <c>CASE WHEN</c>，且**实执行**语句里就带着它。
    /// <para>用只含 Nick 一条声明的 DTO 隔离归因：此时 SQL 里<b>不应出现空串比较</b>——
    /// 若出现，说明两形态串了（emptyAsNull 逻辑被无差别套到 null-only 声明上）。
    /// 判据是实执行 SQL：只有它同时证明「翻译发生了」与「没退化成内存求值」。</para>
    /// </summary>
    [Fact]
    public void sql_contains_case_when_null_only()
    {
        try
        {
            Register(typeof(DpNullOnlyView),
                Pm("Id", "Int32"),
                Pm("Nick", "String", hasDefault: true, defaultValue: "anon"));

            _capture.Clear();
            var rows = _db.Rows.OrderBy(e => e.Id).AsDto().ToList<DpNullOnlyView>();
            Assert.Equal(3, rows.Count);

            var sql = Normalize(LastEfCore());
            Assert.True(sql.Length > 0, "未捕获到 EF Core 实执行 SQL（拦截器未触发＝判据失败）");
            Assert.Contains("CASE WHEN", sql, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("''", sql); // null-only 形态不带空串比较
            Assert.Equal("anon", rows[0].Nick);
        }
        finally
        {
            ClearRegistryState();
        }
    }

    /// <summary>
    /// 条4（第二半）：emptyAsNull 形态翻出「null 或空串」的 <c>CASE WHEN</c>。
    /// <para>用只含 Alias 一条声明的 DTO 隔离归因；EF Core 与 FreeSql 各验一次
    /// （两引擎翻译器不同，不能互相代证）。</para>
    /// </summary>
    [Fact]
    public void sql_contains_case_when_or_empty()
    {
        try
        {
            Register(typeof(DpEmptyView),
                Pm("Id", "Int32"),
                Pm("Alias", "String", hasDefault: true, defaultValue: "anon2", emptyAsNull: true));

            // ① EF Core：实执行语句须含 CASE WHEN 且含空串比较
            _capture.Clear();
            var efRows = _db.Rows.OrderBy(e => e.Id).AsDto().ToList<DpEmptyView>();
            var efSql = Normalize(LastEfCore());
            Assert.True(efSql.Length > 0, "未捕获到 EF Core 实执行 SQL（拦截器未触发＝判据失败）");
            Assert.Contains("CASE WHEN", efSql, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("''", efSql);
            Assert.Equal("anon2", efRows[2].Alias); // 空串 → 常量（取值侧证实语义）

            // ② FreeSql：同形态独立验证（AOP 抓实执行）
            lock (_fsqlSqls) _fsqlSqls.Clear();
            var fsRows = FreeSqlDb().Select<DpEntity>().OrderBy(e => e.Id).AsDto().ToList<DpEmptyView>();
            var fsSql = Normalize(LastFreeSql());
            Assert.True(fsSql.Length > 0, "未捕获到 FreeSql 实执行 SQL（AOP 未触发＝判据失败）");
            Assert.Contains("CASE WHEN", fsSql, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("''", fsSql);
            Assert.Equal("anon2", fsRows[2].Alias);
        }
        finally
        {
            ClearRegistryState();
        }
    }

    // ================================================================
    // 条5（异常·反向断言）：对照组同对 Convert 仍降级
    // ================================================================

    /// <summary>
    /// 条5：同一对里既有 Default（投影表达式确实会含 CASE WHEN）又有 Convert（CLR 委托不可翻译），
    /// 降级判定**必须**仍为 true，原因指向 Convert。
    /// <para><b>为什么这条是反向断言</b>：若谁把「SQL/表达式里出现 CASE WHEN」当成「没降级」的证据，
    /// 这里 CASE WHEN 确实存在（Default 那两列），结论就会翻成『不降级』——而 Convert 在 SQL 侧
    /// 根本翻不出来，投影路径必然塌。本用例把该错误判据钉死。</para>
    /// </summary>
    [Fact]
    public void control_convert_still_degrades()
    {
        try
        {
            Register(typeof(DpBothView),
                Pm("Id", "Int32"),
                Pm("Nick", "String", hasDefault: true, defaultValue: "anon"),
                Pm("Alias", "String", hasDefault: true, defaultValue: "anon2", emptyAsNull: true),
                Pm("Plain", "String", hasConverter: true));

            var needsEf = EfCoreDegradationDetector.NeedsDegradation(typeof(DpEntity), typeof(DpBothView), out var efReason);
            Assert.True(needsEf, "同对含 Convert 时必须降级——不得因 Default 会产出 CASE WHEN 而判为不降级");
            Assert.Contains("Convert", efReason);

            var needsFs = FreeSqlDegradationDetector.NeedsDegradation(typeof(DpEntity), typeof(DpBothView), out var fsReason);
            Assert.True(needsFs, "FreeSql 侧同极性：含 Convert 必须降级");
            Assert.Contains("Convert", fsReason);

            // 降级不是空话：实执行语句必须是整实体查询，不得是 CASE WHEN 投影
            _capture.Clear();
            var rows = _db.Rows.OrderBy(e => e.Id).AsDto().ToList<DpBothView>();
            Assert.Equal(3, rows.Count);

            var sql = Normalize(LastEfCore());
            Assert.True(sql.Length > 0, "降级路径也应产生 SQL（整实体查询）");
            Assert.DoesNotContain("CASE WHEN", sql, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            ClearRegistryState();
        }
    }

    // ================================================================
    // 条6（正常）：Compose 场景带 Default 的属性走降级（二步映射、内存阶段 Default 生效）
    // ================================================================

    /// <summary>Compose 主源实体。</summary>
    public class CmpMain
    {
        /// <summary>主键</summary>
        public int Id { get; set; }

        /// <summary>主源标题</summary>
        public string? Title { get; set; }
    }

    /// <summary>Compose 副源实体（块内 Default 的取值来源）。</summary>
    public class CmpSub
    {
        /// <summary>主键</summary>
        public int Id { get; set; }

        /// <summary>副源标签 —— null 时由 Default 兜底</summary>
        public string? Tag { get; set; }
    }

    /// <summary>目标 DTO（块内 Default 声明的落点）。</summary>
    public class CmpView
    {
        /// <summary>主键</summary>
        public int Id { get; set; }

        /// <summary>主源标题</summary>
        public string? Title { get; set; }

        /// <summary>跨表块内回退列</summary>
        public string Tag { get; set; } = "";
    }

    /// <summary>
    /// 内存阶段承载回退的 DTO —— 特性通道声明（[MapFrom] + 跨表 [MapProperty] + [MapDefault]）。
    /// <para>为什么 Tag 必须带 <c>[MapProperty(typeof(CmpSub), "Tag")]</c>：主源 CmpMain 没有 Tag 列，
    /// 不显式声明跨表来源时该属性无源可读、映射整体跳过（Default 也就没有触发点）。
    /// 这正是「块内 Default」的形态前提——回退常量挂在<b>跨表取值</b>上。</para>
    /// </summary>
    [MapFrom(typeof(CmpMain))]
    public class CmpAttrView
    {
        /// <summary>主键</summary>
        public int Id { get; set; }

        /// <summary>主源标题</summary>
        public string? Title { get; set; }

        /// <summary>回退列（跨表取值 + 特性回退声明，内存映射阶段消费）</summary>
        [MapProperty(typeof(CmpSub), "Tag")]
        [MapDefault("fallback-tag")]
        public string Tag { get; set; } = "";
    }

    /// <summary>
    /// 条6：跨表块内的 Default **必须**降级——副源取值无法在单表投影表达式里判空，
    /// 强行投影等于让声明静默失效（本卡要消除的失败形态）。
    /// <para>三段断言：① 两引擎降级判定为 true 且原因点名 Default（登记表承载 = 生成器物化后的
    /// 块内声明形态）；② 降级后内存阶段回退真生效（特性通道 DTO，源 null → 常量、源有值 → 源值），
    /// 证明降级不是空话；③ 未声明 Default 的通道不被牵连（同一 Compose 调用里 Title 原样透传）。</para>
    /// </summary>
    [Fact]
    public void compose_default_degrades_but_applies()
    {
        try
        {
            // ① 块内 Default 声明（Fluent 块内承载 = RuntimeComposeMapping.HasDefault）
            RuntimeSnapshotStore.Register(new RuntimeMapperMetadata
            {
                SourceType = typeof(CmpMain),
                TargetType = typeof(CmpView),
                SourceTypeFqn = typeof(CmpMain).FullName!,
                TargetTypeFqn = typeof(CmpView).FullName!,
                Channel = RuntimeMappingChannel.Fluent,
                IsFluentForward = true,
                HasComposeMappings = true,
                Properties = new[] { Pm("Id", "Int32"), Pm("Title", "String") },
                AllTargetSlots = new[]
                {
                    Slot("Id", "Int32"), Slot("Title", "String"), Slot("Tag", "String"),
                },
                ComposeMappings = new[]
                {
                    new RuntimeComposeMapping
                    {
                        TargetPropertyName = "Tag",
                        SubSourceTypeRef = typeof(CmpSub),
                        SubSourceTypeName = typeof(CmpSub).FullName!,
                        SourcePathNames = new[] { "Tag" },
                        HasDefault = true,
                        DefaultValue = "fallback-tag",
                    },
                },
            });

            var needsEf = EfCoreDegradationDetector.NeedsDegradation(typeof(CmpMain), typeof(CmpView), out var efReason);
            Assert.True(needsEf, "跨表块内 Default 必须降级（副源取值无法在单表表达式里判空）");
            Assert.Contains("Default", efReason);

            var needsFs = FreeSqlDegradationDetector.NeedsDegradation(typeof(CmpMain), typeof(CmpView), out var fsReason);
            Assert.True(needsFs, "FreeSql 侧同极性：跨表块内 Default 必须降级");
            Assert.Contains("Default", fsReason);

            // ② 内存阶段回退真生效（二步映射路径 Mapper.Compose 逐源求值）
            var fromNull = Mapper.Compose<CmpAttrView>(new CmpMain { Id = 1, Title = "T1" }, new CmpSub { Id = 1, Tag = null });
            Assert.NotNull(fromNull);
            Assert.Equal("fallback-tag", fromNull!.Tag); // 副源 null → 常量
            Assert.Equal("T1", fromNull.Title);          // ③ 其它属性原样透传

            var fromValue = Mapper.Compose<CmpAttrView>(new CmpMain { Id = 2, Title = "T2" }, new CmpSub { Id = 2, Tag = "real" });
            Assert.NotNull(fromValue);
            Assert.Equal("real", fromValue!.Tag);        // 副源有值 → 源值（常量不覆盖真实值）
        }
        finally
        {
            ClearRegistryState();
        }
    }

    // ================================================================
    // 条7（负向）：源非可空时 Default 恒不触发（死配置）
    // ================================================================

    /// <summary>
    /// 条7：源是非可空值类型时 Default 永不触发 —— 投影侧不得凭空造出 CASE WHEN，
    /// 取值原样透传，且该形态的诊断等级为 Info（NCMAP053 在描述符定义处可核）。
    /// <para><b>为什么 Info 而不是 Error</b>：死配置是「声明无效但无害」，编译期提示即可；
    /// 若升级为 Error，用户会被迫删除一半合法的配置代码。</para>
    /// <para>NCMAP053 由源生成器发射，本工程不起生成器（IntegrationTests 未挂 Analyzer），
    /// 故其「Info 级」契约在权威定义处核对；「恒不触发」的行为在本工程实测。</para>
    /// </summary>
    [Fact]
    public void non_nullable_source_dead_config_info()
    {
        try
        {
            Register(typeof(DpDeadConfigView),
                Pm("Id", "Int32"),
                Pm("Age", "Int32", hasDefault: true, defaultValue: 18));

            // 行为面：死配置不触发（非可空源恒有值 → 无回退分支）
            var needs = EfCoreDegradationDetector.NeedsDegradation(typeof(DpEntity), typeof(DpDeadConfigView), out var reason);
            Assert.False(needs, $"死配置不是降级理由（Default 仍走投影路径）。实际原因: {reason}");

            _capture.Clear();
            var rows = _db.Rows.OrderBy(e => e.Id).AsDto().ToList<DpDeadConfigView>();

            var sql = Normalize(LastEfCore());
            Assert.True(sql.Length > 0, "未捕获到 EF Core 实执行 SQL（拦截器未触发＝判据失败）");
            Assert.DoesNotContain("CASE WHEN", sql, StringComparison.OrdinalIgnoreCase);

            // 三行源值 0/7/9 原样透传——回退常量 18 一次都没出现
            Assert.Equal(new[] { 0, 7, 9 }, rows.Select(r => r.Age).ToArray());
            Assert.DoesNotContain(18, rows.Select(r => r.Age));

            // 契约面：NCMAP053 的等级为 Info（描述符定义处可核，防被悄悄升级为 Error/Warning）
            var descriptorPath = Path.Combine(FindRepoRoot(), "src", "NCMapper.SourceGen", "Models.cs");
            Assert.True(File.Exists(descriptorPath), $"未找到诊断描述符定义文件: {descriptorPath}");
            var text = File.ReadAllText(descriptorPath);
            var idIndex = text.IndexOf("\"NCMAP053\"", StringComparison.Ordinal);
            Assert.True(idIndex >= 0, "NCMapper.SourceGen/Models.cs 中未找到 NCMAP053 描述符定义");
            var window = text.Substring(idIndex, Math.Min(600, text.Length - idIndex));
            Assert.Contains("DiagnosticSeverity.Info", window);
            Assert.DoesNotContain("DiagnosticSeverity.Error", window);
        }
        finally
        {
            ClearRegistryState();
        }
    }

    /// <summary>仓库根定位（向上找 <c>NCMapper.slnx</c>）—— 与既有门禁测试同法。</summary>
    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "NCMapper.slnx")))
            dir = dir.Parent;
        return dir?.FullName ?? AppContext.BaseDirectory;
    }
}

/// <summary>转换器夹具 —— <c>[Convert]</c> 承载位指向它（反向断言组用）。</summary>
public static class DpConverters
{
    /// <summary>恒等大写（仅作「不可翻译的 CLR 委托」占位）。</summary>
    /// <param name="value">源值</param>
    /// <returns>大写结果；null 归一为空串</returns>
    public static string ToUpper(string value) => value?.ToUpperInvariant() ?? "";
}
