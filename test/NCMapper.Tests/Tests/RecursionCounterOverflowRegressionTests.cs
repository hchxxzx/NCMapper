using System.Reflection;
using NCMapper;
using Xunit;

namespace NCMapper.Tests.Tests;

/// <summary>
/// 递归深度计数器的常驻回归测试 — 断言「用完回到 0」，而不是试图跑到整数回绕。
/// <para>深度计数器记录的是<b>当前线程正在嵌套几层</b>：进入 +1、退出 -1，一次映射完全退出后必须为 0。
/// 只要这条性质成立，计数值就被限制在 [0, MaxRecursionDepth] 内，不可能随累计调用次数增长，
/// 也就不可能回绕成负数而让深度检查失效——这是「不可能溢出」的充分条件，且能在常规 CI 里跑完。</para>
/// <para>字段是 private 的 [ThreadStatic] 整数，本类通过反射读写，不依赖内部可见性放宽；
/// [ThreadStatic] 的值按线程独立，因此所有读写与断言都在同一线程内同步完成，不跨 await 边界。</para>
/// <para>本类修改全局 <see cref="Mapper.MaxRecursionDepth"/> 并直接写线程静态深度字段，
/// 须与 StressTests 等改全局状态的测试串行（DeepCopyGlobalState 集合），避免并行竞态。</para>
/// </summary>
[Collection("DeepCopyGlobalState")]
public class RecursionCounterOverflowRegressionTests
{
    /// <summary>
    /// 平坦源类型 — 无嵌套、无环，单次映射的真实深度恒为 1。
    /// <para>必须是 public：private 嵌套类型实测不会走深度守卫所在的映射入口。</para>
    /// </summary>
    public class FlatSrc
    {
        /// <summary>
        /// 标识字段
        /// </summary>
        public int Id { get; set; }

        /// <summary>
        /// 名称字段
        /// </summary>
        public string Name { get; set; } = "";
    }

    /// <summary>
    /// 平坦目标类型
    /// </summary>
    public class FlatDst
    {
        /// <summary>
        /// 标识字段
        /// </summary>
        public int Id { get; set; }

        /// <summary>
        /// 名称字段
        /// </summary>
        public string Name { get; set; } = "";
    }

    /// <summary>
    /// 自引用源类型 — Self 指向自身可构成真实循环引用。
    /// <para>必须是 public：private 嵌套类型实测不会触发深度守卫。</para>
    /// </summary>
    public class CycleSrc
    {
        /// <summary>
        /// 自引用（可指向自身成环）
        /// </summary>
        public CycleSrc? Self { get; set; }
    }

    /// <summary>
    /// 自引用目标类型
    /// </summary>
    public class CycleDst
    {
        /// <summary>
        /// 自引用（可指向自身成环）
        /// </summary>
        public CycleDst? Self { get; set; }
    }

    /// <summary>
    /// 反射取指定类型对的深度计数器字段。
    /// <para>MapperBase&lt;TSource, TTarget&gt; 是 internal 泛型类型，先按开放泛型取型再闭合；
    /// 字段为 private static [ThreadStatic]，用 NonPublic | Static 绑定即可读写，
    /// 无需放宽程序集可见性。</para>
    /// </summary>
    /// <param name="sourceType">源类型</param>
    /// <param name="targetType">目标类型</param>
    /// <returns>深度计数器字段</returns>
    private static FieldInfo GetDepthField(Type sourceType, Type targetType)
    {
        var openType = typeof(Mapper).Assembly.GetType("NCMapper.MapperBase`2");
        Assert.NotNull(openType);

        var closedType = openType!.MakeGenericType(sourceType, targetType);
        var field = closedType.GetField("s_depth", BindingFlags.NonPublic | BindingFlags.Static);
        Assert.NotNull(field);

        return field!;
    }

    /// <summary>
    /// 读当前线程的深度计数值。
    /// </summary>
    /// <param name="field">深度计数器字段</param>
    /// <returns>当前活跃嵌套层数</returns>
    private static int ReadDepth(FieldInfo field) => (int)field.GetValue(null)!;

    /// <summary>
    /// 写当前线程的深度计数值。
    /// </summary>
    /// <param name="field">深度计数器字段</param>
    /// <param name="value">写入值</param>
    private static void WriteDepth(FieldInfo field, int value) => field.SetValue(null, value);

