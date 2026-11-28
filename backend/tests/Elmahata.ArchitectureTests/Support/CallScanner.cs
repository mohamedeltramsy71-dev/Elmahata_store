using System.Reflection;
using Mono.Cecil;

namespace Elmahata.ArchitectureTests.Support;

/// <summary>A call found in compiled code.</summary>
internal sealed record CallSite(string CallerType, string Method);

/// <summary>Finds calls to specific methods by reading the compiled instructions.</summary>
internal static class CallScanner
{
    public static IReadOnlyList<CallSite> Find(Assembly assembly, IReadOnlyCollection<string> methods)
    {
        using var module = ModuleDefinition.ReadModule(assembly.Location);

        var calls =
            from type in module.GetTypes()
            from method in type.Methods
            where method.HasBody
            from instruction in method.Body.Instructions
            let called = instruction.Operand as MethodReference
            where called is not null
            let name = $"{called.DeclaringType.FullName}.{called.Name}"
            where methods.Contains(name)
            select new CallSite(GetOutermostType(type).FullName, name);

        return calls.ToList();
    }

    // Lambdas and async methods compile into nested types, so the owner is the outermost type.
    private static TypeDefinition GetOutermostType(TypeDefinition type)
    {
        while (type.DeclaringType is not null)
        {
            type = type.DeclaringType;
        }

        return type;
    }
}
