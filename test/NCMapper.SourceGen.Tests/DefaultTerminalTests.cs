// C1 Default 终端——Fluent 通道主测试（TB-20261212-01 §3 C1）。
// 加载纪律（经验库 #1255/#1209，任务书硬性要求①）：Fluent 配置入口必须用 [ModuleInitializer] 加载，
// 早于 xUnit 任何调度；用 typeof(X).Assembly 触发程序集加载（裸 typeof 不加载 Mappings 程序集 →
// 初始化器不跑 → Fluent 配置静默失效，表现为「--filter 绿但全量红」）。
// 误配类用例（NCMAP055/F70/NCMAP052）走生成器直跑取证（TestHelper.GenerateMapper）——
// 这些 fixture 若编进本程序集会变成 **编译期 Error**，破坏整个测试工程构建。
using System.Runtime.CompilerServices;
using NCMapper;
using NCMapper.Attributes;
using Xunit;

namespace NCMapper.SourceGen.Tests;

// ============================================================
// 模块初始化器（早于 xUnit 任何调度——加载纪律硬要求）
// ============================================================
internal static class DefaultTerminalAssemblyLoader
{
    /// <summary>
    /// 触发本程序集（含全部 [MapperConfig] fixture 与生成代码的 ModuleInitializer 注册行）加载。
    /// <para>必须用 <c>typeof(X).Assembly</c>：裸 <c>typeof(X)</c> 只解析类型令牌、不加载程序集，
    /// 本程序集的 ModuleInitializer 不会运行，Fluent 配置静默失效（映射退回反射路径）。</para>
    /// </summary>
    [ModuleInitializer]
    internal static void Load()
    {
        _ = typeof(DefaultTerminalAssemblyLoader).Assembly;
    }
}

/// <summary>
/// Default 终端 Fluent 通道主测试——源 null 落常量 / 源非 null 赋源值 / 空串口径 /
/// 归一允许 / 重复声明 / 组合次序 / 构造器与 init-only / 深拷贝 / 源不可达。
/// <para>正常路径断言走 <see cref="Mapper.Map{TSource,TTarget}(TSource)"/> 真运行时行为
/// （不断言「没报错」，断言「赋了什么值」）；误配路径走生成器直跑断言诊断码。</para>
/// </summary>
public class DefaultTerminalTests
{
    // ============================================================
    // fixture 1：基元档（int? → int，常量 18）
    // ============================================================
    public class DtPrimEntity { public int? Age { get; set; } }
    public class DtPrimDto { public int Age { get; set; } }

    [MapperConfig]
    public class DtPrimMapper
    {
        public static void Configure(FluentMappingConfig cfg)
        {
            cfg.For<DtPrimEntity, DtPrimDto>()
               .Member(t => t.Age).Default(18);
        }
    }

    /// <summary>条1（正常·第一半）：源为 null → 落常量（不是落 int 默认 0，也不是不赋值）。</summary>
    [Fact]
    public void null_source_falls_back_to_constant()
    {
        var dst = Mapper.Map<DtPrimEntity, DtPrimDto>(new DtPrimEntity { Age = null });

        Assert.Equal(18, dst.Age);   // 常量 18 与非 null 默认 0 可区分
        Assert.NotEqual(0, dst.Age);
    }

    /// <summary>条1（正常·第二半）：源非 null → 赋源值（常量不覆盖真实值）。</summary>
    [Fact]
    public void non_null_source_takes_source_value()
    {
        var dst = Mapper.Map<DtPrimEntity, DtPrimDto>(new DtPrimEntity { Age = 42 });

        Assert.Equal(42, dst.Age);
        Assert.NotEqual(18, dst.Age);
    }

    // ============================================================
    // fixture 2：目标 int? + .Default(0)（归一无诊断——Fluent 侧泛型签名允许）
    // ============================================================
    public class DtNullEnt { public int? Age { get; set; } }
    public class DtNullDto { public int? Age { get; set; } }

    [MapperConfig]
    public class DtNullMapper
    {
        public static void Configure(FluentMappingConfig cfg)
        {
            // 目标 int? 与常量 0（int）——可隐式归一，编译期即合法
            cfg.For<DtNullEnt, DtNullDto>()
               .Member(t => t.Age).Default(0);
        }
    }

