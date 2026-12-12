// C1 Default 终端——运行时反射路径测试（TB-20261212-01 §3 C1）。
// 加载纪律（经验库 #1255/#1209）：入口以 [ModuleInitializer] + typeof(X).Assembly 触发程序集加载，
// 早于 xUnit 任何调度；否则 [MapperConfig] 的 Fluent 配置静默失效。
//
// 本文件专测**运行时反射路径**（AssignmentPlanner 的 Default 判定 + DefaultStrategy 渲染），
// 即源生成器不参与时的行为——与生成器路径互为独立的第二引擎。
//
// 关键做法①：每个用例先显式 RegisterGeneratedCore(null)/RegisterGenerated(null) 清掉生成器注册的
// 委托，强制落到 MapperBase 反射链——否则本工程内的 DTO 已被源生成器接管，测到的是生成路径，
// 运行时路径根本没跑（本文件初版即踩此坑：九条用例全绿但反射链一行未执行）。
// 关键做法②：断言真赋值结果（不断言「没抛异常」）。
using System.Runtime.CompilerServices;
using NCMapper;
using NCMapper.Attributes;
using Xunit;

namespace NCMapper.Tests;

// ============================================================
// 模块初始化器（早于 xUnit 任何调度）
// ============================================================
internal static class MapDefaultRuntimeAssemblyLoader
{
    /// <summary>
    /// 触发本程序集加载（含生成的 ModuleInitializer 缓存注册行）。
    /// <para>必须 <c>typeof(X).Assembly</c>：裸 <c>typeof(X)</c> 不触发程序集加载。</para>
    /// </summary>
    [ModuleInitializer]
    internal static void Load()
    {
        _ = typeof(MapDefaultRuntimeAssemblyLoader).Assembly;
    }
}

/// <summary>
/// <c>[MapDefault]</c> 运行时反射路径测试——属性级标注经<b>特性锚</b>消费，
/// <c>AssignmentPlanner</c> 判定 <c>AssignmentKind.Default</c>，由 <c>DefaultStrategy</c> 渲染兜底。
/// <para>与源生成器路径互为独立引擎：本文件断言运行时表达式树路径的真赋值结果。</para>
/// </summary>
public class MapDefaultAttributeTests
{
    /// <summary>
    /// 清除指定类型对的生成器委托，强制该对落到 <c>MapperBase</c> 反射链。
    /// <para>两个注册入口都要清：<c>RegisterGeneratedCore</c>（快路径）与 <c>RegisterGenerated</c>
    /// （带 Action 路径）；只清一个仍会命中另一条快路径。</para>
    /// </summary>
    private static void ForceReflection<TSource, TTarget>()
        where TSource : class
        where TTarget : class
    {
        Mapper.RegisterGeneratedCore<TSource, TTarget>(null);
        Mapper.RegisterGenerated<TSource, TTarget>(null);
    }
    // ============================================================
    // fixture 1：基元（int? → int，常量 18）
    // ============================================================
    public class RtPrimEntity { public int? Age { get; set; } }

    [MapFrom(typeof(RtPrimEntity))]
    public class RtPrimDto
    {
        [MapDefault(18)]
        public int Age { get; set; }
    }

    /// <summary>
    /// 条13（正常·第一半）：运行时反射路径赋回退值——源 null → 目标落常量 18（非 0）。
    /// <para>这是「双引擎同语义」的运行时侧证据：生成器侧同名语义见
    /// <c>NCMapper.SourceGen.Tests.MapDefaultAttributeTests</c>。</para>
    /// </summary>
    [Fact]
    [Trait("Capability", "A-27")] // Default 终端双通道等价（L3 桶锚点——运行时路径侧）
    public void runtime_reflection_path_assigns_default()
    {
        ForceReflection<RtPrimEntity, RtPrimDto>(); // 强制走 MapperBase 反射链（清生成器委托）
        var dst = Mapper.Map<RtPrimEntity, RtPrimDto>(new RtPrimEntity { Age = null });

        Assert.Equal(18, dst.Age);
        Assert.NotEqual(0, dst.Age);
    }

