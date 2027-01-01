using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    // Imported groups can contain identically named methods from different owners.
    // Preserve the actual definition when it remains in the concrete candidate group.
    private readonly Dictionary<SyntaxNode, FunctionSymbol> selectedMethodDefinitions = [];

    private bool IsGenericMethodSignature(FunctionSymbol symbol) => genericMethods.ContainsKey(symbol) ||
        symbol.GenericTemplate is { } template && genericMethods.ContainsKey(template);

    private static bool SameMethodSignature(FunctionSymbol existing, IReadOnlyList<VariableSymbol> parameters,
        int offset, IReadOnlyList<TypeSymbol> typeParameters)
    {
        if (existing.TypeArguments.Count != typeParameters.Count) return false;
        var previous = existing.Parameters.Skip(existing.Receiver is null ? 0 : 1).ToArray();
        if (previous.Length != parameters.Count - offset) return false;
        var renaming = existing.TypeArguments.Cast<TypeParameterSymbol>().Zip(typeParameters).ToDictionary(p => p.First, p => p.Second);
        return previous.Zip(parameters.Skip(offset)).All(pair =>
            SameConstructorParameterType(pair.First.Type, pair.Second.Type, renaming) &&
            (pair.First.Mode == ParameterMode.Value) == (pair.Second.Mode == ParameterMode.Value));
    }

    private sealed partial class BodyBinder
    {
        private sealed record MethodCandidate(FunctionSymbol Definition, FunctionSymbol Signature, IReadOnlyList<TypeSymbol> Types);

        private MethodCandidate? ProjectMethodCandidate(FunctionSymbol target, IReadOnlyList<TypeSymbol> types, SyntaxNode site)
        {
            if (!frontend.genericMethods.TryGetValue(target, out var definition)) return new(target, target, []);
            if (!frontend.CheckGenericArguments(definition.Parameters, types, target.FullName, site, reportErrors: false)) return null;
            var map = definition.Parameters.Zip(types).ToDictionary(p => p.First, p => p.Second);
            var parameters = target.Parameters.Select(p => p with { Type = frontend.SubstituteType(p.Type, map, site) }).ToArray();
            var signature = target with
            {
                Parameters = parameters, Receiver = target.Receiver is null ? null : parameters[0],
                ReturnType = frontend.SubstituteType(target.ReturnType, map, site), GenericTemplate = target, TypeArguments = types
            };
            return new(target, signature, types);
        }

        private FunctionSymbol? FinishMethodOverload(MethodCandidate candidate, SyntaxNode site, bool extension = false)
        {
            if (frontend.IsOpenFunction(function))
            {
                // Local declarations are recreated in each outer instance and cannot overload.
                if (!frontend.constraintDeclarations.ContainsKey(candidate.Definition) &&
                    !(frontend.genericMethods.TryGetValue(candidate.Definition, out var local) && local.LocalContext is not null))
                {
                    frontend.overloadBindings.TryAdd(site, candidate.Definition.Name);
                    frontend.selectedMethodDefinitions.TryAdd(site, candidate.Definition);
                }
                if (extension) frontend.extensionBindings.TryAdd((InvocationExpressionSyntax)site, candidate.Definition);
            }
            return frontend.genericMethods.TryGetValue(candidate.Definition, out var definition)
                ? frontend.Instantiate(definition, candidate.Types, site) : candidate.Definition;
        }

        private FunctionSymbol? SelectMethodOverload(FunctionSymbol target, List<FunctionSymbol> group,
            InvocationExpressionSyntax invocation, GenericNameSyntax? explicitName, Dictionary<int, HirExpression> inputs,
            Dictionary<ExpressionSyntax, HirExpression> tupleElements, HirExpression? extensionReceiver = null)
        {
            if (frontend.IsConcreteGenericFunction(function) && frontend.selectedMethodDefinitions.TryGetValue(invocation, out var frozenDefinition) &&
                group.Any(method => ReferenceEquals(method, frozenDefinition))) group = [frozenDefinition];
            if (explicitName is null && !group.Any(frontend.genericMethods.ContainsKey))
            {
                var ordinary = SelectOverload(Join(target.Container, target.SourceName), group, invocation.ArgumentList.Arguments,
                    invocation, inputs, tupleElements, constructor: false, extensionReceiver);
                return ordinary is null ? null : FinishMethodOverload(new(ordinary, ordinary, []), invocation, extensionReceiver is not null);
            }
            var supplied = invocation.ArgumentList.Arguments;
            var explicitTypes = explicitName?.TypeArgumentList.Arguments.Select(t => frontend.BindType(t, false, function.Container)).ToArray();
            FunctionSymbol? frozen = null;
            if (frontend.IsConcreteGenericFunction(function))
            {
                if (extensionReceiver is not null) frontend.extensionBindings.TryGetValue(invocation, out frozen);
                else if (frontend.overloadBindings.TryGetValue(invocation, out var original)) frozen = group.Single(method => method.Name == original);
            }
            var shapes = new List<OverloadCandidate>();
            foreach (var method in group)
                if ((frozen is null || ReferenceEquals(method, frozen)) &&
                    (method.IsAccessibleOutsideContainer || frontend.SameTypeDefinition(function.Container, method.Container)) &&
                    (explicitTypes is null || frontend.genericMethods.TryGetValue(method, out var generic) && generic.Parameters.Count == explicitTypes.Length))
                foreach (var candidate in ArgumentCandidates(method, supplied, invocation, extensionReceiver is not null))
                {
                    if (supplied.Select((argument, index) => MatchesArgumentMode(candidate.Parameter(index).Mode, argument.RefKindKeyword.Kind())).All(matches => matches))
                        shapes.Add(candidate);
                }
            var pending = new HashSet<string>();
            if (shapes.Count != 0)
                for (int index = 0; index < supplied.Count; index++)
                {
                    var argument = supplied[index];
                    var syntax = WithoutParentheses(argument.Expression);
                    if (syntax is ConditionalExpressionSyntax conditional && argument.RefKindKeyword.IsKind(SyntaxKind.None))
                    {
                        if (InferConditionalArgument(conditional, tupleElements, pending) is { } natural) inputs.Add(index, natural);
                    }
                    else if (syntax is SwitchExpressionSyntax selection && argument.RefKindKeyword.IsKind(SyntaxKind.None))
                        InferSwitchArgument(selection, pending);
                    else if (syntax is CollectionExpressionSyntax collection && argument.RefKindKeyword.IsKind(SyntaxKind.None))
                        CacheCollection(collection);
                    else if (syntax is TupleExpressionSyntax tuple && argument.RefKindKeyword.IsKind(SyntaxKind.None))
                        CacheTuple(tuple);
                    else if (!Deferred(argument.Expression, argument.RefKindKeyword.IsKind(SyntaxKind.OutKeyword)))
                        inputs.Add(index, argument.RefKindKeyword.IsKind(SyntaxKind.OutKeyword)
                            ? BindOutputArgument(argument, null) : BindExpression(argument.Expression));
                }
            var inferences = new List<MethodInference>();
            foreach (var shape in shapes)
            {
                var types = explicitTypes;
                if (frontend.genericMethods.TryGetValue(shape.Function, out var definition) && types is null)
                {
                    var inferred = new Dictionary<TypeParameterSymbol, TypeSymbol>();
                    var numericBounds = new Dictionary<TypeParameterSymbol, List<TypeSymbol>>();
                    var valid = extensionReceiver is null || InferTypeArguments(shape.Function.Parameters[0].Type,
                        extensionReceiver.Type, definition.Parameters, inferred, shape.Function.Parameters[0].Mode == ParameterMode.Value);
                    for (int index = 0; index < supplied.Count; index++)
                    {
                        var pattern = shape.Parameter(index).Type;
                        var valueParameter = shape.Parameter(index).Mode == ParameterMode.Value;
                        var valueArgument = supplied[index].RefKindKeyword.IsKind(SyntaxKind.None);
                        if (inputs.TryGetValue(index, out var input))
                            valid &= InferTypeArguments(pattern, input.Type, definition.Parameters, inferred, valueParameter, valueArgument ? numericBounds : null);
                        else if (WithoutParentheses(supplied[index].Expression) is SwitchExpressionSyntax selection &&
                            switchInputs.GetValueOrDefault(selection)?.Natural is { } natural)
                            valid &= InferTypeArguments(pattern, natural, definition.Parameters, inferred, valueParameter, valueArgument ? numericBounds : null);
                        else if (WithoutParentheses(supplied[index].Expression) is CollectionExpressionSyntax collection)
                            valid &= InferCollection(pattern, collection, definition.Parameters, inferred, valueArgument ? numericBounds : null);
                        else if (WithoutParentheses(supplied[index].Expression) is TupleExpressionSyntax tuple)
                            valid &= InferTuple(pattern, tuple, definition.Parameters, inferred, valueArgument ? numericBounds : null);
                    }
                    for (int index = 0; index < supplied.Count; index++)
                    {
                        if (shape.Parameter(index).Mode == ParameterMode.Value)
                            valid &= InferNaturalFunctionArguments(supplied[index].Expression, shape.Parameter(index).Type, definition.Parameters, inferred);
                        valid &= InferLambdaSignatures(supplied[index].Expression, shape.Parameter(index).Type, definition.Parameters, inferred);
                    }
                    if (!valid) continue;
                    inferences.Add(new(shape, definition, inferred, numericBounds));
                }
                else
                {
                    frontend.genericMethods.TryGetValue(shape.Function, out var explicitDefinition);
                    if (explicitDefinition is not null && types!.Length != explicitDefinition.Parameters.Count) continue;
                    inferences.Add(new(shape, explicitDefinition, explicitDefinition is null ? [] :
                        explicitDefinition.Parameters.Zip(types!).ToDictionary(pair => pair.First, pair => pair.Second), []));
                }
            }
            InferCallbackOutputs(inferences, supplied, candidate =>
                HasKnownInferenceInputs(candidate, invocation, inputs, tupleElements, extensionReceiver));
            var candidates = new List<MethodCandidate>();
            foreach (var inference in inferences)
            {
                var definition = inference.Definition;
                if (definition is not null && definition.Parameters.Any(parameter => !inference.Types.ContainsKey(parameter))) continue;
                var types = definition is null ? [] : definition.Parameters.Select(parameter => inference.Types[parameter]).ToArray();
                if (ProjectMethodCandidate(inference.Shape.Function, types, invocation) is { } candidate && !candidates.Any(previous => ReferenceEquals(previous.Definition, candidate.Definition) && previous.Types.SequenceEqual(candidate.Types))) candidates.Add(candidate);
            }
            if (candidates.Count == 0)
            {
                diagnostics.Report(group.Count == 1 ? "SHP3038" : "SHP1004", "没有满足实参形状、类型推断及约束的方法重载；可显式提供类型实参。", invocation);
                return null;
            }
            var selected = SelectOverload(Join(target.Container, target.SourceName), candidates.Select(c => c.Signature).ToList(),
                supplied, invocation, inputs, tupleElements, constructor: false, extensionReceiver);
            return selected is null ? null : FinishMethodOverload(candidates.Single(c => ReferenceEquals(c.Signature, selected)), invocation,
                extensionReceiver is not null);

            bool Deferred(ExpressionSyntax expression, bool output = false)
            {
                var syntax = WithoutParentheses(expression);
                if (!syntax.DescendantNodesAndSelf().OfType<IdentifierNameSyntax>().Any(id => pending.Contains(id.Identifier.ValueText)) &&
                    !NeedsConstructorArgumentTarget(syntax, output, []) &&
                    (output || !NeedsDelegateTarget(syntax) || ResolveConstantValue(syntax) is not null)) return false;
                foreach (var declaration in syntax.DescendantNodesAndSelf().OfType<DeclarationExpressionSyntax>())
                    foreach (var name in declaration.Designation.DescendantNodesAndSelf().OfType<SingleVariableDesignationSyntax>())
                        pending.Add(name.Identifier.ValueText);
                return true;
            }

            void CacheCollection(CollectionExpressionSyntax collection)
            {
                foreach (var item in collection.Elements)
                {
                    var expression = item is ExpressionElementSyntax element ? element.Expression : ((SpreadElementSyntax)item).Expression;
                    if (WithoutParentheses(expression) is CollectionExpressionSyntax nested) CacheCollection(nested);
                    else if (WithoutParentheses(expression) is TupleExpressionSyntax tuple) CacheTuple(tuple);
                    else if (WithoutParentheses(expression) is ConditionalExpressionSyntax conditional)
                    {
                        if (InferConditionalArgument(conditional, tupleElements, pending) is { } natural) tupleElements.Add(expression, natural);
                    }
                    else if (WithoutParentheses(expression) is SwitchExpressionSyntax selection) InferSwitchArgument(selection, pending);
                    else if (!Deferred(expression)) tupleElements.Add(expression, BindExpression(expression));
                }
            }

            bool InferCollection(TypeSymbol pattern, CollectionExpressionSyntax collection, IReadOnlyList<TypeParameterSymbol> parameters,
                Dictionary<TypeParameterSymbol, TypeSymbol> inferred, Dictionary<TypeParameterSymbol, List<TypeSymbol>>? bounds)
            {
                if (CollectionArgumentElement(pattern) is not { } element) return true;
                return collection.Elements.All(item =>
                {
                    var expression = item is ExpressionElementSyntax value ? value.Expression : ((SpreadElementSyntax)item).Expression;
                    if (tupleElements.TryGetValue(expression, out var input))
                    {
                        var type = item is SpreadElementSyntax && input.Type is SequenceTypeSymbol sequence ? sequence.ElementType : input.Type;
                        return InferTypeArguments(element, type, parameters, inferred, spanConversions: true, bounds);
                    }
                    return WithoutParentheses(expression) switch
                    {
                        CollectionExpressionSyntax nested => InferCollection(element, nested, parameters, inferred, bounds),
                        TupleExpressionSyntax tuple => InferTuple(element, tuple, parameters, inferred, bounds),
                        _ => true
                    };
                });
            }

            void CacheTuple(TupleExpressionSyntax tuple)
            {
                foreach (var argument in tuple.Arguments)
                    if (WithoutParentheses(argument.Expression) is TupleExpressionSyntax nested) CacheTuple(nested);
                    else if (WithoutParentheses(argument.Expression) is ConditionalExpressionSyntax conditional)
                    {
                        if (InferConditionalArgument(conditional, tupleElements, pending) is { } natural) tupleElements.Add(argument.Expression, natural);
                    }
                    else if (WithoutParentheses(argument.Expression) is SwitchExpressionSyntax selection)
                        InferSwitchArgument(selection, pending);
                    else if (!Deferred(argument.Expression)) tupleElements.Add(argument.Expression, BindExpression(argument.Expression));
            }

            bool InferTuple(TypeSymbol pattern, TupleExpressionSyntax tuple, IReadOnlyList<TypeParameterSymbol> parameters,
                Dictionary<TypeParameterSymbol, TypeSymbol> inferred, Dictionary<TypeParameterSymbol, List<TypeSymbol>>? numericBounds)
            {
                if (pattern is NamedTypeSymbol { IsTuple: true } targetTuple && targetTuple.Fields.Count == tuple.Arguments.Count)
                    return tuple.Arguments.Select((argument, index) =>
                        tupleElements.TryGetValue(argument.Expression, out var input)
                            ? InferTypeArguments(targetTuple.Fields[index].Type, input.Type, parameters, inferred, spanConversions: true, numericBounds)
                            : WithoutParentheses(argument.Expression) is SwitchExpressionSyntax selection &&
                                switchInputs.GetValueOrDefault(selection)?.Natural is { } natural
                                ? InferTypeArguments(targetTuple.Fields[index].Type, natural, parameters, inferred, spanConversions: true, numericBounds)
                                : WithoutParentheses(argument.Expression) is not TupleExpressionSyntax nested ||
                                    InferTuple(targetTuple.Fields[index].Type, nested, parameters, inferred, numericBounds)).All(valid => valid);
                return NaturalTupleType(tuple) is not { } actual || InferTypeArguments(pattern, actual, parameters, inferred, spanConversions: true, numericBounds);
            }

            TypeSymbol? NaturalTupleType(TupleExpressionSyntax tuple)
            {
                var types = tuple.Arguments.Select(argument => tupleElements.GetValueOrDefault(argument.Expression)?.Type ??
                    (WithoutParentheses(argument.Expression) is SwitchExpressionSyntax selection ? switchInputs.GetValueOrDefault(selection)?.Natural :
                    WithoutParentheses(argument.Expression) is TupleExpressionSyntax nested ? NaturalTupleType(nested) : null)).ToArray();
                return types.Any(t => t is null) ? null : frontend.TupleOf(types.Cast<TypeSymbol>().ToArray(),
                    tuple.Arguments.Select(argument => argument.NameColon?.Name.Identifier.ValueText).ToArray(), SourceLocation.At(tuple));
            }
        }
    }
}
