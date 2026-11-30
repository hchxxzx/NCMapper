// NCMapper FreeSql 扩展包 — AsDto 终端操作 + 自动降级
// 用法：fsql.Select<OrderEntity>().Where(...).AsDto().ToList<OrderDto>()
// 依赖：NCMapper + FreeSql
#pragma warning disable NCMapper001 // Compose 为实验性 API，扩展包内部使用

using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using System.Threading;
using FreeSql;
using NCMapper;
using NCMapper.Attributes;
using NCMapper.FreeSql.Internal;
using NCMapper.Internal;

namespace NCMapper.FreeSql;

// 自 NCMapperFreeSqlExtensions.cs 按关切拆分（纯移动，类型与成员逐字不动）。

/// <summary>
/// Compose 通道 SQL 投影分支兜底执行器（TB-20261127-01 卡 C3）
/// <para><b>为什么在 Compose 文件内而非复用 <see cref="FreeSqlSqlProjectionGuard"/></b>：本卡
/// inScope 为文件级（不含 <c>Internal/FreeSqlSqlProjectionGuard.cs</c>），故不改该类型；且该类型的
/// 同步 <c>Run</c> 有一处形态缺口——Compose 的 8 个异步终端实测证明 FreeSql 翻译期异常
/// （<c>null.Id cannot be null</c>）**不在调用时同步抛出，而是在 <c>await</c> 时抛出**
/// （探针实跑：直接 <c>Run(label, () =&gt; select.ToListAsync(...), degrade)</c> 捕不到，异常外冒），
/// 因此异步终端必须用本文的 <c>RunAsync</c>（catch 在 <c>await</c> 之外、方法内）。</para>
/// <para>catch 范围 = 整个 SQL 投影分支（含 Build + 剥除 + FreeSql 翻译执行）；catch 行为 =
/// Trace 完整原始异常（类型 + 消息，诊断不丢失）→ 走降级委托；降级再炸则异常自然上抛（不静默吞真故障）。</para>
/// </summary>
internal static class FreeSqlComposeProjectionGuard
{
    /// <summary>
    /// 同步终端：执行 SQL 投影分支，异常时 Trace（含原始异常）并转降级
    /// </summary>
    /// <param name="label">Trace 标签（含通道与终端名，如 "[FreeSql Compose] ToList"）</param>
    /// <param name="project">SQL 投影委托（BuildCompose → 剥除 → FreeSql 翻译执行）</param>
    /// <param name="degrade">降级委托（自动 Include + 查实体 + 内存 Compose 映射）</param>
    internal static TResult Run<TResult>(string label, Func<TResult> project, Func<TResult> degrade)
    {
        try
        {
            return project();
        }
        catch (Exception ex)
        {
            TraceDegrade(label, ex);
            return degrade();
        }
    }

    /// <summary>
    /// 同步终端（void 形态，ToChunkDto 用）：语义同 <see cref="Run{TResult}"/>
    /// </summary>
    /// <param name="label">Trace 标签</param>
    /// <param name="project">SQL 投影委托（逐页投影回调）</param>
    /// <param name="degrade">降级委托（逐页取元组 → 过滤 → Compose 回调）</param>
    internal static void Run(string label, Action project, Action degrade)
    {
        try
        {
            project();
        }
        catch (Exception ex)
        {
            TraceDegrade(label, ex);
            degrade();
        }
    }

    /// <summary>
    /// 异步终端（有返回值）：<b>catch 必须包住 await</b>——FreeSql 翻译期异常在 await 时抛出，
    /// 只把 Task 交给同步 try/catch 捕不到（实测形态见类型注释）。
    /// </summary>
    /// <param name="label">Trace 标签</param>
    /// <param name="project">SQL 投影委托</param>
    /// <param name="degrade">降级委托</param>
    internal static async Task<TResult> RunAsync<TResult>(
        string label, Func<Task<TResult>> project, Func<Task<TResult>> degrade)
    {
        try
        {
            return await project();
        }
        catch (Exception ex)
        {
            TraceDegrade(label, ex);
            return await degrade();
        }
    }

    /// <summary>
    /// 异步终端（void 形态，ToChunkDtoAsync 用）：语义同 <see cref="RunAsync{TResult}"/>
    /// </summary>
    /// <param name="label">Trace 标签</param>
    /// <param name="project">SQL 投影委托（逐页投影回调）</param>
    /// <param name="degrade">降级委托（逐页取元组 → 过滤 → Compose 回调）</param>
    internal static async Task RunAsync(string label, Func<Task> project, Func<Task> degrade)
    {
        try
        {
            await project();
        }
        catch (Exception ex)
        {
            TraceDegrade(label, ex);
            await degrade();
        }
    }

    /// <summary>
    /// 降级 Trace——原始异常类型与消息完整保留（供用户定位根因，不吞诊断信息）
    /// </summary>
    private static void TraceDegrade(string label, Exception ex)
        => MapTracer.Write(
            $"{label} SQL 投影失败（含嵌套投影 IIF 剥除改写），降级内存映射。" +
            $"原始异常: {ex.GetType().FullName}: {ex.Message}");
}

/// <summary>
/// NCMapper FreeSql 多表查询扩展 — 双表/三表 JOIN 后映射为 DTO
/// </summary>
public static class NCMapperFreeSqlComposeExtensions
{
    /// <summary>
    /// 双表 AsDto 入口
    /// </summary>
    /// <param name="select">FreeSql 双表查询对象</param>
    /// <returns>双表 DTO 选择器</returns>
    [RequiresDynamicCode("AsDto uses BuildProjection with MakeGenericMethod. Not supported in AOT. Projection source generator not yet available.")]
    [RequiresUnreferencedCode("AsDto scans attributes via reflection. Some types may be trimmed.")]
    public static FreeSqlComposeDtoSelector<T1, T2> AsDto<T1, T2>(this ISelect<T1, T2> select)
        where T1 : class
        where T2 : class
        => new(select);

    /// <summary>
    /// 三表 AsDto 入口
    /// </summary>
    /// <param name="select">FreeSql 三表查询对象</param>
    /// <returns>三表 DTO 选择器</returns>
    [RequiresDynamicCode("AsDto uses BuildProjection with MakeGenericMethod. Not supported in AOT. Projection source generator not yet available.")]
    [RequiresUnreferencedCode("AsDto scans attributes via reflection. Some types may be trimmed.")]
    public static FreeSqlComposeDtoSelector3<T1, T2, T3> AsDto<T1, T2, T3>(this ISelect<T1, T2, T3> select)
        where T1 : class
        where T2 : class
        where T3 : class
        => new(select);
}