    /// <summary>条13（正常·第二半）：源非 null → 运行时路径取源值（常量不覆盖真实值）。</summary>
    [Fact]
    public void runtime_reflection_path_keeps_source_value()
    {
        ForceReflection<RtPrimEntity, RtPrimDto>(); // 强制走 MapperBase 反射链（清生成器委托）
        var dst = Mapper.Map<RtPrimEntity, RtPrimDto>(new RtPrimEntity { Age = 42 });

        Assert.Equal(42, dst.Age);
        Assert.NotEqual(18, dst.Age);
    }

    // ============================================================
    // fixture 2：反向不回填（DTO → Entity）
    // ============================================================
    public class RtRevEntity { public int? Age { get; set; } }

    [MapFrom(typeof(RtRevEntity))]
    public class RtRevDto
    {
        [MapDefault(18)]
        public int Age { get; set; }
    }

    /// <summary>
    /// 条12（异常·反向断言）：反向映射（DTO→Entity）**不**回填默认常量——
    /// 显式把实体字段保持为 null 必须可能（否则「清空字段」在 API 上不可能实现）。
    /// </summary>
    [Fact]
    public void reverse_does_not_write_back()
    {
        ForceReflection<RtRevDto, RtRevEntity>(); // 强制走 MapperBase 反射链（清生成器委托）
        var entity = Mapper.Map<RtRevDto, RtRevEntity>(new RtRevDto { Age = 5 });

        Assert.Equal(5, entity.Age);      // 反向按常规转换写回真值
        Assert.NotEqual(18, entity.Age);  // 绝不注入默认常量
    }

    // ============================================================
    // fixture 3：string + EmptyAsNull（运行时路径空串亦回退）
    // ============================================================
    public class RtStrEntity { public string? Nick { get; set; } }

    [MapFrom(typeof(RtStrEntity))]
    public class RtStrDto
    {
        [MapDefault("anon", EmptyAsNull = true)]
        public string Nick { get; set; } = "";
    }

    /// <summary>条4（异常·边界）：运行时路径 <c>EmptyAsNull=true</c> 时空串与 null 均回退。</summary>
    [Fact]
    public void runtime_empty_as_null_falls_back()
    {
        ForceReflection<RtStrEntity, RtStrDto>(); // 强制走 MapperBase 反射链（清生成器委托）
        var fromEmpty = Mapper.Map<RtStrEntity, RtStrDto>(new RtStrEntity { Nick = "" });
        var fromNull = Mapper.Map<RtStrEntity, RtStrDto>(new RtStrEntity { Nick = null });
        var passthrough = Mapper.Map<RtStrEntity, RtStrDto>(new RtStrEntity { Nick = "bob" });

        Assert.Equal("anon", fromEmpty.Nick);
        Assert.Equal("anon", fromNull.Nick);
        Assert.Equal("bob", passthrough.Nick);
    }

    // ============================================================
    // fixture 4：string 默认形态（空串不回退）
    // ============================================================
    public class RtStrBareEntity { public string? Nick { get; set; } }

    [MapFrom(typeof(RtStrBareEntity))]
    public class RtStrBareDto
    {
        [MapDefault("anon")]
        public string Nick { get; set; } = "";
    }

    /// <summary>条3（异常·边界）：运行时路径未设 <c>EmptyAsNull</c> 时空串不回退。</summary>
    [Fact]
    public void runtime_empty_string_not_fallback_by_default()
    {
        ForceReflection<RtStrBareEntity, RtStrBareDto>(); // 强制走 MapperBase 反射链（清生成器委托）
        var dst = Mapper.Map<RtStrBareEntity, RtStrBareDto>(new RtStrBareEntity { Nick = "" });

        Assert.Equal("", dst.Nick);
        Assert.NotEqual("anon", dst.Nick);
    }

    // ============================================================
    // fixture 5：[MapIgnore] 否决——运行时路径同极性
    // ============================================================
    public class RtVetoEntity { public int? Age { get; set; } }

    [MapFrom(typeof(RtVetoEntity))]
    public class RtVetoDto
    {
        [MapIgnore]
        [MapDefault(18)]
        public int Age { get; set; }
    }

