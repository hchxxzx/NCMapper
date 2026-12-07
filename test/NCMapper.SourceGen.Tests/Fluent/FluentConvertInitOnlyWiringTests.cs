// 链式 .Convert × init-only 目标接线回归（REQ-20261208 初始化器路径转换器丢弃修复）。
// 缺陷态：PlanInitOnlyExpr 判定链不查 ConverterDeclaringType——init-only 目标（带/不带 required）
// 的链式 .Convert 位发内建兜底表达式（枚举 switch / 直取）或 default 占位（类型不相容组合），
// Map_Cv_* 辅助方法成孤儿（0 调用点）；零编译错误、零运行时异常、业务静默错误值。
// 修复态：表达式化决策层 ConverterCall 分支（镜像语句版 Convert 优先原则）+ 类型门转换器豁免
// （BuildInitOnlyInitializerMembers / BuildRequiredMembersWithDeepCopyFallback 可达集）——
// 初始化器位发射 Map_Cv_* 调用，与非 required 路径 dst.X = Map_Cv_X(src) 对齐。
// 断言口径对齐 dev-7 验收铁证：第 7 位 StopReasonText 出业务中文展示名（非原始成员名）、
// null 样本保留 null（非 ""）、第 5 位 HasVoid 对已作废样本为 true、Map_Cv_* 调用点 > 0。
using System;
using System.Linq;
using System.Reflection;
using NCMapper.SourceGen.Tests.Helpers;
using Xunit;

namespace NCMapper.SourceGen.Tests.Fluent;

public class FluentConvertInitOnlyWiringTests
{
    private const string Shared = """
        using System;
        using NCMapper;
        public enum FciStopSource { Manual, Auto }
        public class FciEntity
        {
            public int Id { get; set; }
            public FciStopSource? StopSource { get; set; }
            public DateTime? VoidedAt { get; set; }
        }
        public static class FciConv
        {
            public static string? StopReasonText(FciStopSource? s) => s switch
            {
                FciStopSource.Manual => "人工停止",
                FciStopSource.Auto => "自动停止",
                _ => null
            };
            public static bool HasVoid(DateTime? d) => d.HasValue;
        }
        """;

    private const string ConfigBody = """
            cfg.For<{0}, {1}>()
               .Member(d => d.Id).From(s => s.Id)
               .Member(d => d.StopReasonText).From(s => s.StopSource)
               .Member(d => d.StopReasonText).Convert(s => FciConv.StopReasonText(s.StopSource))
               .Member(d => d.HasVoid).From(s => s.VoidedAt)
               .Member(d => d.HasVoid).Convert(s => FciConv.HasVoid(s.VoidedAt));
        """;

    // DTO + MapperConfig 模板（__DTO__ / __MOD__ 令牌替换——插值原始串对字面大括号无转义，
    // 令牌法避开 {{}} 歧义；ConfigBody 经 string.Format 注入 {0}/{1}）
    private const string DtoTemplate = """
        public class __DTO__
        {
            public int Id { get; set; }
            public __MOD__ string? StopReasonText { get; init; }
            public __MOD__ bool HasVoid { get; init; }
        }
        [MapperConfig]
        public class __DTO__Mapper
        {
            public static void Configure(FluentMappingConfig cfg)
            {
        __CONFIG__
            }
        }
        """;

    private static string BuildSource(string dtoName, string memberModifiers)
        => (Shared + DtoTemplate)
            .Replace("__DTO__", dtoName)
            .Replace("__MOD__", memberModifiers)
            .Replace("__CONFIG__", string.Format(ConfigBody, "FciEntity", dtoName));

    /// <summary>正向映射方法体截取（IndexOf 首命中 = 主方法；WithAction/Update 重载在后）。</summary>
    private static string ForwardBody(string generatedCode, string methodName)
    {
        var start = generatedCode.IndexOf(methodName + "(", StringComparison.Ordinal);
        Assert.True(start >= 0, $"应生成正向映射方法 {methodName}");
        return generatedCode.Substring(start, Math.Min(2500, generatedCode.Length - start));
    }

    private delegate void FciEntitySetup(Type srcType, object src);

