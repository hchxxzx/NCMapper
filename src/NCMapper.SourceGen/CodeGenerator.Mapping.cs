using System.Text;
using Microsoft.CodeAnalysis;
using NCMapper.Shared;
namespace NCMapper.SourceGen;

/// <summary>
/// 代码生成器（映射方法生成）— Core/Action/Update/MapList 方法、属性赋值、构造器匹配、内联元素、类型转换与源访问辅助
/// </summary>
internal static partial class CodeGenerator
{
    #region 映射方法生成

    /// <summary>
    /// 生成 Core 映射方法（无 Action 参数，热路径，方法体短可被 JIT 内联）
    /// </summary>
    /// <param name="sb">字符串构建器</param>
    /// <param name="mapping">映射信息</param>
    /// <param name="typeNameMap">类型到"类名+后缀"的映射表，用于嵌套映射引用</param>
    /// <param name="ctx">可选生成上下文（传递全局配置等）</param>
    /// <param name="methodSuffix">方法名后缀（如 "_v2"）</param>
    public static void GenerateCoreMapMethod(StringBuilder sb, MappingSnapshot mapping, Dictionary<TypeRef, string> typeNameMap, GenerationContext? ctx = null, string methodSuffix = "", List<CodeGenerator.SubclassDispatchEntry>? subclassDispatch = null)
    {
        var sourceName = mapping.SourceType.FullName;
        var targetName = mapping.TargetType.FullName;
        var methodName = GetMethodNameWithSuffix(mapping, "Map", methodSuffix);

        // 自引用递归 Map 方法深度保护（与 MapList 同构，见 IsSelfRecursiveMapping 注释）
        var isSelfRecursive = IsSelfRecursiveMapping(mapping);
        if (isSelfRecursive)
        {
            sb.AppendLine($"        /// <summary>");
            sb.AppendLine($"        /// {methodName} 递归深度计数（自引用结构映射，深度保护）");
            sb.AppendLine($"        /// </summary>");
            sb.AppendLine($"        [System.ThreadStatic]");
            sb.AppendLine($"        internal static int s_depth_{methodName};");
            sb.AppendLine();
        }

        sb.AppendLine($"        /// <summary>");
        sb.AppendLine($"        /// 源生成器核心映射：{sourceName} → {targetName}（无 Action，热路径）");
        sb.AppendLine($"        /// </summary>");
        sb.AppendLine($"        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]");

        sb.AppendLine($"        public static {targetName}? {methodName}({sourceName} src)");
        sb.AppendLine($"        {{");

        // MapSubclass 分派链（族 2——Map 族）
        // 体首部、深度卫**之前**（分派先于 ++s_depth，防基类+子类双重计数提前触发
        // MaxRecursionDepth；分派 return 路径不经过 try/finally——深度字段未 ++ 无需归还）。
        // isinst 可赋值匹配（未登记更深派生命中最近登记祖先层）；链序 = 物化期最派生优先排序；
        // 未命中顺序落入既有基类兜底体（不重命名不新增 _base 方法）。
        if (subclassDispatch != null)
        {
            for (var i = 0; i < subclassDispatch.Count; i++)
            {
                var d = subclassDispatch[i];
                sb.AppendLine($"            if (src is {d.MatchTypeFullName} sub_{i}) return {d.CoreMethodName}(sub_{i});");
            }
        }

        if (isSelfRecursive)
        {
            var depthField = $"s_depth_{methodName}";
            sb.AppendLine($"            if (++{depthField} > NCMapper.Mapper.MaxRecursionDepth)");
            sb.AppendLine($"            {{");
            sb.AppendLine($"                --{depthField};");
            sb.AppendLine($"                throw new NCMapper.MapException(NCMapper.ErrorMessages.RecursionDepthExceeded(NCMapper.Mapper.MaxRecursionDepth, typeof({sourceName}).Name, typeof({targetName}).Name), typeof({sourceName}), typeof({targetName}));");
            sb.AppendLine($"            }}");
            sb.AppendLine($"            try");
            sb.AppendLine($"            {{");
        }

        sb.AppendLine($"            if (src is null) return null;");

        bool hasParameterlessCtor = GetConstructors(mapping.TargetType)
            .Any(c => c.Parameters.Count == 0 && c.IsPublic);

        // 绑定非空 → 构造器路径（命中构造器升权选中， /
        // 无参构造器不再短路选器，验收行 2"部分候选"场景；内联门 同步）；
        // 绑定空时谓词与现状逐字节等价
        bool useCtorPath = !hasParameterlessCtor || HasCtorParamBindings(mapping.TargetType);

        if (useCtorPath)
        {
            // ctx 传递（advisory 三站点之一——helper 内去重）
            if (GenerateConstructorMapping(sb, mapping, targetName, ctx: ctx, typeNameMap: typeNameMap))
            {
                // 无公共构造器 → 已生成 throw（MapConfigurationException），方法体到此结束：
                // 跳过属性赋值与 return dst；自递归场景仍需闭合 try/finally（throw 触发 finally 归还深度）
                if (isSelfRecursive)
                {
                    sb.AppendLine($"            }}");
                    sb.AppendLine($"            finally");
                    sb.AppendLine($"            {{");
                    sb.AppendLine($"                --s_depth_{methodName};");
                    sb.AppendLine($"            }}");
                }
                sb.AppendLine($"        }}");
                return;
            }
            // 构造器参数未覆盖的属性仍需赋值（跳过 init-only 和已通过构造器赋值的属性）
            // 构造器一体化形态（实参即首组赋值，构造与赋值不可分）无 Before 插入点 → F37（:86 赋值照旧，钩子不发射）
            ReportBeforeMappingUninsertableIfNeeded(ctx, mapping);
            GeneratePropertyAssignments(sb, mapping, "            ", typeNameMap, skipInitOnly: true, ctx, methodSuffix);
        }
        else
        {
            GeneratePropertyMapping(sb, mapping, targetName, typeNameMap, ctx, methodSuffix);
        }

        AppendAfterMappingCall(sb, mapping, "            ");

        sb.AppendLine($"            return dst;");
        if (isSelfRecursive)
        {
            // 自引用递归 Map：先闭合 try，再 finally 归还深度计数（异常路径也归还，避免残留），最后闭合方法
            sb.AppendLine($"            }}");
            sb.AppendLine($"            finally");
            sb.AppendLine($"            {{");
            sb.AppendLine($"                --s_depth_{methodName};");
            sb.AppendLine($"            }}");
        }
        sb.AppendLine($"        }}");
        sb.AppendLine();
    }

    /// <summary>
    /// 生成 Action 包装方法（复用 Core 方法，仅在有 action 时使用）
    /// </summary>
    /// <param name="sb">字符串构建器</param>
    /// <param name="mapping">映射信息</param>
    /// <param name="methodSuffix">方法名后缀（如 "_v2"）</param>
    public static void GenerateActionMapMethod(StringBuilder sb, MappingSnapshot mapping, string methodSuffix = "")
    {
        var sourceName = mapping.SourceType.FullName;
        var targetName = mapping.TargetType.FullName;
        var coreMethodName = GetMethodNameWithSuffix(mapping, "Map", methodSuffix);
        var actionMethodName = $"{coreMethodName}_WithAction";

        sb.AppendLine($"        /// <summary>");
        sb.AppendLine($"        /// 源生成器映射：{sourceName} → {targetName}（带 Action 回调）");
        sb.AppendLine($"        /// </summary>");
        sb.AppendLine($"        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]");

        sb.AppendLine($"        public static {targetName}? {actionMethodName}({sourceName} src, System.Action<{sourceName}, {targetName}>? action)");
        sb.AppendLine($"        {{");
        sb.AppendLine($"            var dst = {coreMethodName}(src);");
        sb.AppendLine($"            if (dst != null) action?.Invoke(src, dst);");
        sb.AppendLine($"            return dst;");
        sb.AppendLine($"        }}");
        sb.AppendLine();
    }

    /// <summary>
    /// 生成 Update 更新方法（更新已有目标对象，带 Action 回调）
    /// <para>与 Core 方法的属性赋值逻辑一致（值类型直接赋值、引用类型递归映射），
    /// 但不创建新对象——直接赋值到传入的 dst 参数。</para>
    /// <para>跳过 init-only 属性（已有对象无法后续赋值），不涉及构造器参数匹配（dst 已存在）。</para>
    /// </summary>
    /// <param name="sb">字符串构建器</param>
    /// <param name="mapping">映射信息</param>
    /// <param name="typeNameMap">类型到"类名+后缀"的映射表，用于嵌套映射引用</param>
    /// <param name="ctx">可选生成上下文（传递全局配置等）</param>
    /// <param name="methodSuffix">方法名后缀（如 "_v2"）</param>
    public static void GenerateUpdateMapMethod(StringBuilder sb, MappingSnapshot mapping, Dictionary<TypeRef, string> typeNameMap, GenerationContext? ctx = null, string methodSuffix = "", List<SubclassDispatchEntry>? subclassDispatch = null)
    {
        var sourceName = mapping.SourceType.FullName;
        var targetName = mapping.TargetType.FullName;
        var coreMethodName = GetMethodNameWithSuffix(mapping, "Map", methodSuffix);
        var updateMethodName = $"{coreMethodName}_Update";

        sb.AppendLine($"        /// <summary>");
        sb.AppendLine($"        /// 源生成器更新映射：{sourceName} → {targetName}（更新已有目标对象，带 Action 回调）");
        sb.AppendLine($"        /// </summary>");
        sb.AppendLine($"        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]");

        sb.AppendLine($"        public static void {updateMethodName}({sourceName} src, {targetName} dst, System.Action<{sourceName}, {targetName}>? action)");
        sb.AppendLine($"        {{");
        sb.AppendLine($"            if (src is null || dst is null) return;");

        // MapSubclass 双实例匹配分派（族 3——_Update 族）
        // null 卫之后、Before 之前。dst 固定型约束（002 B-1 深层语义）：dst 为调用方已存在实例，
        // 无法"变为"子类实例——src isinst && dst isinst 同时成立才路由子类 Update（全匹配排除
        // 错写路径）；action 经委托逆变透传（Action<S,T> 可赋 Action<子类对>）；
        // dst 运行时非 TTargetDerived → 回落既有基类更新体（残留静默面由 F50③ Info 可见）。
        if (subclassDispatch != null)
        {
            for (var i = 0; i < subclassDispatch.Count; i++)
            {
                var d = subclassDispatch[i];
                sb.AppendLine($"            if (src is {d.MatchTypeFullName} sub_{i} && dst is {d.TargetTypeFullName} subDst_{i})");
                sb.AppendLine($"            {{");
                sb.AppendLine($"                {d.UpdateMethodName}(sub_{i}, subDst_{i}, action);");
                sb.AppendLine($"                return;");
                sb.AppendLine($"            }}");
            }
        }
        /* 复用 GeneratePropertyAssignments（与 Core 方法属性赋值逻辑一致）：
         * skipInitOnly=true 跳过 init-only 属性（已有对象无法后续赋值）。
         * dst 为参数，GeneratePropertyAssignments 生成的 dst.Prop = value 直接赋值到传入对象。 */
        // 赋值前发射 Before——dst 旧值可见（_Update 语义锚，验收 #3）
        AppendBeforeMappingCall(sb, mapping, "            ");
        GeneratePropertyAssignments(sb, mapping, "            ", typeNameMap, skipInitOnly: true, ctx, methodSuffix);
        AppendAfterMappingCall(sb, mapping, "            ");
        sb.AppendLine($"            action?.Invoke(src, dst);");
        sb.AppendLine($"        }}");
        sb.AppendLine();
    }

    #endregion 映射方法生成

    #region 映射方法生成（续）

    /// <summary>
    /// 生成 MapList 方法 — 内联赋值循环
    /// </summary>
    /// <param name="sb">字符串构建器</param>
    /// <param name="mapping">映射信息</param>
    /// <param name="typeNameMap">类型到"类名+后缀"的映射表，用于嵌套映射引用</param>
    /// <param name="ctx">可选生成上下文（传递全局配置等）</param>
    /// <param name="methodSuffix">方法名后缀（如 "_v2"）</param>
    public static void GenerateMapListMethod(StringBuilder sb, MappingSnapshot mapping, Dictionary<TypeRef, string> typeNameMap, GenerationContext? ctx = null, string methodSuffix = "", List<SubclassDispatchEntry>? subclassDispatch = null)
    {
        var sourceName = mapping.SourceType.FullName;
        var targetName = mapping.TargetType.FullName;
        var methodName = GetMethodNameWithSuffix(mapping, "MapList", methodSuffix);

        // 范围扩大：P0 自引用递归 MapList 深度保护
        // 集合属性元素对 == mapping 自身（树形 DTO，如 Category.Children: List<Category>→List<CategoryDto>）
        // 时，生成 MapList 方法会对自引用集合直接递归且无深度保护（运行时 MapperBase 有
        // 线程静态深度计数守卫，生成侧没有）→ 成环数据栈溢出崩溃（实测 Category 测试进程 Stack overflow）。
        // 为递归 MapList 方法生成 ThreadStatic 深度字段 + 入口检查 + try-finally（仅递归方法生成，
        // 常规 MapList 零开销；深度语义与运行时 MaxRecursionDepth 对齐）
        var isSelfRecursive = IsSelfRecursiveMapping(mapping);

        if (isSelfRecursive)
        {
            var depthField = $"s_depth_{methodName}";
            sb.AppendLine($"        /// <summary>");
            sb.AppendLine($"        /// {methodName} 递归深度计数（自引用集合树形映射，深度保护）");
            sb.AppendLine($"        /// </summary>");
            sb.AppendLine($"        [System.ThreadStatic]");
            sb.AppendLine($"        internal static int {depthField};");
            sb.AppendLine();
        }

        sb.AppendLine($"        /// <summary>");
        sb.AppendLine($"        /// 源生成器列表映射：{sourceName} → List&lt;{targetName}&gt;（内联赋值循环 + 预分配容量）");
        sb.AppendLine($"        /// </summary>");
        sb.AppendLine($"        /// <param name=\"sources\">源列表</param>");
        sb.AppendLine($"        /// <returns>映射后的目标列表；sources 为 null 时实际返回 null（null 透传）。签名声明非空仅为满足 Mapper.RegisterGeneratedList 委托契约，运行时 null 语义与简单赋值路径一致</returns>");
        sb.AppendLine($"        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]");

        sb.AppendLine($"        public static System.Collections.Generic.List<{targetName}> {methodName}(System.Collections.Generic.IEnumerable<{sourceName}> sources)");
        sb.AppendLine($"        {{");

        if (isSelfRecursive)
        {
            var depthField = $"s_depth_{methodName}";
            // 入口深度检查（与运行时 MapperBase 的深度守卫语义对齐：
            // 超过 MaxRecursionDepth 视为循环引用，抛 MapException 防栈溢出）
            sb.AppendLine($"            if (++{depthField} > NCMapper.Mapper.MaxRecursionDepth)");
            sb.AppendLine($"            {{");
            sb.AppendLine($"                --{depthField};");
            sb.AppendLine($"                throw new NCMapper.MapException(NCMapper.ErrorMessages.RecursionDepthExceeded(NCMapper.Mapper.MaxRecursionDepth, typeof({sourceName}).Name, typeof({targetName}).Name), typeof({sourceName}), typeof({targetName}));");
            sb.AppendLine($"            }}");
            sb.AppendLine($"            try");
            sb.AppendLine($"            {{");
        }

        sb.AppendLine($"            // 签名非空仅为满足 Mapper.RegisterGeneratedList 委托契约（Func<List<T>, List<T>>），null 透传与简单赋值路径语义一致");
        sb.AppendLine($"            if (sources is null) return null!;");

        // 数组快速路径 — null 元素保留为 null（保持索引一致性 + 精确预分配）
        sb.AppendLine($"            if (sources is {sourceName}[] arr)");
        sb.AppendLine($"            {{");
        sb.AppendLine($"                var list = new System.Collections.Generic.List<{targetName}>(arr.Length);");
        sb.AppendLine($"                for (int i = 0; i < arr.Length; i++)");
        sb.AppendLine($"                {{");
        sb.AppendLine($"                    var src = arr[i];");
        sb.AppendLine($"                    if (src is null)");
        sb.AppendLine($"                    {{");
        sb.AppendLine($"                        list.Add(null!);");
        sb.AppendLine($"                        continue;");
        sb.AppendLine($"                    }}");
        // MapSubclass 元素级分派（族 4 路径①——元素新建目标，
        // dst 固定型不适用，仅源侧 isinst；等价逐元素走 Core 分派语义）
        EmitMapListElementDispatch(sb, subclassDispatch, "                    ", withAction: false);
        GenerateInlineElement(sb, mapping, "                    ", typeNameMap, ctx, methodSuffix);
        sb.AppendLine($"                    list.Add(dst);");
        sb.AppendLine($"                }}");
        sb.AppendLine($"                return list;");
        sb.AppendLine($"            }}");

        // ICollection 路径 — null 元素保留为 null
        sb.AppendLine($"            if (sources is System.Collections.Generic.ICollection<{sourceName}> coll)");
        sb.AppendLine($"            {{");
        sb.AppendLine($"                var list = new System.Collections.Generic.List<{targetName}>(coll.Count);");
        sb.AppendLine($"                foreach (var src in coll)");
        sb.AppendLine($"                {{");
        sb.AppendLine($"                    if (src is null)");
        sb.AppendLine($"                    {{");
        sb.AppendLine($"                        list.Add(null!);");
        sb.AppendLine($"                        continue;");
        sb.AppendLine($"                    }}");
        // 元素级分派（族 4 路径②）
        EmitMapListElementDispatch(sb, subclassDispatch, "                    ", withAction: false);
        GenerateInlineElement(sb, mapping, "                    ", typeNameMap, ctx, methodSuffix);
        sb.AppendLine($"                    list.Add(dst);");
        sb.AppendLine($"                }}");
        sb.AppendLine($"                return list;");
        sb.AppendLine($"            }}");

        // IEnumerable 路径 — null 元素保留为 null
        sb.AppendLine($"            {{");
        sb.AppendLine($"                var list = new System.Collections.Generic.List<{targetName}>();");
        sb.AppendLine($"                foreach (var src in sources)");
        sb.AppendLine($"                {{");
        sb.AppendLine($"                    if (src is null)");
        sb.AppendLine($"                    {{");
        sb.AppendLine($"                        list.Add(null!);");
        sb.AppendLine($"                        continue;");
        sb.AppendLine($"                    }}");
        // 元素级分派（族 4 路径③）
        EmitMapListElementDispatch(sb, subclassDispatch, "                    ", withAction: false);
        GenerateInlineElement(sb, mapping, "                    ", typeNameMap, ctx, methodSuffix);
        sb.AppendLine($"                    list.Add(dst);");
        sb.AppendLine($"                }}");
        sb.AppendLine($"                return list;");
        sb.AppendLine($"            }}");
        if (isSelfRecursive)
        {
            // 自引用递归 MapList：finally 归还深度计数（异常路径也归还，避免残留）
            sb.AppendLine($"            }}");
            sb.AppendLine($"            finally");
            sb.AppendLine($"            {{");
            sb.AppendLine($"                --s_depth_{methodName};");
            sb.AppendLine($"            }}");
        }
        sb.AppendLine($"        }}");
        sb.AppendLine();

        // 带 Action 的 MapList 重载 — 每个元素映射后执行回调
        sb.AppendLine($"        /// <summary>");
        sb.AppendLine($"        /// 源生成器列表映射（带 Action 回调）：{sourceName} → List&lt;{targetName}&gt;");
        sb.AppendLine($"        /// </summary>");
        sb.AppendLine($"        /// <param name=\"sources\">源列表</param>");
        sb.AppendLine($"        /// <param name=\"action\">每个元素映射后的回调</param>");
        sb.AppendLine($"        /// <returns>映射后的目标列表；sources 为 null 时实际返回 null（null 透传）。签名声明非空仅为满足 Mapper.RegisterGeneratedList 委托契约，运行时 null 语义与简单赋值路径一致</returns>");

        sb.AppendLine($"        public static System.Collections.Generic.List<{targetName}> {methodName}(System.Collections.Generic.IEnumerable<{sourceName}> sources, System.Action<{sourceName}, {targetName}>? action)");
        sb.AppendLine($"        {{");
        sb.AppendLine($"            // 签名非空仅为满足 Mapper.RegisterGeneratedList 委托契约（Func<List<T>, List<T>>），null 透传与简单赋值路径语义一致");
        sb.AppendLine($"            if (sources is null) return null!;");
        sb.AppendLine($"            if (action is null) return {methodName}(sources);");
        sb.AppendLine($"            var list = new System.Collections.Generic.List<{targetName}>();");
        sb.AppendLine($"            foreach (var src in sources)");
        sb.AppendLine($"            {{");
        sb.AppendLine($"                if (src is null)");
        sb.AppendLine($"                {{");
        sb.AppendLine($"                    list.Add(null!);");
        sb.AppendLine($"                    continue;");
        sb.AppendLine($"                }}");
        // 元素级分派（族 4 路径④——带 Action 重载；action 语义同构：先映射后回调）
        EmitMapListElementDispatch(sb, subclassDispatch, "                ", withAction: true);
        GenerateInlineElement(sb, mapping, "                ", typeNameMap, ctx, methodSuffix);
        sb.AppendLine($"                action(src, dst);");
        sb.AppendLine($"                list.Add(dst);");
        sb.AppendLine($"            }}");
        sb.AppendLine($"            return list;");
        sb.AppendLine($"        }}");
        sb.AppendLine();
    }

