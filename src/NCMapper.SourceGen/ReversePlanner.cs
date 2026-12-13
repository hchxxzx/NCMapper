using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;

namespace NCMapper.SourceGen;

/// <summary>
/// 反向映射规划器— C1 耦合点前移：
/// 原输出期经 CodeGenerator.BuildReverseSnapshotTable 回调 transform 期类 MappingExtractor
/// （H-1 唯一实证），现反向规划三方法收敛至本类，CodeGenerator 对 MappingExtractor 的依赖归零。
/// <para>三方法自原宿主逐行迁入（行为逐字节等价，仅宿主类引用变化）：</para>
/// <list type="bullet">
/// <item>BuildReverseSnapshotTable ← CodeGenerator.cs（三消费方唯一构造点）</item>
/// <item>CreateReverseMapping ← MappingExtractor.Materialize.cs（值版反向映射）</item>
/// <item>ApplyReverseGlobalIgnoreFilter ← MappingExtractor.SnapshotConfig.cs（反向全局忽略过滤）</item>
/// </list>
/// <para>正向路径广泛复用的辅助判定（ShouldIgnoreGlobalValue / HasExplicitAttributeValue /
/// GetIgnoreMatchDescriptionValue / ShouldIgnoreInDirectionValue）仍留 MappingExtractor，
/// 经 internal 可见性调用——迁移不产生两份实现（单一事实源）。</para>
/// </summary>
internal static class ReversePlanner
{
    /// <summary>
    /// 三消费方唯一构造点 — 输出期建 mapping → 过滤后反向快照 表。
    /// <para>构造链：CreateReverseMapping → ApplyReverseGlobalIgnoreFilter（isToDto=false 双侧过滤 + NCMAP013/021）；
    /// 反向诊断（NCMAP013/031/033/034 等）在此收敛发射一次。</para>
    /// <para>异常边界：per-mapping try/catch——异常时该 mapping 反向降级（表值 null：
    /// 不生成方法/不注册/不生成扩展）+ NCMAP099，不牵连其余 mapping（与主循环 L-08→M 等价边界）。</para>
    /// </summary>
    /// <param name="spc">源生产上下文（NCMAP099 报告）</param>
    /// <param name="mappings">映射快照集合</param>
    /// <param name="mutualPairs">互指有向对字典</param>
    /// <param name="globalConfig">全局映射配置快照（null/空 → 不过滤）</param>
    /// <param name="diagnostics">per-run 诊断收集器（反向诊断收敛发射）</param>
    /// <returns>mapping → 过滤后反向快照（null = 无反向：空反向/构造异常降级）</returns>
    internal static Dictionary<MappingSnapshot, MappingSnapshot?> BuildReverseSnapshotTable(
        SourceProductionContext spc,
        System.Collections.Immutable.ImmutableArray<MappingSnapshot?> mappings,
        Dictionary<TypeRef, TypeRef> mutualPairs,
        GlobalConfigSnapshot? globalConfig,
        DiagnosticCollector diagnostics)
    {
        var table = new Dictionary<MappingSnapshot, MappingSnapshot?>();
        foreach (var mapping in mappings)
        {
            spc.CancellationToken.ThrowIfCancellationRequested();
            if (mapping == null) continue;
            // NCMAP011 / 互指对：不生成代码的 mapping 无需反向快照（与主循环同过滤）
            if (mapping.SkipCodeGeneration) continue;
            if (CodeGenerator.IsMutualPair(mapping, mutualPairs)) continue;
            try
            {
                var reverse = CreateReverseMapping(mapping, out var reverseDiagnostics);
                // 反向诊断无论反向映射是否生成均发射（空反向不吞诊断， 语义保持）
                diagnostics.AddRange(mapping, reverseDiagnostics);
                if (reverse != null)
                {
                    reverse = ApplyReverseGlobalIgnoreFilter(reverse, mapping, globalConfig, out var filterDiagnostics);
                    diagnostics.AddRange(mapping, filterDiagnostics);
                    // D1：冲突检测落在「全局忽略过滤后的最终反向快照」——过滤前会把全局忽略清单
                    // 本要剔除的写入误判为冲突；过滤后为空（reverse == null）不检测。
                    var filtered = reverse;
                    if (filtered != null)
                    {
                        var conflictDiagnostics = DetectReverseWriteConflicts(mapping, filtered);
                        if (conflictDiagnostics.Count > 0)
                            diagnostics.AddRange(mapping, conflictDiagnostics);
                    }
                }
                table[mapping] = reverse;
                // W-4：统一转接登记——反向快照此后是生成期诊断的键，
                // 而 EmitDiagnostics 只遍历正向 mappings；在此登记归属，消费点（GetAppended）
                // 按正向键展开反向键追加诊断。登记取「落表的最终实例」（过滤重建后的对象），
                // 与 CodeGenerator 发射期消费的键同源（table[mapping] 恒同一引用）。
                if (reverse != null)
                    diagnostics.RegisterReverseKey(mapping, reverse);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // 反向降级——该 mapping 不生成方法/不注册/不生成扩展；正向不受影响
                spc.ReportDiagnostic(Diagnostic.Create(
                    DiagnosticDescriptors.GenerationFailedRule,
                    CodeGenerator.RebuildTargetLocation(mapping) ?? Location.None,
                    mapping.SourceType.FullName, mapping.TargetType.FullName,
                    "反向快照唯一构造点失败（F1）: " + ex.Message));
                table[mapping] = null;
            }
        }
        return table;
    }

