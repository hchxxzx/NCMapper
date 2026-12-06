// : ORM 投影内核统一 —— 投影策略（两库差异点收敛为显式声明）
using System;

namespace NCMapper.Internal
{
    /// <summary>
    /// 投影构建策略 —— 两库差异点收敛为显式声明（编译期防漏，避免统一内核中错配）
    /// <para>EFCore: MaxNestingDepth=8, WarningDepth=5, EnableCollectionProjection=true</para>
    /// <para>FreeSql: MaxNestingDepth=3, WarningDepth=2, EnableCollectionProjection=false</para>
    /// <para>作为 s_cache 缓存键的一部分，保证两库同 (Source,Target) 互不串用</para>
    /// </summary>
    /// <param name="MaxNestingDepth">嵌套投影深度上限（超过即放弃嵌套绑定，防自引用类型栈溢出）</param>
    /// <param name="WarningDepth">嵌套深度建议值（超过仅告警，不影响绑定结果）</param>
    /// <param name="EnableCollectionProjection">是否启用集合投影（FreeSql 不启用——集合子查询不可翻译）</param>
    /// <param name="TracePrefix">Trace 输出前缀（区分两库日志来源）</param>
    /// <param name="BindIgnoredAsDefaultConstant">
    /// 被忽略属性是否显式绑定类型默认常量，而不是直接跳过不绑定。
    /// <para><b>为什么需要这个开关</b>：FreeSql 的 <c>ToList(Expression)</c> 在根层 MemberInit 上有一条
    /// 隐式补列规则——「目标 DTO 有该属性」∧「属性名与源实体某列同名」∧「表达式没给该属性赋值」时，
    /// 它会把该列自动加进 SELECT。于是「跳过不绑定」这个原本用于排除列的做法，反而让被忽略的列
    /// 被查出来并回填，敏感字段照常进内存。显式绑一个默认常量后，该属性在表达式里已有赋值，
    /// 补列规则不再触发，SQL 里彻底没有该列。</para>
    /// <para><b>为什么默认 true</b>：FreeSql 需要它才能裁掉列，且不必改动 FreeSql 扩展包。
    /// EF Core 按表达式严格裁剪、本就没有补列规则，多绑常量只会让 SQL 平白多出 NULL 占位列，
    /// 故 EF Core 侧显式设 false 保持 SQL 形态不变。</para>
    /// <para><b>只作用于根层</b>：嵌套层的 ORM 翻译严格按表达式取值，不存在补列规则，
    /// 故该开关不参与嵌套绑定（避免无谓改变嵌套投影形态）。</para>
    /// </param>
    internal sealed record ProjectionStrategy(
        int MaxNestingDepth,
        int WarningDepth,
        bool EnableCollectionProjection,
        string TracePrefix,
        bool BindIgnoredAsDefaultConstant = true);
}
