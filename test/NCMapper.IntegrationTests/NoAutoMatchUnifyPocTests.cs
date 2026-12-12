// 锁定测试（REQ-20261211-05 B' ＋ REQ-20261211-09 全 B）——NoAutoInclude（对级白名单）投影承载统一。
//
// 背景：原特性侧（Channel==MapFrom）白名单对强制降级（DegradationDetectorBase.cs:152 明细腿
// + [MapNoAutoMatch].RequiresDowngrade 协议位腿），Fluent 侧不降级（白名单语义由提取期收窄承载）。
// 用户裁决（2026-12-11）：须统一。B' 删 :152 明细腿、留协议位腿；全 B（REQ-20261211-09）
// 给投影兜底腿加 NoAutoMatch 门（IsNoAutoMatch → 未声明属性不进 SELECT，占位绑定）＋
// 移除协议位腿——反射形态白名单对也能走投影（门与移除同批：先删腿不加门 = 泄漏，P4 修复前曾实证洞）。
// 本文件为落地后锁定测试。
//
// 七用例（EF Core + SQLite 内存库，ToQueryString 抓 SQL + 值断言；P7 另抓 FreeSql 实执行语句）：
//   P1 Fluent 通道 + 快照注册 → 不降级；投影 SQL 仅读声明列（白名单由提取期收窄承载）。
//   P2 特性通道 + 快照注册 → B' 统一：不降级（明细腿已删）；AsDto 走投影、值正确。
//   P3 特性通道 + 快照注册 → 投影 SQL 仅读声明列（直建投影，SQL 级列裁剪证据）。
//   P4 特性通道 + 无快照（纯反射形态，三态③ miss）→ 全 B：不降级（协议位腿已移除）；
//      直建投影 SQL 仅读声明列、未声明列不读出回填（兜底腿门——洞已闭合）。
//   P5 特性通道 + 无快照 → AsDto 端到端（效果判据）：走投影、声明列映射、未声明列留默认。
//   P6 嵌套白名单反射形态 → 嵌套兜底腿门（全 B 同形态，随批）：未声明同名列不进嵌套 SELECT。
//   P7 FreeSql 通道 + 快照注册（F3 收口）：FreeSql 共享 ProjectionExpressionFactory
//      （同 slot 差集重建入口），投影 SQL 仅读声明列、未声明列不读出回填
//      （占位常量顶替该列——FreeSql 根层隐式补列规则不再把该列查回来）。
//
// 统一规则（B'）：「明细可达 → 投影（白名单由提取期收窄承载）；明细不可达 → 降级」
// ——判定不再区分通道；反射形态的降级来自特性承载自声明（IProjectionPolicy），与 Fluent 侧
// off 态身份键降级（三态②）行为对齐（均为不可达即降级）。
//
// 隔离范式：对齐 FluentProjectionMatrixP2Tests——[Collection("PipelineGlobalState")] +
// ClearRegistryState 四清（快照 + Mapper.ClearCache〔含投影缓存链〕+ 两检测器）；
// 每用例自足注册/自足清理，不依赖执行顺序。夹具用独立类型对防投影缓存 s_cache 串扰（经验 #145）。
using FreeSql;
using Microsoft.EntityFrameworkCore;
using NCMapper;
using NCMapper.Attributes;
using NCMapper.EFCore;
using NCMapper.FreeSql;
using NCMapper.Runtime;
using Xunit;

namespace NCMapper.IntegrationTests;

[Collection("PipelineGlobalState")]
public class NoAutoMatchUnifyPocTests : IDisposable
{
    // ================================================================
    // 夹具——三组独立类型对（防 s_cache / 注册表跨用例串扰）
    // 白名单形态：仅 Name 显式声明；Id/Extra 未声明（同名可自动匹配——白名单下不得被读出）。
    // ================================================================