    /// <summary>
    /// 构建反向映射快照 — 将 Source→Target 的映射反转为 Target→Source（值版）
    /// <para>语义与符号版 CreateReverseMapping 逐分支同构：自映射跳过、集合索引路径跳过、
    /// ConvertUsing 无源跳过、setter 可写性检查、[MapIgnore] 方向检查；
    /// 点路径/扁平化属性改为反向写回（ReverseWritePath 目标链 + 中间段可写/可实例化校验）。</para>
    /// </summary>
    /// <param name="forward">正向映射快照</param>
    /// <param name="reverseDiagnostics">反向诊断收集（无论返回 null 与否均完整返回——
    /// 反向无可映射属性时 NCMAP013/NCMAP031 不丢失）</param>
    /// <returns>反转后的映射快照；如果无可映射属性则返回null</returns>
    public static MappingSnapshot? CreateReverseMapping(MappingSnapshot forward, out List<DiagnosticSnapshot> reverseDiagnostics)
    {
        // 自映射类型（Source == Target）的正向和反向方法签名相同，跳过反向避免重复生成
        if (TypeRefHelpers.IsSameType(forward.SourceType, forward.TargetType))
        {
            reverseDiagnostics = new List<DiagnosticSnapshot>();
            return null;
        }

        // : Compose 属性存储在 forward.ComposeMappings 而非 PropertyMappings 中，
        // 下方 foreach 只遍历 PropertyMappings，因此 Compose 属性天然不会被反转，无需额外跳过逻辑。

        var reverseMappings = new List<PropertyMappingSnapshot>();
        reverseDiagnostics = new List<DiagnosticSnapshot>();

        // 条件守卫反向剥离——反向派生 pm 一律不复制条件四字段
        //（ConditionMethodRef/Body/ParamName/Shape，下方全部 new PropertyMappingSnapshot 初始化器
        // 均不设置即默认 null/None）——[MapWhen]/.MapWhen 声明语义绑定正向方向（真才映射的
        // 过滤语义不随反向翻转），反向映射恒无条件赋值；反向写回 pm 同构（独立构造不携带）。
        foreach (var pm in forward.PropertyMappings)
        {
            // HasIndex 门提前——原门位于下方 SourcePath.Count > 1
            // 分支内，单段索引路径（Posts[0]）逃逸到普通反向分支 → 反向生成 entity.Posts = dto.X
            //（索引语义丢失），类型不匹配时生成不可编译代码且不发 NCMAP013。门提前后单段/多段
            // 索引路径统一登记跳过（NCMAP013，文案与多段场景统一——"嵌套路径"表述对单段失实）。
            if (pm.HasIndex)
            {
                reverseDiagnostics.Add(new DiagnosticSnapshot
                {
                    DescriptorId = DiagnosticDescriptors.ReverseMappingSkippedRule.Id,
                    Args = new[] { pm.Target.Name, forward.TargetType.FullName, forward.SourceType.FullName, "集合索引路径不适用反向映射（登记跳过）" },
                });
                continue;
            }

            // →执行后设计修订（用户拍板，附录 B）：反向跳过
            // Format 是单向展示声明（格式化输出有损且随文化，反解析不闭合，往返闭合率实证 8 项 3 断 1 损），
            // 裸声明合法、不强制配套。反向映射跳过该属性（不赋值，不编数据）并给警告级提示；
            // 需要往返的用户自行声明 [ConvertBack]/.ConvertBack（可选增强，组合时反向照常消费、无本警告）。
            // （F67 触发落点）：声明面来自 Fluent .Format（Target.HasFluentExplicit）
            // → 报 Fluent 侧 F67（与特性侧 046 同语义分通道——诊断码归属通道对齐；
            // 两支独立站点形态——发射站点静态扫描约定 *.XxxRule.Id 单形态）
            if (pm.FormatString != null && !pm.Target.HasConvertBackUsing)
            {
                if (pm.Target.HasFluentExplicit)
                {
                    reverseDiagnostics.Add(new DiagnosticSnapshot
                    {
                        DescriptorId = DiagnosticDescriptorsFluent.FormatReverseNotConsumedRule.Id,
                        Args = new[] { pm.Target.Name },
                        Location = pm.Target.Location,
                    });
                }
                else
                {
                    reverseDiagnostics.Add(new DiagnosticSnapshot
                    {
                        DescriptorId = DiagnosticDescriptors.MapFormatReverseNotConsumedRule.Id,
                        Args = new[] { pm.Target.Name },
                        Location = pm.Target.Location,
                    });
                }
                continue;
            }

            // Default 终端反向不消费（正向专属）：
            // 反向回填默认值会让「显式把实体字段清空为 null」变得不可能（与 Format 反向跳过同族理由：
            // 默认值是正向展示关切，写回即编数据）。故反向**不生成该属性的写回**，只发 NCMAP054
            // Warning 告知用户该声明在反向不生效——不静默。
            // 两通道同码（NCMAP054 属 Fluent 侧用例承载，但语义对两通道一致——
            // Default 的正向专属是终端语义而非通道语义；与 Format 的 F67/046 分通道编码不同，
            // 这里刻意收为单码以避免双码重复登记）。
            if (pm.HasDefault)
            {
                reverseDiagnostics.Add(new DiagnosticSnapshot
                {
                    DescriptorId = DiagnosticDescriptors.DefaultNotConsumedInReverseRule.Id,
                    Args = new[] { pm.Target.Name },
                    Location = pm.Target.Location,
                });
                continue;
            }

            // 点路径/扁平化反向写回（SourcePath.Count > 1 → 目标链写回：
            // DTO 扁平属性 → 实体嵌套路径赋值，正向读链的镜像）。
            if (pm.SourcePath.Count > 1)
            {
                // 反向写回：目标链 = 正向 SourcePath（含叶）；中间段须 setter 可重复赋值 + 可实例化
                var writePath = pm.SourcePath;
                var leaf = writePath[writePath.Count - 1];
                var writePathOk = true;

                for (var i = 0; i < writePath.Count - 1; i++)
                {
                    var seg = writePath[i];

                    // 中间段 setter 可写性：需要可重复赋值的 public setter
                    // （init-only/private 在对象构造后无法再赋新实例，评估 改动点 2）
                    if (seg.SetMethodAccessibility != Accessibility.Public || seg.IsInitOnly)
                    {
                        var midSetterDesc = seg.SetMethodAccessibility == Accessibility.NotApplicable
                            ? "无 setter（get-only）"
                            : seg.SetMethodAccessibility.ToString().ToLowerInvariant();
                        reverseDiagnostics.Add(new DiagnosticSnapshot
                        {
                            DescriptorId = DiagnosticDescriptors.ReverseMappingSkippedRule.Id,
                            Args = new[] { pm.Target.Name, forward.TargetType.FullName, forward.SourceType.FullName, $"反向写回路径中间节点 {seg.Name} setter 为 {midSetterDesc}，无法赋值" },
                        });
                        writePathOk = false;
                        break;
                    }

                    // 中间节点类型可访问性（生成代码 new 表达式需 public 类型，NCMAP028 同哲学）
                    if (!TypeRefHelpers.IsAccessibleFromGeneratedCode(seg.Type.Accessibility))
                    {
                        reverseDiagnostics.Add(new DiagnosticSnapshot
                        {
                            DescriptorId = DiagnosticDescriptors.ReverseMappingSkippedRule.Id,
                            Args = new[] { pm.Target.Name, forward.TargetType.FullName, forward.SourceType.FullName, $"反向写回路径中间节点 {seg.Name} 类型 {seg.Type.SimpleName} 非 public，无法生成代码" },
                        });
                        writePathOk = false;
                        break;
                    }

                    // 中间节点可实例化：class 非 abstract + 公共无参构造器；
                    // 接口/抽象/无 ctor → NCMAP031 Error 编译阻断（不生成非法代码）
                    if (seg.Type.Kind != TypeKind.Class || seg.Type.IsAbstract || !seg.Type.HasPublicParameterlessCtor)
                    {
                        reverseDiagnostics.Add(new DiagnosticSnapshot
                        {
                            DescriptorId = DiagnosticDescriptors.ReverseMappingWriteBackNotInstantiableRule.Id,
                            Args = new[]
                            {
                                seg.Type.FullName,
                                seg.Name,
                                string.Join(".", writePath.Select(p => p.Name)),
                                forward.TargetType.FullName,
                                forward.SourceType.FullName,
                            },
                            Location = pm.Target.Location,
                        });
                        writePathOk = false;
                        break;
                    }
                }
                if (!writePathOk) continue;

                // 叶段 setter：写回是赋值语义，init-only 叶无法对已有实例赋值
                // （与普通属性反向的构造器路径不同——写回发生在 dst 实例构造/更新之后）
                if (leaf.SetMethodAccessibility != Accessibility.Public || leaf.IsInitOnly)
                {
                    var leafSetterDesc = leaf.SetMethodAccessibility == Accessibility.NotApplicable
                        ? "无 setter（get-only）"
                        : leaf.SetMethodAccessibility.ToString().ToLowerInvariant();
                    reverseDiagnostics.Add(new DiagnosticSnapshot
                    {
                        DescriptorId = DiagnosticDescriptors.ReverseMappingSkippedRule.Id,
                        Args = new[] { pm.Target.Name, forward.TargetType.FullName, forward.SourceType.FullName, $"目标 setter 为 {leafSetterDesc}，无法赋值" },
                    });
                    continue;
                }

                var wbSource = pm.Target;
                var wbTarget = leaf;

                // 源侧 getter 检查（符号版：revSource.GetMethod == null continue）
                if (wbSource.GetMethodAccessibility == Accessibility.NotApplicable) continue;
                // [MapIgnore] 跳过 — 反向映射检查 DTO 属性（revSource）的 Direction，方向为 ToEntity
                if (MappingExtractor.ShouldIgnoreInDirectionValue(wbSource, toDto: false))
                {
                    // NCMAP057（Info）：反向命中使 [ConvertBack] 永不执行——死声明可见化
                    EmitReverseValueDeclarationVetoed(wbSource, reverseDiagnostics);
                    continue;
                }

                // 写回属性快照：SourcePath 单段（读 DTO 扁平属性），ReverseWritePath = 目标链
                // 反向默认不消费 [Convert]（转换器泛型绑定正向方向）；
                // / DTO 属性标 [ConvertBack] → 写回快照携带反向转换器三字段
                // （正向三元组承载，发射端 BuildStaticConverterCall 消费），
                // 且与 NCMAP033 互斥（该属性反向消费的是 [ConvertBack]，不再是"降级不消费"场景）；
                // 未标 [ConvertBack] 时：原 DTO 属性（锚点）/实体叶属性对侧任一标 [Convert] → 登记 NCMAP033
                if (pm.Target.HasConvertBackUsing)
                {
                    // [ConvertBack] 反向写回：转换器 source 参数 = DTO 对象（wbSource 所在类型）
                    // B 形态方法体三字段随三元组复制（GenerateConverterMethods 发射消费）
                    reverseMappings.Add(new PropertyMappingSnapshot
                    {
                        Target = wbTarget,
                        Source = wbSource,
                        SourcePath = new[] { wbSource },
                        ReverseWritePath = writePath,
                        IsFlattened = false,
                        PathOrigin = PathOrigin.Direct,
                        ConverterDeclaringType = pm.Target.ConverterBackDeclaringType,
                        ConverterMethodName = pm.Target.ConverterBackMethodName,
                        ConverterShape = pm.Target.ConverterBackShape,
                        ConverterMethodBody = pm.Target.ConverterBackMethodBody,
                        ConverterMethodParamTypes = pm.Target.ConverterBackMethodParamTypes,
                        ConverterMethodParamNames = pm.Target.ConverterBackMethodParamNames,
                        IsFromJson = pm.IsFromJson,
                    });
                }
                // 「实体叶标注兜底（X2 补齐）」
                // 的 `else if (pm.Source?.HasConvertBackUsing)` 支按 删除段
                // （"[ConvertBack] 双查仲裁"）退役——写回链单查承载侧（wbSource = pm.Target），
                // 与直接分支（:348-367， 同批退役）及运行时
                // BuildReversePathWriteBackFromPath（ExpressionBuilder.Paths.cs:532-534，
                // T5 已删叶兜底）口径合一；叶标注形态落入下方 else →
                // 参与 NCMAP033"降级不消费"判定（不再作互斥豁免）。
                else
                {
                    // 正向转换器信号读 pm 级三字段（采集侧物化，覆盖目标侧/对侧标注两种场景）；
                    // 原 pm.Target/leaf（PropertyRef 级）正向三字段从不物化恒 null → NCMAP033 永不发射（测试守住）
                    // 原 `&& !(pm.Source?.HasConvertBackUsing == true)` 互斥子句随叶兜底退役删除
                    //（兜底退役后叶标注形态确为"降级不消费"，保留豁免会致静默不报，与"编译期给你看"相悖；
                    // 与直接分支同批处理）
                    var hasForwardConverter = pm.ConverterDeclaringType != null;
                    if (hasForwardConverter)
                    {
                        reverseDiagnostics.Add(new DiagnosticSnapshot
                        {
                            DescriptorId = DiagnosticDescriptors.ConvertUsingNotConsumedInReverseRule.Id,
                            Args = new[] { wbSource.Name, forward.TargetType.FullName, forward.SourceType.FullName },
                            Location = pm.Target.Location,
                        });
                    }
                    reverseMappings.Add(new PropertyMappingSnapshot
                    {
                        Target = wbTarget,
                        Source = wbSource,
                        SourcePath = new[] { wbSource },
                        ReverseWritePath = writePath,
                        IsFlattened = false,
                        PathOrigin = PathOrigin.Direct,
                        IsFromJson = pm.IsFromJson,
                    });
                }
                continue;
            }

            // [Convert] 无匹配源属性场景：pm.Source 为 null
            // 反向映射无法处理（无源属性可反向写入），跳过
            if (pm.Source == null)
            {
                reverseDiagnostics.Add(new DiagnosticSnapshot
                {
                    DescriptorId = DiagnosticDescriptors.ReverseMappingSkippedRule.Id,
                    Args = new[] { pm.Target.Name, forward.TargetType.FullName, forward.SourceType.FullName, "ConvertUsing 无对应源属性，无法反向写入" },
                });
                continue;
            }

            var revSource = pm.Target;
            var revTarget = pm.Source;

            // 源侧 getter 检查（符号版：revSource.GetMethod == null continue）
            if (revSource.GetMethodAccessibility == Accessibility.NotApplicable) continue;
            // 反向 setter 门收紧——与正向门同判（非 public
            // 拒绝，init-only 豁免取消——private init 入生成面即 CS0272；原 P1-SHOULD-8 口径废弃）
            if (revTarget.SetMethodAccessibility != Accessibility.Public)
            {
                var setterDesc = revTarget.SetMethodAccessibility == Accessibility.NotApplicable
                    ? "无 setter（get-only）"
                    : revTarget.SetMethodAccessibility.ToString().ToLowerInvariant();
                reverseDiagnostics.Add(new DiagnosticSnapshot
                {
                    DescriptorId = DiagnosticDescriptors.ReverseMappingSkippedRule.Id,
                    Args = new[] { revTarget.Name, forward.TargetType.FullName, forward.SourceType.FullName, $"目标 setter 为 {setterDesc}，无法赋值" },
                });
                continue;
            }
            // [MapIgnore] 跳过 — 反向映射检查 DTO 属性（revSource）的 Direction，方向为 ToEntity
            if (MappingExtractor.ShouldIgnoreInDirectionValue(revSource, toDto: false))
            {
                // NCMAP057（Info）：反向命中使 [ConvertBack] 永不执行——死声明可见化
                EmitReverseValueDeclarationVetoed(revSource, reverseDiagnostics);
                continue;
            }

            // / DTO 属性标 [ConvertBack] → 反向 pm 携带反向转换器
            // 三字段（正向三元组承载，TSource = DTO = revSource 类型，发射端内联静态调用消费）
            // M-22（20260926-001 五轴审查）：承载侧单查——原"实体侧匹配对兜底"
            // 支按 删除段
            // （"[ConvertBack] 双查仲裁"删除）退役，与运行时 PlanCore 单查承载侧及 M-26 同口径；
            // 原 备案随之退役。
            reverseMappings.Add(new PropertyMappingSnapshot
            {
                Target = revTarget,
                Source = revSource,
                SourcePath = new[] { revSource },
                IsFlattened = false,
                PathOrigin = PathOrigin.Direct,
                IsFromJson = pm.IsFromJson,
                // 承载侧（反向 DTO = revSource）单查——原 revTarget 兜底支已删
                ConverterDeclaringType = revSource.ConverterBackDeclaringType,
                ConverterMethodName = revSource.ConverterBackMethodName,
                ConverterShape = revSource.ConverterBackShape,
                // B 形态方法体三字段随三元组同序复制（后同为 revSource 单取）
                ConverterMethodBody = revSource.ConverterBackMethodBody,
                ConverterMethodParamTypes = revSource.ConverterBackMethodParamTypes,
                ConverterMethodParamNames = revSource.ConverterBackMethodParamNames,
            });

            // G2（NCMAP033）：正向带 [Convert] 的直接属性在反向不消费转换器
            // （转换器泛型绑定正向方向），反向按类型转换路径写入；仅在属性成功进入反向快照时登记（避免跳过属性误报）
            // 互斥：DTO 属性标 [ConvertBack] 时反向消费的是反向转换器，非"降级不消费"场景 → 不登记
            // 实体侧 [ConvertBack] 兜底退役后该形态确为"降级不消费" → 不再作互斥豁免（原 扩展句废止）
            if (pm.ConverterDeclaringType != null && !revSource.HasConvertBackUsing)
            {
                reverseDiagnostics.Add(new DiagnosticSnapshot
                {
                    DescriptorId = DiagnosticDescriptors.ConvertUsingNotConsumedInReverseRule.Id,
                    Args = new[] { revSource.Name, forward.TargetType.FullName, forward.SourceType.FullName },
                    Location = pm.Target.Location,
                });
            }

            // G3（NCMAP034）：带 [Mask] 的 DTO 属性参与反向写回（脱敏值将原样写回）
            if (revSource.HasMask)
            {
                reverseDiagnostics.Add(new DiagnosticSnapshot
                {
                    DescriptorId = DiagnosticDescriptors.MaskReverseWriteBackRule.Id,
                    Args = new[] { revSource.Name, forward.TargetType.FullName, forward.SourceType.FullName },
                    Location = pm.Target.Location,
                });
            }
        }

        // 反向无源转换器映射追加 — 实体属性标 [ConvertBack] 且未被
        // 任何正向 pm 消费（覆盖排除集外）的条目逐条追加为反向 pm（Target=实体属性、
        // Source=null、SourcePath=空数组、三元组=反向转换器——TSource=DTO 对象整传、无源字段
        // 实参恒 default 字面量）。
        // 追加序：主 foreach 之后、计数门之前——「仅剩无源条目」最严场景（正向 pm 集合为空）
        // 反向快照仍非 null、反向方法照常生成（验收 #2）；与运行时镜像追加序对齐（暂挂登记 +
        // EmitPendingBackConverters 于写回链后统一发射，附录 D2「写回链后发射」基准）。
        // 发射端零改动复用：GenerateSinglePropertyAssignment 三字段分支（ConverterDeclaringType
        // != null 先于 Source 判空 → srcAccess=null → BuildStaticConverterCall default 字面量实参，
        // 正向无源同通路）；构造器参数匹配路径 无源守卫同消费；
        // 全局忽略过滤对本类条目 Target（实体属性）照常判定（Source 判空 已有）——全局忽略
        // 同样抑制无源反向转换；互指对沿用 BuildReverseSnapshotTable 既有跳过。
        // 运行时镜像：ExpressionBuilder.BuildBackConverterAssignmentForNullSource（无源块前置分支）。
        foreach (var ro in forward.ReverseOnlyConvertBacks)
        {
            // B 形态方法体三字段随三元组复制（ReverseOnly 条目
            // Fluent ConvertBack 反向无源场景的内联转录产物）
            reverseMappings.Add(new PropertyMappingSnapshot
            {
                Target = ro.Target,
                Source = null,
                SourcePath = Array.Empty<PropertyRef>(),
                IsFlattened = false,
                PathOrigin = PathOrigin.Direct,
                ConverterDeclaringType = ro.ConverterDeclaringType,
                ConverterMethodName = ro.ConverterMethodName,
                ConverterShape = ro.ConverterShape,
                ConverterMethodBody = ro.ConverterMethodBody,
                ConverterMethodParamTypes = ro.ConverterMethodParamTypes,
                ConverterMethodParamNames = ro.ConverterMethodParamNames,
            });
        }

        if (reverseMappings.Count == 0)
            return null;

        return new MappingSnapshot
        {
            SourceType = forward.TargetType,
            TargetType = forward.SourceType,
            SourceClassName = forward.TargetClassName,
            TargetClassName = forward.SourceClassName,
            SkipCodeGeneration = forward.SkipCodeGeneration,
            ReportUnmappedTargetMembers = forward.ReportUnmappedTargetMembers,
            ReportUnmappedSourceMembers = forward.ReportUnmappedSourceMembers,
            PropertyMappings = reverseMappings,
            SourceProperties = forward.AllTargetProperties,
            // 反向快照候选来源补齐（R-A-03，第三轮根因钉死）：方向跳过 pm（ToEntity 反向命中）
            // 在上方 :249/:346 被剔出 PropertyMappings，而 required 防护链
            // BuildRequiredMembersWithDeepCopyFallback 的候选来源只有 AllTargetProperties +
            // DeepCopyNodes 两处——反向腿目标（= 正向源）的 required 成员对防护链完全不可见
            // → 不进初始化器 → CS9035。补齐后：候选① 反向目标属性集（含 required/方向位，
            // 经可达集判定产出占位 + NCMAP048）；候选② DeepCopyNodes 兜底域透传（含被
            // Ignore 排除的属性）。消费面实测可控：SnapshotMetadataEmitter 仅消费正向
            // merged.Mappings（反向快照不进元数据发射）；NCMAP001 发射在提取/配置层不读
            // 此字段——反向快照新增填充无额外产物面。
            AllTargetProperties = forward.SourceProperties,
            DeepCopyNodes = forward.DeepCopyNodes,
            Diagnostics = reverseDiagnostics,
            // （反向快照透传）：对级白名单位随反向快照带位
            // 生成期语义正确性承载（反向快照相等性/哈希与后续消费面不再恒缺省）+ 守恒清单登记成本
            //（SnapshotConservationTests mayOmit 同批移除）。收益定性按开工探针结论（/：
            // 运行时注册表无 (Dto,Entity) 反向条目，透传非运行时反向腿必要条件）。
            NoAutoInclude = forward.NoAutoInclude,
            // 双向忽略目标属性名集不透传（反向快照的目标 = 正向源类型，正向记录的是 DTO 侧属性名；
            // 透传会让同名的实体构造形参被误判否决）。反向腿无 MapCtorParam 绑定
            // （绑定只作用于正向目标类型构造器形状），故恒空集为诚实值。
        };
    }