    /// <summary>运行期调用 Map 方法并读回目标成员值。</summary>
    private static Func<string, object?> RunMap(string source, string dtoName, FciEntitySetup setup)
    {
        var asm = TestHelper.CompileWithGeneratorsAndLoad(source, emitRuntimeSnapshot: false);
        var mapperType = asm.GetTypes().Single(t => t.Name == "GeneratedMapper");
        var mapMethod = mapperType.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)
            .Single(m => m.Name == $"Map_FciEntity_To_{dtoName}");
        var srcType = asm.GetType("FciEntity", throwOnError: true)!;
        var src = Activator.CreateInstance(srcType)!;
        setup(srcType, src);
        var dto = mapMethod.Invoke(null, new[] { src });
        return name => dto?.GetType().GetProperty(name)!.GetValue(dto);
    }

    /// <summary>可空枚举源设值（Enum.Parse 按名解析 → 装箱枚举 → SetValue 到 Nullable 属性；null → 源置 null）。</summary>
    private static void SetStopSource(Type srcType, object src, string? stopSourceMember)
    {
        var prop = srcType.GetProperty("StopSource")!;
        var underlying = Nullable.GetUnderlyingType(prop.PropertyType) ?? prop.PropertyType;
        var value = stopSourceMember == null ? null : Enum.Parse(underlying, stopSourceMember);
        prop.SetValue(src, value);
    }

    // ================================================================
    // ① required + init-only：初始化器位接线 Map_Cv_*（用户验收铁证主场景）
    // ================================================================

    [Fact]
    public void RequiredInit_ChainedConvert_InitializerCallsConverter_NotBuiltinFallback()
    {
        var source = BuildSource("FciReqInitDto", "required");
        var result = TestHelper.GenerateMapper(source);
        var body = ForwardBody(result.GeneratedCode, "Map_FciEntity_To_FciReqInitDto");

        // 判据①：Map_Cv_* 调用点 > 0（缺陷态：辅助方法生成但 0 调用点）
        Assert.Contains("Map_Cv_FciReqInitDto_StopReasonText_", body);
        Assert.Contains("Map_Cv_FciReqInitDto_HasVoid_", body);
        // 判据②：内建兜底枚举 switch 不得再占据转换位（缺陷态签名）
        Assert.DoesNotContain("switch { FciStopSource.Manual", body);
        // 判据③：default 占位不得成为转换位终值（缺陷态签名：HasVoid = default(bool)）
        Assert.DoesNotContain("StopReasonText = default", body);
        Assert.DoesNotContain("HasVoid = default", body);
    }

    [Fact]
    public void RequiredInit_ChainedConvert_RuntimeValues_BusinessCorrect()
    {
        var source = BuildSource("FciReqInitDto", "required");

        // 铁证 1（第 7 位）：StopSource=Manual → 「人工停止」（业务展示名，非原始成员名 "Manual"）
        var get1 = RunMap(source, "FciReqInitDto", (t, s) =>
        {
            t.GetProperty("Id")!.SetValue(s, 1);
            SetStopSource(t, s, "Manual");
            t.GetProperty("VoidedAt")!.SetValue(s, null);
        });
        Assert.Equal("人工停止", get1("StopReasonText"));

        // 铁证 2（第 7 位 null 样本）：StopSource=null → 保留 null（非 ""——缺陷态兜底 switch 出 ""）
        var get2 = RunMap(source, "FciReqInitDto", (t, s) =>
        {
            t.GetProperty("Id")!.SetValue(s, 2);
            SetStopSource(t, s, null);
            t.GetProperty("VoidedAt")!.SetValue(s, null);
        });
        Assert.Null(get2("StopReasonText"));

        // 铁证 3（第 5 位）：VoidedAt 已设 → HasVoid=true（缺陷态：default(bool) 占位恒 false）
        var get3 = RunMap(source, "FciReqInitDto", (t, s) =>
        {
            t.GetProperty("Id")!.SetValue(s, 3);
            SetStopSource(t, s, null);
            t.GetProperty("VoidedAt")!.SetValue(s, new DateTime(2026, 12, 1));
        });
        Assert.Equal(true, get3("HasVoid"));

        // 铁证 4（第 5 位未作废样本）：VoidedAt=null → HasVoid=false
        var get4 = RunMap(source, "FciReqInitDto", (t, s) =>
        {
            t.GetProperty("Id")!.SetValue(s, 4);
            SetStopSource(t, s, null);
            t.GetProperty("VoidedAt")!.SetValue(s, null);
        });
        Assert.Equal(false, get4("HasVoid"));
    }

    // ================================================================
    // ② 无 required + init-only：同链同根因（复现实证变体 D——根修复不止 required 面）
    // ================================================================

    [Fact]
    public void PlainInit_ChainedConvert_InitializerCallsConverter_RuntimeCorrect()
    {
        var source = BuildSource("FciPlainInitDto", "");
        var result = TestHelper.GenerateMapper(source);
        var body = ForwardBody(result.GeneratedCode, "Map_FciEntity_To_FciPlainInitDto");

        Assert.Contains("Map_Cv_FciPlainInitDto_StopReasonText_", body);
        Assert.Contains("Map_Cv_FciPlainInitDto_HasVoid_", body);
        Assert.DoesNotContain("switch { FciStopSource.Manual", body);

        var get = RunMap(source, "FciPlainInitDto", (t, s) =>
        {
            t.GetProperty("Id")!.SetValue(s, 1);
            SetStopSource(t, s, "Auto");
            t.GetProperty("VoidedAt")!.SetValue(s, new DateTime(2026, 12, 1));
        });
        Assert.Equal("自动停止", get("StopReasonText"));
        Assert.Equal(true, get("HasVoid"));
    }

    // ================================================================
    // ③ required + 普通 setter（非 init-only）：既有占位+语句覆盖路径不受损（变体 A 回归门）
    // ================================================================

    [Fact]
    public void RequiredSet_ChainedConvert_StatementPathUnchanged_RuntimeCorrect()
    {
        var source = (Shared + """
            public class FciReqSetDto
            {
                public int Id { get; set; }
                public required string? StopReasonText { get; set; }
                public required bool HasVoid { get; set; }
            }
            [MapperConfig]
            public class FciReqSetDtoMapper
            {
                public static void Configure(FluentMappingConfig cfg)
                {
            __CONFIG__
                }
            }
            """).Replace("__CONFIG__", string.Format(ConfigBody, "FciEntity", "FciReqSetDto"));
        var result = TestHelper.GenerateMapper(source);
        var body = ForwardBody(result.GeneratedCode, "Map_FciEntity_To_FciReqSetDto");

        // 语句路径照常发射转换器调用（占位 default + dst.X = Map_Cv_X(src) 覆盖）
        Assert.Contains("Map_Cv_FciReqSetDto_StopReasonText_", body);
        Assert.Contains("Map_Cv_FciReqSetDto_HasVoid_", body);

        var get = RunMap(source, "FciReqSetDto", (t, s) =>
        {
            t.GetProperty("Id")!.SetValue(s, 1);
            SetStopSource(t, s, "Manual");
            t.GetProperty("VoidedAt")!.SetValue(s, new DateTime(2026, 12, 1));
        });
        Assert.Equal("人工停止", get("StopReasonText"));
        Assert.Equal(true, get("HasVoid"));
    }
}