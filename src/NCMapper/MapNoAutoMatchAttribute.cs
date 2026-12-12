using System;

namespace NCMapper.Attributes;

/// <summary>
/// 对级白名单开关 — 该 (S,T) 对禁用自动匹配（含自动扁平化），仅映射显式声明的属性。
/// <para>标注在映射目标侧（DTO）类上，与 [MapFrom] 同位；语义镜像 Fluent
/// <c>For&lt;S,T&gt;().NoAutoMatch()</c>（对级）。映射本身照常（方法生成/注册/调用不变），
/// 关闭的是"自动"三样：①未声明同名自动配对 ②配置感知补匹配 ③自动扁平化。</para>
/// <para><b>显式声明边界</b>：同属性标注 [MapProperty]（特性通道 ctor 为 (Type fromSource, string fromField)，
/// FromField 须显式给出；Fluent 通道 .Member(d =&gt; d.X) 点名即声明、缺省同名默认——两形态都算声明）。</para>
/// <para><b>与 [MapNoAutoInclude]（属性级）辨析</b>：对级 = 该对禁用自动匹配（整对白名单）；
/// 属性级 = 仅该字段跳过导航收集——粒度不同，双承载并行而非等价，两形态叠加取并集。</para>
/// <para><b>反向派生</b>：反向映射仅翻转正向显式声明（与 Fluent 侧 S-3a 一致）。</para>
/// <para><b>投影路径（全 B）</b>：白名单语义由投影兜底腿门承载
/// （<c>RuntimeSnapshotStore.IsNoAutoMatch</c> → 兜底腿未声明属性不进 SELECT，占位绑定）
/// ＋提取期收窄（快照注册对）；反射形态白名单对走投影不再强制降级。
/// 协议位 <see cref="IProjectionPolicy.RequiresDowngrade"/> 保留（公共 API 面不变），
/// 降级扫描臂不再消费（原协议位腿强制降级已随全 B 移除——兜底腿门与移除同批）。</para>
/// </summary>
[AttributeUsage(AttributeTargets.Class, Inherited = true)]
public class MapNoAutoMatchAttribute : Attribute, IProjectionPolicy
{
    /// <inheritdoc/>
    /// <remarks>保留 true（公共 API 面）；全 B 后降级扫描臂不再消费本特性——白名单语义由投影兜底腿门承载。</remarks>
    public bool RequiresDowngrade => true;
}
