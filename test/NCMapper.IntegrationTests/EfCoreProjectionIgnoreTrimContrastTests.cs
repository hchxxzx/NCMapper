// TB-20261207-01 / t3（W-1）机制候选 A 的 EFCore 对照用例。
//
// 为什么需要这个文件：候选 A 把「叶节点忽略命中」从「返回 null」升级为「返回 null + 出参标记」，
// 调用方据标记改绑占位常量。机制本身若写错（例如把标记判成「一律绑占位」），EFCore 通道的
// SQL 形态会跟着变——而 EFCore 是严格按表达式裁剪列的，多绑一条常量就会在 SELECT 里多出
// "NULL AS \"X\"" 这类占位列。方案 §3「不做什么」明文要求 EFCore 通道零变化（D7），
// 故这里用一条对照用例把 EFCore 侧的形态钉住：同一「叶节点忽略命中」语义下，
// EFCore 的 SQL 里既不出现被忽略的列，也不出现占位列。
//
// 与 FreeSqlProjectionIgnoreTrimTests 互为对照：那边证明 FreeSql 侧列被占位常量顶掉，
// 这边证明 EFCore 侧没被同一机制牵连。两库形态有意不同，由投影策略的
// BindIgnoredAsDefaultConstant 开关承载（EFCore=false，FreeSql=true）。
//
// 隔离范式：本程序集 AssemblyInfo 全局 [assembly: Parallelization(Mode = ParallelMode.None)]，
// 故不加 [Collection]。
using System;
using System.Collections.Generic;
using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using NCMapper;
using NCMapper.Attributes;
using NCMapper.EFCore;
using NCMapper.IntegrationTests.Models;
using Xunit;

namespace NCMapper.IntegrationTests;

/// <summary>
/// EFCore 投影的「叶节点忽略命中」形态对照 —— 列不出现在 SELECT，也不以占位列顶替。
/// <para>判据是实际下发到数据库的命令文本（语句拦截器捕获），不是映射结果：
/// 结果为空既可能「没读」，也可能是「读了但没回填」，两者安全等级不同。</para>
/// </summary>
public class EfCoreProjectionIgnoreTrimContrastTests : IDisposable
{
    /// <summary>敏感叶节点名（全局忽略清单命中项，对应 AuthorEntity.Name）</summary>
    private const string LeafName = nameof(AuthorEntity.Name);

    /// <summary>语句捕获拦截器 —— 记录真正下发到数据库的命令文本。</summary>
    private sealed class CaptureInterceptor : DbCommandInterceptor
    {
        /// <summary>已捕获的命令文本</summary>
        private readonly List<string> _sqls = new();

        /// <summary>取当前捕获快照</summary>
        /// <returns>命令文本副本</returns>
        public List<string> Snapshot()
        {
            lock (_sqls) return new List<string>(_sqls);
        }

        /// <summary>清空捕获缓冲 —— 每段查询前调用，避免建库/写入语句串味</summary>
        public void Clear()
        {
            lock (_sqls) _sqls.Clear();
        }

        /// <summary>执行前记录命令文本</summary>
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

        /// <summary>异步执行前记录命令文本（与同步版同口径）</summary>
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

    /// <summary>带拦截器的上下文 —— 只注册本用例用到的两张表。</summary>
    private sealed class IgnoreTrimDbContext : DbContext
    {
        /// <summary>连接串</summary>
        private readonly string _connectionString;

        /// <summary>语句捕获拦截器</summary>
        private readonly CaptureInterceptor _interceptor;

        /// <summary>构造上下文</summary>
        /// <param name="connectionString">SQLite 连接串</param>
        /// <param name="interceptor">语句捕获拦截器</param>
        public IgnoreTrimDbContext(string connectionString, CaptureInterceptor interceptor)
        {
            _connectionString = connectionString;
            _interceptor = interceptor;
        }

        /// <summary>博客表</summary>
        public DbSet<BlogEntity> Blogs => Set<BlogEntity>();

        /// <summary>作者表</summary>
        public DbSet<AuthorEntity> Authors => Set<AuthorEntity>();

        /// <summary>配置连接与拦截器</summary>
        /// <param name="optionsBuilder">选项构建器</param>
        protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
            => optionsBuilder.UseSqlite(_connectionString).AddInterceptors(_interceptor);

        /// <summary>配置表名与导航关系（对齐 TestDbContext）</summary>
        /// <param name="modelBuilder">模型构建器</param>
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<BlogEntity>().ToTable("Blogs");
            modelBuilder.Entity<AuthorEntity>().ToTable("Authors");
            modelBuilder.Entity<BlogEntity>()
                .HasOne(b => b.Author)
                .WithMany()
                .HasForeignKey(b => b.AuthorId);
        }
    }