/// <summary>
/// FreeSql 双表 DTO 选择器 — 支持正常投影和 Compose 降级
/// </summary>
/// <typeparam name="T1">Compose 映射的第一张源表实体类型</typeparam>
/// <typeparam name="T2">Compose 映射的第二张源表实体类型</typeparam>
public sealed class FreeSqlComposeDtoSelector<T1, T2>
    where T1 : class
    where T2 : class
{
    /// <summary>
    /// FreeSql 双表查询对象
    /// </summary>
    private readonly ISelect<T1, T2> _select;

    /// <summary>
    /// FreeSQL组合DTO选择器。
    /// </summary>
    /// <param name="select">指定选择。</param>
    internal FreeSqlComposeDtoSelector(ISelect<T1, T2> select) => _select = select;


    /// <summary>
    /// 查询并映射为 DTO 列表
    /// <para>正常路径：多参数表达式投影（含 IIF null 保护剥除 + 翻译失败兜底）；降级路径：查实体对 → Compose</para>
    /// </summary>
    /// <returns>DTO 列表</returns>
    [RequiresDynamicCode("ToList uses BuildProjection with MakeGenericMethod. Not supported in AOT. Projection source generator not yet available.")]
    [RequiresUnreferencedCode("ToList scans attributes via reflection. Some types may be trimmed.")]
    public List<TTarget> ToList<TTarget>() where TTarget : class
    {
        // 降级核心（不含自动 Include——Include 由外层编排统一前置，语义与拆分前逐字一致）
        List<TTarget> DegradeCore()
        {
            var tuples = _select.ToList((a, b) => new Tuple<T1, T2>(a, b));
            return FreeSqlComposeSupport.FilterAndMap2<T1, T2, TTarget>(tuples, "[FreeSql Compose] 降级路径剔除了 {0} 条主源为 null 的行（如 Right Join 产生，无主源无法产出 DTO）");
        }

        // 降级判定 + 自动 Include + 路径分发编排收敛 ComposeTerminal 单点；
        // 投影路径再经 guard 兜底（翻译期失败 → Trace 原始异常 → 降级）
        return FreeSqlComposeSupport.ComposeTerminal<List<TTarget>>(
            typeof(T1), new[] { typeof(T2) }, typeof(TTarget), "", "", "<T1,T2>",
            degrade: DegradeCore,
            project: () => ProjectCore());

        // 构建期（配置校验）在 guard 之外 —— 主源不匹配/无参构造缺失等**配置错误必须原样冒出**，
        // 不得被兜底吞成降级（内核 :85「异常语义逐字保留」契约，C21/C22 用例锁定）。
        // 执行期（FreeSql 翻译）在 guard 之内 —— 翻译失败 → Trace 原始异常 + 降级。
        List<TTarget> ProjectCore()
        {
            var expr = FreeSqlNullGuardStripVisitor.Strip(
                FreeSqlProjectionBuilder.BuildCompose<T1, T2, TTarget>());
            return FreeSqlComposeProjectionGuard.Run(
                "[FreeSql Compose] ToList",
                () => _select.ToList(expr),
                () =>
                {
                    FreeSqlComposeSupport.ApplyFreeSqlComposeIncludes(typeof(T1), new[] { typeof(T2) }, typeof(TTarget), "", "<T1,T2>");
                    return DegradeCore();
                });
        }
    }

    /// <summary>
    /// 异步查询并映射为 DTO 列表
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>DTO 列表</returns>
    [RequiresDynamicCode("ToListAsync uses BuildProjection with MakeGenericMethod. Not supported in AOT. Projection source generator not yet available.")]
    [RequiresUnreferencedCode("ToListAsync scans attributes via reflection. Some types may be trimmed.")]
    public async Task<List<TTarget>> ToListAsync<TTarget>(CancellationToken cancellationToken = default)
        where TTarget : class
    {
        async Task<List<TTarget>> DegradeCore()
        {
            var tuples = await _select.ToListAsync((a, b) => new Tuple<T1, T2>(a, b), cancellationToken);
            return FreeSqlComposeSupport.FilterAndMap2<T1, T2, TTarget>(tuples, "[FreeSql Compose] 降级路径剔除了 {0} 条主源为 null 的行（如 Right Join 产生，无主源无法产出 DTO）");
        }

        // 编排收敛 ComposeTerminalAsync 单点；投影路径经 guard（catch 在 await 外，见 guard 类型注释）
        return await FreeSqlComposeSupport.ComposeTerminalAsync<List<TTarget>>(
            typeof(T1), new[] { typeof(T2) }, typeof(TTarget), "", "", "<T1,T2>",
            degrade: DegradeCore,
            project: () => ProjectCoreAsync());

        // 构建期在 guard 之外（配置错误原样冒），执行期在 guard 之内（翻译失败 → 降级）
        async Task<List<TTarget>> ProjectCoreAsync()
        {
            var expr = FreeSqlNullGuardStripVisitor.Strip(
                FreeSqlProjectionBuilder.BuildCompose<T1, T2, TTarget>());
            return await FreeSqlComposeProjectionGuard.RunAsync(
                "[FreeSql Compose] ToListAsync",
                async () => await _select.ToListAsync(expr, cancellationToken),
                async () =>
                {
                    FreeSqlComposeSupport.ApplyFreeSqlComposeIncludes(typeof(T1), new[] { typeof(T2) }, typeof(TTarget), "", "<T1,T2>");
                    return await DegradeCore();
                });
        }
    }

    /// <summary>
    /// 查询第一条记录并映射为 DTO
    /// </summary>
    /// <returns>映射后的 DTO 对象，无结果时返回 null</returns>
    [RequiresDynamicCode("First uses BuildProjection with MakeGenericMethod. Not supported in AOT. Projection source generator not yet available.")]
    [RequiresUnreferencedCode("First scans attributes via reflection. Some types may be trimmed.")]
    public TTarget? First<TTarget>() where TTarget : class
    {
        TTarget? DegradeCore()
        {
            var tuple = _select.First((a, b) => new Tuple<T1, T2>(a, b));
            if (tuple is null) return null;
            // 首行主源缺失时向后查找：附加源为 null 的行必须产出 DTO（与行保全内核同判据），
            // 只有主源为 null 才跳过——直接返回 null 会与 ToList 形成同条件口径分叉。
            if (tuple.Item1 is null)
                tuple = FreeSqlComposeSupport.FirstWithPrimary(
                    (skip, take) => _select.Skip(skip).Take(take).ToList((a, b) => new Tuple<T1, T2>(a, b)),
                    t => t.Item1 != null,
                    "[FreeSql Compose] 降级路径 First 跳过了 {0} 条主源为 null 的行（如 Right Join 产生）");
            if (tuple is null) return null;
            return Mapper.Compose<TTarget>(tuple.Item1, tuple.Item2);
        }

        // 编排收敛 ComposeTerminal 单点；投影路径经 guard 兜底
        return FreeSqlComposeSupport.ComposeTerminal<TTarget?>(
            typeof(T1), new[] { typeof(T2) }, typeof(TTarget), "", "", "<T1,T2>",
            degrade: DegradeCore,
            project: () => ProjectCore());

        TTarget? ProjectCore()
        {
            var expr = FreeSqlNullGuardStripVisitor.Strip(
                FreeSqlProjectionBuilder.BuildCompose<T1, T2, TTarget>());
            return FreeSqlComposeProjectionGuard.Run(
                "[FreeSql Compose] First",
                () => _select.First(expr),
                () =>
                {
                    FreeSqlComposeSupport.ApplyFreeSqlComposeIncludes(typeof(T1), new[] { typeof(T2) }, typeof(TTarget), "", "<T1,T2>");
                    return DegradeCore();
                });
        }
    }

    /// <summary>
    /// 异步查询第一条记录并映射为 DTO
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>映射后的 DTO 对象，无结果时返回 null</returns>
    [RequiresDynamicCode("FirstAsync uses BuildProjection with MakeGenericMethod. Not supported in AOT. Projection source generator not yet available.")]
    [RequiresUnreferencedCode("FirstAsync scans attributes via reflection. Some types may be trimmed.")]
    public async Task<TTarget?> FirstAsync<TTarget>(CancellationToken cancellationToken = default)
        where TTarget : class
    {
        async Task<TTarget?> DegradeCore()
        {
            var tuple = await _select.FirstAsync((a, b) => new Tuple<T1, T2>(a, b), cancellationToken);
            if (tuple is null) return null;
            // 同同步版：只有主源为 null 才向后查找，附加源为 null 的行照常产出 DTO
            if (tuple.Item1 is null)
                tuple = await FreeSqlComposeSupport.FirstWithPrimaryAsync(
                    (skip, take) => _select.Skip(skip).Take(take).ToListAsync((a, b) => new Tuple<T1, T2>(a, b), cancellationToken),
                    t => t.Item1 != null,
                    "[FreeSql Compose] 降级路径 FirstAsync 跳过了 {0} 条主源为 null 的行（如 Right Join 产生）",
                    cancellationToken);
            if (tuple is null) return null;
            return Mapper.Compose<TTarget>(tuple.Item1, tuple.Item2);
        }

        // 编排收敛 ComposeTerminalAsync 单点；投影路径经 guard 兜底
        return await FreeSqlComposeSupport.ComposeTerminalAsync<TTarget?>(
            typeof(T1), new[] { typeof(T2) }, typeof(TTarget), "", "", "<T1,T2>",
            degrade: DegradeCore,
            project: () => ProjectCoreAsync());

        async Task<TTarget?> ProjectCoreAsync()
        {
            var expr = FreeSqlNullGuardStripVisitor.Strip(
                FreeSqlProjectionBuilder.BuildCompose<T1, T2, TTarget>());
            return await FreeSqlComposeProjectionGuard.RunAsync<TTarget?>(
                "[FreeSql Compose] FirstAsync",
                async () => (TTarget?)await _select.FirstAsync(expr, cancellationToken),
                async () =>
                {
                    FreeSqlComposeSupport.ApplyFreeSqlComposeIncludes(typeof(T1), new[] { typeof(T2) }, typeof(TTarget), "", "<T1,T2>");
                    return await DegradeCore();
                });
        }
    }

    /// <summary>
    /// 分页查询并映射为 DTO 列表（Count + 分页均在 SQL 侧）
    /// </summary>
    /// <param name="page">页码（从 1 开始）</param>
    /// <param name="pageSize">每页条数</param>
    /// <returns>分页结果，包含当前页数据和分页信息</returns>
    /// <remarks>
    /// TotalCount 语义：<c>totalCount = _select.Count()</c> 先统计 JOIN 行数，早于任何内存侧剔除。
    /// 降级路径只剔除「主源（T1）为 null」的行——Compose 缺少主源无法产出 DTO；附加源为 null 的行保留，
    /// 其来源字段落默认值。LeftJoin / InnerJoin 下主源恒非空，故 TotalCount 与各页 Items 之和一致；
    /// 只有 RightJoin（或等价的自定义 JOIN）会让主源出现 null 行，该形态下 TotalCount 仍可能大于实际返回行数。
    /// </remarks>
    [RequiresDynamicCode("ToPagedList uses BuildProjection with MakeGenericMethod. Not supported in AOT. Projection source generator not yet available.")]
    [RequiresUnreferencedCode("ToPagedList scans attributes via reflection. Some types may be trimmed.")]
    public PagedList<TTarget> ToPagedList<TTarget>(int page, int pageSize) where TTarget : class
    {
        if (page < 1) throw new ArgumentOutOfRangeException(nameof(page), page, ErrorMessages.PageNumberMustBePositive());
        if (pageSize < 1) throw new ArgumentOutOfRangeException(nameof(pageSize), pageSize, ErrorMessages.PageSizeMustBePositive());

        var totalCount = _select.Count();

        List<TTarget> DegradeCore()
        {
            var tuples = _select.Page(page, pageSize).ToList((a, b) => new Tuple<T1, T2>(a, b));
            return FreeSqlComposeSupport.FilterAndMap2<T1, T2, TTarget>(tuples, "[FreeSql Compose] 降级路径剔除了 {0} 条主源为 null 的行（如 Right Join 产生，无主源无法产出 DTO）");
        }

        // 编排收敛 ComposeTerminal 单点；投影路径经 guard 兜底
        var items = FreeSqlComposeSupport.ComposeTerminal<List<TTarget>>(
            typeof(T1), new[] { typeof(T2) }, typeof(TTarget), "", "", "<T1,T2>",
            degrade: DegradeCore,
            project: () => ProjectCore());

        List<TTarget> ProjectCore()
        {
            var expr = FreeSqlNullGuardStripVisitor.Strip(
                FreeSqlProjectionBuilder.BuildCompose<T1, T2, TTarget>());
            return FreeSqlComposeProjectionGuard.Run(
                "[FreeSql Compose] ToPagedList",
                () => _select.Page(page, pageSize).ToList(expr),
                () =>
                {
                    FreeSqlComposeSupport.ApplyFreeSqlComposeIncludes(typeof(T1), new[] { typeof(T2) }, typeof(TTarget), "", "<T1,T2>");
                    return DegradeCore();
                });
        }

        return new PagedList<TTarget> { Items = items, TotalCount = totalCount, Page = page, PageSize = pageSize };
    }

    /// <summary>
    /// 异步分页查询并映射为 DTO 列表
    /// </summary>
    /// <param name="page">页码（从 1 开始）</param>
    /// <param name="pageSize">每页条数</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>分页结果，包含当前页数据和分页信息</returns>
    /// <remarks>
    /// TotalCount 语义：<c>totalCount = await _select.CountAsync()</c> 先统计 JOIN 行数，早于任何内存侧剔除。
    /// 降级路径只剔除「主源（T1）为 null」的行——Compose 缺少主源无法产出 DTO；附加源为 null 的行保留，
    /// 其来源字段落默认值。LeftJoin / InnerJoin 下主源恒非空，故 TotalCount 与各页 Items 之和一致；
    /// 只有 RightJoin（或等价的自定义 JOIN）会让主源出现 null 行，该形态下 TotalCount 仍可能大于实际返回行数。
    /// </remarks>
    [RequiresDynamicCode("ToPagedListAsync uses BuildProjection with MakeGenericMethod. Not supported in AOT. Projection source generator not yet available.")]
    [RequiresUnreferencedCode("ToPagedListAsync scans attributes via reflection. Some types may be trimmed.")]
    public async Task<PagedList<TTarget>> ToPagedListAsync<TTarget>(
        int page, int pageSize, CancellationToken cancellationToken = default) where TTarget : class
    {
        if (page < 1) throw new ArgumentOutOfRangeException(nameof(page), page, ErrorMessages.PageNumberMustBePositive());
        if (pageSize < 1) throw new ArgumentOutOfRangeException(nameof(pageSize), pageSize, ErrorMessages.PageSizeMustBePositive());

        var totalCount = await _select.CountAsync(cancellationToken);

        async Task<List<TTarget>> DegradeCore()
        {
            var tuples = await _select.Page(page, pageSize).ToListAsync((a, b) => new Tuple<T1, T2>(a, b), cancellationToken);
            return FreeSqlComposeSupport.FilterAndMap2<T1, T2, TTarget>(tuples, "[FreeSql Compose] 降级路径剔除了 {0} 条主源为 null 的行（如 Right Join 产生，无主源无法产出 DTO）");
        }

        // 编排收敛 ComposeTerminalAsync 单点；投影路径经 guard 兜底
        var items = await FreeSqlComposeSupport.ComposeTerminalAsync<List<TTarget>>(
            typeof(T1), new[] { typeof(T2) }, typeof(TTarget), "", "", "<T1,T2>",
            degrade: DegradeCore,
            project: () => ProjectCoreAsync());

        async Task<List<TTarget>> ProjectCoreAsync()
        {
            var expr = FreeSqlNullGuardStripVisitor.Strip(
                FreeSqlProjectionBuilder.BuildCompose<T1, T2, TTarget>());
            return await FreeSqlComposeProjectionGuard.RunAsync(
                "[FreeSql Compose] ToPagedListAsync",
                async () => await _select.Page(page, pageSize).ToListAsync(expr, cancellationToken),
                async () =>
                {
                    FreeSqlComposeSupport.ApplyFreeSqlComposeIncludes(typeof(T1), new[] { typeof(T2) }, typeof(TTarget), "", "<T1,T2>");
                    return await DegradeCore();
                });
        }

        return new PagedList<TTarget> { Items = items, TotalCount = totalCount, Page = page, PageSize = pageSize };
    }

    /// <summary>
    /// 分块查询并映射为 DTO — 使用 Page+ToList 分轮方式实现完整 Compose 映射
    /// <para>将原始 <c>_select.ToChunk</c>（chunk.Object 仅为 List&lt;T1&gt;，无法获取 T2/T3）替换为
    /// <c>while(true) { Page(page,size).ToList((a,b)=>Tuple) → null 过滤 → Compose }</c> 循环，
    /// 确保 T1、T2 字段均正确填充</para>
    /// </summary>
    /// <param name="size">每批条数</param>
    /// <param name="done">分批回调，参数为已 Compose 映射的 DTO 列表</param>
    /// <remarks>
    /// 每批执行一次 SQL（Page + ToList），等价于循环调用 ToPagedList 的 items 部分。
    /// <para>空结果集（0 条）时不会触发 done 回调（与单表 1 次回调不同）。</para>
    /// </remarks>
    [RequiresDynamicCode("ToChunkDto uses BuildProjection with MakeGenericMethod. Not supported in AOT. Projection source generator not yet available.")]
    [RequiresUnreferencedCode("ToChunkDto scans attributes via reflection. Some types may be trimmed.")]
    public void ToChunkDto<TTarget>(int size, Action<List<TTarget>> done) where TTarget : class
    {
        if (size < 1) throw new ArgumentOutOfRangeException(nameof(size), size, ErrorMessages.BatchSizeMustBePositive()); // T-F ② 契约统一

        // T-F ④ 降级判定（S1 设计缺口）：可投影走 SQL 分页；降级走现状内存分批合并路径
        // 分页循环收敛 ComposeChunkDegradeCore/ComposeChunkProjectCore 单点（H-01 终止语义随内核单点）
        if (FreeSqlComposeSupport.NeedsDegradationWithTrace(typeof(T1), new[] { typeof(T2) }, typeof(TTarget), "", "ToChunkDto "))
        {
            DegradeChunk();
            return;
        }

        // 构建期在 guard 之外（配置错误原样冒），执行期在 guard 之内（翻译失败 → 转降级逐页循环）
        ProjectChunk();

        void DegradeChunk()
        {
            FreeSqlComposeSupport.ApplyFreeSqlComposeIncludes(typeof(T1), new[] { typeof(T2) }, typeof(TTarget), "", "<T1,T2>");

            FreeSqlComposeSupport.ComposeChunkDegradeCore<Tuple<T1, T2>, TTarget>(
                p => _select.Page(p, size).ToList((a, b) => new Tuple<T1, T2>(a, b)),
                (tuples, fmt) => FreeSqlComposeSupport.FilterValid2(tuples, fmt),
                validTuples => validTuples.Select(t => Mapper.Compose<TTarget>(t.Item1, t.Item2)!).ToList(),
                "[FreeSql Compose]", size, done);
        }

        void ProjectChunk()
        {
            var expr = FreeSqlNullGuardStripVisitor.Strip(
                FreeSqlProjectionBuilder.BuildCompose<T1, T2, TTarget>());
            FreeSqlComposeProjectionGuard.Run(
                "[FreeSql Compose] ToChunkDto",
                () => FreeSqlComposeSupport.ComposeChunkProjectCore<TTarget>(
                    p => _select.Page(p, size).ToList(expr), size, done),
                DegradeChunk);
        }
    }

    /// <summary>
    /// 异步分块查询并映射为 DTO — 逐页真异步取数（Page + ToListAsync），按 size 分批回调
    /// <para>语义同同步版 <see cref="ToChunkDto"/>：可投影走 SQL 分页 + 编译表达式逐页投影；
    /// 降级走逐页取元组 → null 过滤 → Compose 内存映射（H-01 终止语义随异步内核单点保持）。</para>
    /// <para>分页依赖稳定排序：请在查询上自备 OrderBy，否则大结果集跨页取数可能静默漏行/重行
    /// （与 EFCore 版/单表异步版口径一致）。</para>
    /// </summary>
    /// <param name="size">每批条数</param>
    /// <param name="done">异步分批回调，参数为已 Compose 映射的 DTO 列表</param>
    /// <param name="cancellationToken">取消令牌 — 每轮取数前检查并透传到底层 <c>ToListAsync</c></param>
    /// <returns>表示异步分块操作的任务</returns>
    /// <remarks>
    /// <para>空结果集（0 条）时不会触发 done 回调（与单表 1 次回调不同）。</para>
    /// <para>每批执行一次 SQL（Page + ToListAsync），逐页物化、每页仅 size 条。</para>
    /// </remarks>
    [RequiresDynamicCode("ToChunkDtoAsync uses BuildProjection with MakeGenericMethod. Not supported in AOT. Projection source generator not yet available.")]
    [RequiresUnreferencedCode("ToChunkDtoAsync scans attributes via reflection. Some types may be trimmed.")]
    public async Task ToChunkDtoAsync<TTarget>(int size, Func<List<TTarget>, Task> done, CancellationToken cancellationToken = default)
        where TTarget : class
    {
        if (size < 1) throw new ArgumentOutOfRangeException(nameof(size), size, ErrorMessages.BatchSizeMustBePositive()); // T-F ② 契约统一

        // T-F ④ 降级判定（S1 设计缺口）+ 异步镜像同步版分流，分页循环收敛
        // ComposeChunkDegradeCoreAsync/ComposeChunkProjectCoreAsync 单点（H-01 终止语义随内核单点）
        if (FreeSqlComposeSupport.NeedsDegradationWithTrace(typeof(T1), new[] { typeof(T2) }, typeof(TTarget), "", "ToChunkDtoAsync "))
        {
            await DegradeChunkAsync();
            return;
        }

        // 构建期在 guard 之外（配置错误原样冒）；执行期在 guard 之内
        // （catch 在 await 外——翻译期异常在 await 时抛出）
        await ProjectChunkAsync();

        async Task DegradeChunkAsync()
        {
            FreeSqlComposeSupport.ApplyFreeSqlComposeIncludes(typeof(T1), new[] { typeof(T2) }, typeof(TTarget), "", "<T1,T2>");

            await FreeSqlComposeSupport.ComposeChunkDegradeCoreAsync<Tuple<T1, T2>, TTarget>(
                p => _select.Page(p, size).ToListAsync((a, b) => new Tuple<T1, T2>(a, b), cancellationToken),
                (tuples, fmt) => FreeSqlComposeSupport.FilterValid2(tuples, fmt),
                validTuples => validTuples.Select(t => Mapper.Compose<TTarget>(t.Item1, t.Item2)!).ToList(),
                "[FreeSql Compose]", size, done, cancellationToken);
        }

        async Task ProjectChunkAsync()
        {
            var expr = FreeSqlNullGuardStripVisitor.Strip(
                FreeSqlProjectionBuilder.BuildCompose<T1, T2, TTarget>());
            await FreeSqlComposeProjectionGuard.RunAsync(
                "[FreeSql Compose] ToChunkDtoAsync",
                async () => await FreeSqlComposeSupport.ComposeChunkProjectCoreAsync<TTarget>(
                    p => _select.Page(p, size).ToListAsync(expr, cancellationToken), size, done, cancellationToken),
                DegradeChunkAsync);
        }
    }
}

