using System.IO;
using Xunit;
using FreeSql;
using NCMapper.FreeSql;

namespace NCMapper.IntegrationTests
{
    /// <summary>
    /// Compose 降级路径行保全回归测试
    /// <para>覆盖（路径矩阵全 6 类）：双表/三表 Compose 降级（ConvertUsing 触发）时，Left/Right/Full Join 产生的
    /// null 附加源行被<b>保留</b>（不再丢弃），并同样覆盖 First/FirstAsync 的既有「返回 null」分支。</para>
    /// <para>各入口（ToList / ToListAsync / First / FirstAsync）的行保全逻辑同源（FilterAndMap2/3、FilterValid2/3），本类逐一覆盖。</para>
    /// <para>数据：FreeSqlNullFilterFixture（独立 SQLite）植入 6 Topic，其中 Id=6 orphan（CategoryId=999 无匹配 Category）
    /// 在双表 LeftJoin 产生 null T2 行；Id=5 IsDeleted=true。Active 5 条中仅 orphan 产生 null T2，
    /// 故「Active 行数 = 5」同时是「JOIN 行数」「降级返回行数」「TotalCount」三者的共同真值。</para>
    /// </summary>
    [Collection("MapTracerGlobalState")]
    public class FreeSqlComposeNullFilterTests : IClassFixture<FreeSqlNullFilterFixture>
    {
        private readonly IFreeSql _fsql;

        /// <summary>
        /// 构造 — 从 NT-001 提供的独立 Fixture 获取 FreeSql 实例
        /// </summary>
        /// <param name="fixture">null 过滤专用 Fixture</param>
        public FreeSqlComposeNullFilterTests(FreeSqlNullFilterFixture fixture) => _fsql = fixture.Fsql;

        /// <summary>
        /// 双表 Compose 降级 — null 附加源行<b>保留</b>（orphan 不再被丢弃）。
        /// 验证：DB 共 6 Topic / Active 5；降级后结果 5（orphan 保留）；Trace 告知"保留 1 条附加源为 null 的行"。
        /// </summary>
        [Fact]
        public void NT002_双表降级_null过滤移除orphan且Trace告知()
        {
            // 基线确认：orphan 确实存在于库且为 Active，排除"被 Where 过滤"的干扰
            Assert.Equal(6, _fsql.Select<FsTopic>().Count());
            Assert.Equal(5, _fsql.Select<FsTopic>().Where(t => !t.IsDeleted).Count());

            var sw = new StringWriter();
            MapTracer.GloballyEnabled = true;
            MapTracer.GlobalOutput = sw;
            try
            {
                var dtos = _fsql.Select<FsTopic, FsCategory>()
                    .LeftJoin((a, b) => a.CategoryId == b.Id)
                    .Where((a, b) => !a.IsDeleted)
                    .OrderBy((a, b) => a.Id)
                    .AsDto()
                    .ToList<FsTopicFullConvDto>();

                // Active 5 条中仅 orphan(Id=6) 产生 null T2 → 保留后仍为 5 条（与 JOIN 行数相等）
                Assert.Equal(5, dtos.Count);
                Assert.Contains(dtos, d => d.Id == 6);
                // 结果均含有效 T1 主键，无 null 实体
                Assert.All(dtos, d => Assert.True(d.Id > 0));
                // 行保全行为 + Trace 告知
                var output = sw.ToString();
                Assert.Contains("降级路径保留 1 条附加源为 null 的行", output);
            }
            finally
            {
                MapTracer.GloballyEnabled = false;
                MapTracer.GlobalOutput = Console.Out;
            }
        }