    /// <summary>
    /// 反向同源写目标冲突检测（NCMAP009 提级 Error）— 在「全局忽略过滤后的最终反向快照」上判定：
    /// 同一写目标分组内若存在 ≥2 条反向 pm 的源属性类型相同（同型覆盖冲突），逐对发 Error 级 NCMAP009。
    /// <para>判据三条（D3）：① 来源为正向推导扁平化（<see cref="PathOrigin.DerivedFlatten"/>）的反向 pm
    /// 排除分组——反转时 PathOrigin 恒置 Direct、来源信息被抹掉，故从正向映射构建 DTO 属性名集合携带；
    /// ② 组内按源属性类型（反向 pm 的 Source.Type，DTO 侧）两两比对，仅同型对计入；
    /// ③ Source == null（ReverseOnly 无源转换器）条目不参与分组（已知漏报）。</para>
    /// <para>跨型扇出（组内无同型对）不提级——维持提取期 Warning 语义，与 D6 夹具零改动一致。</para>
    /// </summary>
    /// <param name="forward">正向映射快照（取 SourceType 简单名与 DerivedFlatten 来源集合）</param>
    /// <param name="reverse">过滤后的反向映射快照（分组判定对象）</param>
    /// <returns>冲突诊断集合（同型对逐对一条；Args 四参与提取期同极性，仅 SeverityOverride 提级）</returns>
    private static List<DiagnosticSnapshot> DetectReverseWriteConflicts(
        MappingSnapshot forward, MappingSnapshot reverse)
    {
        var result = new List<DiagnosticSnapshot>();

        // D3①：正向推导扁平化的 DTO 属性名集合。反向 pm 的 Source 恒为正向 pm 的 Target
        // （普通反向分支 revSource = pm.Target、写回分支 wbSource = pm.Target，两分支口径统一），
        // 故按属性名匹配即可判定来源；反转期 PathOrigin 已被抹平为 Direct，无法就地识别。
        var derivedFlattenNames = new HashSet<string>(StringComparer.Ordinal);
        foreach (var fpm in forward.PropertyMappings)
        {
            if (fpm.PathOrigin != PathOrigin.DerivedFlatten) continue;
            if (fpm.Target == null) continue;
            derivedFlattenNames.Add(fpm.Target.Name);
        }

        // D2：按写目标属性分组；order 保分组首次出现序（诊断发射序稳定，增量缓存友好）
        var groups = new Dictionary<string, List<PropertyMappingSnapshot>>(StringComparer.Ordinal);
        var order = new List<string>();
        foreach (var pm in reverse.PropertyMappings)
        {
            // D3③：无源条目（ReverseOnly 无源转换器）不参与分组与判据
            if (pm.Source == null) continue;
            // D3①：推导扁平化来源排除（与正向豁免口径一致——自动行为重复无意义）
            if (derivedFlattenNames.Contains(pm.Source.Name)) continue;

            var key = BuildReverseWriteTargetKey(pm);
            if (!groups.TryGetValue(key, out var members))
            {
                members = new List<PropertyMappingSnapshot>();
                groups[key] = members;
                order.Add(key);
            }
            members.Add(pm);
        }

        foreach (var key in order)
        {
            var members = groups[key];
            if (members.Count < 2) continue;

            // D3②：组内同型对，对序与提取期一致（member0 vs member1、member0 vs member2…），
            // 仅双同型对计入——跨型对不计入，避免把「string→int / string→long」类跨型扇出误提级。
            var head = members[0];
            var headSourceType = head.Source!.Type.NonNullableFullName;
            for (var i = 1; i < members.Count; i++)
            {
                var other = members[i];
                if (!string.Equals(other.Source!.Type.NonNullableFullName, headSourceType, StringComparison.Ordinal))
                    continue;

                // D8：Args 与提取期同极性——{0}/{1} = 两个 DTO（写入方）属性名、
                // {2} = 实体类型简单名（与提取期同粒度）、{3} = 写目标路径键。
                result.Add(new DiagnosticSnapshot
                {
                    DescriptorId = DiagnosticDescriptors.DuplicateFieldMappingRule.Id,
                    SeverityOverride = DiagnosticSeverity.Error,
                    Args = new[]
                    {
                        head.Source!.Name,
                        other.Source!.Name,
                        forward.SourceType.SimpleName,
                        BuildReverseWriteTargetPathKey(head),
                    },
                    Location = head.Target.Location,
                });
            }
        }

        return result;
    }