    // P1——Fluent 通道（plain 类型，无特性 → 无生成快照，手工注册控态）
    public class NamPFEntity { public int Id { get; set; } public string Name { get; set; } = ""; public string Extra { get; set; } = ""; }
    public class NamPFDto { public int Id { get; set; } public string? Name { get; set; } public string? Extra { get; set; } }

    // P2/P3——特性通道真实形态（[MapFrom] + [MapNoAutoMatch] + [MapProperty] 显式声明 Name）
    public class NamPAEntity { public int Id { get; set; } public string Name { get; set; } = ""; public string Extra { get; set; } = ""; }
    [MapFrom(typeof(NamPAEntity))]
    [MapNoAutoMatch]
    public class NamPADto
    {
        public int Id { get; set; }
        [MapProperty(typeof(NamPAEntity), nameof(NamPAEntity.Name))]
        public string? Name { get; set; }
        public string? Extra { get; set; }
    }

    // P4——特性通道反射形态（与 P2/P3 同形、独立类型对；用例内 Clear 掉生成注册 → 三态③ miss）
    public class NamPBEntity { public int Id { get; set; } public string Name { get; set; } = ""; public string Extra { get; set; } = ""; }
    [MapFrom(typeof(NamPBEntity))]
    [MapNoAutoMatch]
    public class NamPBDto
    {
        public int Id { get; set; }
        [MapProperty(typeof(NamPBEntity), nameof(NamPBEntity.Name))]
        public string? Name { get; set; }
        public string? Extra { get; set; }
    }

    // P6——嵌套白名单反射形态（根 DTO [MapFrom] 无白名单；嵌套 DTO [MapFrom]+[MapNoAutoMatch]，
    // City 声明 / Zip 未声明同名；用例内 Clear 掉生成注册 → 嵌套对三态③ miss 走兜底腿）
    public class NamNestRootEntity { public int Id { get; set; } public string Name { get; set; } = ""; public NamNestAddrEntity Address { get; set; } = new(); }
    public class NamNestAddrEntity { public int Id { get; set; } public string City { get; set; } = ""; public string Zip { get; set; } = ""; }
    [MapFrom(typeof(NamNestRootEntity))]
    public class NamNestRootDto { public int Id { get; set; } public string Name { get; set; } = ""; public NamNestAddrDto? Address { get; set; } }
    [MapFrom(typeof(NamNestAddrEntity))]
    [MapNoAutoMatch]
    public class NamNestAddrDto
    {
        [MapProperty(typeof(NamNestAddrEntity), nameof(NamNestAddrEntity.City))]
        public string? City { get; set; }
        /// <summary>未声明同名列——白名单下不得被嵌套投影读出（泄漏载体）。</summary>
        public string? Zip { get; set; }
    }

    private readonly NamDbContext _db;

    // P7（F3）——FreeSql 实例 + 语句捕获（SQLite 临时文件库；Aop.CommandAfter 抓实执行语句）
    private readonly IFreeSql _fsql;
    private readonly string _freeSqlDbPath;
    private readonly List<string> _freeSqlSqls = new();

    public NoAutoMatchUnifyPocTests()
    {
        Mapper.ClearCache();
        var connStr = $"DataSource=file:namunify{Guid.NewGuid():N}?mode=memory&cache=shared";
        _db = new NamDbContext(connStr);
        _db.Database.EnsureCreated();
        _db.PFEntities.Add(new NamPFEntity { Id = 1, Name = "N1", Extra = "E1" });
        _db.PAEntities.Add(new NamPAEntity { Id = 1, Name = "N1", Extra = "E1" });
        _db.PBEntities.Add(new NamPBEntity { Id = 1, Name = "N1", Extra = "E1" });
        _db.NamNestRoots.Add(new NamNestRootEntity { Id = 1, Name = "R1", Address = new NamNestAddrEntity { Id = 1, City = "C1", Zip = "Z1" } });
        _db.SaveChanges();

        // P7（F3）——FreeSql 侧：SQLite 临时文件库 + 种子同一行（AsDto 投影对其执行）
        _freeSqlDbPath = Path.Combine(Path.GetTempPath(), $"ncmapper_namunify_{Guid.NewGuid():N}.db");
        _fsql = new FreeSqlBuilder()
            .UseConnectionString(DataType.Sqlite, $"DataSource={_freeSqlDbPath}")
            .UseAutoSyncStructure(true)
            .Build();
        _fsql.Aop.CommandAfter += (_, e) =>
        {
            lock (_freeSqlSqls) _freeSqlSqls.Add(e.Command.CommandText);
        };
        _fsql.Insert(new NamPAEntity { Id = 1, Name = "N1", Extra = "E1" }).ExecuteAffrows();
        lock (_freeSqlSqls) _freeSqlSqls.Clear(); // 播种语句不计入断言
    }