        /// <summary>
        /// 三表 Compose 降级 — null 附加源行<b>保留</b>（orphan 的 null T2 不再被丢弃；T3 判据同为保留语义）。
        /// 验证：降级后结果 5（orphan 保留）；Trace 告知"保留 1 条附加源为 null 的行"。
        /// </summary>
        [Fact]
        public void NT002_三表降级_null过滤移除orphan且Trace告知()
        {
            var sw = new StringWriter();
            MapTracer.GloballyEnabled = true;
            MapTracer.GlobalOutput = sw;
            try
            {
                var dtos = _fsql.Select<FsTopic, FsCategory, FsCategoryType>()
                    .LeftJoin((a, b, c) => a.CategoryId == b.Id)
                    .LeftJoin((a, b, c) => b.ParentId == c.Id)
                    .Where((a, b, c) => !a.IsDeleted)
                    .OrderBy((a, b, c) => a.Id)
                    .AsDto()
                    .ToList<FsTopicFullConvDto>();

                Assert.Equal(5, dtos.Count);
                Assert.Contains(dtos, d => d.Id == 6);
                Assert.All(dtos, d => Assert.True(d.Id > 0));

                var output = sw.ToString();
                Assert.Contains("降级路径保留 1 条附加源为 null 的行", output);
            }
            finally
            {
                MapTracer.GloballyEnabled = false;
                MapTracer.GlobalOutput = Console.Out;
            }
        }

        /// <summary>
        /// 双表 Compose 降级 — First 命中 orphan（附加源 T2 为 null 的行）时<b>照常返回 DTO</b>，
        /// 与同条件的 ToList 口径一致。覆盖路径矩阵"双表 First"分支。
        /// <para>行保全口径：附加源为 null 的行必须产出 DTO（字段落默认值），只有主源为 null 才跳过。
        /// 本用例反向锁定该口径——若有人把判据改回「任一源为 null 就返回 null」，
        /// 会出现「ToList 能拿到、First 拿不到」的同条件分叉，本用例即红。</para>
        /// </summary>
        [Fact]
        public void NT002_双表降级_First命中orphan仍返回DTO()
        {
            var dto = _fsql.Select<FsTopic, FsCategory>()
                .LeftJoin((a, b) => a.CategoryId == b.Id)
                .Where((a, b) => a.Id == 6)  // 精准锁定 orphan（CategoryId=999 产生 null T2）
                .OrderBy((a, b) => a.Id)
                .AsDto()
                .First<FsTopicFullConvDto>();

            // 与同一条件的 ToList 逐项对齐（这就是口径一致的定义）
            var list = _fsql.Select<FsTopic, FsCategory>()
                .LeftJoin((a, b) => a.CategoryId == b.Id)
                .Where((a, b) => a.Id == 6)
                .OrderBy((a, b) => a.Id)
                .AsDto()
                .ToList<FsTopicFullConvDto>();

            Assert.Single(list);
            Assert.NotNull(dto);
            Assert.Equal(list[0].Id, dto!.Id);
            Assert.Equal(6, dto.Id);
        }

        /// <summary>
        /// 三表 Compose 降级 — First 命中 orphan 时<b>照常返回 DTO</b>（T2/T3 为 null 均保留）。
        /// 覆盖路径矩阵"三表 First"分支；口径同双表版。
        /// </summary>
        [Fact]
        public void NT002_三表降级_First命中orphan仍返回DTO()
        {
            var dto = _fsql.Select<FsTopic, FsCategory, FsCategoryType>()
                .LeftJoin((a, b, c) => a.CategoryId == b.Id)
                .LeftJoin((a, b, c) => b.ParentId == c.Id)
                .Where((a, b, c) => a.Id == 6)
                .OrderBy((a, b, c) => a.Id)
                .AsDto()
                .First<FsTopicFullConvDto>();

            var list = _fsql.Select<FsTopic, FsCategory, FsCategoryType>()
                .LeftJoin((a, b, c) => a.CategoryId == b.Id)
                .LeftJoin((a, b, c) => b.ParentId == c.Id)
                .Where((a, b, c) => a.Id == 6)
                .OrderBy((a, b, c) => a.Id)
                .AsDto()
                .ToList<FsTopicFullConvDto>();

            Assert.Single(list);
            Assert.NotNull(dto);
            Assert.Equal(list[0].Id, dto!.Id);
            Assert.Equal(6, dto.Id);
        }

