namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private static bool InterfaceMethodSignatureMatches(FunctionSymbol actual, FunctionSymbol required)
    {
        if ((actual.Receiver is null) != (required.Receiver is null) ||
            actual.TypeArguments.Count != required.TypeArguments.Count || actual.ReturnMode != required.ReturnMode ||
            actual.Parameters.Count != required.Parameters.Count) return false;
        var renaming = actual.TypeArguments.Cast<TypeParameterSymbol>().Zip(required.TypeArguments)
            .ToDictionary(pair => pair.First, pair => pair.Second);
        var offset = actual.Receiver is null ? 0 : 1;
        if (!SameConstructorParameterType(actual.ReturnType, required.ReturnType, renaming) ||
            !actual.Parameters.Skip(offset).Zip(required.Parameters.Skip(offset)).All(pair => pair.First.Mode == pair.Second.Mode &&
                SameConstructorParameterType(pair.First.Type, pair.Second.Type, renaming))) return false;
        return actual.TypeArguments.Cast<TypeParameterSymbol>().Zip(required.TypeArguments.Cast<TypeParameterSymbol>()).All(pair =>
            pair.First.Constraint == pair.Second.Constraint && pair.First.HasConstructorConstraint == pair.Second.HasConstructorConstraint &&
            SameInterfaces(pair.First.Interfaces, pair.Second.Interfaces));

        bool SameInterfaces(IReadOnlyList<NamedTypeSymbol> left, IReadOnlyList<NamedTypeSymbol> right)
        {
            var first = InterfaceClosure(left); var second = InterfaceClosure(right);
            return first.Count == second.Count && first.All(contract =>
                second.Any(other => SameConstructorParameterType(contract, other, renaming)));
        }
    }
}
