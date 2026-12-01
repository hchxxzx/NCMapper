// 浮点饱和路径快照测试（T6 卡——TB-20261201-01 §2.6）
// 背景：.NET 11 把 float/double → sbyte/byte/short/ushort/char 的非检查转换改为饱和
// （官方兼容性说明 https://learn.microsoft.com/en-us/dotnet/core/compatibility/jit/11/fp-to-small-int）。
// 本库真实消费路径是 src/NCMapper/Strategies/ConvertStrategy.cs:104 的
// Convert(sourceProperty, targetItem.PropertyType)——可空条件转换
// （Equal(HasValue, true) 条件 + Expression.Convert 整体窄化 + Default(target) 假分支），
// Expression.Convert 编译为 unchecked conv 指令，因此窄化语义随运行时变化：
//   net10 及以下：unchecked 截断（模运算）——298.0→byte=42、65578.0→short=42
//   net11.0     ：饱和到目标类型边界——298.0→byte=255、65578.0→short=32767
// 注意：Convert.ChangeType 与此零差异（net10/net11 均抛 OverflowException），
// 饱和行为的消费品是 Expression.Convert 可空条件转换路径，不是 Convert.ChangeType。
// 输入值写死（298 mod 256 = 42；65578 mod 65536 = 42），不得换成 70000.0 等
// （70000 mod 65536 = 4464，net10 腿期望值就不是 42 了）。
using System;
using Xunit;

namespace NCMapper.Tests
{
    /// <summary>
    /// double? → 小整型 可空条件转换越界行为快照（T6 卡 §2.6，输入值 captain 双运行时实测写死）
    /// </summary>
    public class ConvertSaturationTests
    {
        // ---------- 测试模型：double? → byte / short（可空→非可空，规则 7 + IsNullableConditional） ----------

        public class SaturationEntity
        {
            public double? FallbackToByte { get; set; }
            public double? FallbackToShort { get; set; }
        }

        public class SaturationDto
        {
            public byte FallbackToByte { get; set; }
            public short FallbackToShort { get; set; }
        }

        /// <summary>
        /// double? = 298.0 → byte：net11 饱和 255；net10 及以下截断（模 256）得 42。
        /// 消费路径：ConvertStrategy.BuildNullableConditionalValue 的 Expression.Convert。
        /// </summary>
        [Fact]
        public void NullableDouble_To_Byte_OutOfRange_Saturates()
        {
            var dto = Mapper.Map<SaturationEntity, SaturationDto>(new SaturationEntity { FallbackToByte = 298.0 });

#if NET11_0_OR_GREATER
            // .NET 11：float/double → 小整型非检查转换改为饱和，298.0 超出 byte 上限 → 钳到 255
            Assert.Equal((byte?)255, dto?.FallbackToByte);
#else
            // .NET 10 及以下：unchecked 窄化按模截断，298 mod 256 = 42
            Assert.Equal((byte?)42, dto?.FallbackToByte);
#endif
        }

        /// <summary>
        /// double? = 65578.0 → short：net11 饱和 32767；net10 及以下截断（模 65536）得 42。
        /// 消费路径：ConvertStrategy.BuildNullableConditionalValue 的 Expression.Convert。
        /// </summary>
        [Fact]
        public void NullableDouble_To_Short_OutOfRange_Saturates()
        {
            var dto = Mapper.Map<SaturationEntity, SaturationDto>(new SaturationEntity { FallbackToShort = 65578.0 });

#if NET11_0_OR_GREATER
            // .NET 11：饱和到 short 上限 32767
            Assert.Equal((short?)32767, dto?.FallbackToShort);
#else
            // .NET 10 及以下：unchecked 窄化按模截断，65578 mod 65536 = 42
            Assert.Equal((short?)42, dto?.FallbackToShort);
#endif
        }

        /// <summary>
        /// 零差异对照：Convert.ChangeType(298.0 → byte) 在 net10 与 net11 都抛 OverflowException。
        /// 饱和行为是 Expression.Convert（unchecked conv 指令）路径独有的运行时变更；
        /// Convert.ChangeType 走 checked 语义，行为不变——CHANGELOG 条目不得写成本 API 变饱和。
        /// </summary>
        [Fact]
        public void NonNullable_ChangeType_To_Byte_OutOfRange_Throws()
        {
            Assert.Throws<OverflowException>(() => Convert.ChangeType(298.0, typeof(byte)));
        }
    }
}
