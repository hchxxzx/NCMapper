using NCMapper;
using NCMapper.Attributes;
using NCMapper.Samples.Helpers;

namespace NCMapper.Samples.Fluent;

// ================================================================
// 110 Default 终端 — Fluent .Default(...) 与特性 [MapDefault] 双通道
// 演示面四件事：
//   ① 源 null → 落常量；源非 null → 赋源值（常量不覆盖真实值）；
//   ② 空串口径：默认不回退（空串是合法值）；EmptyAsNull=true 才回退；
//   ③ 双通道等价：同一语义两条写法产出同一结果；
//   ④ Ignore 否决：同标 [MapIgnore] + [MapDefault] 时 Default 不执行（Ignore 优先级最高）。
// 断言可真的失败：期望值全为字面量，写错即 Error。
// ================================================================

/// <summary>Default 终端演示源实体（可空列，演示「缺失」形态）。</summary>
public class DfUserEntity
{
    /// <summary>年龄（可空——null 表示未填）</summary>
    public int? Age { get; set; }

    /// <summary>昵称（可空——null/空串两种「缺失」形态）</summary>
    public string? Nick { get; set; }

    /// <summary>会员等级（可空枚举——null 回退到默认等级）</summary>
    public DfLevel? Level { get; set; }
}

/// <summary>会员等级枚举（演示枚举档 Default）。</summary>
public enum DfLevel
{
    /// <summary>未知（枚举零值）</summary>
    Unknown = 0,

    /// <summary>普通</summary>
    Normal = 1,

    /// <summary>VIP</summary>
    Vip = 2,
}

/// <summary>Default 终端演示目标 DTO — Fluent 通道声明（110 场景 .Default 形态）。</summary>
public class DfUserDto
{
    /// <summary>年龄（null → 18）</summary>
    public int Age { get; set; }

    /// <summary>昵称（null → "匿名"，空串不回退）</summary>
    public string Nick { get; set; } = "";

    /// <summary>会员等级（null → Normal）</summary>
    public DfLevel Level { get; set; }
}

/// <summary>
/// Default 终端演示目标 DTO — 特性通道声明（<c>[MapDefault]</c> 形态，与 <see cref="DfUserDto"/> 同语义）。
/// </summary>
[MapFrom(typeof(DfUserEntity))]
public class DfUserAttrDto
{
    /// <summary>年龄（null → 18）</summary>
    [MapDefault(18)]
    public int Age { get; set; }

    /// <summary>昵称（null → "匿名"）</summary>
    [MapDefault("匿名")]
    public string Nick { get; set; } = "";

    /// <summary>会员等级（null → Normal）</summary>
    [MapDefault(DfLevel.Normal)]
    public DfLevel Level { get; set; }
}

/// <summary>空串开关演示目标 DTO — EmptyAsNull=true 时空串也回退。</summary>
public class DfEmptyAsNullDto
{
    /// <summary>昵称（null 与空串都 → "匿名"）</summary>
    public string Nick { get; set; } = "";
}

/// <summary>Ignore 否决演示目标 DTO — [MapIgnore] 与 [MapDefault] 同标，Default 不执行。</summary>
[MapFrom(typeof(DfUserEntity))]
public class DfVetoDto
{
    /// <summary>年龄（被 Ignore 否决：完全不赋值，保持 int 默认 0，不落 18）</summary>
    [MapIgnore]
    [MapDefault(18)]
    public int Age { get; set; }

    /// <summary>昵称（未标 Ignore，Default 正常生效）</summary>
    [MapDefault("匿名")]
    public string Nick { get; set; } = "";
}

/// <summary>
/// Default 终端 Fluent 通道配置（对应架构图「Default 终端」行）——三档同链：
/// <list type="bullet">
/// <item>基元档：<c>.Member(d =&gt; d.Age).Default(18)</c>（源 <c>int?</c> → 目标 <c>int</c>）</item>
/// <item>string 档：<c>.Member(d =&gt; d.Nick).Default("匿名")</c>（空串不触发，只认 null）</item>
/// <item>enum 档：<c>.Member(d =&gt; d.Level).Default(DfLevel.Normal)</c></item>
/// </list>
/// </summary>
[MapperConfig]
public class DfUserMapper
{
    /// <summary>链式声明入口（方法名任意，签名固定）。</summary>
    /// <param name="cfg">Fluent 配置根</param>
    #region Default_Fluent_Configure
    public static void Configure(FluentMappingConfig cfg)
    {
        cfg.For<DfUserEntity, DfUserDto>()
           .Member(d => d.Age).Default(18)
           .Member(d => d.Nick).Default("匿名")
           .Member(d => d.Level).Default(DfLevel.Normal);
    }
    #endregion
}

