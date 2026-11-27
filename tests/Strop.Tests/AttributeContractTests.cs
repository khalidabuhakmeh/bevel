using System.Reflection;
using Xunit;

namespace Strop.Tests;

/// <summary>
/// Guards the public attribute contracts. Code cleanup tools treat <c>Inherited = false</c> as removable noise,
/// but the default is <c>true</c>, so dropping it would change which members carry Strop metadata.
/// </summary>
public sealed class AttributeContractTests
{
    public static TheoryData<Type> NonInheritedAttributes =>
    [
        typeof(GroupByAttribute),
        typeof(GroupByAttribute<>),
        typeof(GroupByDateAttribute),
        typeof(GroupByFlagAttribute),
        typeof(StropReferenceAttribute),
    ];

    [Theory]
    [MemberData(nameof(NonInheritedAttributes))]
    public void GroupingAndReferenceAttributes_AreNotInherited_AndSingleUse(Type attribute)
    {
        var usage = attribute.GetCustomAttribute<AttributeUsageAttribute>(inherit: true)!;
        Assert.False(usage.Inherited, $"{attribute.Name} must declare Inherited = false.");
        Assert.False(usage.AllowMultiple, $"{attribute.Name} must not allow multiple uses.");
        Assert.Equal(AttributeTargets.Parameter | AttributeTargets.Property, usage.ValidOn);
    }
}
