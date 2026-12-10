// 方案 B（运行时列表标量元素路由）回归矩阵 — TB-20261210-01 §2 C1 / 方案书 PD-20261210-01 AC-1/2/3/4/5/6
//
// 载体约定：源实体与运行时目标 DTO 均不标 [MapFrom] → 走运行时表达式树路径
// （GetListExpression 三档分类之前新增的 IsEnumPath 前置闸）。
//
// 修复前的两个误杀形态（回退验证的靶子）：
//   ① List<string>→List<enum>：档2c 混合对抛出 MapConfigurationException；
//   ② List<enum>→List<string>：档1 对象映射委托内 MapperBase.cs:1136 Constant(null, typeof(TSource))
//      对值类型 TSource 非法 → 运行时 ArgumentException；可空孪生 enum?→string 更会静默吞成空串。
using NCMapper.Attributes;
using NCMapper.Tests.Models;
using Xunit;

namespace NCMapper.Tests.Tests
{
    /// <summary>标量元素转换测试用枚举（AC-1/2/3/6 载体）</summary>
    public enum PColor
    {
        /// <summary>红（=1，避免 0 值掩盖"静默 default"缺陷）</summary>
        Red = 1,
        /// <summary>绿</summary>
        Green = 2,
        /// <summary>蓝</summary>
        Blue = 3,
    }

    // ===================== 源实体（AC-1/2/3/6）=====================

    /// <summary>源 — List&lt;string&gt;（AC-1 string→enum / AC-3 string→enum?）</summary>
    public class ScalarStrListSource
    {
        /// <summary>字符串集合</summary>
        public List<string?>? Items { get; set; }
    }

    /// <summary>源 — List&lt;PColor&gt;（AC-2 enum→string / AC-6 enum→int）</summary>
    public class ScalarEnumListSource
    {
        /// <summary>枚举集合</summary>
        public List<PColor>? Items { get; set; }
    }

    /// <summary>源 — List&lt;PColor?&gt;（AC-3 enum?→string）</summary>
    public class ScalarNullableEnumListSource
    {
        /// <summary>可空枚举集合（含 null 元素）</summary>
        public List<PColor?>? Items { get; set; }
    }

    /// <summary>源 — List&lt;int&gt;（AC-6 int→enum 回归）</summary>
    public class ScalarIntListSource
    {
        /// <summary>整数集合</summary>
        public List<int>? Items { get; set; }
    }

    // ===================== 运行时目标 DTO（不标 [MapFrom] → 运行时路径）=====================

    /// <summary>目标 — List&lt;PColor&gt;（AC-1）</summary>
    public class ScalarEnumListDto
    {
        /// <summary>枚举集合</summary>
        public List<PColor>? Items { get; set; }
    }

    /// <summary>目标 — List&lt;string&gt;（AC-2 / AC-3 enum?→string）</summary>
    public class ScalarStrListDto
    {
        /// <summary>字符串集合（含 null 元素）</summary>
        public List<string?>? Items { get; set; }
    }

    /// <summary>目标 — List&lt;PColor?&gt;（AC-3 string→enum?）</summary>
    public class ScalarNullableEnumListDto
    {
        /// <summary>可空枚举集合</summary>
        public List<PColor?>? Items { get; set; }
    }

    /// <summary>目标 — List&lt;int&gt;（AC-6 enum→int）</summary>
    public class ScalarIntListDto
    {
        /// <summary>整数集合</summary>
        public List<int>? Items { get; set; }
    }

    // ===================== 源生成器对照 DTO（AC-4 对照参照，非本卡断言主体）=====================

    /// <summary>
    /// 方案 B 运行时列表标量元素路由回归矩阵（C1 / AC-1/2/3/4/5/6）
    /// </summary>
    public class RuntimeScalarElementConversionTests
    {
        // ===================== AC-1：string→enum（正向 + 负向）=====================