    /// <summary>
    /// 生成 MapListInto 方法 — 批量就地映射
    /// <para>与 GenerateMapListMethod 的差异：入参 IList&lt;TSource&gt; + TTarget[] 目标数组，void 返回；
    /// null 源元素 → continue（C4 槽位保持原值）；destination[i]==null → no-op；
    /// 元素赋值复用 GeneratePropertyAssignments（skipInitOnly: true，与 Update 方法同构——对已有 dst 赋值，
    /// 嵌套引用属性每轮新建子对象 C7）；入参处理两分支（数组快速路径 + 通用索引循环），
    /// 不复刻三分支形态（IList 继承 ICollection，I-1 修订）；自引用递归深度保护同构照搬（v1.3 拍板）</para>
    /// </summary>
    /// <param name="sb">字符串构建器</param>
    /// <param name="mapping">映射信息</param>
    /// <param name="typeNameMap">类型到"类名+后缀"的映射表，用于嵌套映射引用</param>
    /// <param name="ctx">可选生成上下文（传递全局配置等）</param>
    /// <param name="methodSuffix">方法名后缀（如 "_v2"）</param>
    public static void GenerateMapListIntoMethod(StringBuilder sb, MappingSnapshot mapping, Dictionary<TypeRef, string> typeNameMap, GenerationContext? ctx = null, string methodSuffix = "", List<SubclassDispatchEntry>? subclassDispatch = null)
    {
        var sourceName = mapping.SourceType.FullName;
        var targetName = mapping.TargetType.FullName;
        var methodName = GetMethodNameWithSuffix(mapping, "MapListInto", methodSuffix);

        // 自引用递归深度保护 — 与 GenerateMapListMethod（:194-211）同构照搬
        // （v1.3 拍板）：集合属性元素对 == mapping 自身（树形 DTO）时生成独立 ThreadStatic 深度字段 +
        // 入口检查 + try-finally（仅递归方法生成，常规映射零开销；深度语义与运行时 MaxRecursionDepth 对齐）
        var isSelfRecursive = IsSelfRecursiveMapping(mapping);

        if (isSelfRecursive)
        {
            var depthField = $"s_depth_{methodName}";
            sb.AppendLine($"        /// <summary>");
            sb.AppendLine($"        /// {methodName} 递归深度计数（自引用集合树形映射，深度保护）");
            sb.AppendLine($"        /// </summary>");
            sb.AppendLine($"        [System.ThreadStatic]");
            sb.AppendLine($"        internal static int {depthField};");
            sb.AppendLine();
        }

        sb.AppendLine($"        /// <summary>");
        sb.AppendLine($"        /// 源生成器批量就地映射：{sourceName} → {targetName}[]（内联赋值循环，仅覆盖映射字段；复用场景顶层零分配）");
        sb.AppendLine($"        /// </summary>");
        sb.AppendLine($"        /// <param name=\"sources\">源集合</param>");
        sb.AppendLine($"        /// <param name=\"destination\">预分配目标数组（调用方负责初始化每个元素；null 槽位 no-op 跳过，C5）</param>");
        sb.AppendLine($"        /// <param name=\"action\">每个元素映射后的回调，可为 null</param>");
        sb.AppendLine($"        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]");
        sb.AppendLine($"        public static void {methodName}(System.Collections.Generic.IList<{sourceName}> sources, {targetName}[] destination, System.Action<{sourceName}, {targetName}>? action)");
        sb.AppendLine($"        {{");

        if (isSelfRecursive)
        {
            var depthField = $"s_depth_{methodName}";
            // 入口深度检查（与 MapList 版一致：超过 MaxRecursionDepth 视为循环引用，抛 MapException 防栈溢出）
            sb.AppendLine($"            if (++{depthField} > NCMapper.Mapper.MaxRecursionDepth)");
            sb.AppendLine($"            {{");
            sb.AppendLine($"                --{depthField};");
            sb.AppendLine($"                throw new NCMapper.MapException(NCMapper.ErrorMessages.RecursionDepthExceeded(NCMapper.Mapper.MaxRecursionDepth, typeof({sourceName}).Name, typeof({targetName}).Name), typeof({sourceName}), typeof({targetName}));");
            sb.AppendLine($"            }}");
            sb.AppendLine($"            try");
            sb.AppendLine($"            {{");
        }

        // 防御性 null 守卫（公共入口 Mapper.MapListInto 已做 C1/C2 校验；此层保护生成方法被直接调用）
        sb.AppendLine($"            if (sources is null || destination is null) return;");

        // 数组快速路径 — null 源元素 → continue（槽位保持原值）；destination[i]==null → no-op
        sb.AppendLine($"            if (sources is {sourceName}[] srcArr)");
        sb.AppendLine($"            {{");
        sb.AppendLine($"                for (int i = 0; i < srcArr.Length; i++)");
        sb.AppendLine($"                {{");
        sb.AppendLine($"                    var src = srcArr[i];");
        sb.AppendLine($"                    if (src is null) continue;");
        sb.AppendLine($"                    var dst = destination[i];");
        sb.AppendLine($"                    if (dst is null) continue;");
        // MapSubclass 双实例匹配分派（族 5——MapListInto
        // 路径①数组快速路径；双路径必须同插，缺一即该形态静默不分派）。复用子类
        // Update 发射（dst 已存在，与 _Update 同构——dst 固定型双实例匹配；action 逆变透传）。
        EmitListIntoElementDispatch(sb, subclassDispatch, "                    ");
        // 元素赋值 — 复用 GeneratePropertyAssignments（对已有 dst 赋值，与 Update 方法同构；
        // init-only 属性跳过（已有对象无法后续赋值），诊断经 AddDistinct 与 Update 路径去重）
        // 元素赋值前发射 Before（数组快速路径插入点）
        AppendBeforeMappingCall(sb, mapping, "                    ");
        GeneratePropertyAssignments(sb, mapping, "                    ", typeNameMap, skipInitOnly: true, ctx, methodSuffix);
        AppendAfterMappingCall(sb, mapping, "                    ");
        sb.AppendLine($"                    action?.Invoke(src, dst);");
        sb.AppendLine($"                }}");
        sb.AppendLine($"                return;");
        sb.AppendLine($"            }}");

        // 通用索引循环（IList<T>继承 ICollection<T>有 Count；I-1 修订：无需复刻三分支形态）
        sb.AppendLine($"            for (int i = 0; i < sources.Count; i++)");
        sb.AppendLine($"            {{");
        sb.AppendLine($"                var src = sources[i];");
        sb.AppendLine($"                if (src is null) continue;");
        sb.AppendLine($"                var dst = destination[i];");
        sb.AppendLine($"                if (dst is null) continue;");
        // 双实例匹配分派（族 5 路径②通用索引循环——与路径①同构同插）
        EmitListIntoElementDispatch(sb, subclassDispatch, "                ");
        // 元素赋值前发射 Before（通用索引路径插入点）
        AppendBeforeMappingCall(sb, mapping, "                ");
        GeneratePropertyAssignments(sb, mapping, "                ", typeNameMap, skipInitOnly: true, ctx, methodSuffix);
        // ListInto 通用索引路径携带 AfterMapping
        AppendAfterMappingCall(sb, mapping, "                ");
        sb.AppendLine($"                action?.Invoke(src, dst);");
        sb.AppendLine($"            }}");

        if (isSelfRecursive)
        {
            // 自引用递归：finally 归还深度计数（异常路径也归还，避免残留）
            sb.AppendLine($"            }}");
            sb.AppendLine($"            finally");
            sb.AppendLine($"            {{");
            sb.AppendLine($"                --s_depth_{methodName};");
            sb.AppendLine($"            }}");
        }
        sb.AppendLine($"        }}");
        sb.AppendLine();
    }

    /// <summary>
    /// MapList 元素级分派发射（族 4——四个元素路径共用：
    /// 数组/ICollection/IEnumerable/带 Action 重载）。null 元素跳过后、既有内联赋值前插入——
    /// 命中即 list.Add(子类 Core 产物) + continue；未命中顺序落入既有内联基类赋值（兜底）。
    /// 元素新建目标 → dst 固定型不适用（仅源侧 isinst，与逐元素走 Core 分派语义等价）。
    /// </summary>
    /// <param name="sb">字符串构建器</param>
    /// <param name="subclassDispatch">分派链（null/空 = 无登记零发射）</param>
    /// <param name="indent">当前缩进</param>
    /// <param name="withAction">带 Action 重载形态（先映射 → action(src, dst) → Add，语义同构）</param>
    private static void EmitMapListElementDispatch(
        StringBuilder sb, List<SubclassDispatchEntry>? subclassDispatch, string indent, bool withAction)
    {
        if (subclassDispatch == null) return;
        for (var i = 0; i < subclassDispatch.Count; i++)
        {
            var d = subclassDispatch[i];
            if (withAction)
            {
                sb.AppendLine($"{indent}if (src is {d.MatchTypeFullName} sub_{i})");
                sb.AppendLine($"{indent}{{");
                sb.AppendLine($"{indent}    var subDst_{i} = {d.CoreMethodName}(sub_{i});");
                sb.AppendLine($"{indent}    action(src, subDst_{i});");
                sb.AppendLine($"{indent}    list.Add(subDst_{i});");
                sb.AppendLine($"{indent}    continue;");
                sb.AppendLine($"{indent}}}");
            }
            else
            {
                sb.AppendLine($"{indent}if (src is {d.MatchTypeFullName} sub_{i})");
                sb.AppendLine($"{indent}{{");
                sb.AppendLine($"{indent}    list.Add({d.CoreMethodName}(sub_{i}));");
                sb.AppendLine($"{indent}    continue;");
                sb.AppendLine($"{indent}}}");
            }
        }
    }

    /// <summary>
    /// MapListInto 元素级双实例匹配分派发射（族 5
    /// 数组快速路径与通用索引循环两路径同构共用）。dst null 检查后、Before 之前插入——
    /// src isinst &amp;&amp; dst isinst 全匹配 → 复用子类 Update（action 逆变透传）+ continue；
    /// 不全匹配 → 既有就地基类赋值（dst 固定型残留面，F50③ Info 可见）。
    /// </summary>
    /// <param name="sb">字符串构建器</param>
    /// <param name="subclassDispatch">分派链（null/空 = 无登记零发射）</param>
    /// <param name="indent">当前缩进</param>
    private static void EmitListIntoElementDispatch(
        StringBuilder sb, List<SubclassDispatchEntry>? subclassDispatch, string indent)
    {
        if (subclassDispatch == null) return;
        for (var i = 0; i < subclassDispatch.Count; i++)
        {
            var d = subclassDispatch[i];
            sb.AppendLine($"{indent}if (src is {d.MatchTypeFullName} sub_{i} && dst is {d.TargetTypeFullName} subDst_{i})");
            sb.AppendLine($"{indent}{{");
            sb.AppendLine($"{indent}    {d.UpdateMethodName}(sub_{i}, subDst_{i}, action);");
            sb.AppendLine($"{indent}    continue;");
            sb.AppendLine($"{indent}}}");
        }
    }

    /// <summary>
    /// 构造器参数匹配公共逻辑 — 遍历构造器参数，匹配源属性并生成类型转换代码
    /// <para>NCMAP049 构建期拦截（三发射点之一·顶层 record 主路同名臂）：集合对但元素对
    /// 双闸均不命中 → 发诊断＋发射 throw（不再发射 ConvertValue 集合直转）。</para>
    /// </summary>
    /// <param name="mapping">映射信息</param>
    /// <param name="ctor">目标类型构造器</param>
    /// <param name="ctx">生成期上下文（NCMAP049 诊断登记；null 时静默）</param>
    /// <returns>构造器参数表达式列表</returns>
    private static List<string> BuildConstructorArgs(MappingSnapshot mapping, ConstructorRef ctor, GenerationContext? ctx = null)
    {
        var ctorArgs = new List<string>();
        foreach (var param in ctor.Parameters)
        {
            var matched = false;
            // 显式绑定优先——绑定表命中替代同名比对（谓词变化）；
            // SourcePropertyName null（未用 MapCtorParam）恒 false——产物与现状逐字节等价
            if (TryBuildBoundConstructorArg(mapping, param, out var boundArg, ctx))
            {
                ctorArgs.Add(boundArg);
                continue; // 绑定已产实参——跳过同名匹配与 default 回落
            }
            foreach (var pm in mapping.PropertyMappings)
            {
                // 反向写回属性由赋值路径生成（写链+null 创建），不参与构造器参数匹配
                if (pm.IsReverseWriteBack) continue;

                if (System.StringComparer.OrdinalIgnoreCase.Equals(pm.Target.Name, param.Name))
                {
                    // [MapIgnore] 方向控制 — 忽略的属性不匹配构造器参数，走默认值路径
                    if (ShouldSkipForDirectionPair(pm, IsToDtoMapping(mapping))) break;

                    var paramType = param.Type.FullName;
                    // [Convert] 无源属性（SourceProperty == null）时，
                    // 参数类型不依赖源属性——方法引用形态渲染 R6-b 静态调用（T1 M(default)/T2 M(src)/
                    // T3 M(src, default)/T0 M()），接口形态（退役期）直接 default(参数类型)，
                    // 避免 NRE 被 per-mapping try/catch 吞掉报 NCMAP099 导致整个映射族丢失。
                    if (pm.Source == null)
                    {
                        // 守卫三元（条件假 → 构造器参数显式 default）；T1 无源已由
                        // 物化期 F43 门拦截不附着守卫，此处仅 T2（整源）可包裹
                        ctorArgs.Add(ApplyWhenToConstructorArg(pm, pm.ConverterDeclaringType != null
                            ? BuildStaticConverterCall(pm.ConverterDeclaringType, pm.ConverterMethodName!,
                                pm.ConverterShape, null, "src")
                            : $"default({paramType})", param.Type));
                        matched = true;
                        break;
                    }
                    var srcAccess = BuildSourceAccess(pm);
                    var srcPropType = pm.Source!.Type.FullName;

                    // 守卫三元（条件假 → 构造器参数显式 default；
                    // 表达式列表上下文无法 if 化/局部变量承载，三元形态—— 风险点②）
                    // 1318（TB-20261210-01 C2）：集合→集合 enum-path 元素对 → 逐元素转换管线
                    //（三发射点之一·顶层 record 主路，AC-7 载体；漏改本处即 AC-7 变红）
                    string rawArg;
                    if (TryBuildCollectionElementConstructorArg(pm.Source!.Type, param.Type, srcAccess) is { } collArg)
                    {
                        rawArg = collArg;
                    }
                    else if (srcPropType == paramType)
                        rawArg = $"{srcAccess}";
                    else if (TypeRefHelpers.IsImplicitConvertible(pm.Source!.Type, param.Type))
                        rawArg = $"({paramType}){srcAccess}";
                    else if (IsCollectionCtorPairNotConvertible(pm.Source!.Type, param.Type))
                    {
                        // NCMAP049 构建期拦截（三发射点之一）：集合对但元素对双闸均不命中 →
                        // 发诊断＋发射 throw（不再发射 ConvertValue 集合直转；标量对不拦截，落下方回退臂）
                        ReportCollectionCtorPairNotConvertible(ctx, mapping, pm.Source!.Name, pm.Source!.Type, param.Name, param.Type);
                        rawArg = BuildCollectionCtorPairThrowArg(mapping, pm.Source!.Name, pm.Source!.Type, param.Name, param.Type);
                    }
                    else
                        rawArg = $"NCMapper.TypeConvertHelper.ConvertValue<{srcPropType}, {paramType}>({srcAccess})!";

                    // Default 终端（[MapDefault] / Fluent .Default）——构造器实参是**表达式上下文**，
                    // 用三元形态承载「取值链为 null → 回退常量」，与赋值层同序（变换在内、回退在外）。
                    // 共用 BuildDefaultFallbackLiteral 常量单点 + BuildDefaultTernaryExpr 三元单点。
                    if (pm.HasDefault)
                        rawArg = BuildDefaultTernaryExprForCtor(pm, rawArg, param.Type);

                    ctorArgs.Add(ApplyWhenToConstructorArg(pm, rawArg, param.Type));

                    matched = true;
                    break;
                }
            }

            if (!matched)
            {
                if (param.HasExplicitDefaultValue)
                    ctorArgs.Add(FormatExplicitDefault(param.ExplicitDefaultValue, param.Type));
                else if (param.Type.IsReferenceType)
                    ctorArgs.Add("null");
                else
                    ctorArgs.Add($"default({param.Type.FullName})");
            }
        }
        return ctorArgs;
    }