    /// <summary>
    /// 连续 240 次映射，每次调用完全退出后深度计数器都必须回到 0 — 直接证明「不累积」。
    /// <para>若退出递减缺失，计数值会随调用次数线性增长（第 2 次为 2、第 3 次为 3……），
    /// 本用例在第二次调用就会红，并在消息里给出已累积的层数。</para>
    /// </summary>
    [Fact]
    public void RecursionDepth_SequentialCalls_200Plus_FieldReturnsToZero()
    {
        var originalMaxDepth = Mapper.MaxRecursionDepth;
        var field = GetDepthField(typeof(FlatSrc), typeof(FlatDst));
        try
        {
            Mapper.MaxRecursionDepth = 64;

            // 起点干净：没有任何映射在进行中
            Assert.Equal(0, ReadDepth(field));

            const int calls = 240;
            for (int i = 0; i < calls; i++)
            {
                var source = new FlatSrc { Id = i, Name = $"n{i}" };
                var target = new FlatDst();

                Mapper.Map(source, target);

                Assert.Equal(i, target.Id);
                Assert.Equal($"n{i}", target.Name);

                int depthAfterCall = ReadDepth(field);
                Assert.True(depthAfterCall == 0,
                    $"第 {i + 1} 次调用完全退出后深度计数器应为 0，实际为 {depthAfterCall}"
                    + $"（已累积 {depthAfterCall} 次未归还的递增）。"
                    + "深度若随调用次数增长，长驻线程迟早回绕为负，使深度检查永久失效。");
            }

            // 240 次之后仍为 0 — 累计调用次数不影响计数值
            Assert.Equal(0, ReadDepth(field));
        }
        finally
        {
            WriteDepth(field, 0);
            Mapper.MaxRecursionDepth = originalMaxDepth;
        }
    }

    /// <summary>
    /// 映射进行中的深度始终不超过 MaxRecursionDepth，且平坦对象单次调用恰好为 1 层。
    /// <para>采样点取用户 action 回调：此时深度已递增、尚未归还，读到的是本次调用的活跃深度。
    /// 若计数器累积，第 2 次调用起读到的就是 2、3……直至越过上限。</para>
    /// </summary>
    [Fact]
    public void RecursionDepth_DuringCall_NeverExceedsMaxRecursionDepth()
    {
        var originalMaxDepth = Mapper.MaxRecursionDepth;
        var field = GetDepthField(typeof(FlatSrc), typeof(FlatDst));
        try
        {
            Mapper.MaxRecursionDepth = 64;
            Assert.Equal(0, ReadDepth(field));

            const int calls = 240;
            int maxObserved = 0;
            for (int i = 0; i < calls; i++)
            {
                var source = new FlatSrc { Id = i };
                var target = new FlatDst();

                int depthDuringCall = -1;
                Mapper.Map(source, target, (_, _) => depthDuringCall = ReadDepth(field));

                Assert.True(depthDuringCall > 0,
                    $"第 {i + 1} 次调用期间应能观测到活跃深度，实际读到 {depthDuringCall}（采样点可能未落在深度守卫内）。");

                if (depthDuringCall > maxObserved) maxObserved = depthDuringCall;

                Assert.True(depthDuringCall <= Mapper.MaxRecursionDepth,
                    $"第 {i + 1} 次调用期间深度 {depthDuringCall} 已超过上限 {Mapper.MaxRecursionDepth}"
                    + $"（平坦对象单次调用只应占 1 层，超出的 {depthDuringCall - 1} 层是历次调用未归还的残留）。");
            }

            // 平坦对象单次映射恰好占 1 层：既证明采样通道有效，也证明计数没有跨调用叠加
            Assert.True(maxObserved == 1,
                $"平坦对象连续 {calls} 次映射，期间观测到的最大深度应为 1，实际为 {maxObserved}"
                + $"（多出的 {maxObserved - 1} 层是跨调用累积的残留）。");
        }
        finally
        {
            WriteDepth(field, 0);
            Mapper.MaxRecursionDepth = originalMaxDepth;
        }
    }

