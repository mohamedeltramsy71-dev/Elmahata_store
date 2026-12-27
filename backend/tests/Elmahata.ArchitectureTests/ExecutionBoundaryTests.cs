using Elmahata.ArchitectureTests.Support;
using Mono.Cecil;
using Shouldly;

namespace Elmahata.ArchitectureTests;

public sealed class ExecutionBoundaryTests
{
    [Fact]
    public void Executable_code_boundaries_are_limited_to_reviewed_call_sites()
    {
        var actual = new List<string>();
        foreach (var assembly in Layers.All)
        {
            using var module = ModuleDefinition.ReadModule(assembly.Location);
            foreach (var type in module.GetTypes())
            foreach (var method in type.Methods.Where(method => method.HasBody))
            foreach (var instruction in method.Body.Instructions)
            {
                if (instruction.Operand is not MethodReference call || !IsExecutionBoundary(call))
                    continue;

                var owner = type;
                while (owner.DeclaringType is not null)
                    owner = owner.DeclaringType;
                actual.Add($"{owner.FullName}|{call.DeclaringType.GetElementType().FullName}.{call.Name}");
            }
        }

        actual.OrderBy(value => value, StringComparer.Ordinal).ToArray().ShouldBe(new[]
        {
            "Elmahata.Application.Printing.PrintProfileMapping|System.Linq.Expressions.Expression`1.Compile"
        });
    }

    private static bool IsExecutionBoundary(MethodReference call)
    {
        var type = call.DeclaringType.GetElementType().FullName;
        var name = call.Name;
        return (type == "System.Diagnostics.Process" && name == "Start")
            || type == "System.Diagnostics.ProcessStartInfo"
            || (type == "System.Reflection.Assembly" && name.StartsWith("Load", StringComparison.Ordinal))
            || (type == "System.Runtime.Loader.AssemblyLoadContext" && name.StartsWith("Load", StringComparison.Ordinal))
            || (type.StartsWith("System.Reflection.", StringComparison.Ordinal) && name == "Invoke")
            || type.StartsWith("System.Reflection.Emit.", StringComparison.Ordinal)
            || type.StartsWith("System.CodeDom.Compiler.", StringComparison.Ordinal)
            || type.StartsWith("Microsoft.CodeAnalysis.", StringComparison.Ordinal)
            || type.StartsWith("System.Management.Automation.", StringComparison.Ordinal)
            || ((type == "System.Linq.Expressions.LambdaExpression" || type == "System.Linq.Expressions.Expression`1")
                && name.StartsWith("Compile", StringComparison.Ordinal))
            || (type == "System.Data.DataTable" && name == "Compute");
    }
}