    private static bool GenerateConstructorMapping(StringBuilder sb, MappingSnapshot mapping, string targetName, IReadOnlyList<string>? initOnlyMembers = null, string methodSuffix = "", GenerationContext? ctx = null, Dictionary<TypeRef, string>? typeNameMap = null)
    {
        // 选器单点（加权 + advisory——helper 内 AddDistinct 去重）；
        // 绑定集合为空时与既有 Where(IsPublic).OrderByDescending(Count).FirstOrDefault() 等价
        var ctor = SelectTargetConstructor(mapping, ctx);

        if (ctor == null)
        {
            // 无公共构造器 → 生成期直接抛 MapConfigurationException（方案甲，返回 true 表示已 throw）
            // 不可回退公共门面 Mapper.Map：该类型对的生成方法已注册为 GeneratedCache.CoreFunc，
            // 门面命中自身 → 无限互递归 → StackOverflow（崩溃根因）；
            // 行为对齐运行时 MapperBase 路径（抛 MapConfigurationException），双路径同调
            // ErrorMessages.NoPublicConstructor（ErrorMessages 已 public，生成代码可引用）
            sb.AppendLine($"            throw new NCMapper.MapConfigurationException(");
            sb.AppendLine($"                NCMapper.ErrorMessages.NoPublicConstructor(typeof({targetName}).Name),");
            sb.AppendLine($"                typeof({mapping.SourceType.FullName}), typeof({targetName}));");
            return true;
        }
        if (ctor.Parameters.Count == 0)
        {
            // 有无参公共构造器 → 直接构造（原回退 Mapper.Map 会命中自身注册项递归；
            // new T() 语义等价且无递归风险；后续属性赋值路径照常生成）
            // Q7无参构造 + init-only 成员 → 对象初始化器补充赋值
            // required 成员（CS9035 防护）：init-only 走表达式化链取源值（构造后无法赋值）；
            // 非 init-only 占位（占位值由随后的 GeneratePropertyAssignments 语句覆盖）。
            // 排除集：既有初始化器成员（requiredInitOnlyMembers 自带去重）；
            // DeepcopyNodes 候选补齐被 .Ignore() 排除的 required 属性（required+MapIgnore 组合——
            // 占位承载不拷贝语义）+ init-only 无 pm 时 src 直取（表达式化链不可达的唯一合法发射位）。
            var requiredInitOnlyMembers = BuildRequiredInitOnlyMembers(mapping, typeNameMap ?? new Dictionary<TypeRef, string>(), initOnlyMembers ?? (IReadOnlyList<string>)Array.Empty<string>(), Array.Empty<string>(), ctx);
            var coveredNames = CollectCoveredTargetNames(ctor);
            // requiredInitOnlyMembers 自带成员名去重（existingMembers 提取 + coveredNames 并集）
            // 排除集须并入**已有 initOnlyMembers 的成员名**：BuildRequiredInitOnlyMembers 内部已把
            // initOnlyMembers 名字记入自己的 covered 集（故它不会重复产出同一成员），但 combined 列表
            // 是把「原文 initOnlyMembers」与「requiredInitOnlyMembers」两个列表拼接——若 initOnlyMembers
            // 里已含某 required+init-only 成员（init-only 构建期本就收录 required 成员），拼接后同一
            // 成员出现两次 → CS1912「成员初始化重复」（实测：无参构造类 + required init-only 成员
            // + 任一 [Convert] 迫使走本分支②时必现）。此处把 initOnlyMembers 成员名并入排除集，
            // 使 requiredInitOnlyMembers 不再产出已在原文列表中的成员。
            var initOnlyMemberNames = new HashSet<string>(System.StringComparer.OrdinalIgnoreCase);
            foreach (var m in initOnlyMembers ?? Array.Empty<string>())
            {
                var n = ExtractMemberName(m);
                if (n != null) initOnlyMemberNames.Add(n);
            }
            var requiredPlaceholderMembers = BuildRequiredMembersWithDeepCopyFallback(mapping, coveredNames.Union(initOnlyMemberNames).Union(requiredInitOnlyMembers.Select(ExtractMemberName).Where(n => n != null).Select(n => n!)), new Dictionary<string, string>(System.StringComparer.OrdinalIgnoreCase), ctx);
            var combined = new List<string>(initOnlyMembers ?? Array.Empty<string>());
            // requiredInitOnlyMembers 中排除已在 initOnlyMembers 里的成员（唯一性：初始化器内每成员只能赋一次）
            combined.AddRange(requiredInitOnlyMembers.Where(m =>
            {
                var n = ExtractMemberName(m);
                return n == null || !initOnlyMemberNames.Contains(n);
            }));
            combined.AddRange(requiredPlaceholderMembers);
            // W-1：无参形态统一「无条件 new T() + 初始化器非空才追加 { ... }」——
            // init-only 全跳过时 combined 为空 → 后缀 ()（旧 BuildInitializerSuffix 空成员返回空串，
            // 产出 var dst = new T; → CS1526）；禁止补占位成员（用户裁决①）：空初始化器是合法终态。
            sb.AppendLine($"            var dst = new {targetName}{BuildParameterlessInitializerSuffix(combined)};");
            return false;
        }

        var ctorArgs = BuildConstructorArgs(mapping, ctor, ctx);
        // Q7构造器参数 + init-only 成员对象初始化器（C# 允许 new T(args) { Prop = expr }）
        // required 成员（CS9035 防护，W-2 规则探针实测口径）：构造器实参**不豁免** required 义务
        //（未标 [SetsRequiredMembers] 时 new T(args) 仍报 CS9035）——被构参覆盖的 required 成员
        // 须在初始化器后缀补一条赋值，值复用构参同一表达式（再赋 default 会覆盖真实值）；
        // required+init-only 恒走表达式化链单一事实源（init-only 初始化器成员只能赋一次）。
        var requiredMembers = BuildRequiredCtorPathMembers(mapping, ctor, ctorArgs, typeNameMap, initOnlyMembers, ctx);
        var combinedRequired = new List<string>(initOnlyMembers ?? Array.Empty<string>());
        combinedRequired.AddRange(requiredMembers);
        sb.Append($"            var dst = new {targetName}(");
        sb.Append(string.Join(", ", ctorArgs));
        sb.AppendLine($"){BuildInitializerSuffix(combinedRequired)};");
        return false;
    }

    /// <summary>
    /// 构造器路径 required 成员初始化器成员（CS9035 防护，W-2 规则探针实测口径）——
    /// 构造器实参不豁免 required 义务（未标 [SetsRequiredMembers] 时 new T(args) 仍报 CS9035）。
    /// <para>分派：required + init-only → BuildRequiredInitOnlyMembers 表达式化链取源值
    ///（init-only 成员初始化器内只能赋一次，恒走表达式化链单一事实源，不与构参表达式冲突）；
    /// required 非 init-only → 构参同名表达式复用（构参覆盖场景）或 default 占位
    ///（构参未覆盖场景，随语句覆盖）。成员来源 = AllTargetProperties（覆盖未建 pm 的属性——
    /// 构参名命中即表达式复用，不依赖 pm 存在）。</para>
    /// <para>字节不变门：无遗漏的 required 成员返回空列表，产物零变化。</para>
    /// </summary>
    /// <param name="mapping">映射快照</param>
    /// <param name="ctor">选中构造器</param>
    /// <param name="ctorArgs">BuildConstructorArgs 产物（与 ctor.Parameters 顺序一一对应）</param>
    /// <param name="typeNameMap">类型到"类名+后缀"映射表（init-only 表达式化链消费）</param>
    /// <param name="initOnlyMembers">既有 init-only 初始化器成员（existingMembers 去重输入）</param>
    /// <param name="ctx">生成上下文（诊断收集；可为 null）</param>
    /// <param name="assignmentsFollow">初始化器之后是否有属性赋值语句流（标准分支②后随
    /// GeneratePropertyAssignments = true；内联构造器一体化路径 = false——占位即终值）</param>
    /// <returns>required 初始化器成员列表（"Prop = expr" 形式）</returns>
    private static List<string> BuildRequiredCtorPathMembers(MappingSnapshot mapping, ConstructorRef ctor, List<string> ctorArgs, Dictionary<TypeRef, string>? typeNameMap, IReadOnlyList<string>? initOnlyMembers, GenerationContext? ctx, bool assignmentsFollow = true)
    {
        var members = new List<string>();
        // 构参表达式复用表：形参名 → ctorArgs 同位表达式（BuildConstructorArgs 按 Parameters 顺序产出）
        var ctorArgByName = new Dictionary<string, string>(System.StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < ctor.Parameters.Count && i < ctorArgs.Count; i++)
        {
            ctorArgByName[ctor.Parameters[i].Name] = ctorArgs[i];
        }
        // required + init-only：恒走表达式化链（init-only 初始化器成员只能赋一次——构参表达式
        // 复用与表达式化产物并存的 CS9122 面不进入；表达式化链内部经 existingMembers 去重）。
        // coveredNames 传空：构参覆盖**不豁免** required 义务（W-2 规则探针实测口径）——
        // required+init-only 被构参覆盖时同样必须在初始化器出现（表达式化链单一事实源，
        // 其源值语义与构参同名实参一致）。
        var reqInitOnlyMembers = BuildRequiredInitOnlyMembers(mapping, typeNameMap ?? new Dictionary<TypeRef, string>(), initOnlyMembers ?? (IReadOnlyList<string>)Array.Empty<string>(), Array.Empty<string>(), ctx);
        // 已有 init-only 成员名集（去重基准）：init-only 构建期本就收录 required+init-only 成员，
        // 若 reqInitOnlyMembers 再产出同一成员，拼接后初始化器内重复赋值 → CS1912。
        // BuildRequiredInitOnlyMembers 内部把 existingMembers 名并入自身 covered 集，故它不会重复
        // 产出「已存在于 initOnlyMembers」的成员——但为防其内部判定与外部拼接口径分叉，此处仍显式过滤。
        var existingInitOnlyNames = new HashSet<string>(System.StringComparer.OrdinalIgnoreCase);
        if (initOnlyMembers != null)
        {
            foreach (var member in initOnlyMembers)
            {
                var name = ExtractMemberName(member);
                if (name != null) existingInitOnlyNames.Add(name);
            }
        }
        members.AddRange(reqInitOnlyMembers.Where(m =>
        {
            var n = ExtractMemberName(m);
            return n == null || !existingInitOnlyNames.Contains(n);
        }));
        // required 非 init-only：构参覆盖 → 复用构参表达式；构参未覆盖 → default 占位（随语句覆盖）。
        // 排除集：既有 init-only 成员 + reqInitOnlyMembers 产物（同成员不得两处出现）；
        // 方向跳过 pm 不排除（required 占位承载"不拷贝"语义，与 W-2 深拷贝侧对齐）。
        // DeepcopyNodes 候选补齐被 .Ignore() 排除的 required 属性（required+MapIgnore 组合）。
        var covered = new HashSet<string>(System.StringComparer.OrdinalIgnoreCase);
        if (initOnlyMembers != null)
        {
            foreach (var member in initOnlyMembers)
            {
                var name = ExtractMemberName(member);
                if (name != null) covered.Add(name);
            }
        }
        foreach (var member in reqInitOnlyMembers)
        {
            var name = ExtractMemberName(member);
            if (name != null) covered.Add(name);
        }
        members.AddRange(BuildRequiredMembersWithDeepCopyFallback(mapping, covered, ctorArgByName, ctx, assignmentsFollow));
        return members;
    }

    /// <summary>
    /// 构建 required 成员占位/源值混合成员（CS9035 防护，缺口②补齐——required + [MapIgnore] 组合）。
    /// <para>AllTargetProperties 不含被 .Ignore()（Both）排除的属性（物化期 continue 不入候选），
    /// 但 required 义务与忽略声明正交——本 helper 以 DeepCopyNodes 目标节点属性图（含被 Ignore 的
    /// 属性，完整 public 可读面）补齐候选来源。</para>
    /// <para>分派形态（W-2 对齐 + 方向感知）：
    ///  - 构参覆盖 → 复用构参表达式（同一真实值，占位会覆盖构参传入值）；
    ///  - init-only 且源可达 → 直接取 src 属性（值类型/string 直取，引用类型 null 守卫三元）；
    ///  - 其余 → default 占位（**必须产出占位**——continue 跳过会让 covered 已含该名，
    ///    占位链不再产出 → CS9035 复发，把"不拷贝"变成"编译不过"）。</para>
    /// <para>方向语义由「源可达集」承载（review-1 第二层根因裁决，第三条路——优于方案甲/乙）：
    /// 可达集 = 存在同名 pm ∧ pm 有源属性 ∧ 未被方向跳过（<see cref="ShouldSkipForDirectionPair"/>
    /// 与赋值流同判）。方向性 [MapIgnore]/.Ignore(direction) 的 pm **全量保留**在候选①
    ///（特性侧仅双向在遍历门排除、Fluent 侧仅 null/0 排除），方向跳过 pm 被可达集排除 → 占位；
    /// ToEntity 正向 pm 不跳过 → 入集 → src 直取（不丢该拷的拷贝）。候选②兜底域成员 = 被排除出
    /// 候选①者（双向忽略/白名单/冲突门——全部"不拷贝"意图）→ 恒占位，无方向歧义：
    /// 不补 DeepCopyPropertyShape 方向位（对分类器无消费方，三处测试锁步成本不换语义增益）。</para>
    /// <para>类型兼容维度（F4，W-5）：可达集再加「类型可映射」判据——pm 显式映射（[Convert]/
    /// [MapProperty]）或 <see cref="TypeRefHelpers.HasMappingPath"/>(有效源类型, 目标类型) 为真。
    /// 不满足（int→Guid 等"运行时也无法转换"组合）→ 视为不可达 → 占位 + NCMAP048，口径与
    /// 非 required 路径的 NCMAP027 跳过同判（<see cref="BuildInitOnlyInitializerMembers"/> 同款判定）。
    /// 转换器声明豁免：ConverterDeclaringType 非 null 的 pm 不受类型判据拦截（类型变换由转换器
    /// 承载，入集后经 convertPm 分支发射转换器调用——与 BuildInitOnlyInitializerMembers 类型门同口径）。</para>
    /// <para>占位成员图（F4 形态二）：required + init-only + [Convert]（<see cref="PropertyMappingSnapshot.ConverterDeclaringType"/>
    /// 非 null）→ 不走 src 直取（转换器会被无视 + 类型不相容 CS0029），改发射转换器调用表达式
    /// （<see cref="BuildStaticConverterCall"/>，与语句版 <see cref="GenerateSinglePropertyAssignment"/>
    /// 同模板）。仅对 init-only 成员查表——非 init-only 成员的真实值由随后的赋值语句流覆盖。</para>
    /// <para>字节不变门：无遗漏的 required 成员返回空列表，产物零变化。</para>
    /// </summary>
    /// <param name="mapping">映射快照</param>
    /// <param name="coveredNames">已被覆盖的目标属性名（初始化器成员 + 构参形参名；OrdinalIgnoreCase）</param>
    /// <param name="ctorArgByName">构参表达式表（形参名 → 表达式；无参构造传空表）</param>
    /// <param name="ctx">生成上下文（诊断收集；可为 null——兼容无上下文调用）</param>
    /// <param name="assignmentsFollow">初始化器之后是否有属性赋值语句流（分支①③/分支②后随
    /// GeneratePropertyAssignments = true；内联构造器一体化路径 = false——占位即终值）</param>
    /// <returns>required 成员列表（"Prop = expr" 形式）</returns>
    private static List<string> BuildRequiredMembersWithDeepCopyFallback(MappingSnapshot mapping, IEnumerable<string> coveredNames, IReadOnlyDictionary<string, string> ctorArgByName, GenerationContext? ctx = null, bool assignmentsFollow = true)
    {
        var members = new List<string>();
        var covered = new HashSet<string>(coveredNames, System.StringComparer.OrdinalIgnoreCase);
        var toDto = IsToDtoMapping(mapping);
        // 源可达集（review-1 事项三——路B）：存在同名 pm、pm 有源属性、且未被方向跳过——
        // 与 GeneratePropertyAssignments 的赋值流判定同判（ShouldSkipForDirectionPair 同一函数）。
        // 语义：该成员随后是否真的会被真实源值覆盖。方向语义由此自动承载（见方法 summary）。
        // 类型兼容维度（F4）：仅"类型可映射"的 pm 入集（显式映射保留 + HasMappingPath 同 NCMAP027 口径）。
        var reachablePmNames = new HashSet<string>(System.StringComparer.OrdinalIgnoreCase);
        // [Convert] 候选表（F4 形态二）：目标名 → pm（init-only 直取改发射转换器调用）
        var convertPmByName = new Dictionary<string, PropertyMappingSnapshot>(System.StringComparer.OrdinalIgnoreCase);
        // 直取兼容集（F4 补充）：src.X 直取仅在 C# 赋值可直接成立时合法（同型 / 隐式转换 / 同底层可空）。
        // HasMappingPath 为真但需运行时转换的组合（int?→int、string→int、enum→数值等）直取同样
        // 不可编译（CS0266/CS0029）→ 不进本集 → 占位。
        var directAssignablePmNames = new HashSet<string>(System.StringComparer.OrdinalIgnoreCase);
        foreach (var pm in mapping.PropertyMappings)
        {
            if (pm.Source == null) continue;
            if (ShouldSkipForDirectionPair(pm, toDto)) continue;
            var effectiveSrcType = GetEffectiveSourceType(pm)!;
            // 类型兼容维度（F4）：仅"类型可映射"的 pm 入集（显式映射保留 + HasMappingPath 同 NCMAP027 口径）
            // 转换器声明豁免（与 BuildInitOnlyInitializerMembers 类型门同口径）：ConverterDeclaringType
            // 非 null → 类型变换由转换器承载 → 入集（canTakeSource 经 convertPm 分支发射转换器调用，
            // 非原生可映射组合的转换意图不被占位无视）
            if (pm.ConverterDeclaringType == null
                && !IsExplicitlyMapped(pm)
                && !TypeRefHelpers.HasMappingPath(effectiveSrcType, pm.Target.Type))
                continue; // 类型不可映射 → 不可达（占位 + NCMAP048；与 NCMAP027 跳过同口径）
            reachablePmNames.Add(pm.Target.Name);
            // [Convert] 候选表收录门：init-only（构造后不可赋值，转换器必须表达式化）+ 无赋值语句流
            // 路径的**非** init-only 成员（内联构造器一体化 assignmentsFollow=false——占位即终值，
            // 用户声明的转换意图不得被无视，否则 F4 形态二在本路径被绕过）。
            if (pm.ConverterDeclaringType != null && (pm.Target.IsInitOnly == true || !assignmentsFollow))
                convertPmByName[pm.Target.Name] = pm;
            if (IsDirectlyAssignable(effectiveSrcType, pm.Target.Type))
                directAssignablePmNames.Add(pm.Target.Name);
        }
        // 候选来源①：AllTargetProperties（正常建 pm/入候选的属性；方向性忽略经可达集排除）
        foreach (var prop in mapping.AllTargetProperties)
        {
            if (!prop.IsRequired) continue;
            if (!covered.Add(prop.Name)) continue;
            convertPmByName.TryGetValue(prop.Name, out var convertPm);
            members.Add(BuildRequiredMemberExpr(mapping, prop.Name, prop.Type, prop.IsInitOnly, reachablePmNames.Contains(prop.Name), ctorArgByName, ctx, prop.Location, assignmentsFollow, convertPm, directAssignablePmNames.Contains(prop.Name)));
        }
        // 候选来源②：DeepCopyNodes 目标节点属性图（补齐被排除出候选①的属性——
        // 节点按 EqualityKey 匹配目标类型；Properties 含继承链完整 public 可读属性面，
        // 最派生去重由物化期完成）。兜底域成员 = 被排除出候选①者（双向忽略/白名单/冲突门，
        // 全部"不拷贝"意图）→ 无 pm → 源不可达 → 恒占位（无方向歧义，见方法 summary）。
        DeepCopyNodeShape? targetNode = null;
        foreach (var node in mapping.DeepCopyNodes)
        {
            if (TypeRefHelpers.IsSameType(node.Type, mapping.TargetType))
            {
                targetNode = node;
                break;
            }
        }
        if (targetNode != null)
        {
            foreach (var prop in targetNode.Properties)
            {
                if (!prop.IsRequired) continue;
                if (!covered.Add(prop.Name)) continue;
                members.Add(BuildRequiredMemberExpr(mapping, prop.Name, prop.Type, prop.SetterIsInitOnly, sourceReachable: false, ctorArgByName, ctx, prop.Location, assignmentsFollow));
            }
        }
        return members;
    }

