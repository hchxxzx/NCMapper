using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using NCMapper.SourceGen;
using Xunit;

namespace NCMapper.Tests.Tests;

/// <summary>
/// REQ-20261207-11（W-3）正向锚——内联构造器一体化路径（MapList 元素体）中构参外
/// required 非 init-only 成员不得以 <c>default</c> 占位成为终值（AC-4）。
/// <para>触发组合（三者同时成立，与方案书 §2.3 逐条对齐）：</para>
/// <list type="number">
/// <item>集合元素类型有**参数化构造器**（<c>IcpDto(int years)</c>）→ 走内联构造器路径
/// （<c>GenerateInlineConstructorMapping</c>）；</item>
/// <item>required 成员名与构造器形参名**不匹配**（<c>Name</c> vs <c>years</c>）→ 构参表达式复用不命中；</item>
/// <item>该成员**非 init-only**（<c>{ get; set; }</c>）→ 不走 required+init-only 表达式化链。</item>
/// </list>
/// <para>修复前生成体：<c>var dst = new IcpDto(default(int)) { Name = default(string) };</c>
/// —— 内联路径「构造与赋值一体」无后续属性赋值语句流（<c>assignmentsFollow: false</c>），
/// 占位即终值 → 运行时 Name = null（红）。</para>
/// <para>修复后生成体：初始化器成员取源值（<c>Name = src.Name</c>）→ 运行时 Name = 源值（绿）。</para>
/// </summary>
public class InlineCtorRequiredPlaceholderTests
{
    /// <summary>
    /// 集合元素体（MapList 内联路径）：构参外 required 非 init-only 成员值 = 源值（非 default）。
    /// </summary>
    [Fact]
    public void RequiredNonInitOnlyOutsideCtorArgs_TakesSourceValue()
    {
        const string source = """
            using NCMapper.Attributes;
            using System.Collections.Generic;

            public class IcpSrc
            {
                public string Name { get; set; } = "";
                public int Age { get; set; }
            }

            [MapFrom(typeof(IcpSrc))]
            public class IcpDto
            {
                public IcpDto(int years) { Years = years; }
                public int Years { get; }
                public required string Name { get; set; }
            }
            """;

        var (asm, generatedCode) = CompileWithGeneratorAndLoad(source);

        // 生成体形态锚（**仅内联元素体**，MapList 单参重载内 4 条元素路径）：
        // required 成员取源值而非 default 占位。Core Map 方法（分支②）的占位后随
        // GeneratePropertyAssignments 语句覆盖（`dst.Name = src.Name;`），不属本卡范围。
        var inlineBody = ExtractSingleParamMapListBody(generatedCode);
        Assert.Contains("Name = src.Name", inlineBody);
        Assert.DoesNotContain("default(string)", inlineBody);

        var mapperType = asm.GetTypes().Single(t => t.Name == "GeneratedMapper");
        var mapList = mapperType
            .GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)
            .Single(m => m.Name == "MapList_IcpSrc_To_IcpDto" && m.GetParameters().Length == 1);

        var srcType = asm.GetType("IcpSrc", throwOnError: true)!;
        var srcItem = Activator.CreateInstance(srcType)!;
        srcType.GetProperty("Name")!.SetValue(srcItem, "src-name");
        srcType.GetProperty("Age")!.SetValue(srcItem, 7);

        var listType = typeof(List<>).MakeGenericType(srcType);
        var list = (System.Collections.IList)Activator.CreateInstance(listType)!;
        list.Add(srcItem);

        var mapped = (System.Collections.IEnumerable)mapList.Invoke(null, new object[] { list })!;
        var dto = mapped.Cast<object>().Single();

        // required 非 init-only 成员值 = 源值（占位即终值形态下为 null → 本断言即红）
        Assert.Equal("src-name", dto.GetType().GetProperty("Name")!.GetValue(dto));
    }

    /// <summary>
    /// 从生成文本中截取 MapList 单参重载方法体（内联元素体所在方法）。
    /// <para>方法签名定位 <c>MapList_IcpSrc_To_IcpDto(IEnumerable&lt;IcpSrc&gt; sources)</c>，
    /// 由 "{" 起按花括号配对截到方法结束——避免把 Core 方法的占位+后续赋值纳入形态断言。</para>
    /// </summary>
    private static string ExtractSingleParamMapListBody(string generatedCode)
    {
        const string signature = "MapList_IcpSrc_To_IcpDto(System.Collections.Generic.IEnumerable<IcpSrc> sources)";
        var at = generatedCode.IndexOf(signature, StringComparison.Ordinal);
        Assert.True(at >= 0, "生成文本未找到 MapList 单参重载签名");
        var open = generatedCode.IndexOf('{', at);
        Assert.True(open > at, "MapList 单参重载未找到方法体起始");
        var depth = 0;
        for (var i = open; i < generatedCode.Length; i++)
        {
            if (generatedCode[i] == '{') depth++;
            else if (generatedCode[i] == '}')
            {
                depth--;
                if (depth == 0) return generatedCode.Substring(open, i - open + 1);
            }
        }
        throw new InvalidOperationException("MapList 单参重载方法体未闭合");
    }

    /// <summary>
    /// 内存编译 + 双段生成（主生成器）+ Emit 加载 + 回传生成代码文本
    /// （与 <see cref="InitOnlyDefaultPreservationTests"/> 同构；生成代码用于形态锚断言）。
    /// </summary>
    private static (Assembly Assembly, string GeneratedCode) CompileWithGeneratorAndLoad(string source)
    {
        var references = AppDomain.CurrentDomain.GetAssemblies()
            .Where(a => !a.IsDynamic && !string.IsNullOrEmpty(a.Location))
            .Select(a => (MetadataReference)MetadataReference.CreateFromFile(a.Location))
            .ToList();
        var ncmapper = typeof(NCMapper.Mapper).Assembly.Location;
        if (!references.Any(r => r.Display == ncmapper))
            references.Add(MetadataReference.CreateFromFile(ncmapper));

        var compilation = CSharpCompilation.Create(
            "InlineCtorRequiredPlaceholderTest",
            new[] { CSharpSyntaxTree.ParseText(source) },
            references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));

        var driver = CSharpGeneratorDriver.Create(new NCMapperSourceGenerator());
        driver = (CSharpGeneratorDriver)driver.RunGeneratorsAndUpdateCompilation(
            compilation, out var outputCompilation, out _);

        var generatedCode = string.Join("\n", driver.GetRunResult().Results
            .SelectMany(r => r.GeneratedSources)
            .Select(s => s.SourceText.ToString()));

        using var ms = new MemoryStream();
        var emitResult = outputCompilation.Emit(ms);
        Assert.True(emitResult.Success,
            "编译含生成器的源码失败: " + string.Join("; ",
                emitResult.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Take(10)));
        return (Assembly.Load(ms.ToArray()), generatedCode);
    }
}
