using NCMapper.Attributes;
using NCMapper.Shared;
using System;
using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using System.Reflection;
using static System.Linq.Expressions.Expression;

namespace NCMapper.Internal;

/// <summary>
/// Default 终端策略 — AssignmentKind.Default 执行器（默认值回退）。
/// <para><b>语义</b>：源值为 null → 目标写回退常量；源值非 null → 照常赋源值。
/// <c>EmptyAsNull=true</c>（仅 string 目标）时空串也回退。</para>
/// <para><b>组合次序（候选 B：先变换、结果为 null 才回退）</b>：本策略是<b>最外层</b>兜底——
/// 若目标属性同时标 <c>[Convert]</c>（正向），先调
/// <see cref="ExpressionBuilder.BuildConverterValue"/> 得到变换结果，再对<b>变换结果</b>判 null
/// 用回退常量兜底；变换结果非 null 则落变换值。此序与生成侧
/// <c>CodeGenerator.Mapping.cs</c> 的 Default 发射内核逐字同序（「先转换再回退」），
/// 也与既有「Convert 优先于所有其他转换路径」铁律方向一致。
/// <c>.MapWhen</c> 守卫在外层（<c>ExpressionBuilder</c> 以 <c>IfThen(guard, assignment)</c> 包裹），
/// 条件假时本策略整体不执行（Default 亦不生效）。</para>
/// <para><b>赋值形态</b>：三元条件 <c>Condition(判空, 回退常量, 取值链)</c>。
/// 目标为值类型时回退常量按目标类型重新具类型化（<c>Convert(Constant(v), T)</c>），
/// 避免 <c>Constant(object)</c> 与目标类型不匹配导致表达式构建失败。</para>
/// <para>特性查询走 <see cref="PropertyIgnoreChecker.GetMapDefaultAttribute"/> 缓存方法
/// （对齐 Mask/Format 策略，不裸 GetCustomAttribute）。</para>
/// </summary>
internal sealed class DefaultStrategy : IAssignmentStrategy
{
    /// <summary>
    /// 该策略处理的赋值类别 — <see cref="AssignmentKind.Default"/>。
    /// </summary>
    public AssignmentKind Kind => AssignmentKind.Default;