    /// <summary>
    /// 单个 required 成员表达式构建（W-2 分派形态对齐 + 源可达感知）——
    /// 构参覆盖 → 构参表达式复用；init-only 且源可达 → src 直取（值类型/string 直取，
    /// 引用类型 null 守卫三元）；其余 → default 占位（不能跳过——跳过 = 该成员完全不进
    /// 初始化器 → CS9035 复发）。
    /// <para>「占位成为终值」可观测（NCMAP048 Info）：占位且无后续真实源值覆盖时发射——
    /// 源不可达成员（无 pm / pm 无源 / 方向跳过 / 类型不可映射（F4），与赋值流同判）
    /// 或无赋值语句流路径（内联构造器一体化）。源可达非 init-only 成员的占位由
    /// GeneratePropertyAssignments 覆盖，不发。ctx 为 null 时静默（与 NCMAP027 发射位同口径）。</para>
    /// </summary>
    /// <param name="convertPm">F4 形态二：该成员带 [Convert] 且目标 init-only 的 pm（null = 无）——
    /// 非 null 时 init-only 直取改发射转换器调用（用户声明的转换意图不得被无视）</param>
    /// <param name="directlyAssignable">F4：src.X 直取在 C# 赋值语境可直接成立（同型/隐式/同底层可空）；
    /// false 且无 [Convert] → 占位（直取不可编译，如 int?→int、string→int）</param>
    private static string BuildRequiredMemberExpr(MappingSnapshot mapping, string name, TypeRef type, bool isInitOnly, bool sourceReachable, IReadOnlyDictionary<string, string> ctorArgByName, GenerationContext? ctx, LocationSnapshot? location, bool assignmentsFollow = true, PropertyMappingSnapshot? convertPm = null, bool directlyAssignable = false)
    {
        var escaped = SourceGenEscape.Identifier(name);
        // 构参同名命中 → 复用构参表达式（再赋 default 会覆盖构参传入的真实值）
        if (ctorArgByName.TryGetValue(name, out var argExpr))
            return $"{escaped} = {argExpr}";
        // 直取/转换器发射门：源可达 ∧（[Convert] 表达式化 ∨ src.X 直取合法）。
        // 仅 HasMappingPath 为真但需运行时转换的组合（int?→int 等）在此落占位——直取即编译错误。
        var canTakeSource = sourceReachable && (convertPm != null || directlyAssignable);
        // 取源值分支：init-only（构造后不可赋值）恒须取源值；**无赋值语句流**路径
        //（内联构造器一体化 assignmentsFollow=false）下非 init-only 成员同样须取源值——
        // 该路径构造与赋值一体，占位即终值（候选 A：表达式化取源值）。
        if ((isInitOnly || !assignmentsFollow) && canTakeSource)
        {
            // [Convert]（F4 形态二）：发射转换器调用——src 直取会把声明的转换器整个无视
            //（且类型不相容时直接 CS0029）。模板与语句版 GenerateSinglePropertyAssignment 同源。
            if (convertPm != null)
                return $"{escaped} = {BuildStaticConverterCall(convertPm.ConverterDeclaringType!, convertPm.ConverterMethodName!, convertPm.ConverterShape, BuildSourceAccess(convertPm), "src")}";
            // 目标成员不可后置赋值（init-only）或后置赋值语句流缺席（内联构造器一体化）：
            // src 直取，引用类型 null 守卫三元（W-2 无参路径同形态）
            var simple = type.IsValueType
                || type.SpecialType == SpecialType.System_String
                || type.Kind == TypeKind.Enum;
            return simple
                ? $"{escaped} = src.{escaped}"
                : $"{escaped} = src.{escaped} is not null ? src.{escaped} : {TypeRefHelpers.NullLiteralFor(type)}";
        }
        // 占位。占位成为终值（NCMAP048）：源不可达成员的赋值流不覆盖（无 pm / pm 无源 /
        // 方向跳过 / 类型不可映射——与赋值流同判；F4：src 直取不合法且无 [Convert] 时占位，
        // 赋值流对 init-only 跳过 / 内联构造器一体化无赋值流，占位同为终值）；
        // 或无赋值语句流路径但取源值门未通过（内联构造器一体化 + 直取不可编译且无 [Convert]）。
        // AddDistinct 去重：本 helper 被多方法变体（Core/MapList/Update/MapListInto）复用，
        // 同一 (mapping, 成员) 只发射一次（NCMAP032 多路径去重同款）。
        if ((!sourceReachable || ((isInitOnly || !assignmentsFollow) && !canTakeSource)) && ctx != null)
        {
            ctx.Diagnostics.AddDistinct(mapping, new DiagnosticSnapshot
            {
                DescriptorId = DiagnosticDescriptors.RequiredPlaceholderTerminalRule.Id,
                Args = new[] { name, mapping.TargetType.FullName, type.FullName },
                Location = location,
            });
        }
        return $"{escaped} = default({type.FullName})";
    }

    /// <summary>
    /// src.X 直取在 C# 赋值语境可直接成立判定（F4）：同型 / 隐式数值转换 / 同底层可空组合。
    /// <para>与 <see cref="TypeRefHelpers.HasMappingPath"/> 的区别：后者含"运行时可转换"路径
    ///（string↔数值/Guid、enum↔数值、List→Dict 等），这些路径直取不可编译——须由表达式化链/
    /// 转换器发射，required 占位链无该链时落占位。</para>
    /// </summary>
    /// <param name="source">有效源类型</param>
    /// <param name="target">目标类型</param>
    /// <returns>直取可编译时为 true</returns>
    private static bool IsDirectlyAssignable(TypeRef source, TypeRef target)
    {
        // 可空性守卫先于同型判定（IsSameType 忽略 Nullability——int? 与 int 判同型，
        // 但 src.X 直取 int?→int 不可编译 CS0266；反向 int→int? 可隐式，放行）
        var srcNullable = TypeRefHelpers.IsNullableValueType(source);
        var tgtNullable = TypeRefHelpers.IsNullableValueType(target);
        if (srcNullable && !tgtNullable) return false;
        if (TypeRefHelpers.IsSameType(source, target)) return true;
        if (TypeRefHelpers.IsImplicitConvertible(source, target)) return true;
        return false;
    }

    /// <summary>
    /// 从 "Prop = expr" 成员串提取左侧成员名（剥离 Identifier 转义的 @ 前缀）。
    /// </summary>
    /// <param name="member">初始化器成员串（"Prop = expr" 形式）</param>
    /// <returns>成员名（未命中赋值形态返回 null）</returns>
    private static string? ExtractMemberName(string member)
    {
        var eq = member.IndexOf('=');
        if (eq <= 0) return null;
        var name = member.Substring(0, eq).Trim();
        if (name.StartsWith("@")) name = name.Substring(1);
        return name;
    }

    /// <summary>
    /// 收集 required + init-only 且不在既有初始化器成员中的目标属性，
    /// 经 BuildInitOnlyInitializerMembers 同一表达式化链（RenderInitOnlyAssignmentExpr /
    /// ResolveInitOnlyExprPlan 判定内核）构建源值成员（构造后无法再赋值——必须取源值）。
    /// <para>表达式化失败（NotExpressible）的成员跳过：required + init-only + 不可表达式化 =
    /// 现有管线无合法发射位（占位固化错误值、构造后赋值非法）——留待后续登记（不生成不可编译代码）。</para>
    /// <para>字节不变门：无 required+init-only 成员返回空列表，产物零变化。</para>
    /// </summary>
    /// <param name="mapping">映射快照</param>
    /// <param name="typeNameMap">类型到"类名+后缀"映射表（表达式化决策消费）</param>
    /// <param name="existingMembers">既有初始化器成员（去重输入）</param>
    /// <param name="coveredNames">已覆盖目标属性名（OrdinalIgnoreCase；与 existingMembers 并集去重）</param>
    /// <param name="ctx">生成上下文（诊断收集；可为 null）</param>
    /// <returns>required+init-only 源值成员列表（"Prop = expr" 形式）</returns>
    private static List<string> BuildRequiredInitOnlyMembers(MappingSnapshot mapping, Dictionary<TypeRef, string> typeNameMap, IReadOnlyList<string> existingMembers, IEnumerable<string> coveredNames, GenerationContext? ctx)
    {
        var members = new List<string>();
        var covered = new HashSet<string>(coveredNames, System.StringComparer.OrdinalIgnoreCase);
        // existingMembers 形如 "Prop = expr"——提取赋值左侧成员名入排除集（OrdinalIgnoreCase 同判；
        // 名字经 SourceGenEscape.Identifier 转义，关键字属性名带 @ 前缀——提取时剥离还原）
        foreach (var member in existingMembers)
        {
            var name = ExtractMemberName(member);
            if (name != null) covered.Add(name);
        }
        foreach (var pm in mapping.PropertyMappings)
        {
            // 仅 required + init-only 目标属性（非 init-only 走占位链）
            if (pm.Target.IsInitOnly != true || !pm.Target.IsRequired) continue;
            if (!covered.Add(pm.Target.Name)) continue;

            // [MapIgnore] 目标属性：不拷贝 —— required 义务仍须满足（CS9035），
            // 以占位值承载"不拷贝"语义（与深拷贝侧 W-2 同口径：MapIgnore 优先于 init-only 的 src 直取）。
            // 注意：此处必须**产出占位成员**而不是 continue 跳过——continue 会让 covered 已含该名，
            // 占位链 BuildRequiredMembersWithDeepCopyFallback 也不再产出，结果该成员完全不进初始化器
            // → 编译器报 CS9035（required 缺赋值），把"不拷贝"变成"编译不过"。
            if (ShouldSkipForDirectionPair(pm, IsToDtoMapping(mapping)))
            {
                // 占位成为终值可观测（NCMAP048 Info，review-3 发现③——init-only 命中场景
                // 占位同样无后续赋值覆盖：GeneratePropertyAssignments 对 init-only 跳过 +
                // 方向跳过成员不在赋值流。ctx 为 null 时静默，与 NCMAP027 发射位同口径）。
                if (ctx != null)
                {
                    ctx.Diagnostics.Add(mapping, new DiagnosticSnapshot
                    {
                        DescriptorId = DiagnosticDescriptors.RequiredPlaceholderTerminalRule.Id,
                        Args = new[] { pm.Target.Name, mapping.TargetType.FullName, pm.Target.Type.FullName },
                        Location = pm.Target.Location,
                    });
                }
                members.Add($"{SourceGenEscape.Identifier(pm.Target.Name)} = default({pm.Target.Type.FullName})");
                continue;
            }

            // 表达式化链与既有 init-only 路径同一套判定内核
            var expr = RenderInitOnlyAssignmentExpr(pm, ResolveInitOnlyExprPlan(pm, ctx, typeNameMap));
            if (expr == null) continue; // NotExpressible：无合法发射位，跳过（登记面注释见 summary）
            // 初始化器成员名 @ 转义 + When 守卫三元（与 BuildInitOnlyInitializerMembers 同形态）
            members.Add($"{SourceGenEscape.Identifier(pm.Target.Name)} = {ApplyWhenToInitOnlyExpr(pm, expr)}");
        }
        return members;
    }

    /// <summary>
    /// 收集既覆盖目标属性名（构造器实参匹配同形参名）。
    /// <para>注意：方向跳过 pm **不**在此排除——required 占位承载"不拷贝"语义与 W-2 深拷贝侧对齐：
    /// [MapIgnore] 意图是不从源拷贝该属性，但 required 义务仍然成立，占位 default 让编译器认账，
    /// 不产生真实拷贝（占位/直取分派由 BuildRequiredMembersWithDeepCopyFallback 的源可达集判定）。</para>
    /// </summary>
    /// <param name="ctor">选中构造器（null = 无实参覆盖）</param>
    /// <returns>已覆盖目标属性名集合</returns>
    private static HashSet<string> CollectCoveredTargetNames(ConstructorRef? ctor)
    {
        var covered = new HashSet<string>(System.StringComparer.OrdinalIgnoreCase);
        // 构造器实参按形参名覆盖同名目标属性（BuildConstructorArgs 同名匹配口径）
        if (ctor != null)
        {
            foreach (var param in ctor.Parameters)
            {
                covered.Add(param.Name);
            }
        }
        return covered;
    }

    /// <summary>
    /// 生成属性映射代码（逐属性赋值，被 GeneratePropertyMappingSnapshot 和 GenerateInlineElement 共用）
    /// </summary>
    private static void GeneratePropertyMapping(StringBuilder sb, MappingSnapshot mapping, string targetName, Dictionary<TypeRef, string> typeNameMap, GenerationContext? ctx = null, string methodSuffix = "")
    {
        // 声明 BeforeMapping 的对在分支①（对象初始化器——构造与赋值不可分）无 Before 插入点
        // 无 init-only 属性 → 降级分支③"new + 逐语句赋值"形态（首条赋值前发射）；含 init-only 属性 → F37（原发射保留，钩子不发射）；未声明恒分支①（G3 逐字节不变）
        bool beforeHook = !string.IsNullOrEmpty(mapping.BeforeMappingMethodRef);
        if (TryBuildSimpleAssignments(mapping, out var assignments, methodSuffix) && assignments.Count > 0 && !(beforeHook && !HasInitOnlyTargetProperty(mapping)))
        {
            ReportBeforeMappingUninsertableIfNeeded(ctx, mapping);
            // object initializer 语法同时支持公共 setter 和 init-only setter
            // required 成员未参与简单赋值（Convert/复杂映射/被跳过）时补占位成员（CS9035 防护）。
            // 分支①初始化器即全部赋值（无后续赋值语句流）→ assignmentsFollow: false——
            // 占位即终值，NCMAP048 必发（review-3 Case A 路径：MapIgnore required init-only）。
            var requiredMembers = BuildRequiredMembersWithDeepCopyFallback(mapping, assignments.Select(ExtractMemberName).Where(n => n != null).Select(n => n!), new Dictionary<string, string>(System.StringComparer.OrdinalIgnoreCase), ctx, assignmentsFollow: false);
            var allInitMembers = requiredMembers.Count > 0
                ? assignments.Concat(requiredMembers).ToList()
                : (IReadOnlyList<string>)assignments;
            sb.AppendLine($"            var dst = new {targetName}");
            sb.AppendLine($"            {{");
            for (int i = 0; i < allInitMembers.Count; i++)
            {
                var trailing = i < allInitMembers.Count - 1 ? "," : "";
                sb.AppendLine($"                {allInitMembers[i]}{trailing}");
            }
            sb.AppendLine($"            }};");
        }
        else if (HasInitOnlyTargetProperty(mapping))
        {
            // 存在 init-only 属性且简单赋值路径失败（含复杂映射）→ 构造器参数匹配 + 对象初始化器
            // init-only 属性只能通过 object initializer 或构造器参数赋值。
            // Q7现状"构造器未覆盖的 init-only 属性保持默认值"
            // 对全 init-only 目标（如 CleanArchitecture TodoListDto：所有属性 init + 无参构造）产出空方法体
            // （仅 new + return，无属性赋值）→ MapList 走 init-only 运行时回退 Mapper.Map →
            // 双向导航（TodoItem.List/TodoList.Items）反射映射无循环防护 → StackOverflow。
            // 构造器路径追加对象初始化器（object initializer 支持 init setter），
            // 可表达式化的 init-only 属性（简单/嵌套注册/集合注册/转换）在初始化器中赋值；
            // 无法表达式化的 init-only 属性（复杂多语句分支）保持默认值 + Info 诊断。
            var initMembers = BuildInitOnlyInitializerMembers(mapping, typeNameMap, ctx);
            GenerateConstructorMapping(sb, mapping, targetName, initMembers, ctx: ctx, typeNameMap: typeNameMap);
            // 分支②插入点——构造后、非 init-only 属性赋值前发射 Before
            AppendBeforeMappingCall(sb, mapping, "            ");
            // 非 init-only 属性仍可通过 dst.Prop = value 赋值
            GeneratePropertyAssignments(sb, mapping, "            ", typeNameMap, skipInitOnly: true, ctx, methodSuffix);
        }
        else
        {
            // 分支③（逐语句赋值路径）：无参构造 + 逐属性赋值。
            // required 成员不在简单赋值集（Convert/复杂映射/被跳过）时，无参构造直接 CS9035——
            // 构造时以占位值进初始化器让编译器认账，真实值由随后的 GeneratePropertyAssignments 语句覆盖。
            var requiredMembers = BuildRequiredMembersWithDeepCopyFallback(mapping, Array.Empty<string>(), new Dictionary<string, string>(System.StringComparer.OrdinalIgnoreCase), ctx);
            // W-1 纪律统一：无参形态无条件 new T() + 初始化器非空才追加 { ... }
            //（空成员后缀 = ()）——不再依赖 requiredMembers.Count > 0 守卫，两分支收敛同一发射形态。
            sb.AppendLine($"            var dst = new {targetName}{BuildParameterlessInitializerSuffix(requiredMembers)};");
            // 分支③插入点——首条属性赋值前发射 Before（分支①降级对同经此处）
            AppendBeforeMappingCall(sb, mapping, "            ");
            // 第三站点补传 methodSuffix——冲突后缀场景掩码字段
            // 引用/声明名一致（与 :719/:108/:215 等既有传参站点同口径）
            GeneratePropertyAssignments(sb, mapping, "            ", typeNameMap, ctx: ctx, methodSuffix: methodSuffix);
        }
    }

    /// <summary>
    /// 构建 init-only 属性的对象初始化器成员
    /// <para>对 init-only 目标属性生成 "Prop = expr" 成员，供 GenerateConstructorMapping 的对象初始化器使用。
    /// 过滤与 GeneratePropertyAssignments 一致（[MapIgnore] 方向/可访问性/类型完全不相容跳过——
    /// 转换器声明豁免类型不相容跳过）；
    /// 无法表达式化的属性（复杂多语句分支：字典/Json/Mask/未注册集合内联）跳过并登记 Info 诊断。</para>
    /// </summary>
    /// <param name="mapping">映射信息</param>
    /// <param name="typeNameMap">类型到"类名+后缀"映射表</param>
    /// <param name="ctx">生成上下文（诊断收集；可为 null）</param>
    /// <returns>对象初始化器成员列表（"Prop = expr" 形式）</returns>
    private static List<string> BuildInitOnlyInitializerMembers(MappingSnapshot mapping, Dictionary<TypeRef, string> typeNameMap, GenerationContext? ctx)
    {
        var members = new List<string>();
        foreach (var pm in mapping.PropertyMappings)
        {
            // 仅 init-only 目标属性
            if (pm.Target.IsInitOnly != true) continue;

            // [MapIgnore] 方向控制（与 GeneratePropertyAssignments 同判）
            if (ShouldSkipForDirectionPair(pm, IsToDtoMapping(mapping))) continue;

            // 可访问性守卫（CS0122 防护，NCMAP028——与标准路径同判）
            var (accessible, _) = IsAccessiblePair(pm);
            if (!accessible) continue;

            // 类型完全不相容跳过（NCMAP027——与标准路径同判；显式映射保留；：有效源类型）
            // 转换器声明豁免：ConverterDeclaringType 非 null → 类型变换由转换器承载
            //（PlanInitOnlyExpr ConverterCall 分支）——不适用类型不相容跳过，否则非原生可映射
            // 组合（如 DateTime?→bool）在链前被静默跳过、转换器被无视（链式 .Convert 初始化器丢弃修复）
            var effectiveSrcType = GetEffectiveSourceType(pm);
            if (pm.ConverterDeclaringType == null
                && effectiveSrcType != null
                && !IsExplicitlyMapped(pm)
                && !TypeRefHelpers.HasMappingPath(effectiveSrcType, pm.Target.Type))
            {
                continue;
            }

            // W3_1 （C2a 决策前移）：决策已入准备段 Plan（发射期零判定），此处查表 + 纯渲染
            var expr = RenderInitOnlyAssignmentExpr(pm, ResolveInitOnlyExprPlan(pm, ctx, typeNameMap));
            if (expr == null)
            {
                // 无法表达式化的 init-only 属性 → 保持默认值 + Info 诊断（记录差异，不静默）
                if (ctx != null)
                {
                    // 实参同源矫正——resx NCMAP027 第三/四槽语义为
                    // {1}=源类型、{2}=目标类型（消息体 "source type '{1}' and target type '{2}'"）。
                    // 原 Args 第二槽塞目标类型、第三槽塞中文明文 → 渲染 source/target 同值双槽 + 中文混入。
                    // 与既有口径一致（effective 源类型优先，null 回落源根类型）。
                    ctx.Diagnostics.Add(mapping, new DiagnosticSnapshot
                    {
                        DescriptorId = DiagnosticDescriptors.SkippedIncompatibleMemberRule.Id,
                        Args = new[]
                        {
                            pm.Target.Name,
                            GetEffectiveSourceType(pm)?.FullName ?? mapping.SourceType.FullName,
                            pm.Target.Type.FullName,
                        },
                        Location = pm.Target.Location,
                    });
                }
                continue;
            }

            // 守卫三元（条件假 → init-only 成员显式 default；
            // 对象初始化器成员为赋值上下文表达式，三元形态）
            // 初始化器成员名 @ 转义（对象初始化器目标属性名引用）
            members.Add($"{SourceGenEscape.Identifier(pm.Target.Name)} = {ApplyWhenToInitOnlyExpr(pm, expr)}");
        }
        return members;
    }

