// 1318 构造器路径集合转换回归矩阵 — TB-20261210-01 §2 C2 / 方案书 PD-20261210-01 AC-7/8/9
//
// 缺陷形态（修复前）：record 目标的「集合→集合」构造器实参被标量回退误杀——
//   源生成器 3 发射点（Mapping.cs 顶层 record 主路 / Collections.cs 集合元素内联路 /
//   CodeGenerator.cs 显式绑定路）对非标量对一律退回 ConvertValue<List<...>> 直转 → 抛 MapException；
//   运行时 MapperBase.BuildConstructorArgs 判 IsCtorArgConvertible 对集合对不兼容 →
//   抛 MapConfigurationException。修复后：enum-path 元素对（string↔enum，含可空底层视图）
//   走逐元素转换管线（与 C1 方案 B 运行时列表同语义）；非 enum-path 集合对仍抛（负向锁定）。
//
// 载体约定：
//   AC-7 record 源生成器：目标 record 标 [MapFrom]（生成通道）——构造器实参由
//     CodeGenerator.Mapping.BuildConstructorArgs 顶层 record 主路发射（AC-7 载体）。
//   AC-8 record 运行时：目标 record 不标 [MapFrom] → MapperBase.BuildConstructorArgs 表达式树路。
//   隔离范式（经验 #60/#201）：[Collection("GlobalConfigState")] + 构造器/Dispose 双清；
//     record 全 public（生成器 NCMAP011 拦 private——AuditRedTests_H1 先例）。
using System.Reflection;
using NCMapper;
using NCMapper.Attributes;
using NCMapper.Runtime;
using Xunit;

namespace NCMapper.Tests.Tests
{
    // PColor 枚举复用 RuntimeScalarElementConversionTests.cs（C1 落地的同族载体，
    // 底层值 1/2/3——避免 0 值掩盖静默 default 形态）——1318 与方案 B 语义对齐共用同一载体。

    // ===================== AC-7 载体：record 源生成器（[MapFrom] 生成通道）=====================

    /// <summary>AC-7 源 — List&lt;string&gt; 属性</summary>
    public class RecEnumSrc
    {
        /// <summary>字符串集合</summary>
        public List<string>? Items { get; set; }
    }

    /// <summary>
    /// AC-7 目标 record — List&lt;PColor&gt; 构造参数（[MapFrom] → 生成通道顶层 record 主路）
    /// </summary>
    /// <param name="Name">名称（同型标量构参——AC-9① 回归共用）</param>
    /// <param name="Items">枚举集合构参（string→enum 元素对）</param>
    [MapFrom(typeof(RecEnumSrc))]
    public record RecEnumGenDto(string Name, List<PColor>? Items);

    /// <summary>
    /// AC-7 对照目标 record — 构参同型 List&lt;string&gt;（集合同型直连，不进逐元素管线——
    /// 判据链同型直连优先；锁定既有直连产物形态不被 1318 改动）
    /// </summary>
    /// <param name="Items">字符串集合构参（同型）</param>
    [MapFrom(typeof(RecEnumSrc))]
    public record RecStrGenDto(List<string>? Items);

    // ===================== AC-8 载体：record 运行时（不标 [MapFrom]）=====================

    /// <summary>AC-8 源 — List&lt;int&gt; 属性</summary>
    public class RecIntSrc
    {
        /// <summary>整数集合</summary>
        public List<int>? Items { get; set; }
    }

    /// <summary>AC-8 源 — List&lt;string&gt; 属性（AC-9② 非 enum-path 集合负向载体）</summary>
    public class RecStrIntSrc
    {
        /// <summary>字符串集合</summary>
        public List<string>? Items { get; set; }
    }

    /// <summary>
    /// AC-8 目标 record — List&lt;PColor&gt; 构造参数（不标 [MapFrom] → 运行时表达式树路）
    /// </summary>
    /// <param name="Items">枚举集合构参（int→enum 元素对）</param>
    public record RecEnumRuntimeDto(List<PColor>? Items);

    /// <summary>
    /// AC-9② 目标 record — List&lt;int&gt; 构造参数（不标 [MapFrom] → 运行时表达式树路；
    /// 源 List&lt;string&gt; → 构参 List&lt;int&gt; 非 enum-path，锁定仍抛 MapConfigurationException）
    /// </summary>
    /// <param name="Items">整数集合构参（string→int 非 enum-path）</param>
    public record RecIntRuntimeDto(List<int>? Items);