    /// <summary>
    /// 把深度计数器预置到上限后再调用一次映射，必须抛 MapException；抛完之后计数器不得留下残值。
    /// <para>这条模拟「已经嵌套到极限」的状态。超限检测进入时先递增再判断，因此判定为超限后
    /// 只归还这一次递增——预置值原样保留，既没有 +1 残留、也不会额外清空（清空别人的计数会让
    /// 上层各帧的归还变成无源之水，把深度减成负数）。真实嵌套下上层各帧的归还补齐后，
    /// 计数器回到 0，由循环引用用例验证。</para>
    /// </summary>
    [Fact]
    public void RecursionDepth_PresetToLimit_ThrowsAndLeavesNoResidue()
    {
        var originalMaxDepth = Mapper.MaxRecursionDepth;
        var field = GetDepthField(typeof(FlatSrc), typeof(FlatDst));
        try
        {
            Mapper.MaxRecursionDepth = 64;
            int limit = Mapper.MaxRecursionDepth;

            WriteDepth(field, limit);

            // 反射读写通道是实时的：预置值必须原样读回（若恒读 0，下面所有断言都会失去意义）
            Assert.Equal(limit, ReadDepth(field));

            var source = new FlatSrc { Id = 1 };
            var target = new FlatDst();

            Assert.Throws<MapException>(() => Mapper.Map(source, target));

            int depthAfterThrow = ReadDepth(field);
            Assert.True(depthAfterThrow == limit,
                $"预置 {limit} 层后触发超限异常，计数器应原样回到 {limit}（只归还本次递增），"
                + $"实际为 {depthAfterThrow}（差额 {depthAfterThrow - limit} 表示多减或多加）。");

            // 复位到干净状态后，同一类型对的正常映射不受影响
            WriteDepth(field, 0);
            var recoveredTarget = new FlatDst();
            Mapper.Map(new FlatSrc { Id = 9, Name = "recovered" }, recoveredTarget);

            Assert.Equal(9, recoveredTarget.Id);
            Assert.Equal("recovered", recoveredTarget.Name);
            Assert.Equal(0, ReadDepth(field));
        }
        finally
        {
            WriteDepth(field, 0);
            Mapper.MaxRecursionDepth = originalMaxDepth;
        }
    }

    /// <summary>
    /// 真实循环引用仍抛 MapException，且异常完全展开后深度计数器归零 — 超限自清洁未被削弱。
    /// <para>自引用使映射逐层嵌套直到越过上限：触顶那一层抛出并归还自己的递增，
    /// 异常沿栈向外传播时，每个已进入的层都在 finally 里归还自己那一次，最终把计数器还原为 0。
    /// 这条同时守住「循环引用检测仍然有效」与「异常之后计数器不残留」两个性质。</para>
    /// </summary>
    [Fact]
    public void RecursionGuard_RealCycle_StillThrowsAndUnwindsToZero()
    {
        var originalMaxDepth = Mapper.MaxRecursionDepth;
        var field = GetDepthField(typeof(CycleSrc), typeof(CycleDst));
        try
        {
            Mapper.MaxRecursionDepth = 8;
            Assert.Equal(0, ReadDepth(field));

            var node = new CycleSrc();
            node.Self = node;

            var ex = Assert.Throws<MapException>(() => Mapper.Map<CycleSrc, CycleDst>(node));
            Assert.NotNull(ex.Message);

            int depthAfterThrow = ReadDepth(field);
            Assert.True(depthAfterThrow == 0,
                $"循环引用异常完全展开后深度计数器应为 0，实际为 {depthAfterThrow}"
                + $"（残留 {depthAfterThrow} 层未归还，后续映射会带着这笔虚高深度继续累计）。");

            // 异常之后同类型对的正常映射仍可成功
            var acyclic = new CycleSrc { Self = new CycleSrc() };
            var mapped = Mapper.Map<CycleSrc, CycleDst>(acyclic);

            Assert.NotNull(mapped);
            Assert.NotNull(mapped!.Self);
            Assert.Null(mapped.Self!.Self);
            Assert.Equal(0, ReadDepth(field));
        }
        finally
        {
            WriteDepth(field, 0);
            Mapper.MaxRecursionDepth = originalMaxDepth;
        }
    }
}
