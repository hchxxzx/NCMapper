using System.Collections.Generic;

namespace NCMapper.SourceGen;

/// <summary>
/// per-run 诊断收集器 — 生成期追加诊断的临时载体
/// 缓存快照在 RegisterSourceOutput 阶段保持只读；追加诊断按 mapping 分组，
/// 由 EmitDiagnostics 与 transform 期初始诊断合并输出。
/// key 由 MappingInfo 改为 MappingSnapshot（管线缓存值值化）。
/// </summary>
internal sealed class DiagnosticCollector
{
    /// <summary>
    /// per-mapping 诊断载体（值类型重构）
    /// Items 保发射序，Seen 承担去重（DiagnosticSnapshot.GetHashCode 契约已核成立：
    /// 哈希 3 字段 ⊆ Equals 4 字段，Models.Snapshots.cs:1058-1068——IsExplicit 不入哈希为
    /// "子集哈希"合法形态，与 形态同族）。
    /// </summary>
    private sealed class MappingEntry
    {
        public readonly List<DiagnosticSnapshot> Items = new();
        public readonly HashSet<DiagnosticSnapshot> Seen = new();
    }

    /// <summary>
    /// 按映射快照分组的诊断列表（key 仅作标识，不写入）
    /// </summary>
    private readonly Dictionary<MappingSnapshot, MappingEntry> _byMapping = new();

    /// <summary>
    /// 反向键 → 正向键 转接表（REQ-20261207-12 统一转接的注册面，键 = 正向键）
    /// <para>反向快照是输出期独立构造的值对象，生成期以它为键追加的诊断不会命中
    /// <c>EmitDiagnostics</c> 的遍历面（该遍历只走 <c>mappings</c> 正向键）——历史发射面靠
    /// "反向腿不产生追加诊断"的构造巧合成立。本表登记「正向键 → 归属它的反向键集」，
    /// 消费端按正向键取反向键的追加诊断合并发射（单点消费，杜绝双重发射）。</para>
    /// <para>键值均为值语义对象（MappingSnapshot.Equals 深比较）：自映射已在上游跳过、
    /// 互指对不生成，故 forward 与 reverse 恒不同值。</para>
    /// </summary>
    private readonly Dictionary<MappingSnapshot, List<MappingSnapshot>> _relayByForward = new();

    /// <summary>
    /// 追加一条诊断
    /// </summary>
    /// <param name="mapping">映射快照</param>
    /// <param name="diag">诊断快照</param>
    public void Add(MappingSnapshot mapping, DiagnosticSnapshot diag)
    {
        if (!_byMapping.TryGetValue(mapping, out var entry))
            _byMapping[mapping] = entry = new MappingEntry();
        entry.Items.Add(diag);
    }

    /// <summary>
    /// 批量追加诊断
    /// </summary>
    /// <param name="mapping">映射快照</param>
    /// <param name="diags">诊断快照序列</param>
    public void AddRange(MappingSnapshot mapping, IEnumerable<DiagnosticSnapshot> diags)
    {
        foreach (var diag in diags)
            Add(mapping, diag);
    }

    /// <summary>
    /// 追加诊断（按 (mapping, 诊断值) 去重）：
    /// GeneratePropertyAssignments 被多路径复用（更新路径/构造器回退路径均 skipInitOnly: true），
    /// 同一 (mapping, 属性) 只发射一次；DiagnosticSnapshot.Equals 为值语义（描述符 + Args 序列 + 位置）。
    /// <para>原线性 existing.Equals(diag) 全列表扫描 O(n²)
    /// → HashSet.Add O(1) 均摊（Seen 按 mapping 分组承载，跨 mapping 不去重——与原 per-list
    /// 语义逐位一致）；Items 追加序 = 原发射序，GetAppended 消费序零变化。</para>
    /// </summary>
    /// <param name="mapping">映射快照</param>
    /// <param name="diag">诊断快照</param>
    public void AddDistinct(MappingSnapshot mapping, DiagnosticSnapshot diag)
    {
        if (!_byMapping.TryGetValue(mapping, out var entry))
            _byMapping[mapping] = entry = new MappingEntry();
        if (!entry.Seen.Add(diag)) return;
        entry.Items.Add(diag);
    }

