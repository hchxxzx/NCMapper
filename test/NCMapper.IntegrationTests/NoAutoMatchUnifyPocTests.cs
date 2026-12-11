// 锁定测试（REQ-20261211-05，B' 方向已落地）——NoAutoInclude（对级白名单）降级判定双通道统一。
//
// 背景：原特性侧（Channel==MapFrom）白名单对强制降级（DegradationDetectorBase.cs:152 明细腿
// + [MapNoAutoMatch].RequiresDowngrade 协议位腿），Fluent 侧不降级（白名单语义由提取期收窄承载）。
// 用户裁决（2026-12-11）：须统一。POC 四用例实证方向后落地 B'——删 :152 明细腿、留协议位腿。
// 本文件为落地后锁定测试。
//
// 四用例（EF Core + SQLite 内存库，ToQueryString 抓 SQL + 值断言）：
//   P1 Fluent 通道 + 快照注册 → 不降级；投影 SQL 仅读声明列（白名单由提取期收窄承载）。
//   P2 特性通道 + 快照注册 → B' 统一：不降级（明细腿已删）；AsDto 走投影、值正确。
//   P3 特性通道 + 快照注册 → 投影 SQL 仅读声明列（直建投影，SQL 级列裁剪证据）。
//   P4 特性通道 + 无快照（纯反射形态，三态③ miss）→ 协议位腿强制降级（反射形态唯一防线）；
//      旁路降级门建投影 → 兜底腿无白名单门，未声明同名列（Id/Extra）进 SELECT 并回填
//      ⇒ 实证协议位腿不可删（全 B 见 REQ-20261211-09：兜底腿门 + 协议位腿移除同批）。
//
// 统一规则（B'）：「明细可达 → 投影（白名单由提取期收窄承载）；明细不可达 → 降级」
// ——判定不再区分通道；反射形态的降级来自特性承载自声明（IProjectionPolicy），与 Fluent 侧
// off 态身份键降级（三态②）行为对齐（均为不可达即降级）。
//
// 隔离范式：对齐 FluentProjectionMatrixP2Tests——[Collection("PipelineGlobalState")] +
// ClearRegistryState 四清（快照 + Mapper.ClearCache〔含投影缓存链〕+ 两检测器）；
// 每用例自足注册/自足清理，不依赖执行顺序。夹具用独立类型对防投影缓存 s_cache 串扰（经验 #145）。
using Microsoft.EntityFrameworkCore;
using NCMapper;
using NCMapper.Attributes;
using NCMapper.EFCore;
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

    private readonly NamDbContext _db;

    public NoAutoMatchUnifyPocTests()
    {
        Mapper.ClearCache();
        var connStr = $"DataSource=file:namunify{Guid.NewGuid():N}?mode=memory&cache=shared";
        _db = new NamDbContext(connStr);
        _db.Database.EnsureCreated();
        _db.PFEntities.Add(new NamPFEntity { Id = 1, Name = "N1", Extra = "E1" });
        _db.PAEntities.Add(new NamPAEntity { Id = 1, Name = "N1", Extra = "E1" });
        _db.PBEntities.Add(new NamPBEntity { Id = 1, Name = "N1", Extra = "E1" });
        _db.SaveChanges();
    }

    public void Dispose()
    {
        _db.Dispose();
        try { ClearRegistryState(); } catch { }
    }

    private sealed class NamDbContext : DbContext
    {
        private readonly string _connStr;
        public NamDbContext(string connStr) : base() => _connStr = connStr;
        public DbSet<NamPFEntity> PFEntities => Set<NamPFEntity>();
        public DbSet<NamPAEntity> PAEntities => Set<NamPAEntity>();
        public DbSet<NamPBEntity> PBEntities => Set<NamPBEntity>();
        protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
            => optionsBuilder.UseSqlite(_connStr);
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
    /// 模拟提取期白名单收窄后的生成产物形态（未声明列不入 Properties/AllTargetSlots）。</summary>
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
    // P4——特性通道 + 无快照（纯反射形态）：协议位腿现状降级；
    // 反事实：若连协议位腿移除，兜底腿无白名单门 → 未声明列泄漏（洞）。
    // ================================================================

    [Fact]
    public void P4_MapFromChannel_NoSnapshot_ProtocolLegSoleDefense_FallbackLegLeaks()
    {
        ClearRegistryState(); // 清掉生成注册（ModuleInitializer 产物）→ 三态③ miss 纯反射形态
        try
        {
            // ① 现状：协议位腿强制降级（类级扫描臂——[MapNoAutoMatch].RequiresDowngrade）
            var needs = EfCoreDegradationDetector.NeedsDegradation(typeof(NamPBEntity), typeof(NamPBDto), out var reason);
            Assert.True(needs, "纯反射形态白名单对现状强制降级（协议位腿——兜底腿有洞时的唯一防线）");
            Assert.Contains("MapNoAutoMatchAttribute（需要降级）", reason, StringComparison.Ordinal);

            // ② 反事实：若连协议位腿移除，AsDto 将走投影路径——直建投影（三态③ miss → 兜底腿：
            //    特性扫描 + 自动匹配，无 NoAutoMatch 门）。验证洞：未声明同名列进 SELECT 并回填。
            var q = _db.PBEntities.AsNoTracking()
                .Select(EfCoreProjectionBuilder.Build<NamPBEntity, NamPBDto>());
            var sql = q.ToQueryString();
            Assert.True(sql.Contains("Extra"), $"洞证据：未声明列 Extra 被兜底腿自动匹配进 SELECT——SQL: {sql}");
            Assert.True(sql.Contains("\"Id\""), $"洞证据：未声明列 Id 被兜底腿自动匹配进 SELECT——SQL: {sql}");

            // ③ 洞的端到端形态：未声明列被读出回填（白名单语义丢失）
            var d = Assert.Single(q.ToList());
            Assert.Equal("N1", d.Name);      // 声明列照常
            Assert.Equal("E1", d.Extra);     // ← 泄漏：白名单下本应留 null
            Assert.Equal(1, d.Id);           // ← 泄漏：白名单下本应留 0
        }
        finally { ClearRegistryState(); }
    }
}