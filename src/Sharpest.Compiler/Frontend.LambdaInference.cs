using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private sealed partial class BodyBinder
    {
        private sealed record MethodInference(OverloadCandidate Shape, GenericMethod? Definition,
            Dictionary<TypeParameterSymbol, TypeSymbol> Types, Dictionary<TypeParameterSymbol, List<TypeSymbol>> NumericBounds);

        private IEnumerable<(ExpressionSyntax Syntax, DelegateTypeSymbol Type)> CallbackPatterns(ExpressionSyntax expression, TypeSymbol pattern)
        {
            var syntax = WithoutParentheses(expression);
            if (LambdaTarget(pattern) is { } type && (syntax is AnonymousFunctionExpressionSyntax ||
                (syntax is SimpleNameSyntax or MemberAccessExpressionSyntax) && NeedsDelegateTarget(syntax)))
                yield return (syntax, type);
            else if (syntax is TupleExpressionSyntax tuple && ConstructorTupleTarget(pattern) is { } target &&
                tuple.Arguments.Count == target.Fields.Count)
                foreach (var (argument, field) in tuple.Arguments.Zip(target.Fields))
                    foreach (var input in CallbackPatterns(argument.Expression, field.Type)) yield return input;
        }

        private bool InferLambdaSignatures(ExpressionSyntax expression, TypeSymbol pattern,
            IReadOnlyList<TypeParameterSymbol> parameters, Dictionary<TypeParameterSymbol, TypeSymbol> inferred)
        {
            foreach (var (expressionSyntax, type) in CallbackPatterns(expression, pattern))
            {
                if (expressionSyntax is not AnonymousFunctionExpressionSyntax lambda) continue;
                if (!MatchesLambdaReturnMode(lambda, type.Invoke.ReturnMode)) return false;
                var supplied = AnonymousParameters(lambda);
                if (supplied is null)
                {
                    if (type.Invoke.Parameters.Any(parameter => parameter.Mode == ParameterMode.Out)) return false;
                    continue;
                }
                if (supplied.Length != type.Invoke.Parameters.Count) return false;
                for (int i = 0; i < supplied.Length; i++)
                    if (DelegateParameterMode(supplied[i]) != type.Invoke.Parameters[i].Mode || type.Invoke.Parameters[i].IsScoped && !LambdaParameterScope(supplied[i], type.Invoke.Parameters[i]) || supplied[i].Type is { } syntax &&
                        !InferTypeArguments(type.Invoke.Parameters[i].Type, frontend.BindType(syntax, false, function.Container), parameters, inferred)) return false;
                if (lambda is not ParenthesizedLambdaExpressionSyntax { ReturnType: { } result }) continue;
                var reference = result as RefTypeSyntax;
                var mode = reference is null ? ParameterMode.Value : reference.ReadOnlyKeyword.IsKind(SyntaxKind.ReadOnlyKeyword) ? ParameterMode.In : ParameterMode.Ref;
                if (mode != type.Invoke.ReturnMode || !InferTypeArguments(type.Invoke.ReturnType,
                    frontend.BindType(reference?.Type ?? result, reference is null, function.Container), parameters, inferred)) return false;
            }
            return true;
        }

        internal static IEnumerable<TypeParameterSymbol> InferenceParameters(TypeSymbol type) => type switch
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

        private static void CollectCallbackBounds(TypeSymbol pattern, TypeSymbol actual, IReadOnlyList<TypeParameterSymbol> missing,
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
            foreach (var (first, second) in children) CollectCallbackBounds(first, second, missing, bounds);
        }

        private void InferCallbackOutputs(List<MethodInference> candidates, SeparatedSyntaxList<ArgumentSyntax> supplied,
            Func<MethodInference, bool> acceptsKnownInputs)
        {
            bool Unfixed(MethodInference candidate, TypeSymbol value) => candidate.Definition is { } definition &&
                InferenceParameters(value).Any(parameter => definition.Parameters.Contains(parameter) && !candidate.Types.ContainsKey(parameter));

            FunctionSymbol InputSignature(MethodInference candidate, DelegateTypeSymbol type, ExpressionSyntax syntax) => type.Invoke with
            {
                Parameters = type.Invoke.Parameters.Select(parameter => parameter with
                    { Type = frontend.SubstituteType(parameter.Type, candidate.Types, syntax) }).ToArray(),
                ReturnType = Unfixed(candidate, type.Invoke.ReturnType) ? TypeSymbol.Void : frontend.SubstituteType(type.Invoke.ReturnType, candidate.Types, syntax)
            };

            var callbacks = candidates.ToDictionary(candidate => candidate, candidate => supplied.SelectMany((argument, index) =>
                CallbackPatterns(argument.Expression, candidate.Shape.Parameter(index).Type)).ToArray());
            // Discard dependency cycles before they can block another candidate's common input.
            candidates.RemoveAll(candidate =>
            {
                if (candidate.Definition is not { } definition) return false;
                var possible = new HashSet<TypeParameterSymbol>(candidate.Types.Keys.Concat(candidate.NumericBounds.Keys));
                int before;
                do
                {
                    before = possible.Count;
                    foreach (var (_, type) in callbacks[candidate])
                        if (type.Invoke.Parameters.All(parameter =>
                            InferenceParameters(parameter.Type).All(p => !definition.Parameters.Contains(p) || possible.Contains(p))))
                            possible.UnionWith(InferenceParameters(type.Invoke.ReturnType).Where(definition.Parameters.Contains));
                } while (possible.Count != before);
                return definition.Parameters.Any(parameter => !possible.Contains(parameter));
            });
            var hasCallbacks = callbacks.Values.Any(values => values.Length != 0);
            bool progress;
            do
            {
                progress = candidates.RemoveAll(candidate => candidate.NumericBounds.Any(bound =>
                    candidate.Types.TryGetValue(bound.Key, out var type) && bound.Value.Any(value => !HasStandardArgumentConversion(value, type, null))) ||
                    hasCallbacks && !acceptsKnownInputs(candidate)) != 0;
                foreach (var lambda in candidates.SelectMany(candidate => callbacks[candidate]).Select(input => input.Syntax).OfType<AnonymousFunctionExpressionSyntax>().Distinct())
                {
                    if (lambdaInputs.ContainsKey(lambda) || lambda is ParenthesizedLambdaExpressionSyntax { ReturnType: not null }) continue;
                    if (!candidates.Any(candidate => candidate.Definition is { } definition && callbacks[candidate].Any(input => input.Syntax == lambda &&
                        InferenceParameters(input.Type.Invoke.ReturnType).Any(parameter => definition.Parameters.Contains(parameter) && !candidate.Types.ContainsKey(parameter))))) continue;
                    var signatures = new List<FunctionSymbol>();
                    bool ready = true;
                    foreach (var candidate in candidates)
                    {
                        foreach (var (syntax, type) in callbacks[candidate].Where(input => input.Syntax == lambda))
                        {
                            if (type.Invoke.Parameters.Any(parameter => Unfixed(candidate, parameter.Type))) { ready = false; break; }
                            signatures.Add(InputSignature(candidate, type, syntax));
                        }
                        if (!ready) break;
                    }
                    if (ready) PrepareLambdaInput(lambda, signatures);
                }
                foreach (var candidate in candidates.ToArray())
                {
                    if (candidate.Definition is not { } definition) continue;
                    var missing = definition.Parameters.Where(parameter => !candidate.Types.ContainsKey(parameter)).ToArray();
                    var bounds = candidate.NumericBounds.Where(pair => missing.Contains(pair.Key))
                        .ToDictionary(pair => pair.Key, pair => new List<TypeSymbol>(pair.Value));
                    var exactBounds = new Dictionary<TypeParameterSymbol, List<TypeSymbol>>();
                    bool valid = true;
                    foreach (var (syntax, type) in callbacks[candidate])
                    {
                        if (!InferenceParameters(type.Invoke.ReturnType).Any(missing.Contains)) continue;
                        TypeSymbol? result;
                        if (syntax is AnonymousFunctionExpressionSyntax lambda)
                            result = lambdaInputs.TryGetValue(lambda, out var input) ? input.Binder.InferLambdaReturnType(input) : null;
                        else
                        {
                            if (type.Invoke.Parameters.Any(parameter => Unfixed(candidate, parameter.Type))) continue;
                            result = InferMethodGroupResult(syntax, InputSignature(candidate, type, syntax));
                            if (result is null) { valid = false; break; }
                        }
                        if (result is not null && result != TypeSymbol.Void)
                            CollectCallbackBounds(type.Invoke.ReturnType, result, missing, type.Invoke.ReturnMode == ParameterMode.Value ? bounds : exactBounds);
                    }
                    var bounded = bounds.Keys.Concat(exactBounds.Keys).Distinct().ToArray();
                    // A callback's result must wait for its other input type parameters.
                    var independent = bounded.Where(parameter => !callbacks[candidate].Any(input =>
                        InferenceParameters(input.Type.Invoke.ReturnType).Contains(parameter) && input.Type.Invoke.Parameters
                            .SelectMany(p => InferenceParameters(p.Type)).Any(other => other != parameter && missing.Contains(other)))).ToArray();
                    // Existing bounds can break a cycle when no independent variable can be fixed.
                    foreach (var parameter in independent.Length != 0 ? independent : bounded)
                    {
                        var values = bounds.GetValueOrDefault(parameter) ?? [];
                        var exact = exactBounds.GetValueOrDefault(parameter) ?? [];
                        var best = values.Concat(exact).Distinct().Where(type => exact.All(value => value == type) &&
                            values.All(value => HasStandardArgumentConversion(value, type, null))).ToArray();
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