    /// <summary>
    /// 反向写目标分组键（D2）— 普通形态（ReverseWritePath 为 null 或单段）取
    /// 「容器类型全名 + 目标属性名 + 目标类型 NonNullableFullName」；
    /// 写回形态（ReverseWritePath 多段）以 ReverseWritePath 逐段（名 + 类型）序列替代后两段。
    /// <para>写回形态并入中间段序列的目的：同一叶属性经两条同型导航（Child1.X / Child2.X）
    /// 写的是不同子对象、互不覆盖，仅按末段叶分组会误并成冲突。</para>
    /// <para>容器类型缺失（ContainingType 为 null）以空串占位——未知容器归一类，键形态统一无分支；
    /// 类型段一律 NonNullableFullName，消除 string/string? 可空注解抖动导致的拆组漏报。</para>
    /// </summary>
    /// <param name="pm">反向属性映射快照</param>
    /// <returns>分组键字符串（形态前缀 D/W 隔离两种形态，防跨形态键碰撞）</returns>
    /// <summary>
    /// 反向命中 [MapIgnore] 时 [ConvertBack] 死声明 → NCMAP057（Info）。
    /// <para>反向腿（DTO→Entity）命中忽略即该属性不被写回，[ConvertBack] 转换器永不执行；
    /// 本提示让死声明可见。正向面（[Convert]/[Mask]/[MapFormat]/[MapWhen]）由生成侧
    /// 赋值流跳过点发射，两处判定面方向互斥不重叠。</para>
    /// </summary>
    /// <param name="revSource">反向源属性（DTO 侧属性，[MapIgnore] 与值类声明承载位）</param>
    /// <param name="reverseDiagnostics">反向诊断收集</param>
    private static void EmitReverseValueDeclarationVetoed(
        PropertyRef revSource, List<DiagnosticSnapshot> reverseDiagnostics)
    {
        // 反向面只有 [ConvertBack] 有执行落点；其余值类声明属正向面，反向本就不执行（非否决）
        if (!revSource.HasConvertBackUsing) return;
        // OverrideIgnore=true 同标属矛盾配置（NCMAP022 独占可见性），不重复报——与采集侧
        // EmitValueDeclarationVetoedByMapIgnore 的排除门同口径
        if (revSource.HasOverrideIgnore) return;

        reverseDiagnostics.Add(new DiagnosticSnapshot
        {
            DescriptorId = DiagnosticDescriptors.ValueDeclarationVetoedByMapIgnoreRule.Id,
            Args = new[] { revSource.Name, "[ConvertBack]", "ToEntity" },
            Location = revSource.Location,
        });
    }