    public void Dispose()
    {
        _db.Dispose();
        _fsql.Dispose();
        try { if (File.Exists(_freeSqlDbPath)) File.Delete(_freeSqlDbPath); } catch { }
        try { ClearRegistryState(); } catch { }
    }

    private sealed class NamDbContext : DbContext
    {
        private readonly string _connStr;
        public NamDbContext(string connStr) : base() => _connStr = connStr;
        public DbSet<NamPFEntity> PFEntities => Set<NamPFEntity>();
        public DbSet<NamPAEntity> PAEntities => Set<NamPAEntity>();
        public DbSet<NamPBEntity> PBEntities => Set<NamPBEntity>();
        public DbSet<NamNestRootEntity> NamNestRoots => Set<NamNestRootEntity>();
        public DbSet<NamNestAddrEntity> NamNestAddrs => Set<NamNestAddrEntity>();
        protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
            => optionsBuilder.UseSqlite(_connStr);
    }

    /// <summary>取 FreeSql 侧已执行语句的快照（P7/F3）。</summary>
    private List<string> FreeSqlSqls()
    {
        lock (_freeSqlSqls) return new List<string>(_freeSqlSqls);
    }

    // ================================================================
    // 注册辅助（手工注册模拟生成产物——自足、不依赖 ModuleInitializer）
    // ================================================================

    private static void ClearRegistryState()
    {
        RuntimeSnapshotStore.Clear();
        Mapper.ClearCache(); // 含投影缓存清理链（CacheRegistry 登记制——经验 #145）
        EfCoreDegradationDetector.ClearCache();
        NCMapper.FreeSql.FreeSqlDegradationDetector.ClearCache();
    }

    private static RuntimeTargetPropertySlot Slot(string name)
        => new() { Name = name, TypeName = "String" };

    private static RuntimePropertyMapping Pm(string target, string source)
        => new() { Target = Slot(target), SourceName = source };

    /// <summary>收窄明细注册：仅 target 声明（映射自同名源字段），NoAutoInclude=true——
    /// 模拟提取期白名单收窄后的生成产物形态（未声明列不入 Properties/AllTargetSlots）。
    /// 生成产物形态与提取期候选面的一致性由 EquivalenceTests.NoAutoMatch.cs 的
    /// A25_CandidateFace_AttrEqualsFluent_ExcludesUndeclared 锁定
    /// （本程序集未启用源生成器——测试本地非公开类型与生成器冲突，F6 已登记不补真实产物用例的理由）。</summary>
    private static RuntimeMapperMetadata NarrowedMeta(Type src, Type tgt, RuntimeMappingChannel channel)
        => new()
        {
            SourceType = src, TargetType = tgt,
            SourceTypeFqn = src.FullName!, TargetTypeFqn = tgt.FullName!,
            Channel = channel, IsFluentForward = channel == RuntimeMappingChannel.Fluent,
            NoAutoInclude = true,
            Properties = new[] { Pm("Name", "Name") },
            AllTargetSlots = new[] { Slot("Name") },
        };

    // ================================================================
    // P1——Fluent 通道 + 快照注册：现状不降级，投影仅读声明列
    // ================================================================