    /// <summary>
    /// 查询 init-only 表达式化计划（W3_1 C2a 决策前移）— 准备段 Plan 表查表（正常路径）；
    /// miss 兜底现场决策（防御不变量：Plan 覆盖面 = 正向 + 反向全部 init-only pm，理论不可达；
    /// ctx 未挂载/表未含该 pm 时兜底，保证任意调用上下文行为等价）。
    /// </summary>
    /// <param name="pm">属性映射信息</param>
    /// <param name="ctx">生成期上下文（Preparation 通道；可为 null）</param>
    /// <param name="typeNameMap">类型到"类名+后缀"映射表（兜底决策用）</param>
    /// <returns>表达式化路径计划</returns>
    private static InitOnlyExprPlan ResolveInitOnlyExprPlan(PropertyMappingSnapshot pm, GenerationContext? ctx, Dictionary<TypeRef, string> typeNameMap)
    {
        var plans = ctx?.Preparation?.InitOnlyExprPlans;
        if (plans != null && plans.TryGetValue(pm, out var plan))
            return plan;
        // 兜底现场决策路径同传对级后缀表（ctx 通道）；B1-13-兜底路径 mapping 键无源
        // （null → 枚举冲突诊断不发射，理论不可达契约——注释声明）
        return GenerationPreparation.PlanInitOnlyExpr(pm, typeNameMap, ctx?.Preparation?.MethodSuffixMap, ctx, null);
    }

    /// <summary>
    /// 渲染 init-only 属性映射表达式（W3_1 C2a 决策前移）— 按 Plan.Kind 纯模板渲染，
    /// 零判定；模板与原 BuildInitOnlyAssignmentExpr 各分支逐字符一致（判定链已前移
    /// GenerationPreparation.PlanInitOnlyExpr，行为等价由逐字节基线锁定）。
    /// <para>覆盖可单表达式化的映射分支（转换器调用/同类型/隐式转换/Nullable 同底层/嵌套注册/
    /// 嵌套回退/集合注册/枚举）；复杂多语句分支（字典/Json/Mask/未注册集合内联）Plan 为
    /// NotExpressible 返回 null 降级。</para>
    /// </summary>
    /// <param name="pm">属性映射信息</param>
    /// <param name="plan">表达式化路径计划（准备段产物或兜底决策）</param>
    /// <returns>映射表达式字符串；无法表达式化返回 null</returns>
    private static string? RenderInitOnlyAssignmentExpr(PropertyMappingSnapshot pm, InitOnlyExprPlan plan)
    {
        if (plan.Kind == InitOnlyExprKind.NotExpressible) return null;
        // Source==null 仅 ConverterCall 分支可出现（R6-b 无匹配源——PlanInitOnlyExpr 其余判定
        // 均在 Source 判空之后）；BuildSourceAccess 前置 Source 非空，null 直传转换器分支
        // （BuildStaticConverterCall fieldAccess=null → default 字面量承载）
        var srcAccess = pm.Source != null ? BuildSourceAccess(pm) : null;
        var expr = RenderInitOnlyBaseExpr(pm, plan, srcAccess);
        if (expr == null) return null;
        // Default 终端（[MapDefault] / Fluent .Default）——init-only 初始化器为**表达式上下文**
        // （对象初始化器成员无法 if 化），用三元形态承载「变换结果 null → 回退常量」；
        // 与赋值层 GenerateDefaultAssignment 同源同序（先变换、结果为 null 才回退），
        // 常量渲染共用 BuildDefaultFallbackLiteral 单点。
        // 位置在基础表达式求出**之后**包裹：保证变换在内、回退在外（候选 B）。
        return pm.HasDefault ? BuildDefaultTernaryExpr(pm, expr) : expr;
    }

    /// <summary>
    /// init-only 基础表达式渲染（Default 包裹前的「取值链」本体）——按 <see cref="InitOnlyExprPlan"/>
    /// 分派纯渲染，语义与改造前逐行等价（拆分只为让 Default 包裹成为单点后置动作）。
    /// </summary>
    private static string? RenderInitOnlyBaseExpr(PropertyMappingSnapshot pm, InitOnlyExprPlan plan, string? srcAccess)
    {
        switch (plan.Kind)
        {
            case InitOnlyExprKind.SameTypeDirect:
            case InitOnlyExprKind.NullableSameUnderlying:
                return srcAccess;

            case InitOnlyExprKind.ImplicitCast:
                return $"({pm.Target.Type.FullName}){srcAccess}";

            case InitOnlyExprKind.ConverterCall:
                // 转换器调用表达式（与语句版 GenerateSinglePropertyAssignment Convert 分支同模板）
                return BuildStaticConverterCall(
                    pm.ConverterDeclaringType!, pm.ConverterMethodName!, pm.ConverterShape,
                    srcAccess, "src");

            case InitOnlyExprKind.NestedRegistered:
                return $"GeneratedMapper.{plan.RegisteredMethodName}({srcAccess})!";

            case InitOnlyExprKind.NestedRuntimeFallback:
                return $"{srcAccess} == null ? null : NCMapper.Mapper.Map<{plan.RuntimeMapTypeParams}>({srcAccess})";

            case InitOnlyExprKind.CollectionRegistered:
                return $"GeneratedMapper.{plan.RegisteredMethodName}({srcAccess})";

            case InitOnlyExprKind.Enum:
                return plan.EnumExpr;

            case InitOnlyExprKind.Format:
                // 直接表达式化（src.Prop?.ToString("fmt", null)
                // 纯单表达式——探针 1/2 实证形态；可空 ?. 编译器自动生成 Condition 等价结构）
                var effFmtSrc = GetEffectiveSourceType(pm)!;
                return BuildFormattedAssignment(
                    srcAccess!, pm.FormatString!, IsNullableFormattedAccess(effFmtSrc), IsEnumFormattedSource(effFmtSrc));

            default:
                return null;
        }
    }

    /// <summary>
    /// 尝试构建枚举转换表达式（init-only 目标专用）
    /// <para>判定改指共享内核 ClassifyEnumConversion
    ///（CodeGenerator.Conversion.cs——分支选择/退化检测①②/可空性/冲突集合单点）；
    /// 表达式构造形态（单行 join）留本薄壳。与语句版同判定同表达式语义——5 分支表达式化：
    /// enum→string switch / 别名冲突 ToString 退避 / string→enum switch+throw / 大小写冲突精确匹配 / enum→enum 强转；
    /// 退避分支生成表达式与语句版逐字一致（映射结果语义相同，验收 S8 用例矩阵 + 生成文本对比断言）。
    /// 退化诊断 NCMAP023/024 表达式版预存不发射——移 B5-4 预登记。
    /// internal 化供 GenerationPreparation 决策期枚举表达式预计算调用（逻辑逐行不动）。</para>
    /// </summary>
    /// <param name="pm">属性映射信息</param>
    /// <param name="srcAccess">源属性访问表达式</param>
    /// <param name="ctx">生成期上下文（B1-13-R1——枚举冲突退化诊断发射；null = 兜底路径契约不发射）</param>
    /// <param name="mapping">所属映射快照（诊断键；null 不发射——Compose 等无 mapping 上下文路径）</param>
    /// <returns>枚举转换表达式字符串；非枚举转换场景返回 null</returns>
    internal static string? TryBuildEnumConversionExpr(PropertyMappingSnapshot pm, string srcAccess, GenerationContext? ctx = null, MappingSnapshot? mapping = null)
    {
        // B1-13 判定内核单点（发射形态留本薄壳：单行表达式 join）
        var facts = ClassifyEnumConversion(pm.Source!.Type, pm.Target.Type);
        if (facts == null)
            return null;

        // B1-13-枚举冲突退化诊断（表达式路径）——镜像语句版
        // Conversion.cs 形态（Args=[EnumTypeStr]，Location=目标属性）；ctx == null =
        // 兜底路径契约（理论不可达，不发射——ResolveInitOnlyExprPlan 兜底无 mapping 键源）；
        // 双报防护 X6 互斥论证：诊断决策期单点发射（发射端按 Plan.Kind 纯模板渲染零判定，
        // 语句版枚举分支不再调本函数）→ 同 pm 恒单次
        if ((facts.HasNameCollision || facts.HasValueCollision) && ctx != null && mapping != null)
        {
            if (facts.HasNameCollision)
            {
                ctx.Diagnostics.Add(mapping, new DiagnosticSnapshot
                {
                    DescriptorId = DiagnosticDescriptors.EnumNameCollisionDegradedRule.Id,
                    Args = new[] { facts.EnumTypeStr },
                    Location = pm.Target.Location,
                });
            }
            if (facts.HasValueCollision)
            {
                ctx.Diagnostics.Add(mapping, new DiagnosticSnapshot
                {
                    DescriptorId = DiagnosticDescriptors.EnumValueCollisionDegradedRule.Id,
                    Args = new[] { facts.EnumTypeStr },
                    Location = pm.Target.Location,
                });
            }
        }

        // enum → string
        if (facts.Kind == EnumConversionKind.EnumToString)
        {
            // 别名冲突（数值重复成员）退避：与语句版一致 ToString() 调用
            if (facts.HasValueCollision)
            {
                return $"{srcAccess}.ToString()";
            }

            var arms = new List<string>();
            foreach (var (name, _) in facts.EnumValues)
            {
                arms.Add($"{facts.EnumTypeStr}.{name} => \"{name}\"");
            }
            // 可空输入：switch 表达式 null 输入命中 _ 兜底 → ToString() 结果与语句版一致
            arms.Add(facts.SrcIsNullable
                ? $"_ => {srcAccess}?.ToString() ?? \"\""
                : $"_ => {srcAccess}.ToString()");
            return $"{srcAccess} switch {{ {string.Join(", ", arms)} }}";
        }

        // string → enum
        if (facts.Kind == EnumConversionKind.StringToEnum)
        {
            // 非法值统一抛 MapException（主体文本内核单点——B1-13；表达式壳直接使用，无缩进无尾逗号）
            var throwBranch = BuildEnumThrowBranchCore(facts.EnumTypeStr);

            if (facts.HasNameCollision)
            {
                // 退化路径：精确名称匹配（保留大小写敏感现状）+ null 分支 + default 抛 MapException
                //（空串不再落 default——A1-08 契约：落 throw 分支，与运行时同口径）
                var arms = new List<string> { $"null => {facts.EmptyDefaultLiteral}" };
                foreach (var (name, _) in facts.EnumValues)
                {
                    arms.Add($"\"{name}\" => {facts.EnumTypeStr}.{name}");
                }
                arms.Add(throwBranch);
                return $"{srcAccess} switch {{ {string.Join(", ", arms)} }}";
            }

            // 正常路径：全小写标签 + 数字串标签 + null 分支（null → default 与运行时 ConvertValue(null) 一致；
            // 空串不再独立落位——落 _ 分支抛 MapException，对齐运行时 A1-08 空串抛口径）
            var normalArms = new List<string> { $"null => {facts.EmptyDefaultLiteral}" };
            foreach (var (name, value) in facts.EnumValues)
            {
                normalArms.Add($"\"{name.ToLowerInvariant()}\" => {facts.EnumTypeStr}.{name}");
                // 数字串标签：数值互异时逐成员发射；数值重复时数字串维度已退化（仅保留精确名称标签）
                if (!facts.HasValueCollision)
                {
                    normalArms.Add($"\"{value}\" => {facts.EnumTypeStr}.{name}");
                }
            }
            normalArms.Add(throwBranch);
            return $"{srcAccess}?.ToLowerInvariant() switch {{ {string.Join(", ", normalArms)} }}";
        }

        // enum → enum（不同枚举类型，按值强转；主体文本内核单点——B1-13）
        return BuildEnumCastCore(facts.TgtUnderlying, srcAccess);
    }

    /// <summary>
    /// 检测映射是否存在自引用递归（对象嵌套或集合元素对 == mapping 自身）
    /// <para>范围扩大生成 Map/MapList 对自引用结构
    /// （树形 DTO 如 Category.Children / SelfRefNode.Next）直接递归且无深度保护——
    /// 运行时 MapperBase 有线程静态深度计数守卫，生成侧没有 → 成环数据栈溢出崩溃
    /// （实测 Category MapList / SelfRefNode Map 测试进程 Stack overflow）。递归方法生成
    /// ThreadStatic 深度字段 + 入口检查 + try-finally（仅递归方法生成，常规映射零开销）。</para>
    /// </summary>
    /// <param name="mapping">映射信息</param>
    /// <returns>存在自引用递归返回 true</returns>
    private static bool IsSelfRecursiveMapping(MappingSnapshot mapping)
    {
        // 判定结果随 mapping 缓存（lazy 字段）——三调用点
        // Core/Update/MapList（:28/:234/:397）对同一 mapping 重复全属性遍历，首算复用；
        // 正反方向共用（判定纯函数：同 mapping 同结果）；消费域 = 单线程编译器管线
        if (mapping.CachedIsSelfRecursive is bool cached) return cached;
        var result = mapping.PropertyMappings.Any(pm =>
            pm.Source != null && pm.Target != null
            && ((TypeRefHelpers.TryGetCollectionElementTypes(pm.Source!.Type, pm.Target.Type, out var elemSrcSym, out var elemTgtSym)
                    && TypeRefHelpers.IsSameType(elemSrcSym, mapping.SourceType)
                    && TypeRefHelpers.IsSameType(elemTgtSym, mapping.TargetType))
                || (TypeRefHelpers.IsSameType(pm.Source!.Type, mapping.SourceType)
                    && TypeRefHelpers.IsSameType(pm.Target.Type, mapping.TargetType))));
        mapping.CachedIsSelfRecursive = result;
        return result;
    }

    /// <summary>
    /// 判断映射方向是否为 ToDto（Entity→DTO）— 依据目标类型是否标注 [MapFrom]
    /// <para> 范围扩大：生成侧 [MapIgnore] 方向判定由硬编码 toDto:true
    /// 改为按目标 [MapFrom] 推导（与运行时 PropertyMatcher.GetPropertyList 的
    /// isToDto = targetType.IsDefined([MapFrom]) 对齐）——修复反向（DTO→Entity）时源侧
    /// [MapIgnore(ToDto)] 被错误跳过（实测 SgDirection_ToEntity 分叉）。
    /// Fluent 无 [MapFrom]——IsFluentForward 标记补足
    ///（[MapFrom] 通道恒 false，additive 字节不变）</para>
    /// </summary>
    private static bool IsToDtoMapping(MappingSnapshot mapping)
        => mapping.TargetType.MapFromSources.Count > 0 || mapping.IsFluentForward;

    /// <summary>
    /// 检查属性对（源/目标）是否在指定方向应被跳过 — [MapIgnore] 方向控制
    /// <para> 范围扩大：生成侧源侧 [MapIgnore] 补齐
    /// 既有实现只查目标属性（ShouldSkipForDirection(pm.Target)），源属性上的
    /// [MapIgnore]（Both/ToDto）在运行时 PropertyIgnoreChecker 双侧判定生效、生成侧不处理
    /// （该分叉曾实测确认，对应锁定测试类随源侧腿退役移除）。双侧判定与运行时 GetPropertyList 源侧过滤对齐；
    /// [Convert] 无源属性场景（SourceProperty=null）判空跳过源侧。</para>
    /// </summary>
    /// <param name="pm">属性映射信息</param>
    /// <param name="toDto">是否 ToDto 方向（由 IsToDtoMapping 按目标 [MapFrom] 推导）</param>
    /// <returns>源或目标属性在当前方向应被忽略返回 true</returns>
    private static bool ShouldSkipForDirectionPair(PropertyMappingSnapshot pm, bool toDto)
    {
        // T4 源腿退役：双腿 OR 退化单腿（源侧 PropertyRef 不再承载
        // HasMapIgnore/MapIgnoreDirection—— ④ v1.2；目标腿单查语义不变）
        return ShouldSkipForDirection(pm.Target, toDto);
    }

    /// <summary>
    /// 方向性命中 [MapIgnore] 时，本方向实际失效的值类声明 → NCMAP057（Info）。
    /// <para>只在本方向跳过（<see cref="ShouldSkipForDirectionPair"/> 已判 true）时调用，
    /// 即「方向命中、声明失效」——方向不命中（声明生效）不报，与赋值流判定同源。</para>
    /// <para>判定面用 <see cref="PropertyRef"/> 的<b>存在性标志</b>（<c>HasConvertUsing</c>/<c>HasMask</c>/
    /// <c>HasMapFormat</c>/<c>HasConvertBackUsing</c>），不用值字段：方向性命中时属性仍走完整采集，
    /// 但 Mask/MapFormat 的值字段须过校验才置位、[MapWhen] 只挂 pm 级不落 PropertyRef——
    /// 用值字段会漏判（实测 4 格漏报）。存在性标志在采集期无条件置位，与「是否声明」同义。</para>
    /// <para>方向判定面（与 <see cref="ShouldSkipForDirection"/> 同口径）：<c>toDto=true</c> 为正向
    /// （Entity→DTO），<c>false</c> 为反向（DTO→Entity）。</para>
    /// </summary>
    /// <param name="mapping">映射快照（诊断去重键）</param>
    /// <param name="pm">属性映射快照（值类声明承载位）</param>
    /// <param name="toDto">当前映射方向是否为 ToDto</param>
    /// <param name="ctx">生成上下文（诊断收集器）</param>
    private static void EmitValueDeclarationVetoedByDirection(
        MappingSnapshot mapping, PropertyMappingSnapshot pm, bool toDto, GenerationContext ctx)
    {
        // OverrideIgnore=true 同标属矛盾配置（NCMAP022 独占可见性），不重复报——与采集侧
        // EmitValueDeclarationVetoedByMapIgnore 的排除门同口径。判定经方向跳过单点，
        // 保证「跳过判定」与「否决提示判定」读同一字段集。
        ShouldSkipForDirection(pm.Target, toDto, out var overrideIgnoreForm);
        if (overrideIgnoreForm) return;

        var vetoedNames = new List<string>(5);
        if (toDto)
        {
            // 正向面：[Convert]/[Mask]/[MapFormat]/[MapWhen] 都只在正向有执行落点
            if (pm.Target.HasConvertUsing) vetoedNames.Add("[Convert]");
            if (pm.Target.HasMask) vetoedNames.Add("[Mask]");
            if (pm.Target.HasMapFormat) vetoedNames.Add("[MapFormat]");
            if (pm.Target.HasMapWhen) vetoedNames.Add("[MapWhen]");
        }
        else
        {
            // 反向面：[ConvertBack] 只在反向有执行落点
            if (pm.Target.HasConvertBackUsing) vetoedNames.Add("[ConvertBack]");
        }
        if (vetoedNames.Count == 0) return;

        ctx.Diagnostics.AddDistinct(mapping, new DiagnosticSnapshot
        {
            DescriptorId = DiagnosticDescriptors.ValueDeclarationVetoedByMapIgnoreRule.Id,
            Args = new[]
            {
                pm.Target.Name,
                string.Join(", ", vetoedNames),
                toDto ? "ToDto" : "ToEntity",
            },
            Location = pm.Target.Location,
        });
    }