/// <summary>
/// FreeSql 三表 DTO 选择器 — 支持正常投影和 Compose 降级
/// </summary>
/// <typeparam name="T1">Compose 映射的第一张源表实体类型</typeparam>
/// <typeparam name="T2">Compose 映射的第二张源表实体类型</typeparam>
/// <typeparam name="T3">Compose 映射的第三张源表实体类型</typeparam>
public sealed class FreeSqlComposeDtoSelector3<T1, T2, T3>
    where T1 : class
    where T2 : class
    where T3 : class
{
    /// <summary>
    /// FreeSql 三表查询对象
    /// </summary>
    private readonly ISelect<T1, T2, T3> _select;

    /// <summary>
    /// FreeSQL组合DTO选择器3。
    /// </summary>
    /// <param name="select">指定选择。</param>
    internal FreeSqlComposeDtoSelector3(ISelect<T1, T2, T3> select) => _select = select;


    /// <summary>
    /// 查询并映射为 DTO 列表
    /// </summary>
    /// <returns>DTO 列表</returns>
    [RequiresDynamicCode("ToList uses BuildProjection with MakeGenericMethod. Not supported in AOT. Projection source generator not yet available.")]
    [RequiresUnreferencedCode("ToList scans attributes via reflection. Some types may be trimmed.")]
    public List<TTarget> ToList<TTarget>() where TTarget : class
    {
        List<TTarget> DegradeCore()
        {
            var tuples = _select.ToList((a, b, c) => new Tuple<T1, T2, T3>(a, b, c));
            return FreeSqlComposeSupport.FilterAndMap3<T1, T2, T3, TTarget>(tuples, "[FreeSql Compose3] 降级路径剔除了 {0} 条主源为 null 的行（如 Right Join 产生，无主源无法产出 DTO）");
        }

        // 降级判定 + 自动 Include + 路径分发编排收敛 ComposeTerminal 单点；
        // 投影路径再经 guard 兜底（翻译期失败 → Trace 原始异常 → 降级）
        return FreeSqlComposeSupport.ComposeTerminal<List<TTarget>>(
            typeof(T1), new[] { typeof(T2), typeof(T3) }, typeof(TTarget), "3", "", "<T1,T2,T3>",
            degrade: DegradeCore,
            project: () => ProjectCore());

        // 构建期（配置校验）在 guard 之外 —— 配置错误必须原样冒（内核 :85「异常语义逐字保留」，C21/C22 锁定）；
        // 执行期（FreeSql 翻译）在 guard 之内 —— 翻译失败 → Trace 原始异常 + 降级。
        List<TTarget> ProjectCore()
        {
            var expr = FreeSqlNullGuardStripVisitor.Strip(
                FreeSqlProjectionBuilder.BuildCompose3<T1, T2, T3, TTarget>());
            return FreeSqlComposeProjectionGuard.Run(
                "[FreeSql Compose3] ToList",
                () => _select.ToList(expr),
                () =>
                {
                    FreeSqlComposeSupport.ApplyFreeSqlComposeIncludes(typeof(T1), new[] { typeof(T2), typeof(T3) }, typeof(TTarget), "3", "<T1,T2,T3>");
                    return DegradeCore();
                });
        }
    }

    /// <summary>
    /// 异步查询并映射为 DTO 列表
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>DTO 列表</returns>
    [RequiresDynamicCode("ToListAsync uses BuildProjection with MakeGenericMethod. Not supported in AOT. Projection source generator not yet available.")]
    [RequiresUnreferencedCode("ToListAsync scans attributes via reflection. Some types may be trimmed.")]
    public async Task<List<TTarget>> ToListAsync<TTarget>(CancellationToken cancellationToken = default)
        where TTarget : class
    {
        async Task<List<TTarget>> DegradeCore()
        {
            var tuples = await _select.ToListAsync((a, b, c) => new Tuple<T1, T2, T3>(a, b, c), cancellationToken);
            return FreeSqlComposeSupport.FilterAndMap3<T1, T2, T3, TTarget>(tuples, "[FreeSql Compose3] 降级路径剔除了 {0} 条主源为 null 的行（如 Right Join 产生，无主源无法产出 DTO）");
        }

        // 编排收敛 ComposeTerminalAsync 单点；投影路径经 guard（catch 在 await 外）
        return await FreeSqlComposeSupport.ComposeTerminalAsync<List<TTarget>>(
            typeof(T1), new[] { typeof(T2), typeof(T3) }, typeof(TTarget), "3", "", "<T1,T2,T3>",
            degrade: DegradeCore,
            project: () => ProjectCoreAsync());

        async Task<List<TTarget>> ProjectCoreAsync()
        {
            var expr = FreeSqlNullGuardStripVisitor.Strip(
                FreeSqlProjectionBuilder.BuildCompose3<T1, T2, T3, TTarget>());
            return await FreeSqlComposeProjectionGuard.RunAsync(
                "[FreeSql Compose3] ToListAsync",
                async () => await _select.ToListAsync(expr, cancellationToken),
                async () =>
                {
                    FreeSqlComposeSupport.ApplyFreeSqlComposeIncludes(typeof(T1), new[] { typeof(T2), typeof(T3) }, typeof(TTarget), "3", "<T1,T2,T3>");
                    return await DegradeCore();
                });
        }
    }

    /// <summary>
    /// 查询第一条记录并映射为 DTO
    /// </summary>
    /// <returns>映射后的 DTO 对象，无结果时返回 null</returns>
    [RequiresDynamicCode("First uses BuildProjection with MakeGenericMethod. Not supported in AOT. Projection source generator not yet available.")]
    [RequiresUnreferencedCode("First scans attributes via reflection. Some types may be trimmed.")]
    public TTarget? First<TTarget>() where TTarget : class
    {
        TTarget? DegradeCore()
        {
            var tuple = _select.First((a, b, c) => new Tuple<T1, T2, T3>(a, b, c));
            if (tuple is null) return null;
            // 首行主源缺失时向后查找：附加源为 null 的行必须产出 DTO（与行保全内核同判据），
            // 只有主源为 null 才跳过——直接返回 null 会与 ToList 形成同条件口径分叉。
            if (tuple.Item1 is null)
                tuple = FreeSqlComposeSupport.FirstWithPrimary(
                    (skip, take) => _select.Skip(skip).Take(take).ToList((a, b, c) => new Tuple<T1, T2, T3>(a, b, c)),
                    t => t.Item1 != null,
                    "[FreeSql Compose3] 降级路径 First 跳过了 {0} 条主源为 null 的行（如 Right Join 产生）");
            if (tuple is null) return null;
            return Mapper.Compose<TTarget>(tuple.Item1, tuple.Item2, tuple.Item3);
        }

        // 编排收敛 ComposeTerminal 单点；投影路径经 guard 兜底
        return FreeSqlComposeSupport.ComposeTerminal<TTarget?>(
            typeof(T1), new[] { typeof(T2), typeof(T3) }, typeof(TTarget), "3", "", "<T1,T2,T3>",
            degrade: DegradeCore,
            project: () => ProjectCore());

        TTarget? ProjectCore()
        {
            var expr = FreeSqlNullGuardStripVisitor.Strip(
                FreeSqlProjectionBuilder.BuildCompose3<T1, T2, T3, TTarget>());
            return FreeSqlComposeProjectionGuard.Run(
                "[FreeSql Compose3] First",
                () => _select.First(expr),
                () =>
                {
                    FreeSqlComposeSupport.ApplyFreeSqlComposeIncludes(typeof(T1), new[] { typeof(T2), typeof(T3) }, typeof(TTarget), "3", "<T1,T2,T3>");
                    return DegradeCore();
                });
        }
    }

    /// <summary>
    /// 异步查询第一条记录并映射为 DTO
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>映射后的 DTO 对象，无结果时返回 null</returns>
    [RequiresDynamicCode("FirstAsync uses BuildProjection with MakeGenericMethod. Not supported in AOT. Projection source generator not yet available.")]
    [RequiresUnreferencedCode("FirstAsync scans attributes via reflection. Some types may be trimmed.")]
    public async Task<TTarget?> FirstAsync<TTarget>(CancellationToken cancellationToken = default)
        where TTarget : class
    {
        async Task<TTarget?> DegradeCore()
        {
            var tuple = await _select.FirstAsync((a, b, c) => new Tuple<T1, T2, T3>(a, b, c), cancellationToken);
            if (tuple is null) return null;
            // 同同步版：只有主源为 null 才向后查找，附加源为 null 的行照常产出 DTO
            if (tuple.Item1 is null)
                tuple = await FreeSqlComposeSupport.FirstWithPrimaryAsync(
                    (skip, take) => _select.Skip(skip).Take(take).ToListAsync((a, b, c) => new Tuple<T1, T2, T3>(a, b, c), cancellationToken),
                    t => t.Item1 != null,
                    "[FreeSql Compose3] 降级路径 FirstAsync 跳过了 {0} 条主源为 null 的行（如 Right Join 产生）",
                    cancellationToken);
            if (tuple is null) return null;
            return Mapper.Compose<TTarget>(tuple.Item1, tuple.Item2, tuple.Item3);
        }

        // 编排收敛 ComposeTerminalAsync 单点；投影路径经 guard 兜底
        return await FreeSqlComposeSupport.ComposeTerminalAsync<TTarget?>(
            typeof(T1), new[] { typeof(T2), typeof(T3) }, typeof(TTarget), "3", "", "<T1,T2,T3>",
            degrade: DegradeCore,
            project: () => ProjectCoreAsync());

        async Task<TTarget?> ProjectCoreAsync()
        {
            var expr = FreeSqlNullGuardStripVisitor.Strip(
                FreeSqlProjectionBuilder.BuildCompose3<T1, T2, T3, TTarget>());
            return await FreeSqlComposeProjectionGuard.RunAsync<TTarget?>(
                "[FreeSql Compose3] FirstAsync",
                async () => (TTarget?)await _select.FirstAsync(expr, cancellationToken),
                async () =>
                {
                    FreeSqlComposeSupport.ApplyFreeSqlComposeIncludes(typeof(T1), new[] { typeof(T2), typeof(T3) }, typeof(TTarget), "3", "<T1,T2,T3>");
                    return await DegradeCore();
                });
        }
    }

    /// <summary>
    /// 分页查询并映射为 DTO 列表（Count + 分页均在 SQL 侧）
    /// </summary>
    /// <param name="page">页码（从 1 开始）</param>
    /// <param name="pageSize">每页条数</param>
    /// <returns>分页结果，包含当前页数据和分页信息</returns>
    /// <remarks>
    /// TotalCount 语义：<c>totalCount = _select.Count()</c> 先统计 JOIN 行数，早于任何内存侧剔除。
    /// 降级路径只剔除「主源（T1）为 null」的行——Compose 缺少主源无法产出 DTO；附加源为 null 的行保留，
    /// 其来源字段落默认值。LeftJoin / InnerJoin 下主源恒非空，故 TotalCount 与各页 Items 之和一致；
    /// 只有 RightJoin（或等价的自定义 JOIN）会让主源出现 null 行，该形态下 TotalCount 仍可能大于实际返回行数。
    /// </remarks>
    [RequiresDynamicCode("ToPagedList uses BuildProjection with MakeGenericMethod. Not supported in AOT. Projection source generator not yet available.")]
    [RequiresUnreferencedCode("ToPagedList scans attributes via reflection. Some types may be trimmed.")]
    public PagedList<TTarget> ToPagedList<TTarget>(int page, int pageSize) where TTarget : class
    {
        if (page < 1) throw new ArgumentOutOfRangeException(nameof(page), page, ErrorMessages.PageNumberMustBePositive());
        if (pageSize < 1) throw new ArgumentOutOfRangeException(nameof(pageSize), pageSize, ErrorMessages.PageSizeMustBePositive());

        var totalCount = _select.Count();

        List<TTarget> DegradeCore()
        {
            var tuples = _select.Page(page, pageSize).ToList((a, b, c) => new Tuple<T1, T2, T3>(a, b, c));
            return FreeSqlComposeSupport.FilterAndMap3<T1, T2, T3, TTarget>(tuples, "[FreeSql Compose3] 降级路径剔除了 {0} 条主源为 null 的行（如 Right Join 产生，无主源无法产出 DTO）");
        }

        // 编排收敛 ComposeTerminal 单点；投影路径经 guard 兜底
        var items = FreeSqlComposeSupport.ComposeTerminal<List<TTarget>>(
            typeof(T1), new[] { typeof(T2), typeof(T3) }, typeof(TTarget), "3", "", "<T1,T2,T3>",
            degrade: DegradeCore,
            project: () => ProjectCore());

        List<TTarget> ProjectCore()
        {
            var expr = FreeSqlNullGuardStripVisitor.Strip(
                FreeSqlProjectionBuilder.BuildCompose3<T1, T2, T3, TTarget>());
            return FreeSqlComposeProjectionGuard.Run(
                "[FreeSql Compose3] ToPagedList",
                () => _select.Page(page, pageSize).ToList(expr),
                () =>
                {
                    FreeSqlComposeSupport.ApplyFreeSqlComposeIncludes(typeof(T1), new[] { typeof(T2), typeof(T3) }, typeof(TTarget), "3", "<T1,T2,T3>");
                    return DegradeCore();
                });
        }

        return new PagedList<TTarget> { Items = items, TotalCount = totalCount, Page = page, PageSize = pageSize };
    }

    /// <summary>
    /// 异步分页查询并映射为 DTO 列表
    /// </summary>
    /// <param name="page">页码（从 1 开始）</param>
    /// <param name="pageSize">每页条数</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>分页结果，包含当前页数据和分页信息</returns>
    /// <remarks>
    /// TotalCount 语义：<c>totalCount = await _select.CountAsync()</c> 先统计 JOIN 行数，早于任何内存侧剔除。
    /// 降级路径只剔除「主源（T1）为 null」的行——Compose 缺少主源无法产出 DTO；附加源为 null 的行保留，
    /// 其来源字段落默认值。LeftJoin / InnerJoin 下主源恒非空，故 TotalCount 与各页 Items 之和一致；
    /// 只有 RightJoin（或等价的自定义 JOIN）会让主源出现 null 行，该形态下 TotalCount 仍可能大于实际返回行数。
    /// </remarks>
    [RequiresDynamicCode("ToPagedListAsync uses BuildProjection with MakeGenericMethod. Not supported in AOT. Projection source generator not yet available.")]
    [RequiresUnreferencedCode("ToPagedListAsync scans attributes via reflection. Some types may be trimmed.")]
    public async Task<PagedList<TTarget>> ToPagedListAsync<TTarget>(
        int page, int pageSize, CancellationToken cancellationToken = default) where TTarget : class
    {
        if (page < 1) throw new ArgumentOutOfRangeException(nameof(page), page, ErrorMessages.PageNumberMustBePositive());
        if (pageSize < 1) throw new ArgumentOutOfRangeException(nameof(pageSize), pageSize, ErrorMessages.PageSizeMustBePositive());

        var totalCount = await _select.CountAsync(cancellationToken);

        async Task<List<TTarget>> DegradeCore()
        {
            var tuples = await _select.Page(page, pageSize).ToListAsync((a, b, c) => new Tuple<T1, T2, T3>(a, b, c), cancellationToken);
            return FreeSqlComposeSupport.FilterAndMap3<T1, T2, T3, TTarget>(tuples, "[FreeSql Compose3] 降级路径剔除了 {0} 条主源为 null 的行（如 Right Join 产生，无主源无法产出 DTO）");
        }

        // 编排收敛 ComposeTerminalAsync 单点；投影路径经 guard 兜底
        var items = await FreeSqlComposeSupport.ComposeTerminalAsync<List<TTarget>>(
            typeof(T1), new[] { typeof(T2), typeof(T3) }, typeof(TTarget), "3", "", "<T1,T2,T3>",
            degrade: DegradeCore,
            project: () => ProjectCoreAsync());

        async Task<List<TTarget>> ProjectCoreAsync()
        {
            var expr = FreeSqlNullGuardStripVisitor.Strip(
                FreeSqlProjectionBuilder.BuildCompose3<T1, T2, T3, TTarget>());
            return await FreeSqlComposeProjectionGuard.RunAsync(
                "[FreeSql Compose3] ToPagedListAsync",
                async () => await _select.Page(page, pageSize).ToListAsync(expr, cancellationToken),
                async () =>
                {
                    FreeSqlComposeSupport.ApplyFreeSqlComposeIncludes(typeof(T1), new[] { typeof(T2), typeof(T3) }, typeof(TTarget), "3", "<T1,T2,T3>");
                    return await DegradeCore();
                });
        }

        return new PagedList<TTarget> { Items = items, TotalCount = totalCount, Page = page, PageSize = pageSize };
    }

    /// <summary>
    /// 分块查询并映射为 DTO — 使用 Page+ToList 分轮方式实现完整 Compose 映射
    /// <para>将原始 <c>_select.ToChunk</c>（chunk.Object 仅为 List&lt;T1&gt;，无法获取 T2/T3）替换为
    /// <c>while(true) { Page(page,size).ToList((a,b,c)=>Tuple) → null 过滤 → Compose }</c> 循环，
    /// 确保 T1、T2、T3 字段均正确填充</para>
    /// </summary>
    /// <param name="size">每批条数</param>
    /// <param name="done">分批回调，参数为已 Compose 映射的 DTO 列表</param>
    /// <remarks>
    /// 每批执行一次 SQL（Page + ToList），等价于循环调用 ToPagedList 的 items 部分。
    /// <para>空结果集（0 条）时不会触发 done 回调（与单表 1 次回调不同）。</para>
    /// </remarks>
    [RequiresDynamicCode("ToChunkDto uses BuildProjection with MakeGenericMethod. Not supported in AOT. Projection source generator not yet available.")]
    [RequiresUnreferencedCode("ToChunkDto scans attributes via reflection. Some types may be trimmed.")]
    public void ToChunkDto<TTarget>(int size, Action<List<TTarget>> done) where TTarget : class
    {
        if (size < 1) throw new ArgumentOutOfRangeException(nameof(size), size, ErrorMessages.BatchSizeMustBePositive()); // T-F ② 契约统一

        // T-F ④ 降级判定（S1 设计缺口）：可投影走 SQL 分页；降级走现状内存分批合并路径
        // 分页循环收敛 ComposeChunkDegradeCore/ComposeChunkProjectCore 单点（H-01 终止语义随内核单点）
        if (FreeSqlComposeSupport.NeedsDegradationWithTrace(typeof(T1), new[] { typeof(T2), typeof(T3) }, typeof(TTarget), "3", "ToChunkDto "))
        {
            DegradeChunk();
            return;
        }

        // 构建期在 guard 之外（配置错误原样冒），执行期在 guard 之内（翻译失败 → 转降级逐页循环）
        ProjectChunk();

        void DegradeChunk()
        {
            FreeSqlComposeSupport.ApplyFreeSqlComposeIncludes(typeof(T1), new[] { typeof(T2), typeof(T3) }, typeof(TTarget), "3", "<T1,T2,T3>");

            FreeSqlComposeSupport.ComposeChunkDegradeCore<Tuple<T1, T2, T3>, TTarget>(
                p => _select.Page(p, size).ToList((a, b, c) => new Tuple<T1, T2, T3>(a, b, c)),
                (tuples, fmt) => FreeSqlComposeSupport.FilterValid3(tuples, fmt),
                validTuples => validTuples.Select(t => Mapper.Compose<TTarget>(t.Item1, t.Item2, t.Item3)!).ToList(),
                "[FreeSql Compose3]", size, done);
        }

        void ProjectChunk()
        {
            var expr = FreeSqlNullGuardStripVisitor.Strip(
                FreeSqlProjectionBuilder.BuildCompose3<T1, T2, T3, TTarget>());
            FreeSqlComposeProjectionGuard.Run(
                "[FreeSql Compose3] ToChunkDto",
                () => FreeSqlComposeSupport.ComposeChunkProjectCore<TTarget>(
                    p => _select.Page(p, size).ToList(expr), size, done),
                DegradeChunk);
        }
    }

    /// <summary>
    /// 异步分块查询并映射为 DTO — 逐页真异步取数（Page + ToListAsync），按 size 分批回调
    /// <para>语义同同步版 <see cref="ToChunkDto"/>：可投影走 SQL 分页 + 编译表达式逐页投影；
    /// 降级走逐页取元组 → null 过滤 → Compose 内存映射（H-01 终止语义随异步内核单点保持）。</para>
    /// <para>分页依赖稳定排序：请在查询上自备 OrderBy，否则大结果集跨页取数可能静默漏行/重行
    /// （与 EFCore 版/单表异步版口径一致）。</para>
    /// </summary>
    /// <param name="size">每批条数</param>
    /// <param name="done">异步分批回调，参数为已 Compose 映射的 DTO 列表</param>
    /// <param name="cancellationToken">取消令牌 — 每轮取数前检查并透传到底层 <c>ToListAsync</c></param>
    /// <returns>表示异步分块操作的任务</returns>
    /// <remarks>
    /// <para>空结果集（0 条）时不会触发 done 回调（与单表 1 次回调不同）。</para>
    /// <para>每批执行一次 SQL（Page + ToListAsync），逐页物化、每页仅 size 条。</para>
    /// </remarks>
    [RequiresDynamicCode("ToChunkDtoAsync uses BuildProjection with MakeGenericMethod. Not supported in AOT. Projection source generator not yet available.")]
    [RequiresUnreferencedCode("ToChunkDtoAsync scans attributes via reflection. Some types may be trimmed.")]
    public async Task ToChunkDtoAsync<TTarget>(int size, Func<List<TTarget>, Task> done, CancellationToken cancellationToken = default)
        where TTarget : class
    {
        if (size < 1) throw new ArgumentOutOfRangeException(nameof(size), size, ErrorMessages.BatchSizeMustBePositive()); // T-F ② 契约统一

        // T-F ④ 降级判定（S1 设计缺口）+ 异步镜像同步版分流，分页循环收敛
        // ComposeChunkDegradeCoreAsync/ComposeChunkProjectCoreAsync 单点（H-01 终止语义随内核单点）
        if (FreeSqlComposeSupport.NeedsDegradationWithTrace(typeof(T1), new[] { typeof(T2), typeof(T3) }, typeof(TTarget), "3", "ToChunkDtoAsync "))
        {
            await DegradeChunkAsync();
            return;
        }

        // 构建期在 guard 之外（配置错误原样冒）；执行期在 guard 之内
        // （catch 在 await 外——翻译期异常在 await 时抛出）
        await ProjectChunkAsync();

        async Task DegradeChunkAsync()
        {
            FreeSqlComposeSupport.ApplyFreeSqlComposeIncludes(typeof(T1), new[] { typeof(T2), typeof(T3) }, typeof(TTarget), "3", "<T1,T2,T3>");

            await FreeSqlComposeSupport.ComposeChunkDegradeCoreAsync<Tuple<T1, T2, T3>, TTarget>(
                p => _select.Page(p, size).ToListAsync((a, b, c) => new Tuple<T1, T2, T3>(a, b, c), cancellationToken),
                (tuples, fmt) => FreeSqlComposeSupport.FilterValid3(tuples, fmt),
                validTuples => validTuples.Select(t => Mapper.Compose<TTarget>(t.Item1, t.Item2, t.Item3)!).ToList(),
                "[FreeSql Compose3]", size, done, cancellationToken);
        }

        async Task ProjectChunkAsync()
        {
            var expr = FreeSqlNullGuardStripVisitor.Strip(
                FreeSqlProjectionBuilder.BuildCompose3<T1, T2, T3, TTarget>());
            await FreeSqlComposeProjectionGuard.RunAsync(
                "[FreeSql Compose3] ToChunkDtoAsync",
                async () => await FreeSqlComposeSupport.ComposeChunkProjectCoreAsync<TTarget>(
                    p => _select.Page(p, size).ToListAsync(expr, cancellationToken), size, done, cancellationToken),
                DegradeChunkAsync);
        }
    }
}
