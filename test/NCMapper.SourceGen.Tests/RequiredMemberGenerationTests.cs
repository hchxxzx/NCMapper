using System;
using System.Reflection;
using Microsoft.CodeAnalysis;
using NCMapper.SourceGen.Tests.Helpers;
using Xunit;

namespace NCMapper.SourceGen.Tests;

/// <summary>
/// C# 11 required 成员端到端回归测试——锁住 CS9035 修复行为。
/// <para>覆盖矩阵：</para>
/// <list type="bullet">
/// <item>required + 普通 set — 映射后 required 成员是源值，非默认值</item>
/// <item>required + init-only — 值正确填充（绕行方案 [SetsRequiredMembers] 会丢 init-only 值）</item>
/// <item>required + 非简单赋值（Convert）— 生成代码可编译且值正确</item>
/// <item>DeepCopy 对含 required 成员类型生成正确初始化器且编译通过</item>
/// <item>required + init-only + [Convert]（CS1912 回归——无参构造类迫使走分支②的触发器）</item>
/// <item>[MapIgnore(Direction)] × required 三向（Both/ToDto 占位终值 + NCMAP048 可观测；
/// ToEntity 正向守门——防「一刀切」把该拷贝的也干掉）</item>
/// <item>F4（W-5）类型兼容维度：类型不相容占位（int→Guid）/ [Convert] 转换器生效（int→string）/
/// 可空源直取门（int?→int）/ 非 required 同形态守门</item>
/// </list>
/// <para>核心断言：生成代码 0 编译错误（缺陷态 CS9035/CS1912）+ 运行时值正确。</para>
/// </summary>
public class RequiredMemberGenerationTests
{
    /// <summary>
    /// 场景 1：required + 普通 set 目标——
    /// 生成代码应编译通过（缺陷态 CS9035），映射后 required 成员等于源值。
    /// </summary>
    [Fact]
    public void RequiredSettableProperty_MappingCompiles_AndValueIsCorrect()
    {
        var source = """
            using NCMapper.Attributes;
            public class ReqSrc1
            {
                public string Name { get; set; } = "";
                public int Age { get; set; }
            }
            [MapFrom(typeof(ReqSrc1))]
            public class ReqTgt1
            {
                public required string Name { get; set; }
                public required int Age { get; set; }
            }
            """;

        // 编译零错误（缺陷态：CS9035 — required 成员未在对象初始化器中赋值）
        var errors = EmitErrorIds(source);
        Assert.DoesNotContain("CS9035", errors);

        // 运行时值正确
        var asm = TestHelper.CompileWithGeneratorsAndLoad(source, emitRuntimeSnapshot: false);
        var mapperType = asm.GetTypes().Single(t => t.Name == "GeneratedMapper");
        var mapMethod = mapperType.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)
            .Single(m => m.Name == "Map_ReqSrc1_To_ReqTgt1");

        var srcType = asm.GetType("ReqSrc1", throwOnError: true)!;
        var src = Activator.CreateInstance(srcType)!;
        srcType.GetProperty("Name")!.SetValue(src, "Alice");
        srcType.GetProperty("Age")!.SetValue(src, 42);