    /// <summary>
    /// 生成属性映射代码（逐属性赋值，被 GeneratePropertyMappingSnapshot 和 GenerateInlineElement 共用）
    /// </summary>
    /// <param name="sb">字符串构建器</param>
    /// <param name="mapping">映射信息</param>
    /// <param name="indent">缩进字符串</param>
    /// <param name="typeNameMap">类型到"类名+后缀"的映射表，用于嵌套映射引用</param>
    /// <param name="skipInitOnly">是否跳过 init-only 属性（构造器路径回退时为 true，避免生成无法编译的 dst.Prop = value）</param>
    private static void GeneratePropertyAssignments(StringBuilder sb, MappingSnapshot mapping, string indent, Dictionary<TypeRef, string> typeNameMap, bool skipInitOnly = false, GenerationContext? ctx = null, string methodSuffix = "")
    {
        foreach (var pm in mapping.PropertyMappings)
        {
            // init-only 属性无法用 dst.Prop = value 赋值，构造器路径回退时跳过
            if (skipInitOnly && pm.Target.IsInitOnly == true)
            {
                // G1（NCMAP032）：更新期 init-only 跳过零诊断补齐；
                // 多路径复用（更新路径/构造器回退路径均 skipInitOnly: true）按 (mapping, 属性) 去重
                if (ctx != null)
                {
                    ctx.Diagnostics.AddDistinct(mapping, new DiagnosticSnapshot
                    {
                        DescriptorId = DiagnosticDescriptors.InitOnlyUpdateSkipRule.Id,
                        Args = new[] { pm.Target.Name, mapping.SourceType.FullName, mapping.TargetType.FullName },
                        Location = pm.Target.Location,
                    });
                }
                continue;
            }

            // [MapIgnore] 方向控制 — 正向(ToDto)跳过 Direction.ToDto/Both 的属性（双侧判定， 源侧补齐）
            if (ShouldSkipForDirectionPair(pm, IsToDtoMapping(mapping)))
            {
                // NCMAP057（Info）：方向性命中 = 值类声明在当前方向失效（属性不赋值，声明永不执行）。
                // 方向不命中（声明生效）不报——判定面与跳过面同源（ShouldSkipForDirectionPair），
                // 天然与赋值流一致。Both 形态不建 pm，由采集侧 MappingExtractor.cs:168 前发射，两落点不重叠。
                if (ctx != null) EmitValueDeclarationVetoedByDirection(mapping, pm, IsToDtoMapping(mapping), ctx);
                continue;
            }

            // 可访问性守卫（CS0122 防护，NCMAP028）
            // 生成代码仅访问 public：源/目标属性及其容器类型任一非 public → 跳过 + Info 诊断。
            // 判空：pm.Source 为 null（[Convert] 无匹配源属性）跳过源侧检查
            var (accessible, offender) = IsAccessiblePair(pm);
            if (!accessible)
            {
                // 追加诊断改 per-run collector（缓存 MappingSnapshot 只读）；ctx 为 null 时静默（兼容无上下文调用）
                if (ctx != null)
                {
                    ctx.Diagnostics.Add(mapping, new DiagnosticSnapshot
                    {
                        DescriptorId = DiagnosticDescriptors.InaccessibleMemberRule.Id,
                        Args = new[]
                        {
                            pm.Target.Name,
                            offender is PropertyRef offProp ? offProp.Name
                                : offender is TypeRef offType ? offType.SimpleName
                                : pm.Target.Name,
                            offender is PropertyRef offProp2 ? offProp2.DeclaredAccessibility.ToString()
                                : offender is TypeRef offType2 ? offType2.Accessibility.ToString()
                                : "?",
                        },
                        Location = pm.Target.Location,
                    });
                }
                continue;
            }

            // T2/枚举退化诊断收集至 mapping.Diagnostics（EmitDiagnostics 统一 Report）
            // 反向路径写回属性（DTO 扁平 → 实体嵌套路径）走专用生成分支
            //（条件守卫不适用——反向写回 pm 由 ReversePlanner 派生，条件四字段不携带即剥离，D3）
            if (pm.IsReverseWriteBack)
            {
                GenerateReversePathWriteBack(sb, pm, indent, typeNameMap, mapping, ctx);
                continue;
            }
            // 赋值层守卫包裹（双包裹点之一）；
            // 无守卫直通（GenerateSinglePropertyAssignment 原样调用，字节不变门）
            EmitGuardedSinglePropertyAssignment(sb, pm, indent, typeNameMap, methodSuffix, mapping, ctx);
        }
    }

    /// <summary>
    /// 可访问性守卫判定
    /// <para>源/目标属性及其容器类型任一 DeclaredAccessibility != Public 返回 false。
    /// pm.Source 为 null（[Convert] 无匹配源属性）跳过源侧检查（
    /// 该场景由方法引用三字段受控分支处理）。</para>
    /// </summary>
    /// <param name="pm">属性映射信息</param>
    /// <returns>可访问返回 true；不可访问时返回 (false, 不可访问的成员符号)</returns>
    private static (bool Ok, object? Offender) IsAccessiblePair(PropertyMappingSnapshot pm)
    {
        if (pm.Target != null)
        {
            if (!TypeRefHelpers.IsAccessibleFromGeneratedCode(pm.Target.DeclaredAccessibility))
                return (false, pm.Target);
            if (pm.Target.ContainingType != null
                && !TypeRefHelpers.IsAccessibleFromGeneratedCode(pm.Target.ContainingType.Accessibility))
                return (false, pm.Target);
        }

        if (pm.Source != null)
        {
            if (!TypeRefHelpers.IsAccessibleFromGeneratedCode(pm.Source.DeclaredAccessibility))
                return (false, pm.Source);
            if (pm.Source.ContainingType != null
                && !TypeRefHelpers.IsAccessibleFromGeneratedCode(pm.Source.ContainingType.Accessibility))
                return (false, pm.Source);
        }

        return (true, null);
    }

    /// <summary>
    /// 判定属性是否为显式映射（边界）
    /// <para>[MapProperty]（FromField/FromSource/IsFromJson）或 [Convert]/[ConvertBack] 标注的属性属显式映射，
    /// 代表开发者明确意图——不参与"类型完全不相容自动跳过"（保留既有 NCMAP002 fallback / IsFromJson /
    /// 转换器路径语义），仅 [MapFrom] 同名自动匹配参与跳过。
    /// [ConvertBack] 与 [Convert] 同族：特性标在 DTO 属性上，正向快照中 DTO=Target、反向快照中 DTO=Source，双向均甄别。</para>
    /// </summary>
    /// <param name="pm">属性映射信息</param>
    /// <returns>源或目标属性带 [MapProperty]/[Convert]/[ConvertBack] 标注返回 true</returns>
    private static bool IsExplicitlyMapped(PropertyMappingSnapshot pm)
    {
        if (pm.Target != null && (pm.Target.HasMapProperty || pm.Target.HasConvertUsing || pm.Target.HasConvertBackUsing))
            return true;

        if (pm.Source != null && (pm.Source.HasMapProperty || pm.Source.HasConvertUsing || pm.Source.HasConvertBackUsing))
            return true;

        return false;
    }

    /// <summary>
    /// 为单个属性生成赋值代码 — 按类型分发到不同转换路径
    /// <para><b>Convert 优先原则</b>：[Convert] 自定义转换器优先于所有其他转换路径，
    /// 必须最先判断。原因：[Convert] 无匹配源属性场景下 <c>pm.Source</c> 为 null!，
    /// 后续 <c>pm.Source!.Type</c> 访问会抛 NullReferenceException。
    /// 前置此分支后，走到后续代码时 SourceProperty 必非 null。</para>
    /// </summary>
    /// <param name="sb">字符串构建器</param>
    /// <param name="pm">属性映射信息</param>
    /// <param name="indent">缩进字符串</param>
    /// <param name="typeNameMap">类型到"类名+后缀"的映射表</param>
    /// <param name="methodSuffix">方法名后缀（同名类型冲突消歧）</param>
    /// <param name="diagnostics">诊断收集列表（T2/F-01 枚举退化诊断；无 mapping 上下文路径传 null）</param>
    /// <summary>
    /// 脱敏赋值模板单点：收敛 4 处 [Mask] 包装赋值重复
    /// （Convert+Mask / 纯 Mask / 同类型包装 / 隐式转换包装），生成 "Prop = maskField.Mask(expr)" 片段；
    /// 语句形态（sb 路径）由调用处补 "dst." 前缀与 ";" 后缀。
    /// </summary>
    private static string BuildMaskedAssignment(string propName, string maskFieldName, string maskedExpr)
        => $"{SourceGenEscape.Identifier(propName)} = {maskFieldName}.Mask({maskedExpr})";

    /// <summary>
    /// 格式化赋值模板单点（照
    /// BuildMaskedAssignment 单点收敛先例）：生成 "{access}{?.|.}ToString({Literal(format)}, null)"。
    /// <para>nullableAccess=true 时以 "?." 空条件调用发射（null 源 → 目标 null；C# 编译器自动
    /// 生成 Condition(HasValue, …) 等价结构——探针 1 实证形态）；枚举源（isEnumSource=true）发
    /// 单参 ToString(fmt)——.NET 10 起 Enum.ToString(String, IFormatProvider) 标记 [Obsolete]
    /// （provider 参数本就不用于枚举），双参形态在 warnaserror 工程触发 CS0618（CI 实证），
    /// 单参/双参行为等价（枚举格式 G/D/X 与 provider 无关——探针 2 实证三 TFM 一致）；
    /// 非枚举源 provider 恒 null（= 当前文化，与未标注属性恒 Invariant 的转换路径分叉为有意设计）。</para>
    /// </summary>
    private static string BuildFormattedAssignment(string access, string format, bool nullableAccess, bool isEnumSource = false)
        => $"{access}{(nullableAccess ? "?." : ".")}ToString({SourceGenEscape.Literal(format)}{(isEnumSource ? "" : ", null")})";

    /// <summary>
    /// 格式化源是否枚举（含 Nullable&lt;枚举&gt; 解包判定）——枚举源发单参 ToString(fmt)
    /// （规避 .NET 10 Enum.ToString(String, IFormatProvider) 废弃注记的 CS0618）。
    /// </summary>
    private static bool IsEnumFormattedSource(TypeRef effectiveSrcType)
    {
        var t = TypeRefHelpers.IsNullableValueType(effectiveSrcType)
            ? TypeRefHelpers.GetUnderlyingType(effectiveSrcType)
            : effectiveSrcType;
        return t != null && t.Kind == TypeKind.Enum;
    }

    /// <summary>
    /// 格式化源访问是否需要空条件调用（可空感知）——值类型可空源（Nullable&lt;T&gt;）与引用类型
    /// 可空源以 "?." 空条件调用发射；非可空值类型直调。
    /// </summary>
    private static bool IsNullableFormattedAccess(TypeRef effectiveSrcType)
        => !effectiveSrcType.IsValueType || TypeRefHelpers.IsNullableValueType(effectiveSrcType);

    // BuildStaticConverterCall（静态转换方法调用渲染）已移 CodeGenerator.ConverterCall.cs
    // （发射端 partial 拆分，守卫主文件行数承诺线 ≤2460）

    private static void GenerateSinglePropertyAssignment(StringBuilder sb, PropertyMappingSnapshot pm, string indent, Dictionary<TypeRef, string> typeNameMap, string methodSuffix = "", MappingSnapshot? mapping = null, GenerationContext? ctx = null, string? srcAccessOverride = null)
    {
        // Default 终端（[MapDefault] / Fluent .Default）——**共用发射内核**：
        // 双通道填同一组快照字段（HasDefault/DefaultValue/EmptyAsNull），本分支是唯一发射点。
        // 位置必须最先：Default 是最外层兜底（候选 B「先变换、结果为 null 才回退」——
        // 变换（Convert/Format）在内、回退在外），故须在下方 [Convert] 优先分支**之前**拦截。
        // .MapWhen 守卫由 EmitGuardedSinglePropertyAssignment 在**外层**包裹 → 条件假时整段不执行
        // （属性不赋值、Default 亦不生效，语义正确）。
        if (pm.HasDefault && pm.Source != null)
        {
            GenerateDefaultAssignment(sb, pm, indent, methodSuffix, srcAccessOverride);
            return;
        }

        // [Convert] 自定义转换器 — 优先于所有其他转换路径
        // 必须最先判断：pm.Source 可能为 null!（[Convert] 无匹配源属性场景，
        // 如 UserDetailDto.FullName），此时不能访问 pm.Source!.Type
        if (pm.ConverterDeclaringType != null)
        {
            // 方法引用三字段 → 内联 global::FQN.M(args)（不再生成 __conv 单例字段）；
            // R6-b 无匹配源属性 → 字段实参 default 字面量
            // srcAccessOverride（MapWhen T1 局部变量承载）非 null 时替换源访问
            var srcAccess = srcAccessOverride ?? (pm.Source != null ? BuildSourceAccess(pm) : null);
            var convertExpr = BuildStaticConverterCall(pm.ConverterDeclaringType, pm.ConverterMethodName!, pm.ConverterShape, srcAccess, "src");

            // [Convert] + [Mask] 共存：先转换再脱敏
            if (pm.MaskType != null)
            {
                var className = pm.Target.ContainingType?.SimpleName ?? "Anon";
                var maskFieldName = BuildMaskFieldName(className, methodSuffix, pm.Target.Name);
                sb.AppendLine($"{indent}dst.{BuildMaskedAssignment(pm.Target.Name, maskFieldName, convertExpr)};");
            }
            else
            {
                sb.AppendLine($"{indent}dst.{SourceGenEscape.Identifier(pm.Target.Name)} = {convertExpr};");
            }
            return;
        }

        // 接口形态无匹配源属性（桥接期，T-001b 退役）：三字段为空、静态调用无从发射，跳过
        // （方法引用形态无源已由上方三字段分支 R6-b 覆盖；有源接口形态落入下方类型转换路径）
        if (pm.Source == null!)
            return;

        // [Mask] / [MapFormat] / 双标 — 非 Convert 路径
        // IMask.Mask(string?) → string，目标属性必为 string 类型，源属性访问直接传入
        // 入口由 pm.MaskType 扩为 (MaskType || FormatString)
        // 否则纯 [MapFormat]（无 [Mask]）时整块跳过、Format 判定落空（镜像运行时入口扩展）
        if (pm.MaskType != null || pm.FormatString != null)
        {
            var className = pm.Target.ContainingType?.SimpleName ?? "Anon";

            // FormatThenMask 双标（先格式化再脱敏）——须在下方"源非 string 落常规路径"守卫之前：
            // 双标下源本非 string（如 DateTime 源），该守卫不适用（镜像 PlanCore FormatThenMask
            // 在源类型守卫之前的位置语义）；Mask(string?) 输入 = 格式化结果（string），无需源 string 守卫。
            // 无效源（编译期 044 已拦的理论路径）→ fall through 常规转换链（口径——双标整体不消费）
            if (pm.MaskType != null && pm.FormatString != null)
            {
                var effectiveFmtSrc = GetEffectiveSourceType(pm) ?? pm.Source!.Type;
                if (pm.Target.Type.SpecialType == SpecialType.System_String
                    && GenerationPreparation.IsFormattableTypeRef(effectiveFmtSrc))
                {
                    var maskFieldName = BuildMaskFieldName(className, methodSuffix, pm.Target.Name);
                    var srcAccess = srcAccessOverride ?? BuildSourceAccess(pm);
                    var formatted = BuildFormattedAssignment(srcAccess, pm.FormatString!, IsNullableFormattedAccess(effectiveFmtSrc), IsEnumFormattedSource(effectiveFmtSrc));
                    sb.AppendLine($"{indent}dst.{BuildMaskedAssignment(pm.Target.Name, maskFieldName, formatted)};");
                    return;
                }
            }
            else if (pm.MaskType != null)
            {
                // （生成侧守卫）：有效源类型非 string 时不发射 Mask 裸调用
                //（Mask(string?) 对 int 实参 → 生成代码 CS1503 编译失败），fall through 类型转换链——
                // 运行时镜像：AssignmentPlanner.PlanCore 源类型守卫（assignmentplanner.cs:126-141，
                // 双引擎锚点纪律
                var effectiveMaskSrc = GetEffectiveSourceType(pm) ?? pm.Source!.Type;
                if (effectiveMaskSrc.SpecialType == SpecialType.System_String)
                {
                    var maskFieldName = BuildMaskFieldName(className, methodSuffix, pm.Target.Name);
                    // srcAccessOverride（MapWhen T1 局部变量承载）优先
                    var srcAccess = srcAccessOverride ?? BuildSourceAccess(pm);
                    sb.AppendLine($"{indent}dst.{BuildMaskedAssignment(pm.Target.Name, maskFieldName, srcAccess)};");
                    return;
                }
            }
            else
            {
                // Format 单标——源/目标守卫（编译期 NCMAP043/044 已拦，
                // 此处为纯运行时/防御路径的 fall-through 口径：无效源不发射格式化，落常规转换链）
                var effectiveFmtSrc = GetEffectiveSourceType(pm) ?? pm.Source!.Type;
                if (pm.Target.Type.SpecialType == SpecialType.System_String
                    && GenerationPreparation.IsFormattableTypeRef(effectiveFmtSrc))
                {
                    var srcAccess = srcAccessOverride ?? BuildSourceAccess(pm);
                    var formatted = BuildFormattedAssignment(srcAccess, pm.FormatString!, IsNullableFormattedAccess(effectiveFmtSrc), IsEnumFormattedSource(effectiveFmtSrc));
                    sb.AppendLine($"{indent}dst.{SourceGenEscape.Identifier(pm.Target.Name)} = {formatted};");
                    return;
                }
            }
        }

        // 走到这里 SourceProperty 必非 null（仅 [Convert] 无源属性路径会让 SourceProperty=null!）
        // srcPropType 用有效源类型（末段索引=元素类型，与 srcAccess2 表达式类型一致）
        var srcPropType = (GetEffectiveSourceType(pm) ?? pm.Source!.Type).FullName;
        var tgtPropType = pm.Target.Type.FullName;
        // srcAccessOverride（MapWhen T1 局部变量承载）优先——后续全部分支共用
        var srcAccess2 = srcAccessOverride ?? BuildSourceAccess(pm);

        // [MapProperty(IsFromJson = true)] — JSON 序列化/反序列化
        if (pm.IsFromJson)
        {
            var srcIsString = pm.Source!.Type.SpecialType == SpecialType.System_String;
            var tgtIsString = pm.Target.Type.SpecialType == SpecialType.System_String;

            if (srcIsString && !tgtIsString)
            {
                // string → 对象：反序列化
                sb.AppendLine($"{indent}dst.{SourceGenEscape.Identifier(pm.Target.Name)} = global::NCMapper.JsonConverter.JsonConvertToObject<{tgtPropType}>({srcAccess2});");
            }
            else if (!srcIsString && tgtIsString)
            {
                // 对象 → string：序列化（范围扩大：null 守卫与运行时
                // GetJsonByObjectExpression 的 Condition null guard 对齐——null 源 → null 而非 ""，
                // 实测 Map_ObjectToJson_NullSource_ReturnsNull 分叉）
                sb.AppendLine($"{indent}dst.{SourceGenEscape.Identifier(pm.Target.Name)} = {srcAccess2} == null ? null : global::NCMapper.JsonConverter.ObjectConvertToJson({srcAccess2});");
            }
            else
            {
                // string → string：直接赋值
                sb.AppendLine($"{indent}dst.{SourceGenEscape.Identifier(pm.Target.Name)} = {srcAccess2};");
            }
            return;
        }

        // 类型完全不相容 → 跳过（对齐 AutoMapper"不兼容成员不映射"语义，NCMAP027）
        // 插入点：IsFromJson 分支之后（JSON 映射已提前 return，不误杀）、多段路径分支之前
        // 源类型取末端：SourcePath.Count > 1 时用路径末端属性类型，否则 SourceProperty.Type（改键；
        // 末段集合索引时取集合元素类型——GetEffectiveSourceType）
        // （避免扁平化根类型被误判；仅 [MapFrom] 自动匹配跳过，
        //  显式 [MapProperty(FromField/IsFromJson)/Convert] 映射保留既有语义——IsExplicitlyMapped）
        var effectiveSrcType = GetEffectiveSourceType(pm)!;
        if (!IsExplicitlyMapped(pm) && !TypeRefHelpers.HasMappingPath(effectiveSrcType, pm.Target.Type))
        {
            // 追加诊断改 per-run collector（缓存 MappingSnapshot 只读）；mapping/ctx 为 null 时静默（兼容无上下文调用）
            if (mapping != null && ctx != null)
            {
                ctx.Diagnostics.Add(mapping, new DiagnosticSnapshot
                {
                    DescriptorId = DiagnosticDescriptors.SkippedIncompatibleMemberRule.Id,
                    Args = new[] { pm.Target.Name, effectiveSrcType.FullName, pm.Target.Type.FullName },
                    Location = pm.Target.Location,
                });
            }
            return;
        }

        // 多段路径属性（⑤ 保留分支——推导扁平化/显式点路径共用； 改键 SourcePath.Count > 1；
        // 路径解析已单点化， M6-⑤ 不前移）
        // 注：单段集合索引（"B[0]"，Count==1）不走本分支，落入下方 Plan 分派（有效源类型=元素类型）
        if (pm.SourcePath.Count > 1)
        {
            GenerateFlattenedAssignment(sb, pm, indent, srcAccess2, tgtPropType);
            return;
        }

        // ⑥⑦⑨⑩⑪⑫⑬⑭ 八分支判定前移
        // PlanSymbolAdapter.PlanForAssignment（判定序对齐分发链：同型→隐式→可空三态→Nested→集合→字典），
        // 发射端按 Kind + 承载字段分派纯渲染（RenderAssignmentByPlan）——决策与发射分离。
        // 返回 null = 保留分支形态（⑧死分支 / ⑮List→Dict / ⑯枚举 / ⑰fallback，下方原样保留）。
        // 类型判据统一用有效源类型（判定侧输入一致）
        var plan = PlanSymbolAdapter.PlanForAssignment(effectiveSrcType, pm.Target.Type, pm.Source!.Type);
        if (plan != null)
        {
            RenderAssignmentByPlan(sb, pm, indent, typeNameMap, effectiveSrcType, srcAccess2, srcPropType, tgtPropType, plan.Value, ctx);
            return;
        }

        // 以下为保留分支（⑧⑮⑯⑰ 不前移，发射端原样）

        // ⑧ 死分支（⑤ 首分支全捕获 SourcePath.Count>1，本条件恒 false）
        // 原样保留不前移（W3_1 C2b 标记； 登记后续清理）
        if (pm.SourcePath.Count > 1 && TypeRefHelpers.IsNullableValueType(effectiveSrcType)
                 && !TypeRefHelpers.IsNullableValueType(pm.Target.Type))
        {
            sb.AppendLine($"{indent}dst.{SourceGenEscape.Identifier(pm.Target.Name)} = {srcAccess2} ?? default({tgtPropType});");
        }
        else if (!TypeRefHelpers.IsDictionaryType(effectiveSrcType) && TypeRefHelpers.IsDictionaryType(pm.Target.Type)
            && TypeRefHelpers.ImplementsIEnumerable(effectiveSrcType)
            && !TypeRefHelpers.IsStringType(effectiveSrcType))
        {
            // T5/：List/数组 → Dictionary 不兼容路径（与运行时 GetListExpression 同构）
            // 运行时抛 NotSupportedException（ErrorMessages.UnsupportedListToDictionaryConversion），生成侧对齐——
            // 修复仅同步运行时，生成侧落入 ConvertValue fallback 抛 MapException（异常类型分叉）。
            // 源 null → 赋 null 不抛（与运行时 Condition 分支一致）；：
            // 改调 ErrorMessages.UnsupportedListToDictionaryConversion 与运行时双路径同源
            // （ErrorMessages 已 public，生成代码可引用；typeof().Name 运行时计算类型名保持同构）
            // typeof 不可用于 NRT 注解类型（CS8639）——类型名须去 ? 注解（WithNullableAnnotation.NotAnnotated）
            // 追加 !IsStringType——string（实现 IEnumerable<char>）与任何非 string
            // 目标均属"完全不相容"→ 由分发链前置 NCMAP027 跳过（string→Dict 不落入本受控异常分支）；
            // null 侧改 NullLiteralFor（NRT 下裸 null 赋不可空引用类型触发 CS8601/CS8625）
            var t5SrcType = pm.Source!.Type.NonNullableFullName;
            var t5TgtType = pm.Target.Type.NonNullableFullName;
            var nullLiteral = TypeRefHelpers.NullLiteralFor(pm.Target.Type);
            sb.AppendLine($"{indent}dst.{SourceGenEscape.Identifier(pm.Target.Name)} = {srcAccess2} == null ? {nullLiteral} : throw new System.NotSupportedException(NCMapper.ErrorMessages.UnsupportedListToDictionaryConversion(typeof({t5SrcType}).Name, typeof({t5TgtType}).Name));");
        }
        else if (TryGenerateEnumConversion(sb, pm.Source!, pm.Target, srcAccess2, indent, mapping, ctx))
        {
            // 枚举/可空转换已在 TryGenerateEnumConversion 内生成赋值代码（有副作用的条件分支，空体为链占位，
            // -4 评估：不可删/不可去 else 化——去 else 化会破坏 if/else-if 链，
            // 前置分支命中时仍会误执行 Try/fallback 导致双重生成，登记为有意设计保留）
        }
        else
        {
            sb.AppendLine($"{indent}// fallback to runtime: TypeConvertHelper.ConvertValue<{srcPropType}, {tgtPropType}>({srcAccess2})");
            sb.AppendLine($"{indent}dst.{SourceGenEscape.Identifier(pm.Target.Name)} = NCMapper.TypeConvertHelper.ConvertValue<{srcPropType}, {tgtPropType}>({srcAccess2})!;");
        }
    }

