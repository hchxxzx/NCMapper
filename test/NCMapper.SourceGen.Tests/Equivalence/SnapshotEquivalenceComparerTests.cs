using System;
using System.Linq;
using NCMapper.SourceGen;
using Xunit;

namespace NCMapper.SourceGen.Tests.Equivalence;

/// <summary>
/// acceptance tests: denylist registration validation (#2) + coverage self-check (#3).
/// </summary>
public class SnapshotEquivalenceComparerTests
{
    // ----------------------------------------------------------------
    // Acceptance #2: denylist registration validation — typo => Assert.Fail
    // Proof that registration validation is not a no-op
    // ----------------------------------------------------------------

    [Fact]
    public void DenyList_AllFieldsExistInReflectionPropertySet()
    {
        // The comparer's ValidateRegistration runs on first Compare call.
        // If any denylist field name doesn't exist in MappingSnapshot's reflection
        // property set, it throws Assert.Fail — this test proves all entries are valid.
        // (TopLevelDenyList 现 4 项——符号内部改读注册表自动适配)
        var nullResult = SnapshotEquivalenceComparer.Compare(null, null);
        Assert.True(nullResult.AreEquivalent);

        // Also verify denylist entries match expected field names (typo detection)
        var propNames = typeof(MappingSnapshot)
            .GetProperties(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance)
            .Select(p => p.Name)
            .ToHashSet();

        foreach (var denied in SnapshotEquivalenceComparer.TopLevelDenyList)
        {
            Assert.Contains(denied, propNames);
        }
    }

    // ----------------------------------------------------------------
    // Acceptance #3: coverage self-check — projection-cover ∪ stripped = full-set
    // Prep for second-phase frozen assertion
    // ----------------------------------------------------------------

    [Fact]
    public void PropertyMappingSnapshot_CoverageProjectionUnionStripped_EqualsFullSet()
    {
        // 迁移改读 SnapshotFieldRegistry（注册表为唯一数据源，无双源——评审 001 P1-1）
        var regFields = SnapshotFieldRegistry.PropertyMappingSnapshot;
        var covered = regFields.Where(r => r.Role == FieldRole.Compared).Select(r => r.Field).ToList();
        var stripped = regFields.Where(r => r.Role == FieldRole.Stripped).Select(r => r.Field).ToList();

        var allProps = typeof(PropertyMappingSnapshot)
            .GetProperties(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance)
            .Select(p => p.Name)
            .OrderBy(n => n, StringComparer.Ordinal)
            .ToList();
        // PropertyMappingSnapshot: 23 init storage props + 2 expression-bodied derived (stripped)
        // (ConditionMethodRef/ConditionMethodBody/ConditionMethodParamName/ConditionShape 4 守卫字段)
        // (HasDefault/DefaultValue/EmptyAsNull 3 Default 三字段承载——A-27 双通道同值锚)
        // (FormatString 格式化串承载)
        Assert.Equal(23, covered.Count);
        Assert.Equal(2, stripped.Count);  // HasIndex + IsReverseWriteBack (expression-bodied derived)

        var coverUnionStripped = covered.ToList();
        coverUnionStripped.AddRange(stripped);
        coverUnionStripped.Sort(StringComparer.Ordinal);

        Assert.Equal(allProps, coverUnionStripped);
    }

    [Fact]
    public void PropertyRef_CoverageProjectionUnionStripped_EqualsFullSet()
    {
        // 迁移改读 SnapshotFieldRegistry（注册表为唯一数据源，无双源）
        var regFields = SnapshotFieldRegistry.PropertyRef;
        var covered = regFields.Where(r => r.Role == FieldRole.Compared).Select(r => r.Field).ToList();
        var stripped = regFields.Where(r => r.Role == FieldRole.Stripped).Select(r => r.Field).ToList();

        var allProps = typeof(PropertyRef)
            .GetProperties(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance)
            .Select(p => p.Name)
            .OrderBy(n => n, StringComparer.Ordinal)
            .ToList();

        // PropertyRef: 11 symbol structure + 24 attr-snapshot stripped + 1 Location stripped = 36
        // (HasFluentExplicit 通道输入镜像)
        // (ConverterBackMethodBody/ParamTypes/ParamNames 3 B 形态反向转换器镜像)
        // (HasMapFormat 通道输入镜像)
        // (HasMapWhen 通道输入镜像——NCMAP057 死声明判定载体)
        // (IsRequired 符号结构位——required 成员 CS9035 修复新增)
        Assert.Equal(11, covered.Count);
        Assert.Equal(25, stripped.Count);  // 24 attr + 1 Location

        var coverUnionStripped = covered.ToList();
        coverUnionStripped.AddRange(stripped);
        coverUnionStripped.Sort(StringComparer.Ordinal);

        Assert.Equal(allProps, coverUnionStripped);
    }

    [Fact]
    public void PropertyRef_StrippedFieldsMatchTable4AttrSnapshotGroup()
    {
        // 迁移改读 SnapshotFieldRegistry Stripped 项（注册表为唯一数据源）
        var stripped = SnapshotFieldRegistry.PropertyRef
            .Where(r => r.Role == FieldRole.Stripped)
            .Select(r => r.Field)
            .ToList();

        var expectedStripped = new[]
        {
            // Attribute snapshot group (18 + 3 B 形态反向转换器镜像
            //  + 2 通道输入镜像 HasMapFormat/HasMapWhen)
            "HasMapIgnore", "MapIgnoreDirection", "HasMapProperty", "IsFromJson", "HasOverrideIgnore",
            "HasConvertUsing", "ConverterDeclaringType", "ConverterMethodName", "ConverterShape",
            "HasConvertBackUsing", "ConverterBackDeclaringType", "ConverterBackMethodName", "ConverterBackShape",
                  "HasMask", "HasMapFormat", "HasMapWhen", "MaskType", "MapPropertyFromField", "MapPropertyFromSource", "HasMapNoAutoInclude", "HasFluentExplicit",
            "ConverterBackMethodBody", "ConverterBackMethodParamTypes", "ConverterBackMethodParamNames",
            // Location group (1)
            "Location"
        };

        Assert.Equal(expectedStripped.Length, stripped.Count);
        foreach (var field in expectedStripped)
        {
            Assert.Contains(field, stripped);
        }
    }
}