    [Fact]
    public void P1_FluentChannel_Registered_NotDegrades_ProjectionReadsOnlyDeclared()
    {
        ClearRegistryState();
        try
        {
            RuntimeSnapshotStore.Register(NarrowedMeta(typeof(NamPFEntity), typeof(NamPFDto), RuntimeMappingChannel.Fluent));
            EfCoreDegradationDetector.ClearCache();

            // ① 现状：不降级（白名单语义由提取期收窄承载——F4 通道限定判据）
            var needs = EfCoreDegradationDetector.NeedsDegradation(typeof(NamPFEntity), typeof(NamPFDto), out var reason);
            Assert.False(needs, $"Fluent 通道白名单对不应降级（提取期收窄承载）——reason: {reason}");

            // ② 投影 SQL 仅读声明列（Name）——未声明的 Id/Extra 不进 SELECT
            var q = _db.PFEntities.AsNoTracking()
                .Select(EfCoreProjectionBuilder.Build<NamPFEntity, NamPFDto>());
            var sql = q.ToQueryString();
            Assert.Contains("Name", sql);
            Assert.False(sql.Contains("Extra"), $"未声明列不得进 SELECT——SQL: {sql}");
            Assert.False(sql.Contains("\"Id\""), $"未声明列不得进 SELECT——SQL: {sql}");

            // ③ 值：声明列 Name 映射；未声明列 Id/Extra 留默认（未声明列不得被读出）
            var d = Assert.Single(q.ToList());
            Assert.Equal("N1", d.Name);
            Assert.Equal(0, d.Id);
            Assert.Null(d.Extra);
        }
        finally { ClearRegistryState(); }
    }

    // ================================================================
    // P2——特性通道 + 快照注册：B' 统一不降级（:152 明细腿已删），AsDto 走投影值正确
    // ================================================================

    [Fact]
    public void P2_MapFromChannel_Registered_NotDegrades_AfterUnification()
    {
        ClearRegistryState();
        try
        {
            RuntimeSnapshotStore.Register(NarrowedMeta(typeof(NamPAEntity), typeof(NamPADto), RuntimeMappingChannel.MapFrom));
            EfCoreDegradationDetector.ClearCache();

            // ① B' 统一（REQ-20261211-05）：快照注册白名单对不再因 :152 明细腿降级（与 Fluent P1 同口径）
            var needs = EfCoreDegradationDetector.NeedsDegradation(typeof(NamPAEntity), typeof(NamPADto), out var reason);
            Assert.False(needs, $"B' 统一：特性通道快照注册白名单对应不降级（明细腿已删）——reason: {reason}");

            // ② AsDto 真实入口走投影路径：白名单语义由提取期收窄承载——仅显式声明 Name 映射
            var d = Assert.Single(_db.PAEntities.AsDto().ToList<NamPADto>());
            Assert.Equal("N1", d.Name);
            Assert.Equal(0, d.Id);
            Assert.Null(d.Extra);
        }
        finally { ClearRegistryState(); }
    }

    // ================================================================
    // P3——特性通道 + 快照注册：投影 SQL 仅读声明列（B' 实走路径，SQL 级列裁剪证据）
    // ================================================================

    [Fact]
    public void P3_MapFromChannel_Registered_ProjectionReadsOnlyDeclared()
    {
        ClearRegistryState();
        try
        {
            RuntimeSnapshotStore.Register(NarrowedMeta(typeof(NamPAEntity), typeof(NamPADto), RuntimeMappingChannel.MapFrom));
            EfCoreDegradationDetector.ClearCache();

            // B' 后 AsDto 走投影——直建投影表达式（与 AsDtoExecutor project 腿同一构建入口），
            // 验证投影快照腿对白名单对仅读声明列（提取期收窄承载白名单）。
            var q = _db.PAEntities.AsNoTracking()
                .Select(EfCoreProjectionBuilder.Build<NamPAEntity, NamPADto>());
            var sql = q.ToQueryString();
            Assert.Contains("Name", sql);
            Assert.False(sql.Contains("Extra"), $"未声明列不得进 SELECT（白名单泄漏防线）——SQL: {sql}");
            Assert.False(sql.Contains("\"Id\""), $"未声明列不得进 SELECT（白名单泄漏防线）——SQL: {sql}");

            // 值：声明列 Name 映射；未声明列留默认
            var d = Assert.Single(q.ToList());
            Assert.Equal("N1", d.Name);
            Assert.Equal(0, d.Id);
            Assert.Null(d.Extra);
        }
        finally { ClearRegistryState(); }
    }