    /// <summary>
    /// 条9（异常·规则冲突）：运行时路径 <c>[MapIgnore]</c> 同样否决 <c>[MapDefault]</c>——
    /// 属性完全不赋值，回退常量不生效（两引擎同极性）。
    /// </summary>
    [Fact]
    public void runtime_mapignore_vetoes_mapdefault()
    {
        ForceReflection<RtVetoEntity, RtVetoDto>(); // 强制走 MapperBase 反射链（清生成器委托）
        var dst = Mapper.Map<RtVetoEntity, RtVetoDto>(new RtVetoEntity { Age = null });

        Assert.Equal(0, dst.Age);
        Assert.NotEqual(18, dst.Age);
    }

    // ============================================================
    // fixture 6：源非可空值类型（Default 永不触发——死配置不报错、不生效）
    // ============================================================
    public class RtNotNullEntity { public int Age { get; set; } }

    [MapFrom(typeof(RtNotNullEntity))]
    public class RtNotNullDto
    {
        [MapDefault(18)]
        public int Age { get; set; }
    }

    /// <summary>
    /// 条11（异常·死配置）：源是非可空值类型时 Default 永不触发——生成侧报 NCMAP053 Info，
    /// 运行时路径按常规转换取值（0 就是 0，不被 18 顶替）。
    /// </summary>
    [Fact]
    public void runtime_non_nullable_source_never_falls_back()
    {
        ForceReflection<RtNotNullEntity, RtNotNullDto>(); // 强制走 MapperBase 反射链（清生成器委托）
        var dst = Mapper.Map<RtNotNullEntity, RtNotNullDto>(new RtNotNullEntity { Age = 0 });

        Assert.Equal(0, dst.Age);
        Assert.NotEqual(18, dst.Age);

        var valued = Mapper.Map<RtNotNullEntity, RtNotNullDto>(new RtNotNullEntity { Age = 7 });
        Assert.Equal(7, valued.Age);
    }

    // ============================================================
    // fixture 7：Update 路径（已存在目标对象）——Default 同样生效
    // ============================================================
    public class RtUpdEntity { public int? Age { get; set; } }

    [MapFrom(typeof(RtUpdEntity))]
    public class RtUpdDto
    {
        [MapDefault(18)]
        public int Age { get; set; }
    }

    /// <summary>
    /// 条13（正常·第三半）：Update 路径（映射进已存在目标）同样落回退值——
    /// Default 是取值层兜底，与创建/更新形态无关。
    /// </summary>
    [Fact]
    public void runtime_update_path_assigns_default()
    {
        ForceReflection<RtUpdEntity, RtUpdDto>(); // 强制走 MapperBase 反射链（清生成器委托）
        var existing = new RtUpdDto { Age = 99 };
        Mapper.Map<RtUpdEntity, RtUpdDto>(new RtUpdEntity { Age = null }, existing);

        Assert.Equal(18, existing.Age);      // 源 null → 回退常量覆盖旧值
        Assert.NotEqual(99, existing.Age);

        var existing2 = new RtUpdDto { Age = 99 };
        Mapper.Map<RtUpdEntity, RtUpdDto>(new RtUpdEntity { Age = 3 }, existing2);
        Assert.Equal(3, existing2.Age);      // 源有值 → 源值覆盖旧值
    }

    // ============================================================
    // fixture 8：可空目标归一（int? → int?）——运行时同样允许
    // ============================================================
    public class RtNormEntity { public int? Age { get; set; } }

    [MapFrom(typeof(RtNormEntity))]
    public class RtNormDto
    {
        [MapDefault(0)]
        public int? Age { get; set; }
    }

    /// <summary>
    /// 条2（正常）：可空目标 + 可归一常量——运行时路径允许归一，且常量 0 真的落到目标
    /// （区分「源 null 未赋值」与「源 null 落常量 0」需借非 null 初始值判定）。
    /// </summary>
    [Fact]
    public void runtime_nullable_target_normalization_allowed()
    {
        ForceReflection<RtNormEntity, RtNormDto>(); // 强制走 MapperBase 反射链（清生成器委托）
        var dst = new RtNormDto { Age = 5 };
        Mapper.Map<RtNormEntity, RtNormDto>(new RtNormEntity { Age = null }, dst);

        Assert.Equal(0, dst.Age);            // 落常量 0（不是保留旧值 5）
        Assert.NotEqual(5, dst.Age);

        var passthrough = Mapper.Map<RtNormEntity, RtNormDto>(new RtNormEntity { Age = 7 });
        Assert.Equal(7, passthrough.Age);
    }
}
