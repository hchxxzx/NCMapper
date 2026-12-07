// TB-20261207-01 / t4（W-2）—— 八点转精确对：嵌套腿（①②）与 Compose（③④⑤）SQL 判别
//
// 缺陷形态（REQ-20261206-06）：8 处 fail-closed 豁免判定点仍在用旧并集重载
// HasOverrideIgnore(prop)（= HasOverrideIgnore(prop, null)，按目标类型+属性名查任一源条目）。
// 多源共用一 DTO、仅一源声明 overrideIgnore 时，并集口径让「A 源声明豁免」放行「B 源同名敏感列」
// ——未豁免源的敏感列照常进 SELECT 并回填（fail-open）。
//
// 实测校准（t3 已验证）：FreeSql 隐式补列判据 =「DTO 属性名 ＝ 源实体属性名」∧「走 NCMapper AsDto
// 投影 ∧ 该属性被 NCMapper 跳过」。本文件夹具刻意用**属性名异名形态**（DTO 属性 Password，
// 实体敏感属性 Secret）控制补列变量：未豁免源 B 侧若正确「忽略」Password，
// 该属性被 NCMapper 跳过后因「DTO 属性名与实体属性不同名」**不触发补列**，
// SQL 里既无 "Secret" 也无 "Password"——SQL 断言只受精确对判别影响，与补列正交。
// （多源形态下「A/B 各自属性名同名」的补列触发面由 t5 探针卡实测取证。）
//
// 断言纪律（D5）：真实公共入口 fsql.Select<T>().AsDto().ToList<TDto>() ＋ AOP（CommandAfter）抓 SQL；
// NeedsDegradation(...) == false 先验锚；SQL 断言只验「不含列名」（"Secret"）；
// 豁免源侧断言 SQL 含该列且结果有值；未豁免源侧断言 SQL 不含该列且结果为占位。
//
// 隔离范式：本程序集 AssemblyInfo 已全局 [assembly: Parallelization(Mode = ParallelMode.None)]，
// 故不加 [Collection]（与 FreeSqlColumnTrimTests / FreeSqlProjectionIgnoreTrimTests 同口径）。
using System;
using System.Collections.Generic;
using System.IO;
using FreeSql;
using NCMapper;
using NCMapper.FreeSql;
using NCMapper.Runtime;
using Xunit;

namespace NCMapper.IntegrationTests;

/// <summary>
/// 多源精确对 SQL 判别 —— 嵌套腿（①②）与 Compose（③④⑤）的 fail-closed 豁免判定。
/// <para>形态与 <see cref="FreeSqlColumnTrimTests.MultiSource_OnlyOneExempt_ProjectionSqlExactPair"/>
/// 同构（两源共用一 DTO、仅一源声明 Fluent overrideIgnore），现场从顶层快照腿移到嵌套腿与 Compose。
/// 敏感属性名 Secret 与 DTO 属性名 Password 异名（控制 FreeSql 隐式补列变量，见文件头）。</para>
/// </summary>
public class MultiSourceExactPairTests : IDisposable
{
    /// <summary>敏感属性名（全局忽略清单命中项；实体侧属性名）</summary>
    private const string SecretName = "Secret";

    /// <summary>DTO 侧属性名（与实体侧**异名**——控制隐式补列变量）</summary>
    private const string DtoName = "Password";

    private readonly List<string> _sqls = new();

    private readonly string _dbPath;

    private readonly IFreeSql _fsql;

    /// <summary>
    /// 构造 —— 建临时 SQLite 库、灌数据、挂 SQL 捕获钩子，并登记全局忽略清单（命中 Secret）。
    /// </summary>
    public MultiSourceExactPairTests()
    {
        Mapper.ClearCache();
        GlobalMapConfig.ResetForTests();
        RuntimeSnapshotStore.Clear();

        Mapper.RegisterGeneratedConfig(
            new GeneratedMapConfig { IgnoreNames = [SecretName] },
            "MultiSourceExactPair");

        _dbPath = Path.Combine(Path.GetTempPath(), $"ncmapper_msep_{Guid.NewGuid():N}.db");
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

    // ══════════════════════════ 嵌套腿夹具（①②） ══════════════════════════

    /// <summary>嵌套实体（A 源）—— <c>Secret</c> 敏感属性在全局忽略清单里。</summary>
    public class MseOwnerA
    {
        /// <summary>主键</summary>
        public int Id { get; set; }

        /// <summary>敏感口令（清单命中）</summary>
        public string? Secret { get; set; }
    }

    /// <summary>嵌套实体（B 源）—— 与 A 同形状，Fluent 声明不带豁免。</summary>
    public class MseOwnerB
    {
        /// <summary>主键</summary>
        public int Id { get; set; }

        /// <summary>敏感口令（清单命中）</summary>
        public string? Secret { get; set; }
    }

    /// <summary>
    /// 嵌套 DTO（Fluent 注册，**无 [MapFrom]**）—— 豁免位只物化在快照 Target.HasOverrideIgnore。
    /// <para>被 <see cref="MseOwnerA"/>（豁免）与 <see cref="MseOwnerB"/>（未豁免）双源声明。</para>
    /// </summary>
    public class MseOwnerDto
    {
        /// <summary>主键</summary>
        public int Id { get; set; }

        /// <summary>敏感口令（清单命中；读不读由源侧豁免位定）</summary>
        public string? Password { get; set; }
    }

    /// <summary>主实体（A 源）—— 导航属性指向嵌套实体 A。</summary>
    public class MseStaffA
    {
        /// <summary>主键</summary>
        public int Id { get; set; }

        /// <summary>姓名（正常列，正向对照）</summary>
        public string? Name { get; set; }

        /// <summary>外键</summary>
        public int? OwnerId { get; set; }

        /// <summary>嵌套导航（[Navigate] 声明——FreeSql 建第二条 JOIN 用）</summary>
        [FreeSql.DataAnnotations.Navigate(nameof(OwnerId))]
        public MseOwnerA? Owner { get; set; }
    }

    /// <summary>主实体（B 源）—— 导航属性指向嵌套实体 B。</各自的导航链不同实体类型。</summary>
    public class MseStaffB
    {
        /// <summary>主键</summary>
        public int Id { get; set; }

        /// <summary>姓名（正常列，正向对照）</summary>
        public string? Name { get; write placeholder; }
    }
}