    // ================================================================
    // P4——特性通道 + 无快照（纯反射形态）：全 B——协议位腿已移除（不降级）；
    // 兜底腿门承载白名单（直建投影 SQL 仅读声明列，未声明列不读出回填——洞已闭合）。
    // ================================================================

    [Fact]
    public void P4_MapFromChannel_NoSnapshot_FallbackLegGate_ClosesLeak()
    {
        ClearRegistryState(); // 清掉生成注册（ModuleInitializer 产物）→ 三态③ miss 纯反射形态
        try
        {
            // ① 全 B（REQ-20261211-09）：协议位腿已移除——反射形态白名单对不再强制降级
            //（修复前：协议位腿强制降级，reason 含 "MapNoAutoMatchAttribute（需要降级）"）
            var needs = EfCoreDegradationDetector.NeedsDegradation(typeof(NamPBEntity), typeof(NamPBDto), out var reason);
            Assert.False(needs, $"全 B：反射形态白名单对应不降级（兜底腿门承载白名单）——reason: {reason}");

            // ② 兜底腿门：直建投影（三态③ miss → 兜底腿：IsNoAutoMatch 命中 →
            //    未声明同名列不进 SELECT，占位绑定——与快照腿 slot 差集重建同形态）
            var q = _db.PBEntities.AsNoTracking()
                .Select(EfCoreProjectionBuilder.Build<NamPBEntity, NamPBDto>());
            var sql = q.ToQueryString();
            Assert.Contains("Name", sql);
            Assert.False(sql.Contains("Extra"), $"兜底腿门防线：未声明列 Extra 不得进 SELECT——SQL: {sql}");
            Assert.False(sql.Contains("\"Id\""), $"兜底腿门防线：未声明列 Id 不得进 SELECT——SQL: {sql}");

            // ③ 值：声明列 Name 映射；未声明列留默认（洞闭合——修复前 Extra/Id 被读出回填，
            //    泄漏形态实证见 REQ-20261211-09 登记簿 P4 修复前证据）
            var d = Assert.Single(q.ToList());
            Assert.Equal("N1", d.Name);
            Assert.Equal(0, d.Id);
            Assert.Null(d.Extra);
        }
        finally { ClearRegistryState(); }
    }

    // ================================================================
    // P5——特性通道 + 无快照：AsDto 端到端（全 B 效果判据）——
    // 走投影（不降级）、声明列映射、未声明列不被读出回填。
    // ================================================================

    [Fact]
    public void P5_MapFromChannel_NoSnapshot_AsDtoProjection_EffectCriterion()
    {
        ClearRegistryState();
        try
        {
            // 效果判据（REQ-20261211-09）：反射形态（无快照注册）[MapFrom]+[MapNoAutoMatch] 对
            // 走 AsDto 投影——AsDto 终端内部判定不降级（协议位腿已移除）→ 投影路径
            //（与 AsDtoExecutor project 腿同一构建入口；SQL 级列裁剪证据由 P4② 承载）。
            var list = _db.PBEntities.AsDto().ToList<NamPBDto>();
            var d = Assert.Single(list);
            Assert.Equal("N1", d.Name);   // 声明列（[MapProperty]）照常映射
            Assert.Equal(0, d.Id);        // 未声明列不被读出（留默认——白名单语义保持）
            Assert.Null(d.Extra);         // 未声明列不被读出（留默认——白名单语义保持）
        }
        finally { ClearRegistryState(); }
    }