    // ===================== F1-b 负向锁载体：enum→enum（两不同枚举）构造器路（用户 2026-12-11 裁决 b）=====================

    /// <summary>第二枚举（与 PColor 底层值不同）——F1-b enum→enum 构造器路负向锁载体</summary>
    public enum PKind
    {
        /// <summary>默认</summary>
        None = 0,
        /// <summary>Alpha</summary>
        Alpha = 1,
        /// <summary>Beta</summary>
        Beta = 2,
    }

    /// <summary>F1-b 源 — List&lt;PColor&gt; 属性</summary>
    public class RecColorListSrc
    {
        /// <summary>枚举集合</summary>
        public List<PColor>? Items { get; set; }
    }

    /// <summary>
    /// F1-b 目标 record — List&lt;PKind&gt; 构造参数（不标 [MapFrom] → 运行时表达式树路；
    /// PColor→PKind 两不同枚举，双闸放行入逐元素管线 → InvalidCastException，负向锁现状）
    /// </summary>
    /// <param name="Items">枚举集合构参（enum→enum 元素对）</param>
    public record RecKindListRuntimeDto(List<PKind>? Items);

    // ===================== 发射点 3 载体：Fluent MapCtorParam 显式绑定（TryBuildBoundConstructorArg 路）=====================

    /// <summary>发射点 3 源 — List&lt;string&gt; 属性（形参名与源属性名不同构 → 必须显式绑定）</summary>
    public class RecBoundSrc
    {
        /// <summary>字符串集合（构参形参名 Tags——按名匹配不命中，走显式绑定路）</summary>
        public List<string>? Colors { get; set; }
    }

    /// <summary>
    /// 发射点 3 目标 record — List&lt;PColor&gt; 构造参数（[MapperConfig] Fluent 通道承载绑定；
    /// Fluent 通道与 [MapFrom] 对同对互斥（NCMAP_F11），故本载体走纯 Fluent 通道——
    /// 生成器经 [MapperConfig] 扫描 .MapCtorParam 绑定表物化 CtorParamBindings 进 TypeRef.Constructors）
    /// </summary>
    /// <param name="Tags">枚举集合构参（显式绑定 string→enum 元素对）</param>
    public record RecBoundGenDto(List<PColor>? Tags);

    /// <summary>
    /// 发射点 3 绑定配置 — [MapperConfig] .MapCtorParam("tags", s => s.Colors)
    /// <para>Fluent 通道（与 [MapFrom] 对同对互斥，NCMAP_F11——纯 Fluent 承载）；绑定形参名 tags
    /// 与源属性 Colors 不同构 → 实参必经 TryBuildBoundConstructorArg 显式绑定路。</para>
    /// </summary>
    [MapperConfig]
    internal class RecBoundMapper
    {
        public static void Configure(FluentMappingConfig cfg)
            => cfg.For<RecBoundSrc, RecBoundGenDto>()
                  .MapCtorParam("tags", s => s.Colors);
    }

    /// <summary>
    /// 1318 构造器路径集合转换回归（C2 / AC-7/8/9）
    /// </summary>
    [Collection("GlobalConfigState")]
    public class RecordCtorCollectionTests : IDisposable
    {
        public RecordCtorCollectionTests()
        {
            // 注册表复位到「模块加载态」再清生成缓存（同 FluentSourceGenNestedPropertyTests 隔离范式）：
            // Clear 清掉本类生成注册后，Initialize 把真实产物条目恢复回注册表——
            // AC-7 用例须走生成通道（CoreFunc 注册），AC-8 用例不标 [MapFrom] 恒走运行时路。
            RuntimeSnapshotStore.Clear();
            Mapper.ClearCache();
            RuntimeSnapshotMetadataInitializer.Initialize();
        }

        public void Dispose()
        {
            RuntimeSnapshotStore.Clear();
            Mapper.ClearCache();
        }

        // ===================== AC-7：record 源生成器（双路验证：运行期值 + 生成文本）=====================