    private static string BuildReverseWriteTargetKey(PropertyMappingSnapshot pm)
    {
        var writePath = pm.ReverseWritePath;
        var isWriteBack = writePath != null && writePath.Count > 1;
        var root = (isWriteBack ? writePath![0] : pm.Target).ContainingType;

        var sb = new System.Text.StringBuilder();
        sb.Append(root?.FullName ?? "");
        sb.Append('\u0001');
        sb.Append(isWriteBack ? 'W' : 'D');
        sb.Append('\u0001');
        if (!isWriteBack)
        {
            sb.Append(pm.Target.Name);
            sb.Append('\u0001');
            sb.Append(pm.Target.Type.NonNullableFullName);
        }
        else
        {
            for (var i = 0; i < writePath!.Count; i++)
            {
                if (i > 0) sb.Append('\u0002');
                sb.Append(writePath[i].Name);
                sb.Append('\u0003');
                sb.Append(writePath[i].Type.NonNullableFullName);
            }
        }
        return sb.ToString();
    }

    /// <summary>
    /// 反向写目标路径键（D8 的 Args[3]）— 普通形态取目标属性名；写回形态取 ReverseWritePath
    /// 点连全路径（如 <c>Child1.X</c>），与提取期 <c>GetDuplicateDetectionPathKey</c> 的路径键口径一致，
    /// 防同一 DTO 属性在不同写回链下失去区分度。
    /// </summary>
    /// <param name="pm">反向属性映射快照</param>
    /// <returns>写目标路径键</returns>
    private static string BuildReverseWriteTargetPathKey(PropertyMappingSnapshot pm)
    {
        var writePath = pm.ReverseWritePath;
        if (writePath == null || writePath.Count <= 1) return pm.Target.Name;
        return string.Join(".", writePath.Select(p => p.Name));
    }