    // ================================================================
    // P6——嵌套白名单反射形态：嵌套兜底腿门（全 B 同形态，随批）——
    // 嵌套对三态③ miss → 兜底腿；IsNoAutoMatch 反射腿命中 → 未声明同名列（Zip）
    // 不进嵌套 SELECT、不被读出回填（洞闭合——修复前 Zip 被自动匹配回填 "Z1"）。
    // ================================================================

    [Fact]
    public void P6_NestedWhitelist_NoSnapshot_NestedFallbackLegGate_NoLeak()
    {
        ClearRegistryState(); // 清掉生成注册（ModuleInitializer 产物）→ 嵌套对三态③ miss 纯反射形态
        try
        {
            // 直建投影：顶层 Address 属性 → ConvertProjectionType 嵌套判定
            //（TryGetMappingMeta 反射回退 [MapFrom] 命中）→ BuildNestedProjection → 嵌套兜底腿门。
            var q = _db.NamNestRoots.AsNoTracking()
                .Select(EfCoreProjectionBuilder.Build<NamNestRootEntity, NamNestRootDto>());
            var sql = q.ToQueryString();
            Assert.Contains("City", sql);
            Assert.False(sql.Contains("Zip"), $"嵌套兜底腿门防线：未声明列 Zip 不得进 SELECT——SQL: {sql}");

            // 值：声明列 City 映射；未声明列 Zip 留默认（洞开时 Zip 被自动匹配回填 "Z1"）
            var d = Assert.Single(q.ToList());
            Assert.Equal("R1", d.Name);
            Assert.NotNull(d.Address);
            Assert.Equal("C1", d.Address.City);
            Assert.Null(d.Address.Zip);
        }
        finally { ClearRegistryState(); }
    }

    // ================================================================
    // P7——FreeSql 通道 + 快照注册（F3 收口）：FreeSql 共享
    // ProjectionExpressionFactory（同 slot 差集重建入口）——投影 SQL 仅读
    // 声明列、未声明列不读出回填。FreeSql 根层隐式补列规则（目标 DTO 有该
    // 属性 + 与源列同名 + 表达式未赋值 → 自动加进 SELECT）由 slot 差集重建的
    // 占位常量绑定顶替——列名从 SQL 消失（对照 EfCoreSqlShapeTests 口径）。
    // ================================================================

    [Fact]
    public void P7_FreeSqlChannel_Registered_ProjectionReadsOnlyDeclared()
    {
        ClearRegistryState();
        try
        {
            RuntimeSnapshotStore.Register(NarrowedMeta(typeof(NamPAEntity), typeof(NamPADto), RuntimeMappingChannel.MapFrom));
            FreeSqlDegradationDetector.ClearCache();

            // ① 不降级（快照注册白名单对——「明细可达 → 投影」判据双端同一）。
            var needs = FreeSqlDegradationDetector.NeedsDegradation(typeof(NamPAEntity), typeof(NamPADto), out var reason);
            Assert.False(needs, $"FreeSql：快照注册白名单对应不降级——reason: {reason}");

            // ② AsDto 端到端：值——声明列 Name 映射；未声明列不被读出回填（留默认）。
            lock (_freeSqlSqls) _freeSqlSqls.Clear();
            var list = _fsql.Select<NamPAEntity>().AsDto().ToList<NamPADto>();
            var d = Assert.Single(list);
            Assert.Equal("N1", d.Name);
            Assert.Equal(0, d.Id);
            Assert.Null(d.Extra);

            // ③ SQL 级证据：实执行语句仅读声明列（未声明列被占位常量顶替——列名不进 SELECT）。
            var sqls = FreeSqlSqls();
            Assert.NotEmpty(sqls);
            foreach (var sql in sqls)
            {
                Assert.Contains("Name", sql);
                Assert.False(sql.Contains("Extra"), $"FreeSql 白名单对投影不得读出未声明列——SQL: {sql}");
            }
        }
        finally { ClearRegistryState(); }
    }
}
