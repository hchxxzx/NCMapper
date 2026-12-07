using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using NCMapper.SourceGen;
using Xunit;

namespace NCMapper.Tests.Tests;

/// <summary>
/// REQ-20261207-07（W-1）负向锚——用户自写属性初始化器默认值保留（AC-1 负向①）。
/// <para>场景：init-only 成员被 [MapIgnore(Direction.ToDto)] 全跳过 → 生成器走无参构造形态
/// 发射点。修复后发射 <c>var dst = new Dto();</c>——用户自写的属性初始化器默认值
/// （<c>= "user-default"</c>）随构造自然保留。</para>
/// <para>两条红路都被本用例抓住：</para>
/// <list type="number">
/// <item>发射点改回旧形态（new T + 空后缀）→ 生成码 CS1526 → Emit 失败（红）；</item>
/// <item>改走补占位成员路线（用户裁决①禁止）→ 初始化器 <c>Name = default</c> 覆盖用户默认值
/// → 运行时值 = null（红）。</item>
/// </list>
/// <para>注：裸 [MapIgnore]（Both）在提取期即被双向 continue（不入 PropertyMappings），
/// 不命中 init-only 全跳过发射点；Direction.ToDto 形态保留入快照、生成期按方向跳过。</para>
/// </summary>
public class InitOnlyDefaultPreservationTests
{
    /// <summary>
    /// 用户自写初始化器默认值不被占位覆盖：运行时值 = 用户自写默认值（非 default(string) = null）。
    /// </summary>
    [Fact]
    public void UserInitializerDefault_NotOverwrittenByPlaceholder()
    {
        const string source = """
            using NCMapper.Attributes;
            public class IodpSrc { public string Name { get; set; } = "src-name"; }
            [MapFrom(typeof(IodpSrc))]
            public class IodpDto
            {
                [MapIgnore(Direction.ToDto)]
                public string Name { get; init; } = "user-default";
            }
            """;

        var asm = CompileWithGeneratorAndLoad(source);
        var mapperType = asm.GetTypes().Single(t => t.Name == "GeneratedMapper");
        var mapMethod = mapperType
            .GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)
            .Single(m => m.Name == "Map_IodpSrc_To_IodpDto");
        var srcType = asm.GetType("IodpSrc", throwOnError: true)!;
        var src = Activator.CreateInstance(srcType)!;

        var dto = mapMethod.Invoke(null, new[] { src })!;
        var value = dto.GetType().GetProperty("Name")!.GetValue(dto);

        // 用户自写默认值保留（非 default(string) = null）——补占位成员路线（Name = default）即红
        Assert.Equal("user-default", value);
    }

    /// <summary>
    /// 内存编译 + 双段生成（主生成器）+ Emit 加载（与 SourceGen.Tests TestHelper 同构；
    /// 引用面采用 AppDomain 全量程序集 + NCMapper 显式补引——SourceGenEmissionShapeTests 同口径）。
    /// </summary>
    private static Assembly CompileWithGeneratorAndLoad(string source)
    {
        var references = AppDomain.CurrentDomain.GetAssemblies()
            .Where(a => !a.IsDynamic && !string.IsNullOrEmpty(a.Location))
            .Select(a => (MetadataReference)MetadataReference.CreateFromFile(a.Location))
            .ToList();
        var ncmapper = typeof(NCMapper.Mapper).Assembly.Location;
        if (!references.Any(r => r.Display == ncmapper))
            references.Add(MetadataReference.CreateFromFile(ncmapper));

        var compilation = CSharpCompilation.Create(
            "InitOnlyDefaultPreservationTest",
            new[] { CSharpSyntaxTree.ParseText(source) },
            references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));

        var driver = CSharpGeneratorDriver.Create(new NCMapperSourceGenerator());
        driver = (CSharpGeneratorDriver)driver.RunGeneratorsAndUpdateCompilation(
            compilation, out var outputCompilation, out _);

        using var ms = new MemoryStream();
        var emitResult = outputCompilation.Emit(ms);
        Assert.True(emitResult.Success,
            "编译含生成器的源码失败: " + string.Join("; ",
                emitResult.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Take(10)));
        return Assembly.Load(ms.ToArray());
    }
}