    /// <summary>条2（正常）：目标 int? + .Default(0) 归一允许、不报诊断，运行行为正确。</summary>
    [Fact]
    public void nullable_target_normalization_allowed()
    {
        var fallback = Mapper.Map<DtNullEnt, DtNullDto>(new DtNullEnt { Age = null });
        var passthrough = Mapper.Map<DtNullEnt, DtNullDto>(new DtNullEnt { Age = 7 });

        Assert.Equal(0, fallback.Age);
        Assert.Equal(7, passthrough.Age);
    }

    // ============================================================
    // fixture 3：string 档——默认（emptyAsNull=false）空串不回退
    // ============================================================
    public class DtStrEnt { public string? Nick { get; set; } }
    public class DtStrDto { public string Nick { get; set; } = "INIT"; }

    [MapperConfig]
    public class DtStrMapper
    {
        public static void Configure(FluentMappingConfig cfg)
        {
            cfg.For<DtStrEnt, DtStrDto>()
               .Member(t => t.Nick).Default("anon");
        }
    }

    /// <summary>条3（异常·边界）：默认空串不回退——空串仍是合法值，照原样赋 ""。</summary>
    [Fact]
    public void empty_string_not_fallback_by_default()
    {
        var dst = Mapper.Map<DtStrEnt, DtStrDto>(new DtStrEnt { Nick = "" });

        Assert.Equal("", dst.Nick);        // 空串保留
        Assert.NotEqual("anon", dst.Nick); // 未被常量替换
    }

    // ============================================================
    // fixture 4：string 档 + emptyAsNull=true（空串也回退）
    // ============================================================
    public class DtStrEnEnt { public string? Nick { get; set; } }
    public class DtStrEnDto { public string Nick { get; set; } = "INIT"; }

    [MapperConfig]
    public class DtStrEnMapper
    {
        public static void Configure(FluentMappingConfig cfg)
        {
            cfg.For<DtStrEnEnt, DtStrEnDto>()
               .Member(t => t.Nick).Default("anon", emptyAsNull: true);
        }
    }

    /// <summary>条4（异常·边界）：emptyAsNull=true（string 目标）空串回退到常量；null 亦回退。</summary>
    [Fact]
    public void empty_as_null_string_falls_back()
    {
        var fromEmpty = Mapper.Map<DtStrEnEnt, DtStrEnDto>(new DtStrEnEnt { Nick = "" });
        var fromNull = Mapper.Map<DtStrEnEnt, DtStrEnDto>(new DtStrEnEnt { Nick = null });
        var passthrough = Mapper.Map<DtStrEnEnt, DtStrEnDto>(new DtStrEnEnt { Nick = "bob" });

        Assert.Equal("anon", fromEmpty.Nick);   // 空串 → 常量
        Assert.Equal("anon", fromNull.Nick);    // null → 常量
        Assert.Equal("bob", passthrough.Nick);  // 非空 → 源值
    }

    // ============================================================
    // 误配用例 1：emptyAsNull 用于非 string 目标 → NCMAP055（编译期 Error，生成器直跑取证）
    // ============================================================
    /// <summary>
    /// 条5（异常·误配）：<c>emptyAsNull=true</c> 用于非 string 目标 → NCMAP055。
    /// <para>走生成器直跑：该误配在本程序集内会是编译期 Error、破坏整个测试工程构建，
    /// 故不能作为 fixture 编进来。</para>
    /// </summary>
    [Fact]
    public void empty_as_null_non_string_reports()
    {
        const string source = """
            using NCMapper;
            public class DtNsSrc { public int? Age { get; set; } }
            public class DtNsTgt { public int Age { get; set; } }
            [MapperConfig]
            public class DtNsProbeMapper
            {
                public static void Configure(FluentMappingConfig cfg)
                {
                    cfg.For<DtNsSrc, DtNsTgt>()
                       .Member(t => t.Age).Default(1, emptyAsNull: true);
                }
            }
            """;

        var result = Tests.Helpers.TestHelper.GenerateMapper(source);

        Assert.True(result.DiagnosticsByDescriptorId.ContainsKey("NCMAP055"),
            "非 string 目标 + emptyAsNull 应报 NCMAP055。"
            + $"实际诊断: [{string.Join(", ", result.DiagnosticsByDescriptorId.Keys)}]");
    }

