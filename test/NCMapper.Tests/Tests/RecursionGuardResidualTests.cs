using NCMapper;
using Xunit;

namespace NCMapper.Tests.Tests;

/// <summary>
/// 递归深度守卫残留回归测试
/// <para>断言形态：同类型对异常后深度不残留 + 跨类型对隔离 SUCCESS。
/// MapperBase 的深度计数器为泛型实例 [ThreadStatic]：退出递减若漏掉异常路径，
/// 异常后深度会永久残留，并被同类型对的连续调用放大成虚假的「递归深度超限」；
/// 退出递减位于 finally 内，异常路径同样归还，深度不残留。
/// 跨类型对因泛型隔离始终不受影响。</para>
/// <para>本类修改全局 <see cref="Mapper.MaxRecursionDepth"/>，须与 StressTests 等
/// 改全局状态的测试串行（DeepCopyGlobalState 集合），避免并行竞态（验收发现）。</para>
/// </summary>
[Collection("DeepCopyGlobalState")]
public class RecursionGuardResidualTests
{
    /// <summary>
    /// 被测源类型 A — 含非法转换属性（制造异常残留）与自引用链
    /// </summary>
    private class AmpSrc
    {
        /// <summary>
        /// 标识字段
        /// </summary>
        public int Id { get; set; }

        /// <summary>
        /// 类型不匹配字段（"x" 非整数 → 转换异常）
        /// </summary>
        public string Bad { get; set; } = "";

        /// <summary>
        /// 自引用子节点
        /// </summary>
        public AmpSrc? Child { get; set; }
    }

    /// <summary>
    /// 被测目标类型 A — Bad 为 int（与源 string 不匹配）
    /// </summary>
    private class AmpTgt
    {
        /// <summary>
        /// 标识字段
        /// </summary>
        public int Id { get; set; }

        /// <summary>
        /// 目标 int 字段
        /// </summary>
        public int Bad { get; set; }

        /// <summary>
        /// 子节点
        /// </summary>
        public AmpTgt? Child { get; set; }
    }

    /// <summary>
    /// 隔离对照类型 B（独立泛型 ThreadStatic 计数器）
    /// </summary>
    private class BmpSrc
    {
        /// <summary>
        /// 标识字段
        /// </summary>
        public int Id { get; set; }
    }

    /// <summary>
    /// 隔离对照目标类型 B
    /// </summary>
    private class BmpTgt
    {
        /// <summary>
        /// 标识字段
        /// </summary>
        public int Id { get; set; }
    }

    /// <summary>
    /// 同类型对残留不再放大 — 异常路径也经 finally 归还深度
    /// <para>MaxRecursionDepth=5；连续以非法值（Bad 转换失败）对类型对 A 调用 Map：
    /// 每次异常深度都归还，不累积；守卫不应提前触发（单次调用真实深度仅 1，远小于上限 5）。
    /// 原用例断言"残留放大触发守卫"，编码的是缺陷行为（异常后深度永久 +1，累积性故障）；
    /// 该行为已消除，本用例改为验证"不放大 + 正常映射不受误伤"。</para>
    /// </summary>
    [Fact]
    public void RecursionGuard_SameTypePair_NoResidualAmplification_MapSucceeds()
    {
        int original = Mapper.MaxRecursionDepth;
        Mapper.MaxRecursionDepth = 5;
        try
        {
            // 深度 1 的异常调用连续执行，深度不累积，守卫不提前触发
            MapException? guardException = null;
            for (int i = 0; i < Mapper.MaxRecursionDepth + 5; i++)
            {
                var ex = Record.Exception(() =>
                    Mapper.Map<AmpSrc, AmpTgt>(new AmpSrc { Id = 1, Bad = "not-an-int" }));
                Assert.NotNull(ex);

                // 守卫异常（消息含递归深度语义）与转换异常（FormatException 等）区分
                if (ex is MapException me &&
                    (me.Message.Contains("递归", StringComparison.Ordinal) ||
                     me.Message.Contains("recursion", StringComparison.OrdinalIgnoreCase)))
                {
                    guardException = me;
                    break;
                }
            }

            // 不放大实证：残留已消除（异常也配对），守卫不提前触发
            Assert.Null(guardException);

            // 正常映射不受误伤：B 类型对（独立计数器）浅映射 SUCCESS
            var dto = Mapper.Map<BmpSrc, BmpTgt>(new BmpSrc { Id = 9 });
            Assert.NotNull(dto);
            Assert.Equal(9, dto!.Id);
        }
        finally
        {
            Mapper.MaxRecursionDepth = original;
        }
    }

    /// <summary>
    /// 跨类型对隔离 — 类型对 A 的计数不影响类型对 B（泛型 ThreadStatic 独立）
    /// <para>A 连续异常调用之后，B（独立计数器）浅映射 SUCCESS（深度 0），
    /// 证明计数被隔离在各自类型对的 [ThreadStatic] 槽内。</para>
    /// </summary>
    [Fact]
    public void RecursionGuard_CrossTypePair_Isolated_Succeeds()
    {
        int original = Mapper.MaxRecursionDepth;
        Mapper.MaxRecursionDepth = 5;
        try
        {
            // 先对类型对 A 连续触发异常（次数同放大用例）
            for (int i = 0; i < Mapper.MaxRecursionDepth; i++)
            {
                Assert.NotNull(Record.Exception(() =>
                    Mapper.Map<AmpSrc, AmpTgt>(new AmpSrc { Id = 1, Bad = "bad" })));
            }

            // 类型对 B：独立计数器 → 正常 SUCCESS（无残留污染）
            var dto = Mapper.Map<BmpSrc, BmpTgt>(new BmpSrc { Id = 9 });
            Assert.NotNull(dto);
            Assert.Equal(9, dto!.Id);
        }
        finally
        {
            Mapper.MaxRecursionDepth = original;
        }
    }
}