        /// <summary>
        /// AC-7①：record 目标 List&lt;string&gt;→List&lt;PColor&gt; 构造器实参映射成功（源生成器路），
        /// 输出 = [PColor.Red, PColor.Blue]（Enum.Parse ignoreCase——"blue"→Blue）。
        /// <para>修复前：3 发射点标量回退 ConvertValue&lt;List&lt;string&gt;, List&lt;PColor&gt;&gt; 直转
        /// → 抛 MapException；漏改任一发射点本用例变红（负向·三发射点齐改的断言载体）。</para>
        /// </summary>
        [Fact]
        public void TopLevelRecord_StringToEnum_SourceGen()
        {
            var src = new RecEnumSrc { Items = ["Red", "blue"] };

            var dto = Mapper.Map<RecEnumSrc, RecEnumGenDto>(src)!;

            Assert.NotNull(dto);
            Assert.NotNull(dto!.Items);
            Assert.Equal([PColor.Red, PColor.Blue], dto.Items);
            // 逐元素值断言（PColor.Red=1 / Blue=3 非 0 值——静默 default 会露馅）
            Assert.Equal(PColor.Red, dto.Items[0]);
            Assert.Equal(PColor.Blue, dto.Items[1]);
        }

        /// <summary>
        /// AC-7②：生成文本断言——EmitCompilerGeneratedFiles=true 产物 .g.cs 中，
        /// AC-7 载体构造实参为集合逐元素转换形态（List 构造 + Enumerable.Select + 元素级
        /// ConvertValue&lt;string, PColor&gt;），且不含 ConvertValue&lt;System.Collections.Generic.List&lt;
        /// 直转（负向 grep 命中数 = 0）。
        /// <para>双路验证（经验 #1253）：防「碰巧对」误判——运行期值对、但生成代码仍是
        /// 标量直转形态的假通过。</para>
        /// </summary>
        [Fact]
        public void TopLevelRecord_GeneratedText_UsesElementPipeline()
        {
            var code = LoadGeneratedMapperCode();

            // 正向：AC-7 载体实参为逐元素转换形态（缩进 12 空格——顶层 record 主路发射位）
            Assert.Contains(
                "var dst = new NCMapper.Tests.Tests.RecEnumGenDto(null, src.Items == null ? null : new System.Collections.Generic.List<NCMapper.Tests.Tests.PColor>(System.Linq.Enumerable.Select(src.Items, _e => NCMapper.TypeConvertHelper.ConvertValue<string, NCMapper.Tests.Tests.PColor>(_e)!)));",
                code);

            // 负向：生成文本不得出现 List 集合直转形态（grep 命中数 = 0）
            var hits = CountOccurrences(code, "ConvertValue<System.Collections.Generic.List");
            Assert.Equal(0, hits);
        }

        /// <summary>
        /// AC-7 对照：集合同型构参（List&lt;string&gt;→List&lt;string&gt;）维持同型直连形态，
        /// 不进逐元素管线（判据链同型直连优先——1318 前置闸不拦截同型直连）。
        /// </summary>
        [Fact]
        public void TopLevelRecord_SameTypeListCtorArg_DirectAssignment()
        {
            var src = new RecEnumSrc { Items = ["a", "b"] };

            var dto = Mapper.Map<RecEnumSrc, RecStrGenDto>(src)!;

            Assert.NotNull(dto.Items);
            Assert.Equal(["a", "b"], dto.Items);
        }

        // ===================== AC-8：record 运行时（MapperBase.BuildConstructorArgs 路）=====================

        /// <summary>
        /// AC-8：record 目标 List&lt;int&gt;→List&lt;PColor&gt; 构造器实参映射成功（运行时表达式树路），
        /// 输出 = [PColor.Red, PColor.Blue]。
        /// <para>修复前：IsCtorArgConvertible 对集合对判不兼容 → 抛 MapConfigurationException；
        /// 漏改运行时 BuildConstructorArgs 本用例变红。</para>
        /// </summary>
        [Fact]
        public void RecordRuntime_IntToEnum_Runtime()
        {
            var src = new RecIntSrc { Items = [1, 3] };

            var dto = Mapper.Map<RecIntSrc, RecEnumRuntimeDto>(src)!;

            Assert.NotNull(dto);
            Assert.NotNull(dto!.Items);
            Assert.Equal([PColor.Red, PColor.Blue], dto.Items);
            // 逐元素值断言（int→enum 经 ConvertValue 数值→枚举 checked 语义）
            Assert.Equal(PColor.Red, dto.Items[0]);
            Assert.Equal(PColor.Blue, dto.Items[1]);
        }

        // ===================== AC-9①：标量构造实参不变（负向·回归，见 CtorArgCompatibilityTests 6 条）=====================