        /// <summary>
        /// 双表 Compose 降级 — ToListAsync 异步路径行保全与 Trace 告知（与同步路径同源判据）。
        /// 覆盖路径矩阵"双表 ToListAsync"分支。
        /// </summary>
        [Fact]
        public async Task NT002_双表降级_ToListAsync_null过滤()
        {
            var sw = new StringWriter();
            MapTracer.GloballyEnabled = true;
            MapTracer.GlobalOutput = sw;
            try
            {
                var dtos = await _fsql.Select<FsTopic, FsCategory>()
                    .LeftJoin((a, b) => a.CategoryId == b.Id)
                    .Where((a, b) => !a.IsDeleted)
                    .OrderBy((a, b) => a.Id)
                    .AsDto()
                    .ToListAsync<FsTopicFullConvDto>(cancellationToken: TestContext.Current.CancellationToken);

                Assert.Equal(5, dtos.Count);
                Assert.Contains(dtos, d => d.Id == 6);
                Assert.All(dtos, d => Assert.True(d.Id > 0));
                var output = sw.ToString();
                Assert.Contains("降级路径保留 1 条附加源为 null 的行", output);
            }
            finally
            {
                MapTracer.GloballyEnabled = false;
                MapTracer.GlobalOutput = Console.Out;
            }
        }

        /// <summary>
        /// 三表 Compose 降级 — ToListAsync 异步路径行保全与 Trace 告知。
        /// 覆盖路径矩阵"三表 ToListAsync"分支。
        /// </summary>
        [Fact]
        public async Task NT002_三表降级_ToListAsync_null过滤()
        {
            var sw = new StringWriter();
            MapTracer.GloballyEnabled = true;
            MapTracer.GlobalOutput = sw;
            try
            {
                var dtos = await _fsql.Select<FsTopic, FsCategory, FsCategoryType>()
                    .LeftJoin((a, b, c) => a.CategoryId == b.Id)
                    .LeftJoin((a, b, c) => b.ParentId == c.Id)
                    .Where((a, b, c) => !a.IsDeleted)
                    .OrderBy((a, b, c) => a.Id)
                    .AsDto()
                    .ToListAsync<FsTopicFullConvDto>(cancellationToken: TestContext.Current.CancellationToken);

                Assert.Equal(5, dtos.Count);
                Assert.Contains(dtos, d => d.Id == 6);
                Assert.All(dtos, d => Assert.True(d.Id > 0));
                var output = sw.ToString();
                Assert.Contains("降级路径保留 1 条附加源为 null 的行", output);
            }
            finally
            {
                MapTracer.GloballyEnabled = false;
                MapTracer.GlobalOutput = Console.Out;
            }
        }
        /// <summary>
        /// 回归降级路径 ToChunkDto 终止条件改用过滤前 tuples.Count
        /// null 实体行位于中间页时，原实现（validTuples.Count < size 提前 break）静默丢失后续页数据。
        /// 数据：6 Topic（5 有效，Id=6 orphan 产生 null T2）；OrderByDescending 使 orphan 位于第 1 页；
        /// size=2 → 页1=(6,null)+(4) → 第 2 行起完整取回；行保全后应为完整 5 条（6,4,3,2,1）。
        /// </summary>
        [Fact]
        public void H01_降级ToChunkDto_中间页null行_不丢后续页()
        {
            var chunkResults = new List<FsTopicFullConvDto>();

            _fsql.Select<FsTopic, FsCategory>()
                .LeftJoin((a, b) => a.CategoryId == b.Id)
                .Where((a, b) => !a.IsDeleted)
                .OrderByDescending((a, b) => a.Id)
                .AsDto()
                .ToChunkDto<FsTopicFullConvDto>(2, chunk => chunkResults.AddRange(chunk));

            Assert.Equal(5, chunkResults.Count);
            Assert.Equal(new[] { 6, 4, 3, 2, 1 }, chunkResults.Select(d => d.Id).ToArray());
        }

