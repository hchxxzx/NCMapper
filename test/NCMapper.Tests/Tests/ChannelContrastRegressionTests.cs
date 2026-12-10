// AC-12 源生成器/字典通道对照回归 — TB-20261210-01 §2 C3 / 方案书 PD-20261210-01
//
// 目的：防本批 C1（运行时列表方案 B）/ C2（1318 构造器路径）改动误伤「已通通道」。
// 两通道均在本批射程外（方案书 §3 不做什么 3/5：源生成器列表元素路径行为不改；
// 字典通道非同族缺陷显式排除），本文件只断言「现状保持」——不断言任何修复行为
//（负向判据：对照测试不对本批不修通道断言修复）。
//
// 对照通道（方案书 §2.4 通道枚举表）：
//   ① 源生成器列表：GenerationPreparation.PlanElementExpr → RuntimeConvert 兜底
//      ConvertValue（List<string>→List<enum> 逐元素 Enum.Parse ignoreCase）——已通。
//   ② 运行时字典：CollectionCopier.ConvertDictEntry K/V 直接 ConvertValue、无档位闸门
//      （string↔enum 双向本就能转）——已通。
// 载体约定（与 DualEngineSemanticsConformanceTests 同构）：[MapFrom] 目标 DTO 走源生成器
// 注册委托（ModuleInitializer RegisterGenerated）；不标 [MapFrom] 的 DTO 走运行时表达式树。
using NCMapper.Attributes;
using Xunit;

namespace NCMapper.Tests.Tests
{
    /// <summary>对照回归载体枚举（底层值 1/2/3——避免 0 值掩盖静默 default 形态）</summary>
    public enum CcrColor
    {
        /// <summary>红</summary>
        Red = 1,
        /// <summary>绿</summary>
        Green = 2,
        /// <summary>蓝</summary>
        Blue = 3,
    }

    // ===================== ① 源生成器列表载体（List<string>→List<enum>）=====================

    /// <summary>源 — List&lt;string&gt;（源实体侧不参与生成决策）</summary>
    public class CcrTagSource
    {
        /// <summary>字符串集合</summary>
        public List<string>? Tags { get; set; }
    }

    /// <summary>目标 — List&lt;CcrColor&gt;（[MapFrom] 触发源生成器；元素对 string→enum 非注册对
    /// → 内联逐元素 RuntimeConvert，GenerationPreparation.PlanElementExpr 兜底分支）</summary>
    [MapFrom(typeof(CcrTagSource))]
    public class CcrTagGenDto
    {
        /// <summary>枚举集合</summary>
        public List<CcrColor>? Tags { get; set; }
    }

    // ===================== ② 运行时字典载体（K/V string↔enum；均不标 [MapFrom] → 运行时路径）=====================

    /// <summary>字典载体源 — Dictionary&lt;string,string&gt;（V/K string→enum 两格共用源）</summary>
    public class CcrDictSource
    {
        /// <summary>字符串字典</summary>
        public Dictionary<string, string>? Map { get; set; }
    }

    /// <summary>字典载体运行时目标 — Dictionary&lt;string,CcrColor&gt;（V string→enum 格）</summary>
    public class CcrEnumDictRuntimeDto
    {
        /// <summary>枚举值字典</summary>
        public Dictionary<string, CcrColor>? Map { get; set; }
    }

    /// <summary>字典载体源 — Dictionary&lt;string,CcrColor&gt;（V enum→string 格源）</summary>
    public class CcrDictRevSource
    {
        /// <summary>枚举值字典</summary>
        public Dictionary<string, CcrColor>? Map { get; set; }
    }

    /// <summary>字典载体运行时目标 — Dictionary&lt;string,string&gt;（V enum→string 格）</summary>
    public class CcrStrDictRuntimeDto
    {
        /// <summary>字符串字典</summary>
        public Dictionary<string, string>? Map { get; set; }
    }

    /// <summary>字典载体运行时目标 — Dictionary&lt;CcrColor,string&gt;（K string→enum 格；源复用 CcrDictSource）</summary>
    public class CcrDictKeyRuntimeDto
    {
        /// <summary>枚举键字典</summary>
        public Dictionary<CcrColor, string>? Map { get; set; }
    }

    /// <summary>字典载体源 — Dictionary&lt;CcrColor,string&gt;（K enum→string 格源）</summary>
    public class CcrDictKeyRevSource
    {
        /// <summary>枚举键字典</summary>
        public Dictionary<CcrColor, string>? Map { get; set; }
    }

