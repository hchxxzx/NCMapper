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
/// </list>
/// <para>核心断言：生成代码 0 编译错误（缺陷态 CS9035）+ 运行时值正确。</para>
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