        /// <summary>
        /// 回归（三表版）：同双表场景，FilterValid3 保全 null 附加源行后
        /// 中间页提前触底的丢页缺陷；OrderByDescending 使 orphan 位于第 1 页。
        /// </summary>
        [Fact]
        public void H01_三表降级ToChunkDto_中间页null行_不丢后续页()
        {
            var chunkResults = new List<FsTopicFullConvDto>();

            _fsql.Select<FsTopic, FsCategory, FsCategoryType>()
                .LeftJoin((a, b, c) => a.CategoryId == b.Id)
                .LeftJoin((a, b, c) => b.ParentId == c.Id)
                .Where((a, b, c) => !a.IsDeleted)
                .OrderByDescending((a, b, c) => a.Id)
                .AsDto()
                .ToChunkDto<FsTopicFullConvDto>(2, chunk => chunkResults.AddRange(chunk));

            Assert.Equal(5, chunkResults.Count);
            Assert.Equal(new[] { 6, 4, 3, 2, 1 }, chunkResults.Select(d => d.Id).ToArray());
        }

        /// <summary>
        /// 首行即附加源为 null 时，First 与 ToList 必须给出同一答案。
        /// <para>排序把 orphan（Id=6，T2 为 null）顶到结果集第一行——这正是「First 只看第一行」
        /// 会踩到的形态。判据只认主源缺失，故 First 必须返回 Id=6 的 DTO，而不是 null。</para>
        /// </summary>
        [Fact]
        public void NT002_双表降级_首行为null附加源时First与ToList一致()
        {
            var list = _fsql.Select<FsTopic, FsCategory>()
                .LeftJoin((a, b) => a.CategoryId == b.Id)
                .Where((a, b) => !a.IsDeleted)
                .OrderByDescending((a, b) => a.Id)   // orphan 排到第一行
                .AsDto()
                .ToList<FsTopicFullConvDto>();

            var first = _fsql.Select<FsTopic, FsCategory>()
                .LeftJoin((a, b) => a.CategoryId == b.Id)
                .Where((a, b) => !a.IsDeleted)
                .OrderByDescending((a, b) => a.Id)
                .AsDto()
                .First<FsTopicFullConvDto>();

            Assert.Equal(5, list.Count);
            Assert.Equal(6, list[0].Id);              // 确认首行确实是附加源为 null 的 orphan
            Assert.NotNull(first);
            Assert.Equal(list[0].Id, first!.Id);      // 口径一致：First == ToList 首条
        }

        /// <summary>
        /// 异步镜像：FirstAsync 与 ToList 同条件口径一致（首行为附加源为 null 的 orphan）。
        /// </summary>
        [Fact]
        public async Task NT002_双表降级_首行为null附加源时FirstAsync与ToList一致()
        {
            var list = await _fsql.Select<FsTopic, FsCategory>()
                .LeftJoin((a, b) => a.CategoryId == b.Id)
                .Where((a, b) => !a.IsDeleted)
                .OrderByDescending((a, b) => a.Id)
                .AsDto()
                .ToListAsync<FsTopicFullConvDto>(cancellationToken: TestContext.Current.CancellationToken);

            var first = await _fsql.Select<FsTopic, FsCategory>()
                .LeftJoin((a, b) => a.CategoryId == b.Id)
                .Where((a, b) => !a.IsDeleted)
                .OrderByDescending((a, b) => a.Id)
                .AsDto()
                .FirstAsync<FsTopicFullConvDto>(cancellationToken: TestContext.Current.CancellationToken);

            Assert.Equal(5, list.Count);
            Assert.Equal(6, list[0].Id);
            Assert.NotNull(first);
            Assert.Equal(list[0].Id, first!.Id);
        }