    /// <summary>字典载体运行时目标 — Dictionary&lt;string,string&gt;（K enum→string 格）</summary>
    public class CcrDictKeyRevRuntimeDto
    {
        /// <summary>字符串键字典</summary>
        public Dictionary<string, string>? Map { get; set; }
    }

    /// <summary>
    /// AC-12 对照回归 — 源生成器列表 + 运行时字典 string↔enum 现状保持锁定。
    /// <para>两通道本批不修（射程外），本测试只断言已通现状未因 C1/C2 改动回归。</para>
    /// </summary>
    public class ChannelContrastRegressionTests
    {
        /// <summary>
        /// ① 源生成器列表 List&lt;string&gt;→List&lt;CcrColor&gt;：逐元素 ConvertValue（Enum.Parse ignoreCase）。
        /// <para>该通道已通（RuntimeConvert 兜底），本批射程外；断言锁定现状保持，
        /// 防 C1 运行时列表路由 / C2 构造器路径改动误伤（负向判据：不断言修复）。</para>
        /// </summary>
        [Fact]
        public void SourceGenList_StringToEnum_StillWorks()
        {
            var src = new CcrTagSource { Tags = new List<string> { "Red", "blue", "GREEN" } };
            var dto = Mapper.Map<CcrTagSource, CcrTagGenDto>(src)!;

            Assert.NotNull(dto.Tags);
            Assert.Equal(3, dto.Tags!.Count);
            Assert.Equal(CcrColor.Red, dto.Tags[0]);
            Assert.Equal(CcrColor.Blue, dto.Tags[1]); // 小写输入 → ignoreCase 解析
            Assert.Equal(CcrColor.Green, dto.Tags[2]);
        }

        /// <summary>
        /// ② 运行时字典 K/V string↔enum：ConvertDictEntry 直接 ConvertValue、无档位闸门。
        /// <para>四格现状锁定：V string→enum / V enum→string / K string→enum / K enum→string。
        /// 该通道已通且非同族缺陷，本批射程外；只断言现状保持（负向判据：不断言修复）。</para>
        /// </summary>
        [Fact]
        public void RuntimeDict_StringToEnum_StillWorks()
        {
            // 格1 V string→enum：Dictionary<string,string> → Dictionary<string,CcrColor>
            //（键保持 string 直传；值经 ConvertValue string→enum，取合法枚举名含小写格）
            var v1 = Mapper.Map<CcrDictSource, CcrEnumDictRuntimeDto>(
                new CcrDictSource { Map = new Dictionary<string, string> { ["k1"] = "Red", ["k2"] = "blue" } })!;
            Assert.NotNull(v1.Map);
            Assert.Equal(CcrColor.Red, v1.Map!["k1"]);
            Assert.Equal(CcrColor.Blue, v1.Map["k2"]); // ignoreCase

            // 格2 V enum→string：Dictionary<string,CcrColor> → Dictionary<string,string>
            var v2 = Mapper.Map<CcrDictRevSource, CcrStrDictRuntimeDto>(
                new CcrDictRevSource { Map = new Dictionary<string, CcrColor> { ["c1"] = CcrColor.Red, ["c2"] = CcrColor.Green } })!;
            Assert.NotNull(v2.Map);
            Assert.Equal("Red", v2.Map!["c1"]);
            Assert.Equal("Green", v2.Map["c2"]);

            // 格3 K string→enum：Dictionary<string,string> → Dictionary<CcrColor,string>
            var v3 = Mapper.Map<CcrDictSource, CcrDictKeyRuntimeDto>(
                new CcrDictSource { Map = new Dictionary<string, string> { ["Red"] = "r1", ["blue"] = "b2" } })!;
            Assert.NotNull(v3.Map);
            Assert.Equal("r1", v3.Map![CcrColor.Red]);
            Assert.Equal("b2", v3.Map[CcrColor.Blue]);

            // 格4 K enum→string：Dictionary<CcrColor,string> → Dictionary<string,string>
            var v4 = Mapper.Map<CcrDictKeyRevSource, CcrDictKeyRevRuntimeDto>(
                new CcrDictKeyRevSource { Map = new Dictionary<CcrColor, string> { [CcrColor.Red] = "r1", [CcrColor.Green] = "g2" } })!;
            Assert.NotNull(v4.Map);
            Assert.Equal("r1", v4.Map!["Red"]);
            Assert.Equal("g2", v4.Map["Green"]);
        }
    }
}