    /// <summary>
    /// <b>Default 终端共用发射内核</b>——<c>[MapDefault]</c> 与 Fluent <c>.Default()</c> 的<b>唯一</b>发射点。
    /// <para><b>为什么是"共用"</b>：两通道只在提取链分叉（特性采集 vs Fluent 声明），
    /// 到快照层已汇流为同一组字段（<c>HasDefault/DefaultValue/EmptyAsNull</c>）。
    /// 本内核只读快照、不区分通道——这就是 A-27 双通道等价的<b>结构性保证</b>：
    /// 删掉本内核任一分支，两通道会同时失效（变异验证即以此取证）。</para>
    /// <para><b>组合次序（候选 B）</b>：先变换、结果为 null 才回退。本内核先按既有变换链
    /// 求出「取值表达式」（有 [Convert] 时即转换器调用结果，有 [MapFormat] 时即格式化结果），
    /// 再对该结果判空并落回退常量。变换结果本身恒非 null 时（如 string 目标格式化），
    /// 仍保留 null 判定（格式化输入 null → 输出 null，回退仍应生效）。</para>
    /// <para><b>空串口径</b>：默认只判 null（与 <c>??</c> 一致，空串不回退）；
    /// <c>EmptyAsNull=true</c>（仅 string 目标，NCMAP055 已保证）时叠加 <c>== ""</c>。只认 <c>""</c>，
    /// 不扩展到纯空格 / 字面 <c>"null"</c>。</para>
    /// <para><b>回退常量渲染</b>：编译期字面量（<see cref="BuildDefaultFallbackLiteral"/>）——
    /// 不引入运行时装箱/反射，AOT 安全。枚举常量按目标枚举类型回铸（快照存底层整数）。</para>
    /// <para><b>局部变量承载</b>：取值链先落 <c>var __default_src_&lt;Prop&gt;</c> 一次求值，
    /// 判空与赋值共用——避免三元两支各调一次转换器/格式化（值语义不变，副作用不重复）。</para>
    /// </summary>
    /// <param name="sb">产物缓冲</param>
    /// <param name="pm">属性映射（HasDefault=true，Source 非 null）</param>
    /// <param name="indent">缩进</param>
    /// <param name="methodSuffix">方法后缀（Mask 字段命名用）</param>
    /// <param name="srcAccessOverride">源访问覆盖（MapWhen T1 局部变量承载）</param>
    private static void GenerateDefaultAssignment(StringBuilder sb, PropertyMappingSnapshot pm, string indent,
        string methodSuffix, string? srcAccessOverride)
    {
        var propName = SourceGenEscape.Identifier(pm.Target.Name);
        var tgtTypeName = pm.Target.Type.FullName;
        var localName = $"__default_src_{SanitizeIdentifier(pm.Target.Name)}";
        var effectiveSrcType = GetEffectiveSourceType(pm)!;

        // ---- ① 取值链（变换在内）----
        string valueExpr;
        // [Convert] 优先（与下方常规分支同序：Convert 优先于所有其他转换路径）
        if (pm.ConverterDeclaringType != null)
        {
            var srcAccess = srcAccessOverride ?? BuildSourceAccess(pm);
            valueExpr = BuildStaticConverterCall(pm.ConverterDeclaringType, pm.ConverterMethodName!,
                pm.ConverterShape, srcAccess, "src");
        }
        // [MapFormat] 格式化（目标 string 且源 IFormattable——与既有 Format 分支同判据）
        else if (pm.FormatString != null
            && pm.Target.Type.SpecialType == SpecialType.System_String
            && GenerationPreparation.IsFormattableTypeRef(effectiveSrcType))
        {
            var srcAccess = srcAccessOverride ?? BuildSourceAccess(pm);
            valueExpr = BuildFormattedAssignment(srcAccess, pm.FormatString!,
                IsNullableFormattedAccess(effectiveSrcType), IsEnumFormattedSource(effectiveSrcType));
        }
        // 无变换：直接取源值（类型转换由下方转换动作承接）
        else
        {
            valueExpr = srcAccessOverride ?? BuildSourceAccess(pm);
        }

        sb.AppendLine($"{indent}var {localName} = {valueExpr};");
        sb.AppendLine($"{indent}if ({localName} == null{(pm.EmptyAsNull ? $" || {localName} == \"\"" : "")})");
        sb.AppendLine($"{indent}{{");

        // 脱敏字段名（Default + Mask 组合：回退常量同样进脱敏链路——否则常量明文透出）
        string? maskFieldName = pm.MaskType != null
            ? BuildMaskFieldName(pm.Target.ContainingType?.SimpleName ?? "Anon", methodSuffix, pm.Target.Name)
            : null;

        // ---- ② 回退分支：编译期常量 ----
        var fallback = BuildDefaultFallbackLiteral(pm.DefaultValue, pm.Target.Type);
        sb.AppendLine($"{indent}    {BuildDefaultStore(pm, propName, fallback, maskFieldName)}");
        sb.AppendLine($"{indent}}}");
        sb.AppendLine($"{indent}else");
        sb.AppendLine($"{indent}{{");

        // ---- ③ 非空分支：落取值（必要时按既有类型适配动作补转换）----
        var valueType = pm.ConverterDeclaringType != null
            // 转换器返回目标类型（三字段模板已含目标侧）；格式化恒 string
            ? pm.Target.Type
            : pm.FormatString != null ? pm.Target.Type : effectiveSrcType;
        var assignExpr = localName;
        if (!TypeRefHelpers.IsSameType(valueType, pm.Target.Type))
        {
            // 复用既有类型适配：隐式可转 → 显式 cast；否则 ConvertValue 兜底（与常规分支口径一致）
            assignExpr = TypeRefHelpers.IsImplicitConvertible(valueType, pm.Target.Type)
                ? $"({tgtTypeName}){localName}"
                : $"NCMapper.TypeConvertHelper.ConvertValue<{valueType.FullName}, {tgtTypeName}>({localName})!";
        }
        sb.AppendLine($"{indent}    {BuildDefaultStore(pm, propName, assignExpr, maskFieldName)}");
        sb.AppendLine($"{indent}}}");
    }

    /// <summary>
    /// Default 落值语句单点（两分支共用）——<c>dst.Prop = value;</c>，
    /// 带 <c>[Mask]</c> 时改 <c>dst.Prop = maskField.Mask(value);</c>
    /// （回退常量与非空取值同经脱敏链路，避免常量明文透出）。
    /// </summary>
    /// <param name="pm">属性映射（取脱敏对象信息）</param>
    /// <param name="propName">已转义的目标属性名</param>
    /// <param name="valueExpr">落值表达式</param>
    /// <param name="maskFieldName">脱敏字段名（null = 无脱敏）</param>
    /// <returns>完整赋值语句文本（含分号）</returns>
    private static string BuildDefaultStore(PropertyMappingSnapshot pm, string propName,
        string valueExpr, string? maskFieldName)
        => maskFieldName != null
            ? $"dst.{BuildMaskedAssignment(pm.Target.Name, maskFieldName, valueExpr)};"
            : $"dst.{propName} = {valueExpr};";

    /// <summary>
    /// <b>Default 回退常量的编译期字面量渲染</b>——共用发射内核的常量单点。
    /// <para>快照承载装箱 <c>object?</c>（特性侧 <c>TypedConstant.Value</c> / Fluent 侧常量求值，
    /// 枚举已落底层整数）→ 按目标类型渲染 C# 字面量，避免运行时装箱与反射（AOT 友好）。</para>
    /// <list type="bullet">
    /// <item><c>null</c> → 引用类型/E<a cref="Nullable{T}"/> 用 <c>null</c>；非可空值类型用 <c>default(T)</c>。</item>
    /// <item>string → 转义字面量；char → <c>'\xNNNN'</c> 规避转义歧义。</item>
    /// <item>bool → <c>true</c>/<c>false</c>（并降级为小写，C# 关键字）。</item>
    /// <item>数值 → InvariantCulture 文本 + 目标类型后缀（<c>m</c>/<c>f</c>/<c>d</c>/<c>L</c>/<c>UL</c>）；
    /// 目标为 <c>Nullable&lt;T&gt;</c> 时剥到 T 再取后缀（可空提升由赋值隐式完成）。</item>
    /// <item>枚举目标 → <c>(TargetEnum)N</c> 显式回铸（值来自快照底层整数）。</item>
    /// </list>
    /// </summary>
    /// <param name="value">快照承载的装箱常量</param>
    /// <param name="targetType">目标属性类型引用</param>
    /// <returns>C# 字面量文本</returns>
    private static string BuildDefaultFallbackLiteral(object? value, TypeRef targetType)
    {
        // 可空目标剥到可空性（Nullable<T> → T；引用类型注解不影响字面量）
        var bareTarget = TypeRefHelpers.IsNullableValueType(targetType)
            ? TypeRefHelpers.GetUnderlyingType(targetType)!
            : targetType;

        if (value == null)
        {
            return bareTarget.IsValueType
                ? $"default({bareTarget.FullName})"
                : TypeRefHelpers.NullLiteralFor(targetType);
        }

        // 枚举目标：快照存底层整数 → 按目标枚举回铸
        if (bareTarget.EnumMembers is { Count: > 0 })
        {
            return $"({bareTarget.FullName})({Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture)})";
        }

        return value switch
        {
            bool b => b ? "true" : "false",
            string s => SourceGenEscape.Literal(s),
            char c => $"'\\u{(int)c:X4}'",
            float f => f.ToString("R", System.Globalization.CultureInfo.InvariantCulture) + "f",
            double d => d.ToString("R", System.Globalization.CultureInfo.InvariantCulture) + "d",
            decimal m => m.ToString(System.Globalization.CultureInfo.InvariantCulture) + "m",
            long l => l.ToString(System.Globalization.CultureInfo.InvariantCulture) + "L",
            ulong ul => ul.ToString(System.Globalization.CultureInfo.InvariantCulture) + "UL",
            uint ui => ui.ToString(System.Globalization.CultureInfo.InvariantCulture) + "U",
            int i => i.ToString(System.Globalization.CultureInfo.InvariantCulture),
            short sh => $"(short){sh.ToString(System.Globalization.CultureInfo.InvariantCulture)}",
            ushort us => $"(ushort){us.ToString(System.Globalization.CultureInfo.InvariantCulture)}",
            byte by => $"(byte){by.ToString(System.Globalization.CultureInfo.InvariantCulture)}",
            sbyte sbv => $"(sbyte){sbv.ToString(System.Globalization.CultureInfo.InvariantCulture)}",
            // 兜底：转字符串形态的字面量（非预期类型——归一校验已拦）
            _ => SourceGenEscape.Literal(value.ToString() ?? ""),
        };
    }

    /// <summary>
    /// <b>Default 终端调用点</b>——供构造器实参路径与 init-only 初始化器路径共用
    /// （表达式上下文无法 if 化，用三元形态；与赋值层同序：先变换、结果为 null 才回退）。
    /// <para>与 <see cref="GenerateDefaultAssignment"/> 同源同序，仅形态从 if/else 变三元——
    /// 两处产物语义一致（赋值层用 if/else 是为了避开三元两支重复求值，此处调用方已是
    /// 单次求值的表达式位，故三元足够）。</para>
    /// </summary>
    /// <param name="pm">属性映射（HasDefault=true）</param>
    /// <param name="srcExpr">源取值表达式（已含变换/路径访问）</param>
    /// <returns>三元表达式文本</returns>
    private static string BuildDefaultTernaryExpr(PropertyMappingSnapshot pm, string srcExpr)
    {
        var fallback = BuildDefaultFallbackLiteral(pm.DefaultValue, pm.Target.Type);
        var emptyClause = pm.EmptyAsNull ? $" || {srcExpr} == \"\"" : "";
        return $"{srcExpr} == null{emptyClause} ? {fallback} : {srcExpr}";
    }

    /// <summary>
    /// <b>Default 三元（构造器实参位专用口径）</b>——判空对象是「已按参数类型适配过的实参表达式」
    /// （构造器路径的取值链包含类型转换/集合转换，与属性赋值路径的形态不同）。
    /// <para>判空对象取 <paramref name="argExpr"/>：它可能是 <c>(T)x</c> 强转或 <c>ConvertValue&lt;,&gt;(x)!</c>
    /// ——两者在源为 null 时分别产生 <c>null</c>（引用/可空）与运行期异常。
    /// 因此本重载的判空条件回到**源访问表达式**，回退常量按参数类型渲染——语义为
    /// 「源为 null → 参数落回退值；否则走既有适配链」，与赋值层同序。</para>
    /// </summary>
    /// <param name="pm">属性映射（HasDefault=true）</param>
    /// <param name="argExpr">已适配的构造器实参表达式（非空分支）</param>
    /// <param name="paramType">构造器形参类型</param>
    /// <returns>三元表达式文本</returns>
    private static string BuildDefaultTernaryExprForCtor(PropertyMappingSnapshot pm, string argExpr, TypeRef paramType)
    {
        // 判空基准 = 源访问（构造器路径的 argExpr 在源 null 时形态不可靠——强转/ConvertValue 皆然）
        var srcAccess = BuildSourceAccess(pm);
        var fallback = BuildDefaultFallbackLiteralForType(pm.DefaultValue, paramType);
        var emptyClause = pm.EmptyAsNull ? $" || {srcAccess} == \"\"" : "";
        return $"{srcAccess} == null{emptyClause} ? {fallback} : {argExpr}";
    }

    /// <summary>
    /// Default 回退常量的字面量渲染（按**任意**目标类型——构造器形参位与属性位共用常量单点）。
    /// <para>与 <see cref="BuildDefaultFallbackLiteral"/> 同判据，仅入参形态从 TypeRef 快照放宽到
    /// 调用方给定的目标类型（构造器形参类型可能与目标属性类型不同——record 主构造器场景）。</para>
    /// </summary>
    private static string BuildDefaultFallbackLiteralForType(object? value, TypeRef targetType)
        => BuildDefaultFallbackLiteral(value, targetType);

    /// <summary>
    /// 按赋值计划渲染— GenerateSinglePropertyAssignment
    /// 分发链 ⑥⑦⑨⑩⑪⑫⑬⑭ 八分支的发射端纯渲染（判定已前移 PlanSymbolAdapter.PlanForAssignment）。
    /// <para>按 plan.Kind + 承载字段分派：⑥ Direct 直赋 / ⑦ Convert cast / ⑨⑩⑪ Convert + NullableCompatibility
    /// 三态（子分支按底层类型渲染期判定，与改造前逐行等价——子分支表达式对应 / I-3 精确形态）/
    /// ⑫ Nested / ⑬⑭ Collection（⑭ IsDictionaryShape 承载区分；元素/键值类型渲染期提取—— 后注）。</para>
    /// <para>同类型集合/字典复制路径说明（继承自改造前 ⑥ 注释）：运行时对同类型集合复制（新实例，
    /// CollectionCopier CopyList/CopyArray/CopyHashSet），生成侧直接赋值共享引用分叉（实测
    /// Array_Of_Int/HashSet_Of_String/Map_SameType_List NotSame 失败）——同类型集合/字典由判定侧
    /// 落入 ⑬⑭ 走复制路径（新实例）；string 实现 IEnumerable（char 枚举）但属标量，判定侧已显式排除。</para>
    /// </summary>
    private static void RenderAssignmentByPlan(StringBuilder sb, PropertyMappingSnapshot pm, string indent,
        Dictionary<TypeRef, string> typeNameMap, TypeRef effectiveSrcType, string srcAccess, string srcPropType,
        string tgtPropType, AssignmentPlan plan, GenerationContext? ctx)
    {
        // ⑥ 同类型直接赋值
        if (plan.Kind == AssignmentKind.Direct)
        {
            sb.AppendLine($"{indent}dst.{SourceGenEscape.Identifier(pm.Target.Name)} = {srcAccess};");
            return;
        }

        // ⑦ 隐式数值转换（int→long 等）
        if (plan.Kind == AssignmentKind.Convert && plan.NullableCompatibility == NullableKind.None)
        {
            sb.AppendLine($"{indent}dst.{SourceGenEscape.Identifier(pm.Target.Name)} = ({tgtPropType}){srcAccess};");
            return;
        }

        // ⑨⑩⑪ 可空组合转换（NullableCompatibility 三态承载，子分支渲染期判定）
        if (plan.Kind == AssignmentKind.Convert)
        {
            RenderNullableConversion(sb, pm, indent, effectiveSrcType, srcAccess, srcPropType, tgtPropType, plan.NullableCompatibility);
            return;
        }

        // ⑫ 嵌套类映射（渲染内部注册对子判定/环降级查询保持现状；
        // plan.IsRegisteredMapFromPair 承载为 TG-P2 映射锁定与 渲染器族抽取预留）
        if (plan.Kind == AssignmentKind.Nested)
        {
            // 嵌套调用名对级后缀表经 ctx 通道透传
            GenerateNestedClassMapping(sb, pm, indent, typeNameMap, srcAccess, srcPropType, tgtPropType,
                ctx?.Preparation?.MethodSuffixMap);
            return;
        }

        // ⑭ 双字典形态（复用 Collection Kind + IsDictionaryShape 承载——M6-②；
        // 键值类型渲染期提取，plan 判定时已确认双字典两侧提取成功，此处必然成功）
        if (plan.Kind == AssignmentKind.Collection && plan.IsDictionaryShape)
        {
            TypeRefHelpers.TryGetDictionaryKeyValueTypes(effectiveSrcType, out var srcKey, out var srcVal);
            TypeRefHelpers.TryGetDictionaryKeyValueTypes(pm.Target.Type, out var tgtKey, out var tgtVal);
            GenerateDictionaryMapping(sb, pm, srcAccess, indent, srcKey!, srcVal!, tgtKey!, tgtVal!, typeNameMap, ctx);
            return;
        }

        // ⑬ 集合形态（元素类型渲染期提取—— 后注；判定时已成功，此处必然成功）
        if (plan.Kind == AssignmentKind.Collection)
        {
            TypeRefHelpers.TryGetCollectionElementTypes(effectiveSrcType, pm.Target.Type, out var elemSrc, out var elemTgt);
            GenerateCollectionMapping(sb, pm, indent, typeNameMap, srcAccess, elemSrc!, elemTgt!, ctx);
            return;
        }
    }

    // RenderNullableConversion（⑨⑩⑪ 可空组合转换纯渲染）已移 CodeGenerator.WhenGuard.cs
    //（预算补偿外移——主文件承诺线 ≤2460，MapWhen 守卫发射占用后以既有渲染函数外移平衡）

    /// <summary>
    /// 从可空值类型显示名提取底层类型名 — 用于 NonNullableToNullable 转换的类型转换
    /// <para>例："int?" → "int"，"long?" → "long"，"System.Nullable&lt;int&gt;" → "int"</para>
    /// </summary>
    /// <param name="nullableTypeName">可空值类型的 ToDisplayString() 结果</param>
    /// <returns>底层类型名；无法提取时返回原字符串</returns>
    private static string GetUnderlyingNullableTypeName(string nullableTypeName)
    {
        // "int?" 格式 → 去掉末尾 "?"
        if (nullableTypeName.EndsWith("?"))
            return nullableTypeName.Substring(0, nullableTypeName.Length - 1);
        // "System.Nullable<int>" 格式 → 提取尖括号内类型
        var openIdx = nullableTypeName.IndexOf('<');
        var closeIdx = nullableTypeName.LastIndexOf('>');
        if (openIdx >= 0 && closeIdx > openIdx)
            return nullableTypeName.Substring(openIdx + 1, closeIdx - openIdx - 1);
        return nullableTypeName;
    }

    /// <summary>
    /// 生成扁平化属性赋值代码
    /// <para>：索引段三元表达式结果非提升（default 推断元素类型）；
    /// 纯属性链 ?. 对值类型成员提升为可空（int?）——表达式可空性判定：
    /// 索引段 = 元素类型可空性；纯链 = 值类型即可空（原 IsValueType 判据语义）。</para>
    /// </summary>
    private static void GenerateFlattenedAssignment(StringBuilder sb, PropertyMappingSnapshot pm, string indent, string srcAccess, string tgtPropType)
    {
        var srcType = GetEffectiveSourceType(pm)!;
        var srcIsNullableVT = TypeRefHelpers.IsNullableValueType(srcType);
        // 纯属性链：?. 对值类型提升为可空（int → int?）；索引段：三元结果 = 元素类型（可空性 = 元素可空性）
        var exprIsNullable = pm.HasIndex ? srcIsNullableVT : srcType.IsValueType;
        if (exprIsNullable && !TypeRefHelpers.IsNullableValueType(pm.Target.Type))
            sb.AppendLine($"{indent}dst.{SourceGenEscape.Identifier(pm.Target.Name)} = {srcAccess} ?? default({tgtPropType});");
        else
            sb.AppendLine($"{indent}dst.{SourceGenEscape.Identifier(pm.Target.Name)} = {srcAccess};");
    }

    /// <summary>
    /// 生成反向路径写回赋值代码— DTO 扁平属性 → 实体嵌套路径（折叠）
    /// <para>语义：
    /// ① 带 [ConvertBack]（pm.ConverterDeclaringType 非 null，反向方法引用三字段，
    /// ReversePlanner 从 PropertyRef.ConverterBack* 三元组携带）→ 内联静态方法调用
    /// （global::FQN.M(args)，四模板 + 守卫变体，与直接属性路径同源）；
    /// ② 无 [ConvertBack] → 一律不消费 [Convert]（转换器泛型绑定正向方向，A-1 写回快照已不携带，
    /// NCMAP033 登记），统一走类型转换路径（BuildLeafValueExpr）；
    /// 源可空 → null=清空形态（源 null：链存在则清叶、链不存在 no-op 不创建中间节点且不调转换器；源非 null：写链）；
    /// 中间节点 null → new 创建（物化期已校验 setter public + 类型 public + 可实例化，B10）；
    /// 已有中间节点 → 复用（不覆盖既有导航对象，仅创建 null 段）；
    /// 集合索引路径已登记跳过，ReverseWritePath 恒为纯属性链。</para>
    /// </summary>
    private static void GenerateReversePathWriteBack(StringBuilder sb, PropertyMappingSnapshot pm, string indent,
        Dictionary<TypeRef, string> typeNameMap, MappingSnapshot? mapping = null, GenerationContext? ctx = null)
    {
        var path = pm.ReverseWritePath!;
        var srcAccess = $"src.{SourceGenEscape.Identifier(pm.Source!.Name)}";
        var srcType = pm.Source.Type;
        var leaf = path[path.Count - 1];
        var leafType = leaf.Type.FullName;

        // 带 [ConvertBack]（读反向方法引用三字段，
        // ReversePlanner 携带）→ 内联静态方法调用（四模板 + 守卫变体：T1 M(值)/T2 M(dto)/T3 M(dto, 值)）。
        // 转换器调用表达式仅在源非 null 写分支求值（null=清空形态 / 源值 null 守卫包裹），
        // 源 null 走清空分支不调转换器（N-1 语义保持）。
        // 无 [ConvertBack] → 一律不消费 [Convert]（物化端 已不携带），
        // 统一走类型转换路径（BuildLeafValueExpr）。
        string valueExpr;
        if (pm.ConverterDeclaringType != null)
        {
            valueExpr = BuildStaticConverterCall(pm.ConverterDeclaringType, pm.ConverterMethodName!,
                pm.ConverterShape, srcAccess, "src");
        }
        else
        {
            valueExpr = BuildLeafValueExpr(pm, srcAccess);
        }

        // 源可空 → null=清空形态。
        // 源 null：链存在则清叶（可空叶 null / 非可空值叶 default(T)），清空路径逐段不创建中间节点；
        // 源非 null：写链（中间段 null → new 创建，现状语义）。
        var srcNullable = srcType.IsReferenceType || TypeRefHelpers.IsNullableValueType(srcType);
        if (srcNullable)
        {
            var leafNullable = leaf.Type.IsReferenceType || TypeRefHelpers.IsNullableValueType(leaf.Type);
            var clearValue = leafNullable ? "null" : $"default({leaf.Type.FullName})";

            sb.AppendLine($"{indent}if ({srcAccess} != null)");
            sb.AppendLine($"{indent}{{");
            var writeIndent = indent + "    ";

            // 写分支：中间节点 null 创建守卫（每段不含叶）；非 null 中间节点复用（不覆盖既有导航对象）
            var writeChain = "dst";
            for (var i = 0; i < path.Count - 1; i++)
            {
                var seg = path[i];
                var segAccess = $"{writeChain}.{seg.Name}";
                sb.AppendLine($"{writeIndent}if ({segAccess} == null) {segAccess} = new {seg.Type.NonNullableFullName}();");
                writeChain = segAccess;
            }

            var writeLeafAccess = $"{writeChain}.{leaf.Name}";
            sb.AppendLine($"{writeIndent}{writeLeafAccess} = {valueExpr};");
            sb.AppendLine($"{indent}}}");

            // 清空分支：链存在（中间段全非 null）→ 清叶；链不存在 → no-op（不创建中间节点）。
            // 无 else 兜底——ReverseWritePath 三个产点（ReversePlanner
            // 写回快照构造）均位于 SourcePath.Count > 1 门内（ReversePlanner.cs "点路径/扁平化反向写回"
            // 分支），恒有中间段，chainExistsParts 恒非空；原防御 else 分支恒死已删。
            var chainExistsParts = new List<string>();
            var checkChain = "dst";
            for (var i = 0; i < path.Count - 1; i++)
            {
                checkChain = $"{checkChain}.{path[i].Name}";
                chainExistsParts.Add($"{checkChain} != null");
            }
            sb.AppendLine($"{indent}else if ({string.Join(" && ", chainExistsParts)})");
            sb.AppendLine($"{indent}{{");
            sb.AppendLine($"{writeIndent}{writeLeafAccess} = {clearValue};");
            sb.AppendLine($"{indent}}}");
            return;
        }

        // 中间节点 null 创建守卫（每段不含叶）：if (dst.A == null) dst.A = new A();
        // 非 null 中间节点复用（不覆盖既有导航对象）；段类型物化期已校验可实例化。
        // 原第二处 if (srcNullable) null 守卫恒死已删——上方首个
        // if (srcNullable) 块以无条件 return 收尾，此后仅 srcNullable == false 可达；
        // bodyIndent/guardWritten 随死分支一并重整（恒为 indent/false，等价论证见）。
        var chain = "dst";
        for (var i = 0; i < path.Count - 1; i++)
        {
            var seg = path[i];
            var segAccess = $"{chain}.{seg.Name}";
            sb.AppendLine($"{indent}if ({segAccess} == null) {segAccess} = new {seg.Type.NonNullableFullName}();");
            chain = segAccess;
        }

        // 叶赋值：链式目标 + 值表达式（类型转换路径内联）
        var leafAccess = $"{chain}.{leaf.Name}";
        sb.AppendLine($"{indent}{leafAccess} = {valueExpr};");
    }

    /// <summary>
    /// 构建反向写回叶值表达式— 源（DTO 属性）类型 → 叶类型转换
    /// <para>分支语义与 GenerateSinglePropertyAssignment 同源（同类型直赋 / 隐式转换 cast /
    /// Nullable 组合三元 / 兜底 TypeConvertHelper.ConvertValue），仅返回表达式不生成赋值语句。</para>
    /// </summary>
    private static string BuildLeafValueExpr(PropertyMappingSnapshot pm, string srcAccess)
    {
        var srcType = pm.Source!.Type;
        var tgtType = pm.Target.Type;
        var srcTypeName = srcType.FullName;
        var tgtTypeName = tgtType.FullName;

        if (TypeRefHelpers.IsSameType(srcType, tgtType))
            return srcAccess;
        if (TypeRefHelpers.IsImplicitConvertible(srcType, tgtType))
            return $"({tgtTypeName}){srcAccess}";
        if (TypeRefHelpers.IsNullableToNullable(srcType, tgtType))
        {
            var uSrc = TypeRefHelpers.GetUnderlyingType(srcType);
            var uTgt = TypeRefHelpers.GetUnderlyingType(tgtType);
            if (TypeRefHelpers.IsSameType(uSrc, uTgt))
                return srcAccess;
            if (TypeRefHelpers.IsImplicitConvertible(uSrc, uTgt))
                return $"{srcAccess}.HasValue ? ({tgtTypeName}){srcAccess}.Value : null";
        }
        else if (TypeRefHelpers.IsNullableToNonNullable(srcType, tgtType))
        {
            var uSrc = TypeRefHelpers.GetUnderlyingType(srcType);
            if (TypeRefHelpers.IsSameType(uSrc, tgtType))
                return $"{srcAccess}.HasValue ? {srcAccess}.Value : default";
            if (TypeRefHelpers.IsImplicitConvertible(uSrc, tgtType))
                return $"{srcAccess}.HasValue ? ({tgtTypeName}){srcAccess}.Value : default";
        }
        else if (TypeRefHelpers.IsNonNullableToNullable(srcType, tgtType))
        {
            var uTgt = TypeRefHelpers.GetUnderlyingType(tgtType)!;
            if (TypeRefHelpers.IsSameType(srcType, uTgt) || TypeRefHelpers.IsImplicitConvertible(srcType, uTgt))
                return $"new {tgtTypeName}(({uTgt.FullName}){srcAccess})";
        }
        return $"NCMapper.TypeConvertHelper.ConvertValue<{srcTypeName}, {tgtTypeName}>({srcAccess})!";
    }

    #endregion 映射方法生成（续）
}