    /// <summary>
    /// 全局忽略过滤（反向，值版）— 以 isToDto=false 对反向 PropertyMappings 双侧（源=DTO、目标=实体）
    /// 执行 ShouldIgnoreGlobalValue，过滤后为空 → 返回 null（等同 CreateReverseMapping 空反向）；诊断经 out 完整返回（不吞诊断）。
    /// </summary>
    /// <param name="reverse">反向映射快照</param>
    /// <param name="forward">正向映射快照（对照用）</param>
    /// <param name="config">全局配置快照（null/空 → 不过滤）</param>
    /// <param name="filterDiagnostics">过滤过程产生的诊断（out 返回）</param>
    /// <returns>过滤后的反向映射快照；过滤后为空时为 null</returns>
    internal static MappingSnapshot? ApplyReverseGlobalIgnoreFilter(
        MappingSnapshot reverse, MappingSnapshot forward, GlobalConfigSnapshot? config,
        out List<DiagnosticSnapshot> filterDiagnostics)
    {
        filterDiagnostics = new List<DiagnosticSnapshot>();
        if (config == null || config.IsEmpty) return reverse;

        var pms = reverse.PropertyMappings.ToList();
        for (var i = pms.Count - 1; i >= 0; i--)
        {
            var pm = pms[i];
            // 双侧判定（isToDto=false）：源 = DTO 属性（reverse 的 Source），目标 = 实体属性（reverse 的 Target）
            // OverrideIgnore 豁免与正向同构（HasOverrideIgnore → 不命中）
            var hitSource = pm.Source != null
                && !pm.Source.HasOverrideIgnore
                && MappingExtractor.ShouldIgnoreGlobalValue(pm.Source, config, isToDto: false);
            var hitTarget = !pm.Target.HasOverrideIgnore
                && MappingExtractor.ShouldIgnoreGlobalValue(pm.Target, config, isToDto: false);
            if (!hitSource && !hitTarget) continue;

            // 显式特性命中 → NCMAP021（处置指引，与正向语义一致）；其余场景 NCMAP013 登记跳过
            var hitProp = hitSource ? pm.Source! : pm.Target;
            if (MappingExtractor.HasExplicitAttributeValue(hitProp))
            {
                filterDiagnostics.Add(new DiagnosticSnapshot
                {
                    DescriptorId = DiagnosticDescriptors.ExplicitMappingHitGlobalIgnoreRule.Id,
                    Args = new[] { hitProp.Name, MappingExtractor.GetIgnoreMatchDescriptionValue(hitProp, config, isToDto: false) },
                });
            }
            filterDiagnostics.Add(new DiagnosticSnapshot
            {
                DescriptorId = DiagnosticDescriptors.ReverseMappingSkippedRule.Id,
                Args = new[]
                {
                    pm.Source?.Name ?? pm.Target.Name,
                    forward.TargetType.FullName,
                    forward.SourceType.FullName,
                    "命中全局 ToEntity 忽略清单（F1 对齐）",
                },
                Location = pm.Target.Location,
            });
            pms.RemoveAt(i);
        }

        if (pms.Count == 0) return null;

        // 不可变重建（仅替换 PropertyMappings；其余字段透传）——部分透传站点：12 项反向恒缺省
        // 登记于 SnapshotConservationTests mayOmit 白名单（B3-09 单点指引：新增字段须按白名单
        // 口径决策透传或登记缺省；：NoAutoInclude 由恒缺省转透传，同批移出清单；
        // R-A-03：AllTargetProperties/DeepCopyNodes 由恒缺省转透传（候选来源补齐——
        // CreateReverseMapping 已填，过滤重建丢字段会让防护链再度不可见），同批移出清单）
        return new MappingSnapshot
        {
            SourceType = reverse.SourceType,
            TargetType = reverse.TargetType,
            SourceClassName = reverse.SourceClassName,
            TargetClassName = reverse.TargetClassName,
            SkipCodeGeneration = reverse.SkipCodeGeneration,
            ReportUnmappedTargetMembers = reverse.ReportUnmappedTargetMembers,
            ReportUnmappedSourceMembers = reverse.ReportUnmappedSourceMembers,
            PropertyMappings = pms,
            SourceProperties = reverse.SourceProperties,
            // R-A-03 透传：候选来源字段（CreateReverseMapping 补齐后必须穿透过滤重建，
            // 否则全局忽略过滤后的反向快照 required 防护链再度不可见 → CS9035 复发）
            AllTargetProperties = reverse.AllTargetProperties,
            DeepCopyNodes = reverse.DeepCopyNodes,
            Diagnostics = reverse.Diagnostics,
            // （回验）：本处取 reverse.NoAutoInclude——其余字段自 reverse 透传，
            // CreateReverseMapping 构造补齐后两处值等价
            NoAutoInclude = reverse.NoAutoInclude,
            // 双向忽略目标属性名集恒空集（CreateReverseMapping 不填——见该处说明），
            // 本重建不赋值保持同值
        };
    }
}
