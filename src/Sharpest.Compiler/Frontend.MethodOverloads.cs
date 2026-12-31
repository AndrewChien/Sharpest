using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private readonly Dictionary<string, List<FunctionSymbol>> methodGroups = [];
    private readonly HashSet<string> restrictedMethodGroups = [];

    private List<FunctionSymbol>? MethodOverloads(FunctionSymbol symbol) =>
        constraintOverloads.TryGetValue(symbol, out var constrained) ? constrained :
        methodGroups.GetValueOrDefault(Join(symbol.Container, symbol.SourceName)) is { Count: > 1 } group &&
        group.Any(candidate => ReferenceEquals(candidate, symbol)) ? group : null;

    private sealed partial class BodyBinder
    {
        private FunctionSymbol? SelectMethodGroupOverload(FunctionSymbol target, DelegateTypeSymbol type, ExpressionSyntax syntax,
            GenericNameSyntax? explicitName)
        {
            if (frontend.MethodOverloads(target) is not { } group) return target;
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
                    candidate.Signature.Parameters.Select(p => (p.Type, p.Mode)).SequenceEqual(type.Invoke.Parameters.Select(p => (p.Type, p.Mode))))
                    matches.Add(candidate);
            }
            var best = matches.Where(candidate => matches.All(other => ReferenceEquals(candidate, other) || MoreSpecific(candidate, other))).ToArray();
            if (best.Length != 1)
            {
                diagnostics.Report(matches.Count == 0 ? "SHP3058" : "SHP3063", "方法组需要唯一且签名完全相同的可访问 static 重载。", syntax);
                return null;
            }
            return FinishMethodOverload(best[0], syntax);

            static bool MoreSpecific(MethodCandidate left, MethodCandidate right)
            {
                if ((left.Types.Count == 0) != (right.Types.Count == 0)) return left.Types.Count == 0;
                var directions = (left.Definition.GenericTemplate ?? left.Definition).Parameters.Zip((right.Definition.GenericTemplate ?? right.Definition).Parameters)
                    .Select(pair => ConstructorTypeSpecificity(pair.First.Type, pair.Second.Type)).ToArray();
                return directions.Contains(1) && directions.All(direction => direction is 0 or 1);
            }
        }

        private bool RejectImplicitMethodOverloads(FunctionSymbol? target, SyntaxNode site)
        {
            if (target is null || frontend.MethodOverloads(target) is null) return false;
            diagnostics.Report("SHP3062", "隐式模式调用的重载选择尚未开放；请显式调用所需方法。", site);
            return true;
        }
    }
}