/// <summary>空串开关 Fluent 通道配置（<c>emptyAsNull: true</c> 形态）。</summary>
[MapperConfig]
public class DfEmptyAsNullMapper
{
    /// <summary>链式声明入口（方法名任意，签名固定）。</summary>
    /// <param name="cfg">Fluent 配置根</param>
    #region Default_EmptyAsNull_Configure
    public static void Configure(FluentMappingConfig cfg)
    {
        cfg.For<DfUserEntity, DfEmptyAsNullDto>()
           .Member(d => d.Nick).Default("匿名", emptyAsNull: true);
    }
    #endregion
}

/// <summary>
/// 场景 110 — Default 终端双通道演示。
/// <para>断言口径：期望值全为字面量（18 / "匿名" / Normal），写错即 <see cref="OutputHelper.Error"/>；
/// 另设负向断言（空串不得被替换、Ignore 否决后不得落 18），防「看起来都对」的恒真断言。</para>
/// </summary>
public static class DefaultTerminalScenarios
{
    /// <summary>
    /// Fluent 通道三档映射（基元 / string / enum）。
    /// </summary>
    /// <param name="src">源实体</param>
    /// <returns>三档回退后的 DTO</returns>
    public static DfUserDto MapFluent(DfUserEntity src)
        => Mapper.Map<DfUserEntity, DfUserDto>(src)!;

    /// <summary>
    /// 特性通道三档映射（<c>[MapDefault]</c>，与 Fluent 通道同语义）。
    /// </summary>
    /// <param name="src">源实体</param>
    /// <returns>三档回退后的 DTO</returns>
    public static DfUserAttrDto MapAttribute(DfUserEntity src)
        => Mapper.Map<DfUserEntity, DfUserAttrDto>(src)!;

    /// <summary>
    /// 空串开关映射（<c>emptyAsNull: true</c>）。
    /// </summary>
    /// <param name="src">源实体</param>
    /// <returns>空串也回退后的 DTO</returns>
    public static DfEmptyAsNullDto MapEmptyAsNull(DfUserEntity src)
        => Mapper.Map<DfUserEntity, DfEmptyAsNullDto>(src)!;

    /// <summary>
    /// Ignore 否决映射（<c>[MapIgnore]</c> 优先于 <c>[MapDefault]</c>）。
    /// </summary>
    /// <param name="src">源实体</param>
    /// <returns>Age 未赋值、Nick 正常回退的 DTO</returns>
    public static DfVetoDto MapVeto(DfUserEntity src)
        => Mapper.Map<DfUserEntity, DfVetoDto>(src)!;

