namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private readonly List<DelegateTypeSymbol> synthesizedDelegates = [];

    private DelegateTypeSymbol NaturalDelegate(IReadOnlyList<VariableSymbol> parameters, TypeSymbol result, SourceLocation location)
    {
        var arguments = parameters.Select(parameter => parameter.Type).ToArray();
        if (parameters.All(parameter => parameter.Mode == ParameterMode.Value))
            return BuiltinDelegate(result == TypeSymbol.Void, result == TypeSymbol.Void ? arguments : [..arguments, result], location);
        var existing = synthesizedDelegates.FirstOrDefault(type => type.Invoke.ReturnType == result &&
            type.Invoke.Parameters.Select(parameter => (parameter.Type, parameter.Mode))
                .SequenceEqual(parameters.Select(parameter => (parameter.Type, parameter.Mode))));
        if (existing is not null) return existing;
        var name = "<anonymous-delegate" + synthesizedDelegates.Count + ">";
        var type = new DelegateTypeSymbol(name, name)
        {
            IsSynthesized = true,
            TypeArguments = result == TypeSymbol.Void ? arguments : [..arguments, result]
        };
        type.Invoke = new(functions.Count, "Invoke", name, result, parameters.Select((parameter, index) =>
            new VariableSymbol(nextVariable++, parameters.Count == 1 ? "arg" : "arg" + (index + 1), parameter.Type, location, parameter.Mode)).ToArray(), location, true)
            { IsDelegateInvoke = true };
        functions.Add(type.Invoke.FullName + "#" + functions.Count, type.Invoke);
        synthesizedDelegates.Add(type);
        return type;
    }
}