        /// <summary>
        /// AC-1 正向：运行时 List&lt;string&gt;→List&lt;PColor&gt; 映射成功，元素经 Enum.Parse(ignoreCase) 解析
        /// <para>输入混大小写 ["Red","blue"] → [PColor.Red, PColor.Blue]（ignoreCase 生效）。
        /// 修复前：档2c 混合对抛出 MapConfigurationException（回退验证靶子）。</para>
        /// </summary>
        [Fact]
        public void StringToEnum_ValidNames_MapToEnumValues()
        {
            var src = new ScalarStrListSource { Items = ["Red", "blue"] };

            var dto = Mapper.Map<ScalarStrListSource, ScalarEnumListDto>(src)!;

            Assert.NotNull(dto.Items);
            Assert.Equal([PColor.Red, PColor.Blue], dto.Items);
            // 逐元素值断言（明确"不是静默 default"——PColor.Red=1 非 0 值，default 会露馅）
            Assert.Equal(PColor.Red, dto.Items[0]);
            Assert.Equal(PColor.Blue, dto.Items[1]);
        }

        /// <summary>
        /// AC-1 负向：非法枚举名抛 MapException（枚举值不匹配），非静默置 default
        /// <para>TypeConvertHelper.ConvertValue:198-199 走 Enum.Parse → ArgumentException →
        /// :216-222 统一转 MapException（EnumConversionFailedNoMatch）。</para>
        /// </summary>
        [Fact]
        public void StringToEnum_InvalidName_ThrowsMapException()
        {
            var src = new ScalarStrListSource { Items = ["NoSuchMember"] };

            var ex = Assert.Throws<MapException>(
                () => Mapper.Map<ScalarStrListSource, ScalarEnumListDto>(src));

            // 双语容忍断言（先例 RuntimeCollectionDefectsTests.KnownIssueTests：ErrorMessages 按 UICulture 分支）
            Assert.True(
                ex.Message.Contains("枚举值不匹配") || ex.Message.Contains("enum value mismatch"),
                $"Expected bilingual no-match message in: {ex.Message}");
            // 不得是 MapConfigurationException（那是修复前档2c 的构建期误杀形态，语义完全不同）
            Assert.IsNotType<MapConfigurationException>(ex);
        }

        // ===================== AC-2：enum→string =====================

        /// <summary>
        /// AC-2：运行时 List&lt;PColor&gt;→List&lt;string&gt; 映射成功，元素经 ToString
        /// <para>修复前：档1 对象映射委托内 Constant(null, typeof(TSource))（MapperBase.cs:1136）
        /// 对值类型 TSource 非法 → ArgumentException（回退验证靶子）。</para>
        /// </summary>
        [Fact]
        public void EnumToString_UsesToString()
        {
            var src = new ScalarEnumListSource { Items = [PColor.Red, PColor.Blue] };

            var dto = Mapper.Map<ScalarEnumListSource, ScalarStrListDto>(src)!;

            Assert.NotNull(dto.Items);
            Assert.Equal(["Red", "Blue"], dto.Items);
        }

        // ===================== AC-3：可空变体逐格（null 语义）=====================

        /// <summary>
        /// AC-3 可空逐格：string→enum? 与 enum?→string，逐元素写死期望值
        /// <para>string→enum?：["Red", null, "Blue"] → [PColor.Red, null, PColor.Blue]；
        /// enum?→string：[PColor.Red, null, PColor.Blue] → ["Red", null, "Blue"]——
        /// 有值元素必须保留枚举名（修复前基线 ['', &lt;null&gt;, ''] 的有值元素被静默吞成空串，
        /// 不得作为期望）。null 元素 → null（不为空串）。</para>
        /// </summary>
        [Fact]
        public void NullableVariants_PerCellExpected()
        {
            // ① string → enum?
            var strSrc = new ScalarStrListSource { Items = ["Red", null, "Blue"] };
            var enumDto = Mapper.Map<ScalarStrListSource, ScalarNullableEnumListDto>(strSrc)!;

            Assert.NotNull(enumDto.Items);
            Assert.Equal(3, enumDto.Items.Count);
            Assert.Equal(PColor.Red, enumDto.Items[0]);
            Assert.Null(enumDto.Items[1]);
            Assert.Equal(PColor.Blue, enumDto.Items[2]);
            Assert.Equal([PColor.Red, null, PColor.Blue], enumDto.Items);

            // ② enum? → string
            var enumSrc = new ScalarNullableEnumListSource { Items = [PColor.Red, null, PColor.Blue] };
            var strDto = Mapper.Map<ScalarNullableEnumListSource, ScalarStrListDto>(enumSrc)!;

            Assert.NotNull(strDto.Items);
            Assert.Equal(3, strDto.Items.Count);
            Assert.Equal("Red", strDto.Items[0]);
            Assert.Null(strDto.Items[1]);
            Assert.Equal("Blue", strDto.Items[2]);
            Assert.Equal(["Red", null, "Blue"], strDto.Items);
            // 负向：有值元素不得为空串（修复前基线形态）
            Assert.False(string.IsNullOrEmpty(strDto.Items[0]));
            Assert.False(string.IsNullOrEmpty(strDto.Items[2]));
        }