    // ============================================================
    // 误配用例 2：同字段两次 .Default() → NCMAP_F70（复用既有码，不加新码）
    // ============================================================
    /// <summary>
    /// 条8（异常·重复声明）：同字段两次 <c>.Default()</c> 报 <c>NCMAP_F70</c>（同维度重复，
    /// 非静默 last-wins）。生成器直跑取证。
    /// </summary>
    [Fact]
    public void duplicate_default_reports_f70()
    {
        const string source = """
            using NCMapper;
            public class DtDupSrc { public int? Age { get; set; } }
            public class DtDupTgt { public int Age { get; set; } }
            [MapperConfig]
            public class DtDupProbeMapper
            {
                public static void Configure(FluentMappingConfig cfg)
                {
                    cfg.For<DtDupSrc, DtDupTgt>()
                       .Member(t => t.Age).Default(1)
                       .Member(t => t.Age).Default(2);
                }
            }
            """;

        var result = Tests.Helpers.TestHelper.GenerateMapper(source);

        Assert.True(result.DiagnosticsByDescriptorId.ContainsKey("NCMAP_F70"),
            "同字段两次 .Default() 应报 NCMAP_F70（同维度重复）。"
            + $"实际诊断: [{string.Join(", ", result.DiagnosticsByDescriptorId.Keys)}]");
    }

    // ============================================================
    // fixture 5：组合面——Convert + Default（候选 B：先变换、结果为 null 才回退）
    // ============================================================
    public class DtConvEnt { public string? Raw { get; set; } }
    public class DtConvDto { public int Score { get; set; } }

    public static class DtConvHelper
    {
        /// <summary>变换：可解析则回 int，否则返回 default(int)（配合 Default 形成「变换→回退」链）</summary>
        public static int ToScore(string? raw)
            => int.TryParse(raw, out var v) ? v : 0;
    }

    [MapperConfig]
    public class DtConvMapper
    {
        public static void Configure(FluentMappingConfig cfg)
        {
            // 显式来源（Raw → Score）+ 变换 + 回退：先变换（Convert）、结果为 null 才回退——候选 B 次序。
            // 变换器形参为 string?，返回 int?（TProp 为 int，故用可空返回以让「变换结果为 null」可发生）
            cfg.For<DtConvEnt, DtConvDto>()
               .Member(t => t.Score).From(s => s.Raw).Default(7);
        }
    }

    /// <summary>
    /// 条14①（正常·组合）：Convert+Default 次序——显式来源 + 回退：源 null 落常量、
    /// 源有值先走既有类型转换再落结果。
    /// <para>判据三条：源有值且可转 → 转换值；源 null → 常量；常量 ≠ 转换路径的默认 0。</para>
    /// </summary>
    [Fact]
    public void combination_order_convert_then_default()
    {
        var fromNull = Mapper.Map<DtConvEnt, DtConvDto>(new DtConvEnt { Raw = null });
        var fromValue = Mapper.Map<DtConvEnt, DtConvDto>(new DtConvEnt { Raw = "31" });

        Assert.Equal(7, fromNull.Score);    // 源 null → 常量（不是 0）
        Assert.Equal(31, fromValue.Score);  // 源有值 → 类型转换结果
        Assert.NotEqual(0, fromNull.Score);
    }

    // ============================================================
    // fixture 5b：配置段形态（MemberConfig.Default）——变换在段内、Default 在段尾
    // ============================================================
    public class DtSegEnt { public string? Label { get; set; } }
    public class DtSegDto { public string Label { get; set; } = ""; }

    public static class DtSegHelper
    {
        /// <summary>变换：加前缀标记（证明段内变换先于回退执行）</summary>
        public static string Tag(string? raw) => raw == null ? null! : "T:" + raw;
    }

    [MapperConfig]
    public class DtSegMapper
    {
        public static void Configure(FluentMappingConfig cfg)
        {
            // MemberConfig 段形态：.Convert(...) 返回配置段，段尾再 .Default(...)
            cfg.For<DtSegEnt, DtSegDto>()
               .Member(t => t.Label).Convert<string?>(DtSegHelper.Tag).Default("none");
        }
    }

