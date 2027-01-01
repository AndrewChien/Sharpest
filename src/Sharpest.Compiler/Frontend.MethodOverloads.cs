using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private readonly Dictionary<string, List<FunctionSymbol>> methodGroups = [];

    private List<FunctionSymbol>? MethodOverloads(FunctionSymbol symbol) =>
        constraintOverloads.TryGetValue(symbol, out var constrained) ? constrained :
        methodGroups.GetValueOrDefault(Join(symbol.Container, symbol.SourceName)) is { Count: > 1 } group &&
        group.Any(candidate => ReferenceEquals(candidate, symbol)) ? group : null;

    private sealed partial class BodyBinder
    {
        private static bool SameMethodGroupSignature(FunctionSymbol method, DelegateTypeSymbol type) =>
            method.Receiver is null && method.ReturnType == type.Invoke.ReturnType && method.ReturnMode == type.Invoke.ReturnMode &&
            method.Parameters.Select(p => (p.Type, p.Mode)).SequenceEqual(type.Invoke.Parameters.Select(p => (p.Type, p.Mode)));

        private bool? HasMethodGroupArgumentConversion(ExpressionSyntax syntax, TypeSymbol target)
        {
            if (GetMethodGroupInput(syntax) is not { } input) return null;
            if (input.Value is { } value) return HasConstructorArgumentConversion(value.Type, target, syntax);
            if (input.Target is not { } method) return null;
            var type = target as DelegateTypeSymbol ?? (target as VariantTypeSymbol)?.ValueType as DelegateTypeSymbol;
            if (type is null) return false;
            return input.Rebound ? SameMethodGroupSignature(method, type)
                : SelectMethodGroupCandidate(method, type, syntax, input.Arguments, reportErrors: false) is not null;
        }

        private FunctionSymbol? SelectMethodGroupOverload(FunctionSymbol target, DelegateTypeSymbol type, ExpressionSyntax syntax,
            GenericNameSyntax? explicitName)
        {
            var candidate = SelectMethodGroupCandidate(target, type, syntax, explicitName, reportErrors: true);
            return candidate is null ? null : FinishMethodOverload(candidate, syntax);
        }

        private MethodCandidate? SelectMethodGroupCandidate(FunctionSymbol target, DelegateTypeSymbol type, ExpressionSyntax syntax,
            GenericNameSyntax? explicitName, bool reportErrors)
        {
            var group = frontend.MethodOverloads(target) ?? [target];
            var explicitTypes = explicitName?.TypeArgumentList.Arguments.Select(t => frontend.BindType(t, false, function.Container)).ToArray();
            var frozen = frontend.IsConcreteGenericFunction(function) && frontend.overloadBindings.TryGetValue(syntax, out var original)
                ? original : null;
            var matches = new List<MethodCandidate>();
            foreach (var method in group.Where(candidate => candidate.Receiver is null &&
                (frozen is null || candidate.Name == frozen) &&
                (candidate.IsAccessibleOutsideContainer || frontend.SameTypeDefinition(function.Container, candidate.Container)) &&
                candidate.Parameters.Count == type.Invoke.Parameters.Count))
            {
                var arguments = explicitTypes;
                if (frontend.genericMethods.TryGetValue(method, out var definition))
                {
                    if (arguments is null)
                    {
                        var inferred = new Dictionary<TypeParameterSymbol, TypeSymbol>();
                        if (!method.Parameters.Zip(type.Invoke.Parameters).All(pair =>
                            InferTypeArguments(pair.First.Type, pair.Second.Type, definition.Parameters, inferred)) ||
                            definition.Parameters.Any(p => !inferred.ContainsKey(p))) continue;
                        arguments = definition.Parameters.Select(p => inferred[p]).ToArray();
                    }
                    if (arguments.Length != definition.Parameters.Count) continue;
                }
                else if (arguments is not null) continue;
                if (ProjectMethodCandidate(method, arguments ?? [], syntax) is { } candidate &&
                    SameMethodGroupSignature(candidate.Signature, type))
                    matches.Add(candidate);
            }
            var best = matches.Where(candidate => matches.All(other => ReferenceEquals(candidate, other) || MoreSpecific(candidate, other))).ToArray();
            if (best.Length != 1)
            {
                if (reportErrors)
                    diagnostics.Report(matches.Count == 0 ? "SHP3058" : "SHP3063", "方法组需要唯一且签名完全相同的可访问 static 重载。", syntax);
                return null;
            }
            return best[0];

            static bool MoreSpecific(MethodCandidate left, MethodCandidate right)
            {
                if ((left.Types.Count == 0) != (right.Types.Count == 0)) return left.Types.Count == 0;
                var directions = (left.Definition.GenericTemplate ?? left.Definition).Parameters.Zip((right.Definition.GenericTemplate ?? right.Definition).Parameters)
                    .Select(pair => ConstructorTypeSpecificity(pair.First.Type, pair.Second.Type)).ToArray();
                return directions.Contains(1) && directions.All(direction => direction is 0 or 1);
            }
        }
    }
}
