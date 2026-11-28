using Elmahata.ArchitectureTests.Support;
using NetArchTest.Rules;
using Shouldly;

namespace Elmahata.ArchitectureTests;

public class LayerDependencyTests
{
    private const string PersistenceNamespace = "Elmahata.Infrastructure.Persistence";

    private static readonly string[] ForbiddenInApplication =
    [
        Layers.InfrastructureName,
        Layers.ApiName,
        "Microsoft.AspNetCore",
        "Microsoft.Data.SqlClient",
        "Microsoft.EntityFrameworkCore.SqlServer",
        "Microsoft.IdentityModel",
        "System.IdentityModel",
        "System.Security.Cryptography",
    ];

    [Fact]
    public void Domain_references_only_the_base_framework()
    {
        var external = Layers.Domain
            .GetReferencedAssemblies()
            .Select(reference => reference.Name!)
            .Where(name => !name.StartsWith("System", StringComparison.Ordinal) && name != "netstandard")
            .ToList();

        external.ShouldBeEmpty();
    }

    [Fact]
    public void Application_does_not_use_outer_layers_or_infrastructure_concerns()
    {
        var result = Types.InAssembly(Layers.Application)
            .ShouldNot()
            .HaveDependencyOnAny(ForbiddenInApplication)
            .GetResult();

        ShouldPass(result);
    }

    [Fact]
    public void Application_does_not_reference_forbidden_assemblies()
    {
        var forbidden = Layers.Application
            .GetReferencedAssemblies()
            .Select(reference => reference.Name!)
            .Where(name => ForbiddenInApplication.Any(
                prefix => name.StartsWith(prefix, StringComparison.Ordinal)))
            .ToList();

        forbidden.ShouldBeEmpty();
    }

    [Fact]
    public void Infrastructure_does_not_depend_on_the_api()
    {
        var result = Types.InAssembly(Layers.Infrastructure)
            .ShouldNot()
            .HaveDependencyOnAny(Layers.ApiName)
            .GetResult();

        ShouldPass(result);
    }

    [Fact]
    public void Api_does_not_use_the_persistence_types()
    {
        var result = Types.InAssembly(Layers.Api)
            .ShouldNot()
            .HaveDependencyOnAny(PersistenceNamespace)
            .GetResult();

        ShouldPass(result);
    }

    [Fact]
    public void Controllers_do_not_access_data_directly()
    {
        var result = Types.InAssembly(Layers.Api)
            .That()
            .ResideInNamespace($"{Layers.ApiName}.Controllers")
            .ShouldNot()
            .HaveDependencyOnAny(
                Layers.InfrastructureName,
                "Microsoft.EntityFrameworkCore",
                $"{Layers.ApplicationName}.Abstractions.IAppDbContext")
            .GetResult();

        ShouldPass(result);
    }

    private static void ShouldPass(NetArchTest.Rules.TestResult result)
    {
        result.IsSuccessful.ShouldBeTrue(
            $"Types breaking the rule: {string.Join(", ", result.FailingTypeNames ?? [])}");
    }
}