    /// <summary>点路径形态 DTO —— 取值来自 Author.Name（叶节点被忽略清单命中）</summary>
    [MapFrom(typeof(BlogEntity))]
    public class ContrastDotPathDto
    {
        /// <summary>主键</summary>
        public int Id { get; set; }

        /// <summary>取值来自 Author.Name（叶节点被忽略）</summary>
        [MapProperty(typeof(BlogEntity), "Author.Name")]
        public string? AuthorName { get; set; }
    }

    /// <summary>扁平化形态 DTO —— AuthorName 按命名约定拆成 Author.Name（叶节点被忽略）</summary>
    [MapFrom(typeof(BlogEntity))]
    public class ContrastFlattenedDto
    {
        /// <summary>主键</summary>
        public int Id { get; set; }

        /// <summary>取值来自命名约定扁平化 Author.Name（叶节点被忽略）</summary>
        public string? AuthorName { get; set; }
    }

    private readonly CaptureInterceptor _interceptor = new();

    private readonly string _connectionString;

    /// <summary>构造 —— 建内存共享库并灌数据，同时登记全局忽略清单。</summary>
    public EfCoreProjectionIgnoreTrimContrastTests()
    {
        Mapper.ClearCache();
        GlobalMapConfig.ResetForTests();

        Mapper.RegisterGeneratedConfig(new GeneratedMapConfig { IgnoreNames = [LeafName] }, "EfIgnoreTrimContrast");

        _connectionString = $"DataSource=file:eFigtrim{Guid.NewGuid():N}?mode=memory&cache=shared";
        using var db = new IgnoreTrimDbContext(_connectionString, _interceptor);
        db.Database.EnsureCreated();
        db.Authors.Add(new AuthorEntity { Id = 1, Name = "Alice Writer", Email = "alice@blog.com" });
        db.Blogs.Add(new BlogEntity { Id = 1, Title = "NCMapper 入门指南", AuthorId = 1 });
        db.SaveChanges();
        _interceptor.Snapshot(); // 丢弃建库/写入阶段捕获的语句（不参与断言）
    }

    /// <summary>释放 —— 清全局状态。</summary>
    public void Dispose()
    {
        Mapper.ClearCache();
        GlobalMapConfig.ResetForTests();
    }

    /// <summary>
    /// EFCore 对照：点路径叶节点忽略命中时，SQL 既不含被忽略的列，也不含占位列。
    /// <para>「不含占位列」是本用例的核心：候选 A 若把「忽略命中」错误地推成「一律绑占位」，
    /// EFCore 会多出 <c>NULL AS "X"</c> 这类列——它不泄露数据，但改变了 263e66d 锁定的形态。</para>
    /// </summary>
    [Fact]
    public void EFCore_DotPath_IgnoreHit_NoColumnNoPlaceholder()
    {
        using var db = new IgnoreTrimDbContext(_connectionString, _interceptor);
        _interceptor.Clear();

        var list = db.Blogs
            .Where(b => b.Id == 1)
            .Select(EfCoreProjectionBuilder.Build<BlogEntity, ContrastDotPathDto>())
            .ToList();

        var sqls = _interceptor.Snapshot();
        Assert.NotEmpty(sqls);
        // 叶节点被忽略 → 不映射（与 FreeSql 侧同语义）
        Assert.Single(list);
        Assert.Null(list[0].AuthorName);
        Assert.Equal(1, list[0].Id);
        foreach (var sql in sqls)
        {
            Assert.DoesNotContain($"\"{LeafName}\"", sql, StringComparison.Ordinal);
            Assert.DoesNotContain($"AS \"AuthorName\"", sql, StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// EFCore 对照：扁平化叶节点忽略命中时，SQL 同样既不含被忽略的列，也不含占位列。
    /// </summary>
    [Fact]
    public void EFCore_Flattened_IgnoreHit_NoColumnNoPlaceholder()
    {
        using var db = new IgnoreTrimDbContext(_connectionString, _interceptor);
        _interceptor.Clear();

        var list = db.Blogs
            .Where(b => b.Id == 1)
            .Select(EfCoreProjectionBuilder.Build<BlogEntity, ContrastFlattenedDto>())
            .ToList();

        var sqls = _interceptor.Snapshot();
        Assert.NotEmpty(sqls);
        Assert.Single(list);
        Assert.Null(list[0].AuthorName);
        Assert.Equal(1, list[0].Id);
        foreach (var sql in sqls)
        {
            Assert.DoesNotContain($"\"{LeafName}\"", sql, StringComparison.Ordinal);
            Assert.DoesNotContain($"AS \"AuthorName\"", sql, StringComparison.Ordinal);
        }
    }
}