        var dto = mapMethod.Invoke(null, new[] { src })!;
        Assert.Equal("Alice", dto.GetType().GetProperty("Name")!.GetValue(dto));
        Assert.Equal(42, dto.GetType().GetProperty("Age")!.GetValue(dto));
    }

    /// <summary>
    /// 场景 2：required + init-only 目标——
    /// 重点验证值真的填充了（绕行方案 [SetsRequiredMembers] 会导致 init-only 丢值）。
    /// </summary>
    [Fact]
    public void RequiredInitOnlyProperty_MappingCompiles_AndValueIsCorrect()
    {
        var source = """
            using NCMapper.Attributes;
            public class ReqSrc2
            {
                public string Title { get; set; } = "";
                public int Count { get; set; }
            }
            [MapFrom(typeof(ReqSrc2))]
            public class ReqTgt2
            {
                public required string Title { get; init; }
                public required int Count { get; init; }
            }
            """;

        var errors = EmitErrorIds(source);
        Assert.DoesNotContain("CS9035", errors);

        var asm = TestHelper.CompileWithGeneratorsAndLoad(source, emitRuntimeSnapshot: false);
        var mapperType = asm.GetTypes().Single(t => t.Name == "GeneratedMapper");
        var mapMethod = mapperType.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)
            .Single(m => m.Name == "Map_ReqSrc2_To_ReqTgt2");

        var srcType = asm.GetType("ReqSrc2", throwOnError: true)!;
        var src = Activator.CreateInstance(srcType)!;
        srcType.GetProperty("Title")!.SetValue(src, "Hello");
        srcType.GetProperty("Count")!.SetValue(src, 99);

        var dto = mapMethod.Invoke(null, new[] { src })!;
        // 关键断言：init-only + required 必须是源值，不能是默认值（缺陷绕行 [SetsRequiredMembers] 会丢值）
        Assert.Equal("Hello", dto.GetType().GetProperty("Title")!.GetValue(dto));
        Assert.Equal(99, dto.GetType().GetProperty("Count")!.GetValue(dto));
    }

    /// <summary>
    /// 场景 3：required + 非简单赋值（Convert 转换）——
    /// 非简单赋值的 required 成员须进入对象初始化器（最易漏的分支）。
    /// 用 [Convert] 特性（T1 单值模板），类型差异触发转换逻辑，
    /// 验证 required 成员即使不是简单赋值也能正确初始化（CS9035 不触发）。
    /// </summary>
    [Fact]
    public void RequiredProperty_WithConvert_MappingCompiles_AndValueIsCorrect()
    {
        var source = """
            using NCMapper.Attributes;

            public class ReqSrc3
            {
                public int Value { get; set; }
            }

            public static class ReqConv3
            {
                public static string Convert(int v) => $"VAL-{v}";
            }

            [MapFrom(typeof(ReqSrc3))]
            public class ReqTgt3
            {
                [Convert(typeof(ReqConv3), nameof(ReqConv3.Convert))]
                public required string Value { get; set; }
            }
            """;

        var errors = EmitErrorIds(source);
        // 核心断言：required + Convert 不触发 CS9035（缺陷态：非简单赋值的 required 成员漏进初始化器）
        Assert.DoesNotContain("CS9035", errors);

        var asm = TestHelper.CompileWithGeneratorsAndLoad(source, emitRuntimeSnapshot: false);
        var mapperType = asm.GetTypes().Single(t => t.Name == "GeneratedMapper");
        var mapMethod = mapperType.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)
            .Single(m => m.Name == "Map_ReqSrc3_To_ReqTgt3");

        var srcType = asm.GetType("ReqSrc3", throwOnError: true)!;
        var src = Activator.CreateInstance(srcType)!;
        srcType.GetProperty("Value")!.SetValue(src, 7);

        var dto = mapMethod.Invoke(null, new[] { src })!;
        // 非简单赋值的 required 成员必须有正确转换结果
        Assert.Equal("VAL-7", dto.GetType().GetProperty("Value")!.GetValue(dto));
    }

    /// <summary>
    /// 场景 4：DeepCopy 对含 required 成员的类型——
    /// 深拷贝生成代码应编译通过（CS9035），且使用对象初始化器承载 required 成员。
    /// </summary>
    [Fact]
    public void DeepCopy_OfRequiredMemberType_Compiles_AndUsesObjectInitializer()
    {
        var source = """
            using NCMapper.Attributes;
            public class ReqDcSrc
            {
                public string Name { get; set; } = "";
                public int Score { get; set; }
            }
            [MapFrom(typeof(ReqDcSrc))]
            public class ReqDcDto
            {
                public required string Name { get; set; }
                public required int Score { get; set; }
            }
            """;

        // 编译零错误（缺陷态：CS9035）
        var errors = EmitErrorIds(source);
        Assert.DoesNotContain("CS9035", errors);

        // 生成 DeepCopy 方法
        var result = TestHelper.GenerateMapper(source);
        Assert.True(result.Methods.ContainsKey("DeepCopy_ReqDcDto"),
            "含 required 成员的类型应生成 DeepCopy 方法");
        var dcBody = result.Methods["DeepCopy_ReqDcDto"][0].Body;

        // 应有对象初始化器形态（非裸 new T() ）—— required 成员必须在初始化器中出现
        // 验证：new ReqDcDto 后跟 { （即对象初始化器）
        Assert.Contains("new ReqDcDto", dcBody);
        Assert.Contains("Name =", dcBody);
        Assert.Contains("Score =", dcBody);
    }

    /// <summary>
    /// 场景 5（review-3 CS1912 回归）：无参构造类 + required init-only 成员 + 任一 [Convert] 成员——
    /// 该组合迫使映射走分支②（构造器路径 + initOnlyMembers 对象初始化器），
    /// 曾经生成 new T { Name = x, Name = x } 双发 CS1912。
    /// 断言：编译通过（CS1912 本身即断言）+ 运行期 required init-only 成员填了源值。
    /// </summary>
    [Fact]
    public void RequiredInitOnly_WithAnyConvertMember_Branch2_Compiles_AndValueIsCorrect()
    {
        var source = """
            using NCMapper.Attributes;

            public class RmCs1912Source
            {
                public string Name { get; set; } = "";
                public string NumText { get; set; } = "";
            }

            public static class RmCs1912Conv
            {
                public static int ToInt(string s) => int.TryParse(s, out var v) ? v : 0;
            }

            [MapFrom(typeof(RmCs1912Source))]
            public class RmCs1912Target
            {
                public required string Name { get; init; }
                [Convert(typeof(RmCs1912Conv), nameof(RmCs1912Conv.ToInt))]
                public int Num { get; set; }
            }
            """;

        // 断言①：编译零错误（缺陷态：CS1912「成员初始化重复」）
        var errors = EmitErrorIds(source);
        Assert.DoesNotContain("CS1912", errors);
        Assert.DoesNotContain("CS9035", errors);

        // 断言②：运行期 required init-only 成员是源值（不是 null/空）。
        // 注：Num 无同名源属性（源为 NumText）且无绑定声明 → 转换器收 default（值为 0）——
        // 本用例锁的是 CS1912 回归与 required init-only 取值，不断言转换值本身。
        var asm = TestHelper.CompileWithGeneratorsAndLoad(source, emitRuntimeSnapshot: false);
        var mapperType = asm.GetTypes().Single(t => t.Name == "GeneratedMapper");
        var mapMethod = mapperType.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)
            .Single(m => m.Name == "Map_RmCs1912Source_To_RmCs1912Target");

        var srcType = asm.GetType("RmCs1912Source", throwOnError: true)!;
        var src = Activator.CreateInstance(srcType)!;
        srcType.GetProperty("Name")!.SetValue(src, "kept");

        var dto = mapMethod.Invoke(null, new[] { src })!;
        Assert.Equal("kept", dto.GetType().GetProperty("Name")!.GetValue(dto));
    }

    /// <summary>
    /// 场景 6（review-1 三向守门）：[MapIgnore] × required × init-only 的方向矩阵——
    /// Both/ToDto 正向 → 占位终值（不拷贝）且发 NCMAP048 Info；ToEntity 正向 → 必须等于源值
    ///（第 4 条是防「一刀切 HasMapIgnore」的守门测试：修过头 = 从「多拷」缺陷变「少拷」缺陷）。
    /// </summary>
    [Theory]
    [InlineData(0, false, "NCMAP048")] // Both → 占位终值
    [InlineData(1, false, "NCMAP048")] // ToDto（正向）→ 占位终值
    [InlineData(2, true, null)]        // ToEntity（正向）→ 等于源值，不忽略
    public void MapIgnoreDirection_OnRequiredInitOnly_PositiveMapping_Matrix(int direction, bool expectSourceValue, string? expectedDiagnosticId)
    {
        var attr = direction switch { 0 => "[NCMapper.Attributes.MapIgnore]", 1 => "[NCMapper.Attributes.MapIgnore(NCMapper.Attributes.Direction.ToDto)]", _ => "[NCMapper.Attributes.MapIgnore(NCMapper.Attributes.Direction.ToEntity)]" };
        // $$ 形态：raw interpolated string 无 {{}} 转义（单 { 即插值孔），孔分隔宽度 = $ 数——
        // 字面大括号单写、插值孔 {{attr}}。
        var source = $$"""
            using NCMapper.Attributes;
            public class RmDirSrc
            {
                public string Name { get; set; } = "";
                public string Secret { get; set; } = "s";
            }
            [MapFrom(typeof(RmDirSrc))]
            public class RmDirTgt
            {
                public required string Name { get; init; }
                {{attr}}
                public required string Secret { get; init; }
            }
            """;

        // 编译零错误（缺陷态之一：占位链 continue 跳过 → CS9035 复发）
        var errors = EmitErrorIds(source);
        Assert.DoesNotContain("CS9035", errors);
        Assert.DoesNotContain("CS1912", errors);

        // 运行期值分派
        var asm = TestHelper.CompileWithGeneratorsAndLoad(source, emitRuntimeSnapshot: false);
        var mapperType = asm.GetTypes().Single(t => t.Name == "GeneratedMapper");
        var mapMethod = mapperType.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)
            .Single(m => m.Name == "Map_RmDirSrc_To_RmDirTgt");

        var srcType = asm.GetType("RmDirSrc", throwOnError: true)!;
        var src = Activator.CreateInstance(srcType)!;
        srcType.GetProperty("Name")!.SetValue(src, "n");
        srcType.GetProperty("Secret")!.SetValue(src, "s");

        var dto = mapMethod.Invoke(null, new[] { src })!;
        var secret = dto.GetType().GetProperty("Secret")!.GetValue(dto);
        if (expectSourceValue)
        {
            // ToEntity 正向：不能被一刀切占位——必须是源值（守门断言）
            Assert.Equal("s", secret);
        }
        else
        {
            // Both/ToDto 正向：占位成为终值（不拷贝），default(string) = null
            Assert.Null(secret);
        }

        // NCMAP048 可观测断言：占位终值场景必发 Info；守门场景（ToEntity 正向拷贝）不发
        var gen = TestHelper.GenerateMapper(source);
        if (expectedDiagnosticId != null)
        {
            Assert.True(gen.DiagnosticsByDescriptorId.ContainsKey(expectedDiagnosticId),
                $"{expectedDiagnosticId} 应对占位终值场景发射（占位静默成终值不可观测 = 缺陷）");
        }
        else
        {
            Assert.False(gen.DiagnosticsByDescriptorId.ContainsKey("NCMAP048"),
                "ToEntity 正向拷贝场景不应发 NCMAP048（该成员被真实源值覆盖）");
        }
    }

    /// <summary>
    /// 场景 7（review-1 事项三——路B）：目标 required + init-only 成员在源类型上无同名属性——
    /// 映射本无从建立，fallback 链不得发射 src.Token（缺陷态 CS1061「源类型不包含 Token 定义」，
    /// 修复前从 CS9035 换成 CS1061 继续编译失败 = 等于没修）。占位可编译 + NCMAP048 可观测。
    /// </summary>
    [Fact]
    public void RequiredInitOnly_SourceUnreachable_PlaceholderCompiles_NoCs1061()
    {
        var source = """
            using NCMapper.Attributes;
            public class RmUnreachSrc
            {
                public string Name { get; set; } = "";
            }
            [MapFrom(typeof(RmUnreachSrc))]
            public class RmUnreachTgt
            {
                public required string Name { get; init; }
                public required string Token { get; init; }
            }
            """;

        // 断言①：编译零错误（缺陷态：CS1061 src.Token 不存在 / CS9035 占位链漏产出）
        var errors = EmitErrorIds(source);
        Assert.DoesNotContain("CS1061", errors);
        Assert.DoesNotContain("CS9035", errors);

        // 断言②：运行期 Name 是源值；Token 保持 default（源不可达，占位即终值）
        var asm = TestHelper.CompileWithGeneratorsAndLoad(source, emitRuntimeSnapshot: false);
        var mapperType = asm.GetTypes().Single(t => t.Name == "GeneratedMapper");
        var mapMethod = mapperType.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)
            .Single(m => m.Name == "Map_RmUnreachSrc_To_RmUnreachTgt");

        var srcType = asm.GetType("RmUnreachSrc", throwOnError: true)!;
        var src = Activator.CreateInstance(srcType)!;
        srcType.GetProperty("Name")!.SetValue(src, "n");

        var dto = mapMethod.Invoke(null, new[] { src })!;
        Assert.Equal("n", dto.GetType().GetProperty("Name")!.GetValue(dto));
        Assert.Null(dto.GetType().GetProperty("Token")!.GetValue(dto));

        // 断言③：NCMAP048 可观测（占位终值不静默）
        var gen = TestHelper.GenerateMapper(source);
        Assert.True(gen.DiagnosticsByDescriptorId.ContainsKey("NCMAP048"),
            "源不可达的 required 占位终值应发 NCMAP048（不静默）");
    }

    /// <summary>
    /// 场景 8（R-A-03，review-2 第三轮根因）：反向映射 + 方向跳过 + 反向目标 required——
    /// [MapIgnore(Direction.ToEntity)] 在正向（Entity→Dto）不生效，但反向腿（Dto→Entity）命中
    /// 方向跳过被剔出 PropertyMappings；反向快照若缺候选来源（AllTargetProperties/DeepCopyNodes），
    /// 该 required 成员对防护链完全不可见 → 不进初始化器 → CS9035 复发（5 处）。
    /// 修复后：占位可编译（default(string)=null，captain 探针断言口径——勿用 =="" ）+ NCMAP048 发射。
    /// </summary>
    [Fact]
    public void ReverseMapping_DirectionSkip_RequiredTarget_PlaceholderCompiles()
    {
        var source = $$"""
            using NCMapper.Attributes;
            public class RmRevEntity
            {
                public required int Id { get; init; }
                public required string Secret { get; init; }
            }
            [MapFrom(typeof(RmRevEntity))]
            public class RmRevDto
            {
                public int Id { get; set; }
                [NCMapper.Attributes.MapIgnore(NCMapper.Attributes.Direction.ToEntity)]
                public string Secret { get; set; } = "";
            }
            """;

        // 断言①：编译零错误（缺陷态：CS9035 反向腿 new Entity { Id = src.Id } 缺 Secret）
        var errors = EmitErrorIds(source);
        Assert.DoesNotContain("CS9035", errors);
        Assert.DoesNotContain("CS1061", errors);

        // 断言②：运行期——反向 Map_RmRevDto_To_RmRevEntity：Id 真实拷贝；Secret 占位（null）
        var asm = TestHelper.CompileWithGeneratorsAndLoad(source, emitRuntimeSnapshot: false);
        var mapperType = asm.GetTypes().Single(t => t.Name == "GeneratedMapper");
        var mapMethod = mapperType.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)
            .Single(m => m.Name == "Map_RmRevDto_To_RmRevEntity");

        var dtoType = asm.GetType("RmRevDto", throwOnError: true)!;
        var dto = Activator.CreateInstance(dtoType)!;
        dtoType.GetProperty("Id")!.SetValue(dto, 7);

        var entity = mapMethod.Invoke(null, new[] { dto })!;
        Assert.Equal(7, entity.GetType().GetProperty("Id")!.GetValue(entity));
        Assert.Null(entity.GetType().GetProperty("Secret")!.GetValue(entity));

        // 断言③：NCMAP048 发射（反向占位终值不静默）
        var gen = TestHelper.GenerateMapper(source);
        Assert.True(gen.DiagnosticsByDescriptorId.ContainsKey("NCMAP048"),
            "反向方向跳过的 required 占位终值应发 NCMAP048（不静默）");
    }

    /// <summary>
    /// 场景 9（R-A-03 守门）：反向映射 + 普通映射（无方向跳过）+ 反向目标 required——
    /// ReversePlanner 快照构造改动不得破坏反向正常路径：值正确拷贝、不发 NCMAP048。
    /// </summary>
    [Fact]
    public void ReverseMapping_PlainRequiredTarget_ValueCopied_NoNcm048()
    {
        var source = """
            using NCMapper.Attributes;
            public class RmPlainEntity
            {
                public required int Id { get; init; }
                public required string Name { get; init; }
            }
            [MapFrom(typeof(RmPlainEntity))]
            public class RmPlainDto
            {
                public int Id { get; set; }
                public string Name { get; set; } = "";
            }
            """;

        // 编译零错误
        var errors = EmitErrorIds(source);
        Assert.DoesNotContain("CS9035", errors);
        Assert.DoesNotContain("CS1061", errors);

        // 反向值正确拷贝（守门——ReversePlanner 快照构造演进不得修坏反向正常路径）
        var asm = TestHelper.CompileWithGeneratorsAndLoad(source, emitRuntimeSnapshot: false);
        var mapperType = asm.GetTypes().Single(t => t.Name == "GeneratedMapper");
        var mapMethod = mapperType.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)
            .Single(m => m.Name == "Map_RmPlainDto_To_RmPlainEntity");

        var dtoType = asm.GetType("RmPlainDto", throwOnError: true)!;
        var dto = Activator.CreateInstance(dtoType)!;
        dtoType.GetProperty("Id")!.SetValue(dto, 3);
        dtoType.GetProperty("Name")!.SetValue(dto, "plain");

        var entity = mapMethod.Invoke(null, new[] { dto })!;
        Assert.Equal(3, entity.GetType().GetProperty("Id")!.GetValue(entity));
        Assert.Equal("plain", entity.GetType().GetProperty("Name")!.GetValue(entity));

        // 反向正常拷贝不发 NCMAP048
        var gen = TestHelper.GenerateMapper(source);
        Assert.False(gen.DiagnosticsByDescriptorId.ContainsKey("NCMAP048"),
            "反向正常拷贝场景不应发 NCMAP048");
    }

    /// <summary>
    /// 场景 10（F4 形态一，W-5）：required + init-only 成员源/目标类型不相容（int 源 → Guid 目标）——
    /// 缺陷态生成 <c>Num = src.Num</c>（int 赋给 Guid）→ CS0029（5 处发射点）。修复后：
    /// 类型不可映射 → 视为源不可达 → 占位 + NCMAP048，编译通过；可达的同型成员仍正常拷贝。
    /// </summary>
    [Fact]
    public void RequiredInitOnly_TypeIncompatible_PlaceholderCompiles_NoCs0029()
    {
        var source = """
            using System;
            using NCMapper.Attributes;
            public class RmF4Src1
            {
                public int Num { get; set; }
                public string Name { get; set; } = "";
            }
            [MapFrom(typeof(RmF4Src1))]
            public class RmF4Tgt1
            {
                public required Guid Num { get; init; }
                public required string Name { get; init; }
            }
            """;

        // 断言①：编译零错误（缺陷态：CS0029「无法将类型 int 隐式转换为 Guid」）
        var errors = EmitErrorIds(source);
        Assert.DoesNotContain("CS0029", errors);
        Assert.DoesNotContain("CS9035", errors);

        // 断言②：运行期——类型不相容成员占位（Guid.Empty），可达成员正常拷贝
        var asm = TestHelper.CompileWithGeneratorsAndLoad(source, emitRuntimeSnapshot: false);
        var mapperType = asm.GetTypes().Single(t => t.Name == "GeneratedMapper");
        var mapMethod = mapperType.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)
            .Single(m => m.Name == "Map_RmF4Src1_To_RmF4Tgt1");

        var srcType = asm.GetType("RmF4Src1", throwOnError: true)!;
        var src = Activator.CreateInstance(srcType)!;
        srcType.GetProperty("Num")!.SetValue(src, 5);
        srcType.GetProperty("Name")!.SetValue(src, "n");

        var dto = mapMethod.Invoke(null, new[] { src })!;
        Assert.Equal(Guid.Empty, dto.GetType().GetProperty("Num")!.GetValue(dto));
        Assert.Equal("n", dto.GetType().GetProperty("Name")!.GetValue(dto));

        // 断言③：NCMAP048 可观测（类型不相容占位终值不静默）
        var gen = TestHelper.GenerateMapper(source);
        Assert.True(gen.DiagnosticsByDescriptorId.ContainsKey("NCMAP048"),
            "类型不相容的 required 占位终值应发 NCMAP048（不静默）");
        // 断言④：正向映射产物不含不可编译的 src.Num 直取（int → Guid）——限定正向方法体
        //（反向腿 Guid→int 为普通 setter 的独立映射，走既有运行时转换，与本缺陷无关）
        var fwdStart = gen.GeneratedCode.IndexOf("Map_RmF4Src1_To_RmF4Tgt1(", StringComparison.Ordinal);
        Assert.True(fwdStart >= 0, "应生成正向映射方法 Map_RmF4Src1_To_RmF4Tgt1");
        var fwdBody = gen.GeneratedCode.Substring(fwdStart, Math.Min(2000, gen.GeneratedCode.Length - fwdStart));
        Assert.DoesNotContain("Num = src.Num", fwdBody);
    }

    /// <summary>
    /// 场景 11（F4 形态二，W-5）：required + init-only 成员带 [Convert]（int 源 → string 目标）——
    /// 缺陷态生成 <c>Age = src.Age</c>：声明的转换器被整个无视 + 类型不相容 CS0029。修复后：
    /// 发射转换器调用 <c>global::Conv.ToStr(src.Age)</c>，编译通过且值为转换结果（非空、非占位）。
    /// <para>探针 D7：int 源 → [Convert] string 目标，断言值 = "42"。</para>
    /// </summary>
    [Fact]
    public void RequiredInitOnly_WithConvert_ConverterInvoked_AndValueIsConverted()
    {
        var source = """
            using System;
            using NCMapper.Attributes;
            public class RmF4Src2
            {
                public int Age { get; set; }
            }
            public static class RmF4Conv
            {
                public static string ToStr(int v) => v.ToString();
            }
            [MapFrom(typeof(RmF4Src2))]
            public class RmF4Tgt2
            {
                [Convert(typeof(RmF4Conv), nameof(RmF4Conv.ToStr))]
                public required string Age { get; init; }
            }
            """;

        // 断言①：编译零错误（缺陷态：CS0029「无法将类型 int 隐式转换为 string」）
        var errors = EmitErrorIds(source);
        Assert.DoesNotContain("CS0029", errors);
        Assert.DoesNotContain("CS9035", errors);

        // 断言②：转换器必须被调用（不得被无视）——正向映射产物含静态调用（断言限定正向方法体：
        // 反向腿 string→int 为普通 setter 的独立映射，走既有运行时转换，与本缺陷无关）
        var gen = TestHelper.GenerateMapper(source);
        var fwdStart = gen.GeneratedCode.IndexOf("Map_RmF4Src2_To_RmF4Tgt2(", StringComparison.Ordinal);
        Assert.True(fwdStart >= 0, "应生成正向映射方法 Map_RmF4Src2_To_RmF4Tgt2");
        var fwdBody = gen.GeneratedCode.Substring(fwdStart, Math.Min(2000, gen.GeneratedCode.Length - fwdStart));
        Assert.Contains("RmF4Conv.ToStr(src.Age)", fwdBody);
        Assert.DoesNotContain("Age = src.Age", fwdBody);

        // 断言③：运行期值 = 转换后结果（int 42 → "42"，非 null/空/占位）
        var asm = TestHelper.CompileWithGeneratorsAndLoad(source, emitRuntimeSnapshot: false);
        var mapperType = asm.GetTypes().Single(t => t.Name == "GeneratedMapper");
        var mapMethod = mapperType.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)
            .Single(m => m.Name == "Map_RmF4Src2_To_RmF4Tgt2");

        var srcType = asm.GetType("RmF4Src2", throwOnError: true)!;
        var src = Activator.CreateInstance(srcType)!;
        srcType.GetProperty("Age")!.SetValue(src, 42);

        var dto = mapMethod.Invoke(null, new[] { src })!;
        Assert.Equal("42", dto.GetType().GetProperty("Age")!.GetValue(dto));
    }

    /// <summary>
    /// 场景 12（F4 补充形态，W-5）：required + init-only 成员源为可空值类型、目标为同底层非可空
    ///（int? 源 → int 目标）——HasMappingPath 判可映射，但 src.X 直取不可编译（CS0266）。
    /// 修复后落占位（直取兼容门：可空源 → 非可空目标不放行直取），编译通过。
    /// </summary>
    [Fact]
    public void RequiredInitOnly_NullableToNonNullable_PlaceholderCompiles_NoCs0266()
    {
        var source = """
            using NCMapper.Attributes;
            public class RmF4Src3
            {
                public int? Age { get; set; }
            }
            [MapFrom(typeof(RmF4Src3))]
            public class RmF4Tgt3
            {
                public required int Age { get; init; }
            }
            """;

        // 编译零错误（缺陷态：CS0266「无法将类型 int? 隐式转换为 int」）
        var errors = EmitErrorIds(source);
        Assert.DoesNotContain("CS0266", errors);
        Assert.DoesNotContain("CS9035", errors);

        // 运行期：占位（default(int) = 0），不抛、不读空
        var asm = TestHelper.CompileWithGeneratorsAndLoad(source, emitRuntimeSnapshot: false);
        var mapperType = asm.GetTypes().Single(t => t.Name == "GeneratedMapper");
        var mapMethod = mapperType.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)
            .Single(m => m.Name == "Map_RmF4Src3_To_RmF4Tgt3");

        var srcType = asm.GetType("RmF4Src3", throwOnError: true)!;
        var src = Activator.CreateInstance(srcType)!;

        var dto = mapMethod.Invoke(null, new[] { src })!;
        Assert.Equal(0, dto.GetType().GetProperty("Age")!.GetValue(dto));
    }

    /// <summary>
    /// 场景 13（F4 守门，W-5）：非 required 的同形态（类型不相容）行为不得变——
    /// 仍走既有 NCMAP027 跳过 + 编译通过 + 目标保持默认值（本次修复只挂 required 分派链）。
    /// <para>用普通 set 成员（既有「优雅跳过」口径的承载形态）。注：非 required + init-only +
    /// 类型不相容在基线即生成非法 <c>new T;</c>（CS1526），属既有独立缺陷、与本卡无关，
    /// 不在本守门断言面内（避免把既有缺陷误当回归）。</para>
    /// </summary>
    [Fact]
    public void NonRequired_TypeIncompatible_StillSkippedGracefully()
    {
        var source = """
            using System;
            using NCMapper.Attributes;
            public class RmF4Src4
            {
                public int Num { get; set; }
            }
            [MapFrom(typeof(RmF4Src4))]
            public class RmF4Tgt4
            {
                public Guid Num { get; set; }
            }
            """;

        // 编译零错误（既有行为：类型不相容优雅跳过）
        Assert.Empty(EmitErrorIds(source));

        // 运行期：目标保持默认值（Guid.Empty）
        var asm = TestHelper.CompileWithGeneratorsAndLoad(source, emitRuntimeSnapshot: false);
        var mapperType = asm.GetTypes().Single(t => t.Name == "GeneratedMapper");
        var mapMethod = mapperType.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)
            .Single(m => m.Name == "Map_RmF4Src4_To_RmF4Tgt4");

        var srcType = asm.GetType("RmF4Src4", throwOnError: true)!;
        var src = Activator.CreateInstance(srcType)!;
        srcType.GetProperty("Num")!.SetValue(src, 5);

        var dto = mapMethod.Invoke(null, new[] { src })!;
        Assert.Equal(Guid.Empty, dto.GetType().GetProperty("Num")!.GetValue(dto));

        // NCMAP027 可观测（既有跳过诊断仍在）
        var gen = TestHelper.GenerateMapper(source);
        Assert.True(gen.DiagnosticsByDescriptorId.ContainsKey("NCMAP027"),
            "非 required 类型不相容场景应仍发 NCMAP027（既有行为不得变）");
    }

    /// <summary>
    /// 场景 14（REQ-20261208 初始化器路径转换器丢弃修复——属性通道姊妹例，场景 11 的非 required 形态）：
    /// 非 required init-only 成员带 [Convert]（int 源 → string 目标）——缺陷态 PlanInitOnlyExpr
    /// 不查 ConverterDeclaringType → NotExpressible → 跳过（NCMAP027）→ 成员保持默认值、转换器被无视
    ///（required 形态由 F4 占位链承载，非 required 无占位链承载——同根因不同落点）。
    /// 修复后：表达式化决策层 ConverterCall 分支接线 → 初始化器发射转换器调用、值 = 转换结果。
    /// </summary>
    [Fact]
    public void InitOnly_WithConvert_NonRequired_ConverterInvoked()
    {
        var source = """
            using System;
            using NCMapper.Attributes;
            public class RmF4Src5
            {
                public int Age { get; set; }
            }
            public static class RmF4Conv2
            {
                public static string ToStr(int v) => "age:" + v;
            }
            [MapFrom(typeof(RmF4Src5))]
            public class RmF4Tgt5
            {
                [Convert(typeof(RmF4Conv2), nameof(RmF4Conv2.ToStr))]
                public string Age { get; init; } = "";
            }
            """;

        // 断言①：编译零错误
        Assert.Empty(EmitErrorIds(source));

        // 断言②：转换器调用接线（缺陷态：NotExpressible 跳过 → 无调用点、成员保持默认 ""）
        var gen = TestHelper.GenerateMapper(source);
        var fwdStart = gen.GeneratedCode.IndexOf("Map_RmF4Src5_To_RmF4Tgt5(", StringComparison.Ordinal);
        Assert.True(fwdStart >= 0, "应生成正向映射方法 Map_RmF4Src5_To_RmF4Tgt5");
        var fwdBody = gen.GeneratedCode.Substring(fwdStart, Math.Min(2000, gen.GeneratedCode.Length - fwdStart));
        Assert.Contains("RmF4Conv2.ToStr(src.Age)", fwdBody);

        // 断言③：运行期值 = 转换后结果（int 42 → "age:42"，非默认 ""）
        var asm = TestHelper.CompileWithGeneratorsAndLoad(source, emitRuntimeSnapshot: false);
        var mapperType = asm.GetTypes().Single(t => t.Name == "GeneratedMapper");
        var mapMethod = mapperType.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)
            .Single(m => m.Name == "Map_RmF4Src5_To_RmF4Tgt5");

        var srcType = asm.GetType("RmF4Src5", throwOnError: true)!;
        var src = Activator.CreateInstance(srcType)!;
        srcType.GetProperty("Age")!.SetValue(src, 42);

        var dto = mapMethod.Invoke(null, new[] { src })!;
        Assert.Equal("age:42", dto.GetType().GetProperty("Age")!.GetValue(dto));
    }

    /// <summary>Emit 编译错误 ID 提取（含生成码 output 诊断）。</summary>
    private static List<string> EmitErrorIds(string source)
    {
        var compilation = TestHelper.BuildCompilation(source);
        var driver = Microsoft.CodeAnalysis.CSharp.CSharpGeneratorDriver.Create(new NCMapperSourceGenerator().AsSourceGenerator());
        driver.RunGeneratorsAndUpdateCompilation(compilation, out var output, out _);
        return output.GetDiagnostics()
            .Where(d => d.Severity == DiagnosticSeverity.Error)
            .Select(d => d.Id)
            .ToList();
    }
}