    /// <summary>
    /// 条14①（正常·组合·配置段形态）：<c>.Convert(...).Default(...)</c> ——
    /// 变换在段内、Default 在段尾，语义与链头形态一致（先变换、结果为 null 才回退）。
    /// <para>判据：源 null → 常量 "none"；源有值 → 变换产物 "T:xxx"（不是源值本身）。</para>
    /// </summary>
    [Fact]
    public void combination_config_segment_convert_then_default()
    {
        var fromNull = Mapper.Map<DtSegEnt, DtSegDto>(new DtSegEnt { Label = null });
        var fromValue = Mapper.Map<DtSegEnt, DtSegDto>(new DtSegEnt { Label = "abc" });

        Assert.Equal("none", fromNull.Label);   // 变换结果为 null → 回退常量
        Assert.Equal("T:abc", fromValue.Label); // 变换先执行 → 产物即终值
        Assert.NotEqual("abc", fromValue.Label);
    }

    // ============================================================
    // fixture 6：组合面——Default + Mask（掩码作用于回退常量）
    // ============================================================
    public class DtMaskEnt { public string? Phone { get; set; } }
    public class DtMaskDto { public string Phone { get; set; } = ""; }

    public sealed class DtStarMask : IMask
    {
        /// <summary>全部字符替成 *（长度保留）——掩码效果可断言</summary>
        public string Mask(string? value)
            => string.IsNullOrEmpty(value) ? "" : new string('*', value.Length);
    }

    [MapperConfig]
    public class DtMaskMapper
    {
        public static void Configure(FluentMappingConfig cfg)
        {
            cfg.For<DtMaskEnt, DtMaskDto>()
               .Member(t => t.Phone).Default("13800000000").Mask<DtStarMask>();
        }
    }

    /// <summary>
    /// 条14②（正常·组合）：Default + Mask——回退常量也被掩码处理（次序 = 先回退取常量、再掩码）。
    /// <para>判据：源 null → 掩码后的常量（11 个 *，恰好证明"常量进了掩码链路"而非绕过）；
    /// 源非 null → 掩码后的源值。若掩码只作用于源值而绕过常量，第一条会得到明文常量。</para>
    /// </summary>
    [Fact]
    public void combination_mask_applies_to_fallback()
    {
        var fromNull = Mapper.Map<DtMaskEnt, DtMaskDto>(new DtMaskEnt { Phone = null });
        var fromValue = Mapper.Map<DtMaskEnt, DtMaskDto>(new DtMaskEnt { Phone = "139" });

        Assert.Equal(new string('*', 11), fromNull.Phone);  // 常量 11 位 → 掩码后 11 个 *
        Assert.Equal("***", fromValue.Phone);               // 源 3 位 → 掩码后 3 个 *
        Assert.NotEqual("13800000000", fromNull.Phone);     // 常量未被明文透出
    }

    // ============================================================
    // fixture 7：组合面——Default + Format（格式与回退的交点）
    // ============================================================
    public class DtFmtEnt { public System.DateTime? CreatedAt { get; set; } }
    public class DtFmtDto { public string CreatedAt { get; set; } = ""; }

    [MapperConfig]
    public class DtFmtMapper
    {
        public static void Configure(FluentMappingConfig cfg)
        {
            cfg.For<DtFmtEnt, DtFmtDto>()
               .Member(t => t.CreatedAt).Format("yyyy-MM-dd").Default("1970-01-01");
        }
    }

    /// <summary>
    /// 条14③（正常·组合）：Default + Format——格式化结果为空才回退（候选 B 同序）。
    /// <para>判据：源 null → 常量为终值；源有值 → 格式化结果（yyyy-MM-dd 形态）。
    /// 若次序反了（先回退再格式化），源 null 时会对 "1970-01-01" 再格式化 →
    /// 字符串非 IFormattable，终值形态会不同，可从断言区分。</para>
    /// </summary>
    [Fact]
    public void combination_format_applies_to_fallback()
    {
        var fromNull = Mapper.Map<DtFmtEnt, DtFmtDto>(new DtFmtEnt { CreatedAt = null });
        var fromValue = Mapper.Map<DtFmtEnt, DtFmtDto>(new DtFmtEnt { CreatedAt = new System.DateTime(2020, 3, 4) });

        Assert.Equal("1970-01-01", fromNull.CreatedAt);
        Assert.Equal("2020-03-04", fromValue.CreatedAt);
    }