        /// <summary>
        /// 空结果集的两个终端必须同为「没有」：ToList 空 + First 为 null（不得因跳过逻辑改变空集语义）。
        /// </summary>
        [Fact]
        public void NT002_降级空结果集_First仍为null()
        {
            var list = _fsql.Select<FsTopic, FsCategory>()
                .LeftJoin((a, b) => a.CategoryId == b.Id)
                .Where((a, b) => a.Id == 999)
                .AsDto()
                .ToList<FsTopicFullConvDto>();
            var first = _fsql.Select<FsTopic, FsCategory>()
                .LeftJoin((a, b) => a.CategoryId == b.Id)
                .Where((a, b) => a.Id == 999)
                .AsDto()
                .First<FsTopicFullConvDto>();

            Assert.Empty(list);
            Assert.Null(first);
        }

        /// <summary>
        /// 内核级用例：<b>首行主源为 null、紧随其后就是有效行</b> —— 验证向后查找不漏掉紧邻首行的行。
        /// <para>为什么必须单独锁这一条：真实库里要造出「主源为 null」的行需要 Right Join，而 SQLite 不支持
        /// （实测报 "RIGHT and FULL OUTER JOINs are not currently supported"），所以主源为 null 的分支
        /// 在真实查询里测不到。若向后查找的起始偏移写错（从一块之后而不是首行之后开始），
        /// 本类其余用例仍会全绿，只有本用例会红。这里直接用手工构造的行集喂内核，绕开数据库方言限制。</para>
        /// </summary>
        [Fact]
        public void FirstWithPrimary_首行主源null_紧随的有效行必须被找到()
        {
            var rows = new List<Tuple<FsTopic?, FsCategory?>>
            {
                new(null, new FsCategory { Id = 1, Name = "c1" }),          // 首行：主源 null（应跳过）
                new(new FsTopic { Id = 7, Title = "有效行" }, new FsCategory { Id = 2, Name = "c2" }), // 紧随其后
                new(new FsTopic { Id = 8, Title = "更后面的行" }, null),
            };

            var hit = FreeSqlComposeSupport.FirstWithPrimary(
                (skip, take) => rows.Skip(skip).Take(take).ToList(),
                t => t.Item1 != null,
                "trace {0}");

            Assert.NotNull(hit);
            Assert.Equal(7, hit!.Item1!.Id);
        }

        /// <summary>
        /// 内核级用例（异步镜像）：语义同 <see cref="FirstWithPrimary_首行主源null_紧随的有效行必须被找到"/>。
        /// </summary>
        [Fact]
        public async Task FirstWithPrimaryAsync_首行主源null_紧随的有效行必须被找到()
        {
            var rows = new List<Tuple<FsTopic?, FsCategory?>>
            {
                new(null, new FsCategory { Id = 1, Name = "c1" }),
                new(new FsTopic { Id = 7, Title = "有效行" }, new FsCategory { Id = 2, Name = "c2" }),
            };

            var hit = await FreeSqlComposeSupport.FirstWithPrimaryAsync(
                (skip, take) => Task.FromResult(rows.Skip(skip).Take(take).ToList()),
                t => t.Item1 != null,
                "trace {0}",
                TestContext.Current.CancellationToken);

            Assert.NotNull(hit);
            Assert.Equal(7, hit!.Item1!.Id);
        }

        /// <summary>
        /// 内核级用例：结果集内全为主源 null 时必须返回 null（不得因向后查找变成死循环或无终点）。
        /// </summary>
        [Fact]
        public void FirstWithPrimary_全为主源null_返回null()
        {
            var rows = new List<Tuple<FsTopic?, FsCategory?>>
            {
                new(null, new FsCategory { Id = 1, Name = "c1" }),
                new(null, new FsCategory { Id = 2, Name = "c2" }),
            };

            var hit = FreeSqlComposeSupport.FirstWithPrimary(
                (skip, take) => rows.Skip(skip).Take(take).ToList(),
                t => t.Item1 != null,
                "trace {0}");

            Assert.Null(hit);
        }
    }
}
