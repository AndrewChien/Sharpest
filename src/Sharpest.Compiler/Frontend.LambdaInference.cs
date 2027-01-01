using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private sealed partial class BodyBinder
    {
        private sealed record MethodInference(OverloadCandidate Shape, GenericMethod? Definition,
            Dictionary<TypeParameterSymbol, TypeSymbol> Types);

        private static IEnumerable<(LambdaExpressionSyntax Lambda, DelegateTypeSymbol Type)> LambdaPatterns(ExpressionSyntax expression, TypeSymbol pattern)
        {
            if (WithoutParentheses(expression) is LambdaExpressionSyntax lambda && LambdaTarget(pattern) is { } type)
                yield return (lambda, type);
            else if (WithoutParentheses(expression) is TupleExpressionSyntax tuple && ConstructorTupleTarget(pattern) is { } target &&
                tuple.Arguments.Count == target.Fields.Count)
                foreach (var (argument, field) in tuple.Arguments.Zip(target.Fields))
                    foreach (var input in LambdaPatterns(argument.Expression, field.Type)) yield return input;
        }

        private bool InferLambdaSignatures(ExpressionSyntax expression, TypeSymbol pattern,
            IReadOnlyList<TypeParameterSymbol> parameters, Dictionary<TypeParameterSymbol, TypeSymbol> inferred)
        {
            foreach (var (lambda, type) in LambdaPatterns(expression, pattern))
            {
                var supplied = lambda is SimpleLambdaExpressionSyntax simple ? [simple.Parameter]
                    : ((ParenthesizedLambdaExpressionSyntax)lambda).ParameterList.Parameters.ToArray();
                if (supplied.Length != type.Invoke.Parameters.Count) return false;
                for (int i = 0; i < supplied.Length; i++)
                    if (DelegateParameterMode(supplied[i]) != type.Invoke.Parameters[i].Mode || supplied[i].Type is { } syntax &&
                        !InferTypeArguments(type.Invoke.Parameters[i].Type, frontend.BindType(syntax, false, function.Container), parameters, inferred)) return false;
                if (lambda is not ParenthesizedLambdaExpressionSyntax { ReturnType: { } result }) continue;
                var reference = result as RefTypeSyntax;
                var mode = reference is null ? ParameterMode.Value : reference.ReadOnlyKeyword.IsKind(SyntaxKind.ReadOnlyKeyword) ? ParameterMode.In : ParameterMode.Ref;
                if (mode != type.Invoke.ReturnMode || !InferTypeArguments(type.Invoke.ReturnType,
                    frontend.BindType(reference?.Type ?? result, reference is null, function.Container), parameters, inferred)) return false;
            }
            return true;
        }

        private static IEnumerable<TypeParameterSymbol> InferenceParameters(TypeSymbol type) => type switch
        {
            TypeParameterSymbol parameter => [parameter],
            DelegateTypeSymbol callable => callable.TypeArguments.SelectMany(InferenceParameters),
            NamedTypeSymbol { IsTuple: true } tuple => tuple.Fields.SelectMany(field => InferenceParameters(field.Type)),
            NamedTypeSymbol named => named.TypeArguments.SelectMany(InferenceParameters),
            SequenceTypeSymbol sequence => InferenceParameters(sequence.ElementType),
            IteratorTypeSymbol iterator => InferenceParameters(iterator.ElementType),
            VariantTypeSymbol variant => InferenceParameters(variant.ValueType).Concat(variant.ErrorType is { } error ? InferenceParameters(error) : []),
            _ => []
        };

        private static void CollectLambdaBounds(TypeSymbol pattern, TypeSymbol actual, IReadOnlyList<TypeParameterSymbol> missing,
            Dictionary<TypeParameterSymbol, List<TypeSymbol>> bounds)
        {
            if (pattern is TypeParameterSymbol parameter && missing.Contains(parameter))
            {
                if (!bounds.TryGetValue(parameter, out var values)) bounds.Add(parameter, values = []);
                values.Add(actual);
                return;
            }
            IEnumerable<(TypeSymbol First, TypeSymbol Second)> children = (pattern, actual) switch
            {
                (DelegateTypeSymbol a, DelegateTypeSymbol b) when SameDelegateDefinition(a, b) => a.TypeArguments.Zip(b.TypeArguments),
                (NamedTypeSymbol { IsTuple: true } a, NamedTypeSymbol { IsTuple: true } b) when a.Fields.Count == b.Fields.Count =>
                    a.Fields.Select(field => field.Type).Zip(b.Fields.Select(field => field.Type)),
                (NamedTypeSymbol a, NamedTypeSymbol b) when (a.GenericDefinition ?? a) == (b.GenericDefinition ?? b) => a.TypeArguments.Zip(b.TypeArguments),
                (SequenceTypeSymbol a, SequenceTypeSymbol b) when a.GetType() == b.GetType() &&
                    (a is not SpanTypeSymbol view || b is SpanTypeSymbol target && view.ReadOnly == target.ReadOnly) => [(a.ElementType, b.ElementType)],
                (IteratorTypeSymbol a, IteratorTypeSymbol b) => [(a.ElementType, b.ElementType)],
                (VariantTypeSymbol a, VariantTypeSymbol b) when a.IsNullable == b.IsNullable && a.IsOption == b.IsOption =>
                    a.ErrorType is { } error && b.ErrorType is { } other ? [(a.ValueType, b.ValueType), (error, other)] : [(a.ValueType, b.ValueType)],
                _ => []
            };
            foreach (var (first, second) in children) CollectLambdaBounds(first, second, missing, bounds);
        }

        private void InferLambdaOutputs(List<MethodInference> candidates, SeparatedSyntaxList<ArgumentSyntax> supplied)
        {
            var callbacks = candidates.ToDictionary(candidate => candidate, candidate => supplied.SelectMany((argument, index) =>
                LambdaPatterns(argument.Expression, candidate.Shape.Parameter(index).Type)).ToArray());
            // Discard dependency cycles before they can block another candidate's common input.
            candidates.RemoveAll(candidate =>
            {
                if (candidate.Definition is not { } definition) return false;
                var possible = new HashSet<TypeParameterSymbol>(candidate.Types.Keys);
                int before;
                do
                {
                    before = possible.Count;
                    foreach (var (_, type) in callbacks[candidate])
                        if (type.Invoke.ReturnMode == ParameterMode.Value && type.Invoke.Parameters.All(parameter =>
                            InferenceParameters(parameter.Type).All(p => !definition.Parameters.Contains(p) || possible.Contains(p))))
                            possible.UnionWith(InferenceParameters(type.Invoke.ReturnType).Where(definition.Parameters.Contains));
                } while (possible.Count != before);
                return definition.Parameters.Any(parameter => !possible.Contains(parameter));
            });
            bool progress;
            do
            {
                progress = false;
                foreach (var lambda in candidates.SelectMany(candidate => callbacks[candidate]).Select(input => input.Lambda).Distinct())
                {
                    if (lambdaInputs.ContainsKey(lambda) || lambda is ParenthesizedLambdaExpressionSyntax { ReturnType: not null }) continue;
                    if (!candidates.Any(candidate => candidate.Definition is { } definition && callbacks[candidate].Any(input => input.Lambda == lambda &&
                        InferenceParameters(input.Type.Invoke.ReturnType).Any(parameter => definition.Parameters.Contains(parameter) && !candidate.Types.ContainsKey(parameter))))) continue;
                    var signatures = new List<FunctionSymbol>();
                    bool ready = true;
                    foreach (var candidate in candidates)
                    {
                        foreach (var (syntax, type) in callbacks[candidate].Where(input => input.Lambda == lambda))
                        {
                            bool Unfixed(TypeSymbol value) => candidate.Definition is { } definition &&
                                InferenceParameters(value).Any(parameter => definition.Parameters.Contains(parameter) && !candidate.Types.ContainsKey(parameter));
                            if (type.Invoke.Parameters.Any(parameter => Unfixed(parameter.Type))) { ready = false; break; }
                            signatures.Add(type.Invoke with
                            {
                                Parameters = type.Invoke.Parameters.Select(parameter => parameter with
                                    { Type = frontend.SubstituteType(parameter.Type, candidate.Types, syntax) }).ToArray(),
                                ReturnType = Unfixed(type.Invoke.ReturnType) ? TypeSymbol.Void : frontend.SubstituteType(type.Invoke.ReturnType, candidate.Types, syntax)
                            });
                        }
                        if (!ready) break;
                    }
                    if (ready) PrepareLambdaInput(lambda, signatures);
                }
                foreach (var candidate in candidates.ToArray())
                {
                    if (candidate.Definition is not { } definition) continue;
                    var missing = definition.Parameters.Where(parameter => !candidate.Types.ContainsKey(parameter)).ToArray();
                    var bounds = new Dictionary<TypeParameterSymbol, List<TypeSymbol>>();
                    foreach (var (lambda, type) in callbacks[candidate])
                    {
                        if (!lambdaInputs.TryGetValue(lambda, out var input) || input.Binder.InferLambdaReturnType(input) is not { } result || result == TypeSymbol.Void) continue;
                        CollectLambdaBounds(type.Invoke.ReturnType, result, missing, bounds);
                    }
                    bool valid = true;
                    foreach (var (parameter, values) in bounds)
                    {
                        var best = values.Distinct().Where(type => values.All(value => HasStandardArgumentConversion(value, type, null))).ToArray();
                        if (best.Length != 1) { valid = false; break; }
                        candidate.Types.Add(parameter, best[0]);
                        progress = true;
                    }
                    if (valid && definition.Parameters.All(candidate.Types.ContainsKey))
                        valid = frontend.CheckGenericArguments(definition.Parameters, definition.Parameters.Select(parameter => candidate.Types[parameter]).ToArray(),
                            candidate.Shape.Function.FullName, supplied.Count == 0 ? definition.Syntax : supplied[0], reportErrors: false);
                    if (!valid) { candidates.Remove(candidate); progress = true; }
                }
            } while (progress);
        }
    }
}