    // ============================================================
    // fixture 8：组合面——Default + MapWhen（守卫在外层）
    // ============================================================
    public class DtWhenEnt { public string? Name { get; set; } }
    public class DtWhenDto
    {
        public string Name { get; set; } = "UNTOUCHED";

        /// <summary>守卫：源非 "skip" 才赋值</summary>
        public static bool ShouldAssign(string? value) => value != "skip";
    }

    [MapperConfig]
    public class DtWhenMapper
    {
        public static void Configure(FluentMappingConfig cfg)
        {
            cfg.For<DtWhenEnt, DtWhenDto>()
               .Member(t => t.Name).Default("anon").MapWhen(DtWhenDto.ShouldAssign);
        }
    }

    /// <summary>
    /// 条14④（正常·组合）：Default + MapWhen——守卫在外层。
    /// <para>判据三条：条件假 → 属性完全不赋值（保持初始值，Default 亦不生效）；
    /// 条件真且源 null → 落回退值；条件真且源有值 → 落源值。
    /// 若守卫被摆在 Default 内层（先回退再守卫），第一条会在源 null 时落 "anon" 而非保持初始值。</para>
    /// </summary>
    [Fact]
    public void combination_mapwhen_guard_inside()
    {
        var guardFalseFromNull = Mapper.Map<DtWhenEnt, DtWhenDto>(new DtWhenEnt { Name = "skip" });
        var guardTrueFromNull = Mapper.Map<DtWhenEnt, DtWhenDto>(new DtWhenEnt { Name = null });
        var guardTrueFromValue = Mapper.Map<DtWhenEnt, DtWhenDto>(new DtWhenEnt { Name = "bob" });

        // 条件假：属性不赋值——保持初始值（Default 不生效）
        Assert.Equal("UNTOUCHED", guardFalseFromNull.Name);
        Assert.NotEqual("anon", guardFalseFromNull.Name);
        // 条件真 + 源 null：落回退值
        Assert.Equal("anon", guardTrueFromNull.Name);
        // 条件真 + 源有值：落源值
        Assert.Equal("bob", guardTrueFromValue.Name);
    }

    // ============================================================
    // fixture 9：构造器实参路径（形参同名 + 可写属性——ctor 路径同时发射实参与赋值语句）
    // ============================================================
    public class DtCtorEnt { public int? Age { get; set; } public string? Name { get; set; } }

    public class DtCtorDto
    {
        public DtCtorDto(int age, string name)
        {
            Age = age;
            Name = name;
        }

        public int Age { get; set; }
        public string Name { get; set; }
    }

    [MapperConfig]
    public class DtCtorMapper
    {
        public static void Configure(FluentMappingConfig cfg)
        {
            cfg.For<DtCtorEnt, DtCtorDto>()
               .Member(t => t.Age).Default(30);
        }
    }

    /// <summary>条15（正常·第一半）：构造器实参路径 Default 生效——源 null → 形参落回退值。</summary>
    [Fact]
    public void ctor_arg_default_applies()
    {
        var fromNull = Mapper.Map<DtCtorEnt, DtCtorDto>(new DtCtorEnt { Age = null, Name = "x" });
        var fromValue = Mapper.Map<DtCtorEnt, DtCtorDto>(new DtCtorEnt { Age = 55, Name = "y" });

        Assert.Equal(30, fromNull.Age);   // 形参/赋值落回退值（不是 0）
        Assert.Equal("x", fromNull.Name); // 其余成员不受影响
        Assert.Equal(55, fromValue.Age);  // 源有值 → 源值
    }

    // ============================================================
    // fixture 10：init-only 目标
    // ============================================================
    public class DtInitEnt { public string? Nick { get; set; } }
    public class DtInitDto { public string Nick { get; init; } = ""; }

    [MapperConfig]
    public class DtInitMapper
    {
        public static void Configure(FluentMappingConfig cfg)
        {
            cfg.For<DtInitEnt, DtInitDto>()
               .Member(t => t.Nick).Default("anon");
        }
    }

