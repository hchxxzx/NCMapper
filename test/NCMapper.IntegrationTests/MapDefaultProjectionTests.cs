// C1 Default 终端——ORM 投影面（L4 桶）集成测试（TB-20261212-01 §3 C1）。
// 覆盖 A-27 的 L4 锚点：Default 是「正路线 CASE WHEN」而非 AsDto 降级——
//   RequiresDowngrade 恒 false，故 Default 必须能被 SQL 翻译；
//   若投影下 Default 静默失效，本文件的取值断言会红（这是本卡要消除的失败形态）。
using Microsoft.EntityFrameworkCore;
using NCMapper;
using NCMapper.Attributes;
using NCMapper.EFCore;
using NCMapper.Runtime;
using Xunit;

namespace NCMapper.IntegrationTests;

[Collection("PipelineGlobalState")]
public class MapDefaultProjectionTests : IDisposable
{
    // ================================================================
    // 夹具
    // ================================================================

    public class MdpEntity
    {
        public int Id { get; set; }
        public string? Nick { get; set; }
    }

    // 命名避开 Dto 后缀（NCMAP019 命名启发式噪音规避先例同款）
    public class MdpView
    {
        public int Id { get; set; }
        public string Nick { get; set; } = "";
    }

    private static void ClearRegistryState()
    {
        RuntimeSnapshotStore.Clear();
        EfCoreDegradationDetector.ClearCache();
        NCMapper.FreeSql.FreeSqlDegradationDetector.ClearCache();
    }

    public MapDefaultProjectionTests()
    {
        var connStr = $"DataSource=file:mdpx{Guid.NewGuid():N}?mode=memory&cache=shared";
        _db = new MdpDbContext(connStr);
        _db.Database.EnsureCreated();
    }

    public void Dispose()
    {
        _db.Dispose();
        try { ClearRegistryState(); } catch { }
    }

    private sealed class MdpDbContext : DbContext
    {
        private readonly string _connStr;
        public MdpDbContext(string connStr) : base() => _connStr = connStr;
        public DbSet<MdpEntity> MdpEntities => Set<MdpEntity>();
        protected override void OnConfiguring(DbContextOptionsBuilder options)
            => options.UseSqlite(_connStr);
    }

    private readonly MdpDbContext _db;

    // ================================================================
    // 用例 1（正常路径）：Default 不强制降级 + 投影下 CASE WHEN 真生效
    // ================================================================
    [Fact]
    [Trait("Capability", "A-27")] // Default 终端 ORM 投影承载（正路线 CASE WHEN，非降级）
    public void Default_DoesNotForceDegradation_And_CaseWhenAppliesInProjection()
    {
        try
        {
            ClearRegistryState();
            RuntimeSnapshotStore.Register(new RuntimeMapperMetadata
            {
                SourceType = typeof(MdpEntity),
                TargetType = typeof(MdpView),
                SourceTypeFqn = typeof(MdpEntity).FullName!,
                TargetTypeFqn = typeof(MdpView).FullName!,
                Channel = RuntimeMappingChannel.Fluent,
                IsFluentForward = true,
                Properties = new[]
                {
                    new RuntimePropertyMapping
                    {
                        Target = new RuntimeTargetPropertySlot { Name = "Id", TypeName = "Int32" },
                        SourceName = "Id",
                    },
                    new RuntimePropertyMapping
                    {
                        Target = new RuntimeTargetPropertySlot { Name = "Nick", TypeName = "String" },
                        SourceName = "Nick",
                        HasDefault = true,
                        DefaultValue = "anon",
                    },
                },
                AllTargetSlots = new[]
                {
                    new RuntimeTargetPropertySlot { Name = "Id", TypeName = "Int32" },
                    new RuntimeTargetPropertySlot { Name = "Nick", TypeName = "String" },
                },
            });

            // 判定面：Default 是正路线（CASE WHEN），不得强制降级
            var needs = EfCoreDegradationDetector.NeedsDegradation(typeof(MdpEntity), typeof(MdpView), out var reason);
            Assert.False(needs, $"Default 应走投影路径（正路线 CASE WHEN），不应强制降级。实际原因: {reason}");

            _db.MdpEntities.AddRange(
                new MdpEntity { Id = 1, Nick = null },
                new MdpEntity { Id = 2, Nick = "bob" });
            _db.SaveChanges();

            var rows = _db.MdpEntities.OrderBy(e => e.Id).AsDto().ToList<MdpView>();

            Assert.Equal(2, rows.Count);
            Assert.Equal("anon", rows[0].Nick); // 源 null → SQL CASE WHEN 回退常量
            Assert.Equal("bob", rows[1].Nick);  // 源有值 → 源值
        }
        finally
        {
            ClearRegistryState();
        }
    }

    // ================================================================
    // 用例 2（异常·反向断言）：无 Default 声明时必须原样透传 null
    // ——这条防「Default 逻辑写宽了，把未声明的属性也兜底」
    // ================================================================
    [Fact]
    [Trait("Capability", "A-27")] // Default 终端的边界守卫（未声明不得兜底）
    public void NoDefaultDeclaration_LeavesNullUntouched()
    {
        try
        {
            ClearRegistryState();
            RuntimeSnapshotStore.Register(new RuntimeMapperMetadata
            {
                SourceType = typeof(MdpEntity),
                TargetType = typeof(MdpView),
                SourceTypeFqn = typeof(MdpEntity).FullName!,
                TargetTypeFqn = typeof(MdpView).FullName!,
                Channel = RuntimeMappingChannel.Fluent,
                IsFluentForward = true,
                Properties = new[]
                {
                    new RuntimePropertyMapping
                    {
                        Target = new RuntimeTargetPropertySlot { Name = "Id", TypeName = "Int32" },
                        SourceName = "Id",
                    },
                    new RuntimePropertyMapping
                    {
                        Target = new RuntimeTargetPropertySlot { Name = "Nick", TypeName = "String" },
                        SourceName = "Nick",
                        // HasDefault 未声明（默认 false）
                    },
                },
                AllTargetSlots = new[]
                {
                    new RuntimeTargetPropertySlot { Name = "Id", TypeName = "Int32" },
                    new RuntimeTargetPropertySlot { Name = "Nick", TypeName = "String" },
                },
            });

            _db.MdpEntities.Add(new MdpEntity { Id = 1, Nick = null });
            _db.SaveChanges();

            var rows = _db.MdpEntities.OrderBy(e => e.Id).AsDto().ToList<MdpView>();

            Assert.Single(rows);
            Assert.Null(rows[0].Nick); // 未声明 Default → 恒透传 null（不得兜底成 "anon"）
        }
        finally
        {
            ClearRegistryState();
        }
    }
}
