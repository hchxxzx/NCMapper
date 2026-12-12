// C1 Default 终端——AssignmentKind 枚举顺序锁定（TB-20261212-01 §3 C1 硬性要求）。
//
// **为什么要这条**：策略分发器按 `(int)Kind` 数组下标查表，而槽位是**按名**注册的
// （`arr[(int)AssignmentKind.Default] = new DefaultStrategy()`）。这两件事组合起来有个危险性质：
// 若有人把新枚举项插在中间，**所有**槽位仍按新下标重新填好，程序照常工作——
// 但任何把 Kind 的整数值持久化/跨程序集传递的路径（旧 DLL 的生成代码、缓存文件）都会**静默错配**，
// 且不抛异常、不报警。
//
// 本文件把「枚举项 → 整数值」映射钉成显式快照：**任何人改顺序或插中间，这条立刻红**。
// 新增枚举项时同步改本快照表——那一步骤本身就是「确认这是追加、不是插中间」的人工确认点。
using System;
using System.Linq;
using NCMapper.Shared;
using Xunit;

namespace NCMapper.Tests.Tests;

/// <summary>
/// <see cref="AssignmentKind"/> 整数值顺序锁定——追加-only 契约的机器守卫。
/// </summary>
public class AssignmentKindOrderContractTests
{
    /// <summary>
    /// 枚举项 → 整数值的**显式快照**（顺序即契约）。
    /// <para>新增枚举项只能追加到末尾：把新项加在本表末尾，绝不插到中间或改既有项的值。</para>
    /// </summary>
    private static readonly (string Name, int Value)[] ExpectedOrder =
    {
        ("Direct", 0),
        ("Convert", 1),
        ("Collection", 2),
        ("Nested", 3),
        ("Ignore", 4),
        ("Skip", 5),
        ("Json", 6),
        ("CrossTable", 7),
        ("ConvertUsing", 8),
        ("Mask", 9),
        ("ConvertUsingThenMask", 10),
        ("ConvertBackUsing", 11),
        ("Format", 12),
        ("FormatThenMask", 13),
        ("Default", 14),
    };

    /// <summary>
    /// 枚举整数值与快照逐项一致——防「中途插入 / 改顺序 / 改显式赋值」。
    /// <para>失败时先看是否把新项插到了中间：正确做法是追加到末尾并同步本快照表的末行。</para>
    /// </summary>
    [Fact]
    public void AssignmentKind_IntegerValues_MatchAppendOnlySnapshot()
    {
        var actual = Enum.GetValues<AssignmentKind>()
            .Select(k => (Name: k.ToString(), Value: (int)k))
            .ToArray();

        Assert.Equal(ExpectedOrder.Length, actual.Length);

        for (var i = 0; i < ExpectedOrder.Length; i++)
        {
            Assert.True(ExpectedOrder[i].Name == actual[i].Name,
                $"AssignmentKind 顺序漂移：槽位 {i} 期望 '{ExpectedOrder[i].Name}'，实际 '{actual[i].Name}'。"
                + "枚举项只能追加到末尾（策略数组按 (int)Kind 下标查表——插中间会让持久化/跨程序集的整数值静默错配）。");
            Assert.True(ExpectedOrder[i].Value == actual[i].Value,
                $"AssignmentKind 整数值漂移：'{actual[i].Name}' 期望 {ExpectedOrder[i].Value}，实际 {actual[i].Value}。");
        }
    }

    /// <summary>
    /// <c>Default</c> 恒为最后一个枚举项——策略数组末槽的追加契约。
    /// </summary>
    [Fact]
    public void Default_IsLastEnumMember()
    {
        var all = Enum.GetValues<AssignmentKind>();
        Assert.Equal(nameof(AssignmentKind.Default), all[^1].ToString());
    }
}