        // ===================== AC-4：对象映射回归（负向·不误杀）=====================

        /// <summary>
        /// AC-4：既有对象映射对 M14ListSource→M14ListRuntimeDto 不受前置闸影响
        /// <para>IsEnumPath 对类元素对返回 false（UnderlyingIsEnum/UnderlyingIsString 均 false），
        /// 仍走档1 委托注册；断言元素数量与逐元素属性值不变。</para>
        /// </summary>
        [Fact]
        public void ObjectMapping_M14List_NotAffectedByEnumGate()
        {
            var src = new M14ListSource { Items = { new M14ItemSource { Id = 11 }, new M14ItemSource { Id = 22 } } };

            var rt = Mapper.Map<M14ListSource, M14ListRuntimeDto>(src)!;

            Assert.NotNull(rt.Items);
            Assert.Equal(2, rt.Items.Count);
            Assert.Equal(11, rt.Items[0].Id);
            Assert.Equal(22, rt.Items[1].Id);
        }

        // ===================== AC-5：用例 7 锁定（负向·不改 string→int）=====================

        /// <summary>
        /// AC-5：List&lt;string&gt;→List&lt;int&gt; 仍抛 MapConfigurationException（消息含「集合元素类型对不可映射」）
        /// <para>IsEnumPath 对 string→int 为 false（目标底层非枚举）→ 前置闸不命中 → 仍落档2c。
        /// 与 RuntimeCollectionDefectsTests.L01_Case07 同一断言口径，本处复锁一次（防本卡回归）。</para>
        /// </summary>
        [Fact]
        public void StringToInt_MixedPair_StillThrowsMapConfigurationException()
        {
            var src = new ScalarStrListSource { Items = ["1", "2"] };

            var ex = Assert.Throws<MapConfigurationException>(
                () => Mapper.Map<ScalarStrListSource, ScalarIntListDto>(src));

            // 双语容忍断言：中文「集合元素类型对（…）不可映射」/ 英文 "Cannot map collection elements"
            Assert.True(
                (ex.Message.Contains("集合元素类型对") && ex.Message.Contains("不可映射"))
                || (ex.Message.Contains("Cannot map collection elements") && ex.Message.Contains("no mapping delegate")),
                $"Expected bilingual mixed-pair message in: {ex.Message}");
        }

        // ===================== AC-6：int↔enum 回归 =====================

        /// <summary>
        /// AC-6：int↔enum 双向元素值与顺序不变（本批"保持正常"格）
        /// <para>List&lt;int&gt;→List&lt;PColor&gt; = [Red, Blue]（1→Red、3→Blue）；
        /// List&lt;PColor&gt;→List&lt;int&gt; = [1, 3]。两者均落档2a/2b（IsEnumPath 双向 false：
        /// 源/目标底层均非 enum↔string 对），行为不受前置闸影响。</para>
        /// </summary>
        [Fact]
        public void IntToEnum_EnumToInt_Regression()
        {
            // int → enum
            var intSrc = new ScalarIntListSource { Items = [1, 3] };
            var enumDto = Mapper.Map<ScalarIntListSource, ScalarEnumListDto>(intSrc)!;

            Assert.NotNull(enumDto.Items);
            Assert.Equal([PColor.Red, PColor.Blue], enumDto.Items);

            // enum → int
            var enumSrc = new ScalarEnumListSource { Items = [PColor.Red, PColor.Blue] };
            var intDto = Mapper.Map<ScalarEnumListSource, ScalarIntListDto>(enumSrc)!;

            Assert.NotNull(intDto.Items);
            Assert.Equal([1, 3], intDto.Items);
        }
    }
}
