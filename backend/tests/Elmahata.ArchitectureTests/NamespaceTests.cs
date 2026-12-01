using Elmahata.ArchitectureTests.Support;
using Shouldly;

namespace Elmahata.ArchitectureTests;

/// <summary>
/// A file placed in the wrong project can still compile, and keeps the namespace
/// of the project it was meant for.
/// </summary>
public class NamespaceTests
{
    [Fact]
    public void Types_are_named_after_the_project_that_holds_them()
    {
        var misplaced =
            from assembly in Layers.All
            let project = assembly.GetName().Name
            from type in assembly.GetTypes()
            where IsOurs(type.Namespace) && !IsInside(type.Namespace, project)
            select $"{type.FullName} is in {project}";

        misplaced.ToList().ShouldBeEmpty();
    }

    private static bool IsOurs(string? typeNamespace) =>
        typeNamespace?.StartsWith("Elmahata.", StringComparison.Ordinal) == true;

    private static bool IsInside(string? typeNamespace, string? project) =>
        typeNamespace == project
        || typeNamespace?.StartsWith($"{project}.", StringComparison.Ordinal) == true;
}
