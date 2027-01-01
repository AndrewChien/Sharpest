namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private readonly List<DelegateTypeSymbol> synthesizedDelegates = [];

    private DelegateTypeSymbol NaturalDelegate(IReadOnlyList<VariableSymbol> parameters, TypeSymbol result, SourceLocation location,
        HirExpression?[]? defaults = null)
    {
        defaults ??= new HirExpression?[parameters.Count];
        var arguments = parameters.Select(parameter => parameter.Type).ToArray();
        if (parameters.All(parameter => parameter.Mode == ParameterMode.Value && !parameter.IsParams && !parameter.IsScoped) && defaults.All(value => value is null))
            return BuiltinDelegate(result == TypeSymbol.Void, result == TypeSymbol.Void ? arguments : [..arguments, result], location);
        var existing = synthesizedDelegates.FirstOrDefault(type => type.Invoke.ReturnType == result &&
            type.Invoke.Parameters.Select(parameter => (parameter.Type, parameter.Mode, parameter.IsParams, parameter.IsScoped))
                .SequenceEqual(parameters.Select(parameter => (parameter.Type, parameter.Mode, parameter.IsParams, parameter.IsScoped))) &&
            SameNaturalDefaults(type.ParameterDefaults, defaults));
        if (existing is not null) return existing;
        var name = "<anonymous-delegate" + synthesizedDelegates.Count + ">";
        var type = new DelegateTypeSymbol(name, name)
        {
            IsSynthesized = true, ParameterDefaults = defaults,
            TypeArguments = result == TypeSymbol.Void ? arguments : [..arguments, result]
        };
        type.Invoke = new(functions.Count, "Invoke", name, result, parameters.Select((parameter, index) =>
            new VariableSymbol(nextVariable++, parameters.Count == 1 ? "arg" : "arg" + (index + 1), parameter.Type, location, parameter.Mode) { IsParams = parameter.IsParams, IsScoped = parameter.IsScoped }).ToArray(), location, true)
            { IsDelegateInvoke = true };
        functions.Add(type.Invoke.FullName + "#" + functions.Count, type.Invoke);
        methodDefaults.Add(type.Invoke, defaults);
        synthesizedDelegates.Add(type);
        return type;
    }

    private static bool SameNaturalDefaults(IReadOnlyList<HirExpression?> left, IReadOnlyList<HirExpression?> right) =>
        left.Count == right.Count && left.Zip(right).All(pair => SameNaturalDefault(pair.First, pair.Second));

    private static bool SameNaturalDefault(HirExpression? left, HirExpression? right) => (left, right) switch
    {
        (HirUnary { Operator: UnaryOperator.Identity or UnaryOperator.WidenByte or UnaryOperator.NarrowByte or UnaryOperator.WidenChar or UnaryOperator.NarrowChar or UnaryOperator.WidenSByte or UnaryOperator.NarrowSByte or UnaryOperator.WidenShort or UnaryOperator.NarrowShort or UnaryOperator.WidenUShort or UnaryOperator.NarrowUShort } unary, _) =>
            SameNaturalDefault(unary.Operand, right),
        (_, HirUnary { Operator: UnaryOperator.Identity or UnaryOperator.WidenByte or UnaryOperator.NarrowByte or UnaryOperator.WidenChar or UnaryOperator.NarrowChar or UnaryOperator.WidenSByte or UnaryOperator.NarrowSByte or UnaryOperator.WidenShort or UnaryOperator.NarrowShort or UnaryOperator.WidenUShort or UnaryOperator.NarrowUShort } unary) =>
            SameNaturalDefault(left, unary.Operand),
        (null, null) => true,
        (HirConstant first, HirConstant second) => first.Value == second.Value,
        (HirStringLiteral first, HirStringLiteral second) => first.Utf8.AsSpan().SequenceEqual(second.Utf8),
        (HirDefault, HirDefault) => true,
        (HirDefault, HirConstant { Value: 0 }) or (HirConstant { Value: 0 }, HirDefault) => true,
        (HirDefault, HirVariant { Tag: 0, Payload: null }) or (HirVariant { Tag: 0, Payload: null }, HirDefault) => true,
        (HirVariant first, HirVariant second) => first.Tag == second.Tag && SameNaturalDefault(first.Payload, second.Payload),
        _ => false
    };
}