/// <summary>
/// 嵌套互调环降级对缓存（A2；W3_1）
/// <para>环检测决策逻辑（依赖图构建 + DFS 检测长度 ≥2 互调环 + 降级标记，边=嵌套注册对
/// IsMapFromRegistered 口径与生成分发链 1:1——S9）已前移 GenerationPreparation.PlanCycleDetection
/// （发射前准备段， C3 完整面—— 补迁）；本类收敛为降级对缓存：
/// per-run per-thread 表（Reset 重建 + TryMarkDegraded 写 + IsDegraded 读）。</para>
/// <para>降级语义（决策侧承载，不变）：环上全部注册对降级（目标属性保持默认值 + NCMAP029 Info
/// 诊断）——确定性，同输入同输出；直接自引用（长度 1）由 IsSelfRecursiveMapping 深度保护
/// 维持（P0，不降级——B1）；集合元素边不纳入图（与 Q7 既有降级不叠加）。</para>
/// </summary>
internal static class NestedCycleDetector
{
    /// <summary>
    /// 降级注册对集合（源类型 → 目标类型）— per-run per-thread 缓存（Reset 重置；生成阶段只读）
    /// <para>[ThreadStatic] 线程隔离修复并发竞态——原静态字段在
    /// 并发编译（多目标并行/VBCSCompiler 共享进程）与并行测试（xUnit 线程池）下，另一 run 的
    /// Prepare 重置与本 run 的 IsDegraded 读写重叠（非并发字典损坏 → InvalidOperationException/
    /// 降级集意外丢失）。C3 前移拉长"Prepare → 发射期读"窗口后竞态显形；线程隔离后同线程内
    /// Prepare→读序不变（行为等价），跨线程各自独立表（语义不变——每 run 全量重建）。</para>
    /// </summary>
    [ThreadStatic]
    private static Dictionary<TypeRef, TypeRef>? _degradedPairs;

    /// <summary>
    /// 重置降级对表（每次生成 run 开头由准备段 PlanCycleDetection 调用）
    /// </summary>
    internal static void Reset() => _degradedPairs = new Dictionary<TypeRef, TypeRef>();

    /// <summary>
    /// 尝试标记降级对——不存在时写入并返回 true，已存在返回 false（幂等：已降级对不重复标记/诊断；
    /// 原 DegradeCycle ContainsKey 判断 + 写入合并为 TryAdd 语义，W3_1 决策前移重构）
    /// </summary>
    internal static bool TryMarkDegraded(TypeRef srcType, TypeRef tgtType)
    {
        if (_degradedPairs!.ContainsKey(srcType)) return false;
        _degradedPairs[srcType] = tgtType;
        return true;
    }

    /// <summary>
    /// 查询注册对是否被降级（互调环上，生成委托前调用）
    /// </summary>
    /// <param name="srcType">源类型</param>
    /// <param name="tgtType">目标类型</param>
    /// <returns>命中降级返回 true</returns>
    public static bool IsDegraded(TypeRef srcType, TypeRef tgtType)
    {
        return _degradedPairs != null
            && _degradedPairs.TryGetValue(srcType, out var tgt)
            && TypeRefHelpers.IsSameType(tgt, tgtType);
    }
}