        /// <summary>
        /// 发射点 3：Fluent MapCtorParam 显式绑定集合构参（TryBuildBoundConstructorArg 路）——
        /// record 目标 List&lt;string&gt;→List&lt;PColor&gt; 构造器实参映射成功，输出 = [PColor.Red, PColor.Blue]。
        /// <para>形参名 tags 与源属性名 Colors 不同构（按名匹配不命中）→ 实参必经显式绑定路；
        /// 漏改发射点 3（TryBuildBoundConstructorArg 未接 1318 管线）本用例变红
        ///（修复前形态：ConvertValue&lt;List&lt;string&gt;, List&lt;PColor&gt;&gt; 标量直转抛 MapException）。</para>
        /// </summary>
        [Fact]
        public void BoundCtorParam_StringToEnum_SourceGen()
        {
            var src = new RecBoundSrc { Colors = ["Red", "blue"] };

            var dto = Mapper.Map<RecBoundSrc, RecBoundGenDto>(src)!;

            Assert.NotNull(dto);
            Assert.NotNull(dto!.Tags);
            Assert.Equal([PColor.Red, PColor.Blue], dto.Tags);
        }

        // ===================== AC-9①：标量构造实参不变（负向·回归，见 CtorArgCompatibilityTests 6 条）=====================

        /// <summary>
        /// AC-9① 复锁（本卡内联一条）：标量 string→enum 构造实参仍抛 MapConfigurationException
        ///（审计 A1 锁定语义——IsCtorArgConvertible 对标量对精确化判不兼容；1318 集合管线
        /// 只拦「集合→集合」元素对，标量对不进本管线、行为不变）。
        /// <para>完整 6 条矩阵由 CtorArgCompatibilityTests 承载（verify 命令一并跑）；
        /// CtorArgSrc/CtorArgEnumPerson 复用该文件夹具（同族载体零复制）。</para>
        /// </summary>
        [Fact]
        public void ScalarCtorArg_StringToEnum_StillThrows()
        {
            var source = new global::NCMapper.Tests.Tests.CtorArgCompatibilityTests.CtorArgSrc { Name = "Test", Age = "25", Color = "Red" };

            var ex = Assert.Throws<MapConfigurationException>(
                () => Mapper.Map<global::NCMapper.Tests.Tests.CtorArgCompatibilityTests.CtorArgSrc,
                    global::NCMapper.Tests.Tests.CtorArgCompatibilityTests.CtorArgEnumPerson>(source));
            Assert.Contains("Color", ex.Message);
        }

        // ===================== AC-9②：非 enum-path 集合构造实参仍抛（负向·锁定）=====================

        /// <summary>
        /// AC-9②：非 enum-path 集合构造实参（源属性 List&lt;string&gt; → 构造参数 List&lt;int&gt;）
        /// 仍抛 MapConfigurationException + 消息上下文（源属性类型/参数类型）。
        /// <para>锁定语义：1318 前置闸只放行 IsEnumPath 元素对；string→int 非 enum-path
        /// → 不命中 → IsCtorArgConvertible 判不兼容 → 抛（与 C1 用例 7「集合元素类型对
        /// 不可映射」同族负向，双闸窄口径不改泛化行为）。</para>
        /// </summary>
        [Fact]
        public void NonEnumPathCtorArg_ListStringToListInt_Throws()
        {
            var src = new RecStrIntSrc { Items = ["1", "2"] };

            var ex = Assert.Throws<MapConfigurationException>(
                () => Mapper.Map<RecStrIntSrc, RecIntRuntimeDto>(src));

            // 消息上下文：源属性/参数类型（B1 消息形态——srcType.Name 对集合类型为 List`1）
            Assert.Contains(nameof(RecStrIntSrc), ex.Message);
            Assert.Contains(nameof(RecIntRuntimeDto), ex.Message);
            Assert.Contains("Items", ex.Message);
        }

        // ===================== F1-b 负向锁：enum→enum 构造器路（用户 2026-12-11 裁决 b）=====================

