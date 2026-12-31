using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private readonly Dictionary<string, List<FunctionSymbol>> methodGroups = [];
    private readonly HashSet<string> restrictedMethodGroups = [];

    private List<FunctionSymbol>? MethodOverloads(FunctionSymbol symbol) =>
        methodGroups.GetValueOrDefault(Join(symbol.Container, symbol.SourceName)) is { Count: > 1 } group &&
        group.Any(candidate => ReferenceEquals(candidate, symbol)) ? group : null;

    private sealed partial class BodyBinder
    {
        private FunctionSymbol? SelectMethodGroupOverload(FunctionSymbol target, DelegateTypeSymbol type, ExpressionSyntax syntax)
        {
            if (frontend.MethodOverloads(target) is not { } group) return target;
            if (frontend.IsConcreteGenericFunction(function) && frontend.overloadBindings.TryGetValue(syntax, out var original))
                return group.Single(candidate => candidate.Name == original);
            var matches = group.Where(candidate => candidate.Receiver is null &&
                (candidate.IsAccessibleOutsideContainer || frontend.SameTypeDefinition(function.Container, candidate.Container)) &&
                candidate.Parameters.Select(p => (p.Type, p.Mode)).SequenceEqual(type.Invoke.Parameters.Select(p => (p.Type, p.Mode)))).ToArray();
            var best = matches.Where(candidate => matches.All(other => ReferenceEquals(candidate, other) || MoreSpecific(candidate, other))).ToArray();
            if (best.Length != 1)
            {
                diagnostics.Report(matches.Length == 0 ? "SHP3058" : "SHP3063", "方法组需要唯一且签名完全相同的可访问 static 重载。", syntax);
                return null;
            }
            if (frontend.IsOpenFunction(function)) frontend.overloadBindings.TryAdd(syntax, best[0].Name);
            return best[0];

            static bool MoreSpecific(FunctionSymbol left, FunctionSymbol right)
            {
                var directions = (left.GenericTemplate ?? left).Parameters.Zip((right.GenericTemplate ?? right).Parameters)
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