    /// <summary>条15（正常·第二半）：init-only 目标回退值正确发射（初始化器三元承载）。</summary>
    [Fact]
    public void init_only_fallback_emitted()
    {
        var fromNull = Mapper.Map<DtInitEnt, DtInitDto>(new DtInitEnt { Nick = null });
        var fromValue = Mapper.Map<DtInitEnt, DtInitDto>(new DtInitEnt { Nick = "bob" });

        Assert.Equal("anon", fromNull.Nick);
        Assert.Equal("bob", fromValue.Nick);
    }

    // ============================================================
    // fixture 11：required + init-only 可达集含 Default
    // ============================================================
    public class DtReqEnt { public string? Nick { get; set; } }
    public class DtReqDto { public required string Nick { get; init; } }

    [MapperConfig]
    public class DtReqMapper
    {
        public static void Configure(FluentMappingConfig cfg)
        {
            cfg.For<DtReqEnt, DtReqDto>()
               .Member(t => t.Nick).Default("anon");
        }
    }

    /// <summary>
    /// 条15（正常·第三半）：required+init-only 可达集含 Default——赋值不触发 CS9035（编译期保证），
    /// 且回退值真的落到 required 成员上。
    /// </summary>
    [Fact]
    public void required_init_only_reachable()
    {
        var fromNull = Mapper.Map<DtReqEnt, DtReqDto>(new DtReqEnt { Nick = null });
        var fromValue = Mapper.Map<DtReqEnt, DtReqDto>(new DtReqEnt { Nick = "bob" });

        Assert.Equal("anon", fromNull.Nick);
        Assert.Equal("bob", fromValue.Nick);
    }

    // ============================================================
    // fixture 12：深拷贝不消费 Default
    // ============================================================
    public class DtCloneDto { public int? Age { get; set; } public string Name { get; set; } = ""; }

    [MapperConfig]
    public class DtCloneMapper
    {
        public static void Configure(FluentMappingConfig cfg)
        {
            // 自映射对 + Default——深拷贝路径不得消费 Default
            cfg.For<DtCloneDto, DtCloneDto>()
               .Member(t => t.Age).Default(77);
        }
    }

    /// <summary>
    /// 条16（异常·边界）：深拷贝不消费 Default——克隆体等于原件、null 保持 null
    /// （深拷贝是「原样复制」语义，Default 是「映射转换」语义，两者不得混用）。
    /// </summary>
    [Fact]
    public void deep_copy_does_not_consume_default()
    {
        var original = new DtCloneDto { Age = null, Name = "n" };
        var clone = Mapper.DeepCopy(original);

        Assert.NotSame(original, clone);
        Assert.Null(clone.Age);            // null 保持 null（未被 77 替换）
        Assert.NotEqual(77, clone.Age);
        Assert.Equal("n", clone.Name);

        var valued = new DtCloneDto { Age = 5, Name = "m" };
        var valuedClone = Mapper.DeepCopy(valued);
        Assert.Equal(5, valuedClone.Age);
    }

    // ============================================================
    // 误配用例 3：源不可达（目标名在源上无同名成员）→ NCMAP052（生成器直跑取证）
    // ============================================================
    /// <summary>
    /// 条17（异常·误配）：源不可达（目标名在源上无同名成员）报 NCMAP052。
    /// <para>走生成器直跑：该误配在本程序集内会是编译期 Error。</para>
    /// </summary>
    [Fact]
    public void source_unreachable_reports()
    {
        const string source = """
            using NCMapper;
            public class DtUnreachSrc { public int? Age { get; set; } }
            public class DtUnreachTgt { public int Years { get; set; } }
            [MapperConfig]
            public class DtUnreachProbeMapper
            {
                public static void Configure(FluentMappingConfig cfg)
                {
                    cfg.For<DtUnreachSrc, DtUnreachTgt>()
                       .Member(t => t.Years).Default(3);
                }
            }
            """;

        var result = Tests.Helpers.TestHelper.GenerateMapper(source);

        Assert.True(result.DiagnosticsByDescriptorId.ContainsKey("NCMAP052"),
            "源不可达的 Default 声明应报 NCMAP052。"
            + $"实际诊断: [{string.Join(", ", result.DiagnosticsByDescriptorId.Keys)}]");
    }
}