    /// <summary>
    /// 渲染默认值回退赋值表达式。
    /// <para>无同步变换：<c>target.Prop = src.Prop == null ? 默认值 : src.Prop</c>
    /// （<c>EmptyAsNull</c> 时为 <c>src == null || src == "" ? 默认值 : src</c>）；</para>
    /// <para>有同步 <c>[Convert]</c>：<c>target.Prop = __v == null ? 默认值 : __v</c>
    /// （<c>__v = 转换器调用</c>，以 Block 局部承载「变换一次求值」——不在三元两支各调一次）。</para>
    /// </summary>
    /// <param name="session">构建会话（不可变上下文）</param>
    /// <param name="sourceItem">源属性（Default 必非空——PlanCore 已守卫无源场景）</param>
    /// <param name="targetItem">目标属性</param>
    /// <param name="attr">[MapProperty] 特性（Default 分支不消费）</param>
    /// <param name="plan">赋值计划</param>
    /// <returns>赋值表达式</returns>
    [RequiresDynamicCode("BuildExpression builds expressions via MakeGenericMethod/MakeGenericType or Expression.Compile(). Not supported in AOT.")]
    [RequiresUnreferencedCode("BuildExpression scans type members and attributes via reflection. Some members may be trimmed.")]
    public Expression? BuildExpression(in BuildSession session, PropertyInfo? sourceItem, PropertyInfo targetItem,
        MapPropertyAttribute? attr, AssignmentPlan plan)
    {
        // PlanCore 只在承载侧（DTO 目标属性）命中 [MapDefault] 且正向时才产本 Kind，
        // 进入本策略时特性必非 null；null 属内部不变式违约（与 Mask/Convert 策略同口径）
        var defaultAttr = PropertyIgnoreChecker.GetMapDefaultAttribute(targetItem)
            ?? throw new MapException(ErrorMessages.ConverterExpressionNull(
                targetItem.Name, "（Default Kind 但未查到 MapDefaultAttribute 特性——内部不变式违约）"));

        var (sourceProperty, targetProperty) = AssignmentStrategyResolver.BuildPropertyPair(session, sourceItem!, targetItem);

        // ---- 取值链（候选 B：变换在内、回退在外）----
        // 同步 [Convert] 正向：先变换，变换结果为 null 才回退
        var converterAttr = PropertyIgnoreChecker.GetConvertAttribute(targetItem);
        if (converterAttr != null)
        {
            var converted = ExpressionBuilder.BuildConverterValue(
                sourceItem!, targetItem, converterAttr, sourceProperty, session.SourceParameter)
                ?? throw new MapException(ErrorMessages.ConverterExpressionNull(targetItem.Name));

            // 变换结果一次求值（Block 局部承载）——不在三元两支各调一次转换器
            var convertedVar = Variable(converted.Type, "__default_src");
            var fallbackForConverted = BuildDefaultConstant(defaultAttr.DefaultValue, targetItem.PropertyType);

            // 变换结果可为 null 时判空回退；不可空（值类型非可空）则变换恒非 null，直接落变换值
            var convertedNullable = !converted.Type.IsValueType
                || Nullable.GetUnderlyingType(converted.Type) != null;
            Expression convertedBody = convertedNullable
                ? (Expression)Condition(
                    Equal(convertedVar, Constant(null, converted.Type)),
                    fallbackForConverted,
                    convertedVar)
                : convertedVar;

            return Block(
                new[] { convertedVar },
                Assign(convertedVar, converted),
                Assign(targetProperty, convertedBody));
        }

        // ---- 无变换：直接对源值判空回退 ----
        var isNull = Equal(sourceProperty, Constant(null, sourceProperty.Type));
        Expression condition = isNull;
        if (defaultAttr.EmptyAsNull)
        {
            // 仅 string 目标可用（PlanCore 已按目标类型守卫；此处源必为 string）
            condition = OrElse(isNull, Equal(sourceProperty, Constant("", typeof(string))));
        }

        var fallback = BuildDefaultConstant(defaultAttr.DefaultValue, targetItem.PropertyType);

        // 源可空（引用类型 / Nullable<T>）时三元两支持有相同静态类型；
        // 目标为可空提升形态时补一次 Convert 统一分支类型
        Expression sourceArm = sourceProperty;
        if (sourceArm.Type != targetItem.PropertyType && fallback.Type == targetItem.PropertyType)
        {
            sourceArm = Convert(sourceArm, targetItem.PropertyType);
        }

        return Assign(targetProperty, Condition(condition, fallback, sourceArm));
    }

    /// <summary>
    /// 回退常量的具类型化构建 — 目标类型与常量装箱类型一致时直用，
    /// 否则按目标类型 <c>Convert</c>（隐式/显式常量转换；枚举装箱走 Convert 打通）；
    /// <c>null</c> 常量按目标类型空引用/可空形态发出。
    /// </summary>
    /// <param name="value">特性承载的装箱常量</param>
    /// <param name="targetType">目标属性类型</param>
    /// <returns>目标类型化的常量表达式</returns>
    private static Expression BuildDefaultConstant(object? value, Type targetType)
    {
        if (value == null)
        {
            // 引用类型 / Nullable<T> 可用 null 字面量；值类型（非可空）给 default
            return targetType.IsValueType && Nullable.GetUnderlyingType(targetType) == null
                ? Default(targetType)
                : (Expression)Constant(null, targetType);
        }

        if (value.GetType() == targetType)
            return Constant(value, targetType);

        return Convert(Constant(value, value.GetType()), targetType);
    }
}