    /// <summary>
    /// 场景调度 — 顺序执行全部子场景并输出。
    /// </summary>
    #region Default_Run
    public static void Run()
    {
        // 1. Fluent channel: all-null source -> every tier falls back to its constant
        var nullSrc = new DfUserEntity { Age = null, Nick = null, Level = null };
        var nullDto = MapFluent(nullSrc);
        OutputHelper.Dump("110-default-null-falls-back", nullSrc, nullDto);
        if (nullDto.Age != 18)
            OutputHelper.Error($"110-default-null-falls-back: Age should fall back to 18 (actual: {nullDto.Age})");
        if (nullDto.Nick != "匿名")
            OutputHelper.Error($"110-default-null-falls-back: Nick should fall back to 匿名 (actual: \"{nullDto.Nick}\")");
        if (nullDto.Level != DfLevel.Normal)
            OutputHelper.Error($"110-default-null-falls-back: Level should fall back to Normal (actual: {nullDto.Level})");

        // 2. Fluent channel: valued source -> source value wins (constant never overrides it)
        var valueSrc = new DfUserEntity { Age = 42, Nick = "bob", Level = DfLevel.Vip };
        var valueDto = MapFluent(valueSrc);
        OutputHelper.Dump("110-default-source-value-wins", valueSrc, valueDto);
        if (valueDto.Age != 42)
            OutputHelper.Error($"110-default-source-value-wins: Age should keep source value 42 (actual: {valueDto.Age})");
        if (valueDto.Nick != "bob")
            OutputHelper.Error($"110-default-source-value-wins: Nick should keep source value bob (actual: \"{valueDto.Nick}\")");
        if (valueDto.Level != DfLevel.Vip)
            OutputHelper.Error($"110-default-source-value-wins: Level should keep source value Vip (actual: {valueDto.Level})");

        // 3. Empty-string rule: by default (emptyAsNull=false) an empty string does not fall back -- it is a legal value
        var emptySrc = new DfUserEntity { Age = 1, Nick = "", Level = DfLevel.Normal };
        var emptyDto = MapFluent(emptySrc);
        OutputHelper.Dump("110-default-empty-string-kept", emptySrc, emptyDto);
        if (emptyDto.Nick != "")
            OutputHelper.Error($"110-default-empty-string-kept: empty string is a legal value and must not be replaced (actual: \"{emptyDto.Nick}\")");
        if (emptyDto.Nick == "匿名")
            OutputHelper.Error("110-default-empty-string-kept: empty string must NOT fall back to the default constant");

        // 4. EmptyAsNull=true: an empty string falls back just like null
        var eanFromEmpty = MapEmptyAsNull(emptySrc);
        var eanFromNull = MapEmptyAsNull(new DfUserEntity { Nick = null });
        OutputHelper.Dump("110-default-empty-as-null", new { fromEmpty = emptySrc.Nick, fromNull = (string?)null },
            new { emptyInput = eanFromEmpty.Nick, nullInput = eanFromNull.Nick });
        if (eanFromEmpty.Nick != "匿名")
            OutputHelper.Error($"110-default-empty-as-null: emptyAsNull=true should fall back on empty string (actual: \"{eanFromEmpty.Nick}\")");
        if (eanFromNull.Nick != "匿名")
            OutputHelper.Error($"110-default-empty-as-null: emptyAsNull=true should also fall back on null (actual: \"{eanFromNull.Nick}\")");

        // 5. Dual-channel equivalence: attribute [MapDefault] and Fluent .Default agree on every input
        var attrFromNull = MapAttribute(nullSrc);
        var attrFromValue = MapAttribute(valueSrc);
        OutputHelper.Dump("110-default-dual-channel",
            new { nullSrc, valueSrc },
            new { attrFromNull, attrFromValue });
        if (attrFromNull.Age != nullDto.Age || attrFromNull.Nick != nullDto.Nick || attrFromNull.Level != nullDto.Level)
            OutputHelper.Error($"110-default-dual-channel: attribute channel must match fluent channel on null source (attr: {attrFromNull.Age}/{attrFromNull.Nick}/{attrFromNull.Level})");
        if (attrFromValue.Age != valueDto.Age || attrFromValue.Nick != valueDto.Nick || attrFromValue.Level != valueDto.Level)
            OutputHelper.Error($"110-default-dual-channel: attribute channel must match fluent channel on valued source (attr: {attrFromValue.Age}/{attrFromValue.Nick}/{attrFromValue.Level})");

        // 6. Ignore veto: [MapIgnore] has the highest priority -> Default does not execute (property left unassigned)
        var vetoDto = MapVeto(nullSrc);
        OutputHelper.Dump("110-default-ignore-veto", nullSrc, vetoDto);
        if (vetoDto.Age == 18)
            OutputHelper.Error("110-default-ignore-veto: [MapIgnore] must veto [MapDefault] — Age must not receive the fallback 18");
        if (vetoDto.Age != 0)
            OutputHelper.Error($"110-default-ignore-veto: ignored Age should stay at its type default 0 (actual: {vetoDto.Age})");
        if (vetoDto.Nick != "匿名")
            OutputHelper.Error($"110-default-ignore-veto: Nick (no Ignore) should still fall back to 匿名 (actual: \"{vetoDto.Nick}\")");
    }
    #endregion
}