        /// <summary>
        /// F1-b 负向锁：enum→enum（两不同枚举 PColor→PKind）构造实参仍抛——钉住
        /// MapException（映射期，内层 InvalidCastException）。
        /// <para>口径（C4 复审 F1，用户 2026-12-11 裁决 b；异常类型以 F1-b 实测为准）：
        /// 1318 双闸「双值类型」臂放行 enum→enum 元素对（两端皆值类型）入逐元素管线；
        /// 修复前该对被 IsCtorArgConvertible 判不兼容 → 抛 MapConfigurationException（构建期
        /// 带类型上下文），修复后 → 经 TypeConvertHelper.ConvertValue（:181）抛 MapException
        /// （映射期），内层 InvalidCastException（枚举不可直接互转）——与列表路一致（同
        /// ConvertValue 路径），「同一元素对两路结果一致」（AC-8 强制双闸）的必然结果。
        /// 本用例锁定现状、防契约静默漂移。注：C4 复审 F1 原文「InvalidCastException」系
        /// 内层异常，实测顶层为 MapException，本用例以实测为准。</para>
        /// </summary>
        [Fact]
        public void EnumToEnumCtorArg_ThrowsMapException()
        {
            var src = new RecColorListSrc { Items = [PColor.Red, PColor.Blue] };

            var ex = Assert.Throws<MapException>(
                () => Mapper.Map<RecColorListSrc, RecKindListRuntimeDto>(src));
            // 双层契约：顶层 MapException（映射期）+ 内层 InvalidCastException（枚举不可直接互转）
            Assert.IsType<InvalidCastException>(ex.InnerException);
        }

        // ===================== 生成产物读取辅助（真实构建产物 = 权威输出）=====================

        /// <summary>
        /// 读 NCMapper.Tests 工程真实构建产物（EmitCompilerGeneratedFiles=true 落
        /// obj/Generated 的 NCMapper_Generated_GeneratedMapper.g.cs）——
        /// 与 SourceGenEmissionShapeTests.LoadGeneratedCode 同口径（真实编译下的权威输出）。
        /// </summary>
        private static string LoadGeneratedMapperCode()
        {
            var projectRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../.."));
            var genFile = Path.Combine(
                projectRoot,
                "obj/Generated/NCMapper.SourceGen/NCMapper.SourceGen.NCMapperSourceGenerator/NCMapper_Generated_GeneratedMapper.g.cs");
            Assert.True(File.Exists(genFile),
                $"生成产物不存在：{genFile}（NCMapper.Tests.csproj 的 SourceGen Analyzer 引用缺失或被总开关关闭）");
            return File.ReadAllText(genFile);
        }

        /// <summary>子串计数（负向 grep 命中数断言用）——IndexOf 起始位递进（REQ-20261211-08 修复：
        /// 原形态 IndexOf 未带起始偏移，命中 ≥1 次时 idx 回写后仍从 0 重扫同一命中 → 死循环；
        /// 基线未触发仅因 :202 为负向断言期望 0 命中。修复后计数语义不变（非重叠子串计数），
        /// 与 RecordCtorCollectionTests.D2NegativeLock.cs 同名辅助同口径。
        /// 空模式短路（repair-round-2，t4 评审 F5）：IndexOf("", idx) 恒返回 idx、idx += 0 不前进 →
        /// 空模式死循环（修复前后同缺陷、非本卡引入）；入口短路返回 0，边界用例 CountOccurrences_EmptyPattern_ReturnsZero_NoHang 锁定）</summary>
        private static int CountOccurrences(string text, string pattern)
        {
            if (string.IsNullOrEmpty(pattern)) return 0;
            var count = 0;
            var idx = 0;
            while ((idx = text.IndexOf(pattern, idx, StringComparison.Ordinal)) >= 0)
            {
                count++;
                idx += pattern.Length;
            }
            return count;
        }

        /// <summary>
        /// CountOccurrences 边界锁定（repair-round-2，t4 评审 F5）：空模式返回 0 且不死循环——
        /// 原形态（含起始偏移修复后）IndexOf("", idx) 恒返回 idx、idx += 0 不前进 → 死循环；
        /// 方法入口空模式短路为修复。私有辅助——反射直调锁边界（不改变辅助可见性面）。
        /// </summary>
        [Fact]
        public void CountOccurrences_EmptyPattern_ReturnsZero_NoHang()
        {
            var method = typeof(RecordCtorCollectionTests).GetMethod(
                nameof(CountOccurrences), BindingFlags.NonPublic | BindingFlags.Static);
            Assert.NotNull(method);
            // 空模式 × 非空文本 / 空模式 × 空文本——均短路返回 0（死循环即超时变红）
            Assert.Equal(0, method!.Invoke(null, new object[] { "abc", "" }));
            Assert.Equal(0, method.Invoke(null, new object[] { "", "" }));
        }
    }
}
