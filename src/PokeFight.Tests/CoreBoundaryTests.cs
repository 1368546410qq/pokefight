using System.Reflection;
using System.Runtime.Versioning;
using Xunit;

namespace PokeFight.Tests;

public class CoreBoundaryTests
{
    private static readonly Assembly Core = Assembly.Load("PokeFight.Core");

    [Fact]
    public void CoreTargetsNet10()
    {
        var target = Core.GetCustomAttribute<TargetFrameworkAttribute>();
        Assert.Equal(".NETCoreApp,Version=v10.0", target?.FrameworkName);
    }

    [Fact]
    public void CoreDoesNotReferenceGodotOrHostAssemblies()
    {
        Assert.DoesNotContain(Core.GetReferencedAssemblies(), reference =>
            reference.Name is "PokeFight.Client" or "PokeFight.Server" ||
            reference.Name?.StartsWith("Godot", StringComparison.OrdinalIgnoreCase) == true);
    }
}