    /// <summary>
    /// 登记「反向键 → 正向键」归属（REQ-20261207-12 统一转接，生成点登记）
    /// <para>由反向快照构造点（<c>ReversePlanner.BuildReverseSnapshotTable</c>）在反向快照
    /// 落表后调用一次；此后反向腿以反向键追加的任何诊断，经
    /// <see cref="GetAppended"/> 按正向键 flush 时一并取出。</para>
    /// <para>去重语义：同一 (forward, reverse) 对重复登记幂等（TryAdd 语义）；不复制、不搬移
    /// 已追加条目——转接发生在消费点，生成点零诊断搬运（故与既有"生成点重挂"形态天然互斥，
    /// 不会双重发射）。反向快照为 null（无可映射属性/构造异常降级）时无需登记。</para>
    /// </summary>
    /// <param name="forward">正向映射快照（EmitDiagnostics 遍历面的键）</param>
    /// <param name="reverse">该正向对的反向快照（生成期诊断键）</param>
    public void RegisterReverseKey(MappingSnapshot forward, MappingSnapshot reverse)
    {
        if (!_relayByForward.TryGetValue(forward, out var list))
            _relayByForward[forward] = list = new List<MappingSnapshot>(1);
        // 幂等（TryAdd 语义）：同一对重复登记不产生重复转接——防双重发射的第一道门
        foreach (var existing in list)
        {
            if (ReferenceEquals(existing, reverse) || Equals(existing, reverse)) return;
        }
        list.Add(reverse);
    }

    /// <summary>
    /// 供 EmitDiagnostics 消费：按 mapping 取出追加诊断（不存在返回空列表）
    /// <para>REQ-20261207-12：<paramref name="mapping"/> 若为正向键，返回「正向键自身追加诊断 +
    /// 归属于它的全部反向键追加诊断」（正向在前、反向按登记序在后——正向产物序不变）；
    /// 若传入的是反向键（未登记归属），按原语义只返回自身列表。</para>
    /// <para>单点消费保证：转接表只在生成点登记、只在本方法展开，无第二处搬运面
    /// （NCMAP048 旧单点重挂已由本机制替代，见 CodeGenerator.cs 反向腿段）。</para>
    /// </summary>
    /// <param name="mapping">映射快照（正向键或反向键）</param>
    /// <returns>该映射的追加诊断列表（不存在时为空列表）</returns>
    public IReadOnlyList<DiagnosticSnapshot> GetAppended(MappingSnapshot mapping)
    {
        var hasOwn = _byMapping.TryGetValue(mapping, out var entry);
        var relayed = CollectRelayed(mapping);
        if (relayed.Count == 0)
        {
            // 无转接：原语义逐位不变（含"不存在返回空列表"）
            return hasOwn ? entry!.Items : System.Array.Empty<DiagnosticSnapshot>();
        }
        // 有转接：正向自身追加（若有）在前 + 反向键追加按登记序在后
        var own = hasOwn ? entry!.Items.Count : 0;
        var merged = new List<DiagnosticSnapshot>(own + relayed.Count);
        if (hasOwn) merged.AddRange(entry!.Items);
        merged.AddRange(relayed);
        return merged;
    }

    /// <summary>
    /// 收集归属于 <paramref name="forward"/> 的反向键追加诊断（按登记序）。
    /// <para>正向键无自身追加诊断时也必须返回转接结果——「正向腿零追加 + 反向腿有追加」
    /// 正是 REQ-12 的漏发面，不得早退。</para>
    /// </summary>
    /// <param name="forward">正向映射快照</param>
    /// <returns>转接诊断列表（无归属反向键时为空列表）</returns>
    private List<DiagnosticSnapshot> CollectRelayed(MappingSnapshot forward)
    {
        if (_relayByForward.Count == 0) return s_empty;
        if (!_relayByForward.TryGetValue(forward, out var reverseKeys)) return s_empty;
        List<DiagnosticSnapshot>? relayed = null;
        foreach (var reverseKey in reverseKeys)
        {
            if (!_byMapping.TryGetValue(reverseKey, out var reverseEntry)) continue;
            if (reverseEntry.Items.Count == 0) continue;
            relayed ??= new List<DiagnosticSnapshot>();
            relayed.AddRange(reverseEntry.Items);
        }
        return relayed ?? s_empty;
    }

    /// <summary>空列表常量（避免无转接时反复分配）</summary>
    private static readonly List<DiagnosticSnapshot> s_empty = new();
}
