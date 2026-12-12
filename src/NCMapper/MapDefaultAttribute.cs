using System;

namespace NCMapper.Attributes;

/// <summary>
/// 标注属性在映射时「源值为 null → 落编译期常量」— Default 终端的特性侧形态。
/// <para>用法：<c>[MapDefault(0)]</c> / <c>[MapDefault("")]</c> / <c>[MapDefault(Status.Unknown)]</c> /
/// <c>[MapDefault("未知", EmptyAsNull = true)]</c>。</para>
/// <para><b>语义</b>：源属性可读且其值为 null 时，目标属性写 <see cref="DefaultValue"/>；
/// 源值非 null 时照常赋源值（含类型转换）。空串<b>不</b>算子 null——
/// 需要「空串也回退」须显式开 <see cref="EmptyAsNull"/>（仅 string 目标可用）。</para>
/// <para><b>类型域（特性侧分档）</b>：形参为 <see cref="object"/>，写入前须「可隐式常量转换归一」到目标属性类型。
/// 基元类型 / string / 枚举 / null 四档可直接表达；decimal / Guid / DateTime
/// 无编译期常量形态（C# 语言限制，<c>[MapDefault(1.5)]</c> 的装箱类型是 <c>double</c>，
/// 对 <c>decimal</c> 属性归一失败）→ 这类类型请改用 Fluent <c>.Default(常量)</c> 或 <c>[Convert]</c>。
/// 归一失败由源生成器报 NCMAP050（编译期可见，不静默）。</para>
/// <para><b>方向</b>：仅正向（Entity→DTO）消费。反向派生不消费本特性（属性照常按类型转换写回，
/// 默认值不回填），源生成器报 NCMAP054。</para>
/// <para><b>与 Ignore 的关系</b>：<c>[MapIgnore]</c> 优先级最高——
/// 同标 <c>[MapIgnore] + [MapDefault]</c> 时 Default 不执行（属性不被赋值），并报 NCMAP051 Info 提示；
/// <c>OverrideIgnore</c> 不免除该否决。全局忽略清单则可由 <c>OverrideIgnore</c> 豁免。</para>
/// <para><b>组合次序（候选 B）</b>：先变换（Convert/Format/Mask/FromJson）、结果为 null 才回退；
/// <c>.MapWhen</c> 守卫在外层——条件假时整个属性不赋值（Default 亦不生效）。</para>
/// <para><b>不覆盖的场景</b>：深拷贝（<c>Mapper.DeepCopy</c>）拷贝原样、不消费本特性；
/// 表达式回退（<c>() =&gt; DateTime.Now</c>）不支持——实参须为编译期常量，动态值请走 <c>[Convert]</c>。</para>
/// <para><b>投影路径</b>：实现 <see cref="IProjectionPolicy"/>（<c>RequiresDowngrade =&gt; false</c>，
/// 积极路线）——无锚映射对的主 AsDto 路径翻译为 SQL <c>CASE WHEN ... IS NOT NULL ...</c>，
/// 不触发整个 DTO 降级为二步映射。</para>
/// <para><b>路径说明（无锚不消费口径，与 [Mask]/[MapFormat] 同）</b>：本特性标注在其所在类标
/// <c>[MapFrom]</c>（或经 Fluent 声明为映射目标）时生效；所在类无锚时标注不消费，
/// 无锚属性级标注由 NCMAP019 编译期拦截。</para>
/// </summary>
[AttributeUsage(AttributeTargets.Property, AllowMultiple = false, Inherited = false)]
public class MapDefaultAttribute : Attribute, IProjectionPolicy
{
    /// <summary>
    /// 源值为 null 时的回退常量（装箱形态；写入目标属性前须可隐式常量归一）
    /// </summary>
    public object DefaultValue { get; }

    /// <summary>
    /// 是否把「空串」也当作 null 处理（仅 string 目标可用）；默认 false = 只处理 null
    /// <para>开启后空串与 null 同样落到 <see cref="DefaultValue"/>；非 string 目标标注本项
    /// 由源生成器报 NCMAP055（编译期拦截，不静默）。</para>
    /// </summary>
    public bool EmptyAsNull { get; set; }

    /// <summary>
    /// 命中全局忽略清单时显式豁免；默认 false = 服从全局忽略
    /// <para>豁免作用于映射对整体（与 [Convert]/[Mask]/[MapFormat] 同口径）。
    /// <b>不免除属性级 [MapIgnore] 的否决</b>——<c>[MapIgnore]</c> 为最高优先级显式忽略
    /// （先例：NCMAP022 口径），Default 仍不执行。</para>
    /// </summary>
    public bool OverrideIgnore { get; set; }

    /// <summary>
    /// 回退常量为纯元数据 + CASE WHEN 可翻译路径，不需要投影降级
    /// </summary>
    public bool RequiresDowngrade => false;

    /// <summary>
    /// 创建指定回退常量的特性实例
    /// </summary>
    /// <param name="defaultValue">源为 null 时写入目标属性的常量</param>
    public MapDefaultAttribute(object defaultValue)
    {
        DefaultValue = defaultValue;
    }
}
