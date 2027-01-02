using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private sealed record GenericMethod(FunctionSymbol Symbol, SyntaxNode Syntax,
        IReadOnlyList<TypeParameterSymbol> Parameters, LocalFunctionContext? LocalContext = null);
    private sealed record GenericBinding(GenericMethod? Definition, IReadOnlyList<TypeSymbol> Arguments,
        string InstanceName, int Depth)
    {
        public bool IsOpen => Arguments.Any(ContainsTypeParameter);
    }
    private sealed record GenericKey(GenericMethod Definition, IReadOnlyList<TypeSymbol> Arguments);
    private sealed class GenericKeyComparer : IEqualityComparer<GenericKey>
    {
        public bool Equals(GenericKey? left, GenericKey? right) => left is not null && right is not null &&
            ReferenceEquals(left.Definition, right.Definition) && left.Arguments.SequenceEqual(right.Arguments);
        public int GetHashCode(GenericKey key)
        {
            var hash = new HashCode(); hash.Add(System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(key.Definition));
            foreach (var argument in key.Arguments) hash.Add(argument);
            return hash.ToHashCode();
        }
    }
    private readonly Dictionary<FunctionSymbol, GenericMethod> genericMethods = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<FunctionSymbol, GenericBinding> genericBindings = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<GenericKey, FunctionSymbol> genericInstances = new(new GenericKeyComparer());
    private readonly HashSet<FunctionSymbol> requestedGenericBodies = new(ReferenceEqualityComparer.Instance);
    private IReadOnlyDictionary<string, TypeSymbol>? activeTypeArguments;
    private int activeGenericDepth;
    private bool bindingOpenTemplate;

    private static bool ContainsTypeParameter(TypeSymbol type) => type switch
    {
        TypeParameterSymbol => true,
        SequenceTypeSymbol sequence => ContainsTypeParameter(sequence.ElementType),
        IteratorTypeSymbol iterator => ContainsTypeParameter(iterator.ElementType),
        NamedTypeSymbol named => named.TypeArguments.Any(ContainsTypeParameter),
        DelegateTypeSymbol callable => callable.TypeArguments.Any(ContainsTypeParameter),
        VariantTypeSymbol variant => ContainsTypeParameter(variant.ValueType) ||
            variant.ErrorType is { } error && ContainsTypeParameter(error),
        _ => false
    };

    private void CollectGenericMethod(MethodDeclarationSyntax syntax, NamedTypeSymbol owner)
    {
        var parameters = CollectTypeParameters(syntax.TypeParameterList!, syntax.ConstraintClauses);
        if (arrayAlgorithmDeclarations.Contains(syntax) && ArrayPredicateKind(syntax.Identifier.ValueText) is { } queryKind)
            foreach (var parameter in parameters)
            {
                parameter.HasRuntimeCopyProof = true;
                parameter.HasRuntimeDefaultValueProof = queryKind is ListPredicateQueryKind.Find or ListPredicateQueryKind.FindLast;
            }
        if (arrayAlgorithmDeclarations.Contains(syntax) && syntax.Identifier.ValueText is "ConvertAll" or "ForEach" or "Copy")
            parameters[0].HasRuntimeCopyProof = true;
        if (diagnostics.HasErrors) return;
        var previous = activeTypeArguments;
        activeTypeArguments = previous is null ? [] : new Dictionary<string, TypeSymbol>(previous);
        foreach (var parameter in parameters) ((Dictionary<string, TypeSymbol>)activeTypeArguments)[parameter.Name] = parameter;
        try
        {
            BindInterfaceConstraints(parameters, syntax.ConstraintClauses, owner.FullName);
            CollectMethod(syntax, owner, new(null, parameters, syntax.Identifier.ValueText, 0));
        }
        finally { activeTypeArguments = previous; }
        if (!diagnostics.HasErrors)
        {
            var symbol = methodGroups[Join(owner.FullName, syntax.Identifier.ValueText)][^1];
            genericMethods.Add(symbol, new(symbol, syntax, parameters));
            timings?.RecordGenericDefinition(symbol.FullName);
        }
    }

    private HirFunction BindMethodBody(FunctionSymbol symbol, MethodDeclarationSyntax syntax)
    {
        if ((BindConsoleWriteBody(symbol, syntax) ?? BindBitCastBody(symbol, syntax) ?? BindBitOperationsBody(symbol, syntax) ?? BindIndexRangeGuard(symbol, syntax) ?? BindSplitOptionsGuard(symbol, syntax) ?? BindFileGuard(symbol, syntax)) is { } intrinsic) return intrinsic;
        var previous = activeTypeArguments;
        var depth = activeGenericDepth;
        var wasOpen = bindingOpenTemplate;
        var binding = genericBindings.GetValueOrDefault(symbol);
        bindingOpenTemplate = IsOpenFunction(symbol);
        if (genericTypeOwners.TryGetValue(symbol.Container, out var owner))
        {
            var definition = genericTypes[owner.GenericDefinition ?? owner];
            activeTypeArguments = definition.Parameters.Zip(owner.TypeArguments).ToDictionary(p => p.First.Name, p => p.Second);
        }
        var ownerTypeArguments = activeTypeArguments;
        if (binding is not null)
        {
            var names = syntax.TypeParameterList!.Parameters.Select(p => p.Identifier.ValueText);
            var map = activeTypeArguments is null ? new Dictionary<string, TypeSymbol>() : new(activeTypeArguments);
            foreach (var pair in names.Zip(binding.Arguments)) map[pair.First] = pair.Second;
            activeTypeArguments = map;
            activeGenericDepth = binding.Depth;
        }
        using var timing = binding is { IsOpen: false } ? timings?.Measure($"frontend.generic-instance:{symbol.FullName}") : null;
        var start = timings is not null && binding is { IsOpen: false } ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
        try
        {
            var binder = new BodyBinder(this, diagnostics, symbol);
            if (partialMethodBodies.GetValueOrDefault(syntax) is { } implementation)
            {
                if (binding is not null && implementation.TypeParameterList is { } implementationTypes)
                {
                    var aliases = ownerTypeArguments is null ? new Dictionary<string, TypeSymbol>() : new(ownerTypeArguments);
                    foreach (var (name, type) in implementationTypes.Parameters.Zip(binding.Arguments)) aliases[name.Identifier.ValueText] = type;
                    activeTypeArguments = aliases;
                }
                syntax = implementation;
                binder.UsePartialParameterNames(implementation);
            }
            return new(symbol, syntax.Body is not null ? binder.BindBlock(syntax.Body, newScope: false)
                : binder.BindExpressionBody(syntax.ExpressionBody!.Expression));
        }
        finally
        {
            if (timings is not null && binding is { IsOpen: false })
                timings.RecordGenericBinding(symbol, System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds, binding.Definition!.Symbol.FullName);
            activeTypeArguments = previous; activeGenericDepth = depth; bindingOpenTemplate = wasOpen;
        }
    }

    private static bool IsUnmanaged(TypeSymbol type) => type switch
    {
        TypeParameterSymbol p => p.Constraint == TypeParameterConstraint.Unmanaged,
        EnumTypeSymbol => true,
        NamedTypeSymbol { IsStruct: true, IsRefLike: false } named => named.Fields.All(f => IsUnmanaged(f.Type)),
        _ => NumericTypes.IsNumeric(type) || type == TypeSymbol.Bool
    };

    private bool CheckGenericArguments(IReadOnlyList<TypeParameterSymbol> parameters, IReadOnlyList<TypeSymbol> arguments,
        string name, SyntaxNode site, bool reportErrors = true, IReadOnlySet<TypeParameterSymbol>? unfixedParameters = null)
    {
        if (arguments.Count != parameters.Count)
        {
            if (reportErrors) diagnostics.Report("SHP3038", $"{name} 需要 {parameters.Count} 个类型实参。", site);
            return false;
        }
        var pending = new Stack<TypeSymbol>(arguments);
        for (var count = 0; pending.TryPop(out var type); count++)
        {
            if (count >= 256)
            {
                if (reportErrors) diagnostics.Report("SHP3039", "泛型实参的类型结构超过256个节点；请检查不断扩张的类型。", site);
                return false;
            }
            if (type is NamedTypeSymbol named) foreach (var argument in named.TypeArguments) pending.Push(argument);
            if (type is DelegateTypeSymbol callable) foreach (var argument in callable.TypeArguments) pending.Push(argument);
            if (type is SequenceTypeSymbol sequence) pending.Push(sequence.ElementType);
            if (type is IteratorTypeSymbol iterator) pending.Push(iterator.ElementType);
            if (type is VariantTypeSymbol variant)
            {
                pending.Push(variant.ValueType);
                if (variant.ErrorType is { } error) pending.Push(error);
            }
        }
        var allValid = true;
        for (var i = 0; i < arguments.Count; i++)
        {
            var argument = arguments[i];
            var valid = !argument.IsBorrowedValue && argument != TypeSymbol.Void && argument is not NamedTypeSymbol { IsStatic: true } && argument is not NamedTypeSymbol { IsInterface: true };
            valid &= parameters[i].Constraint switch
            {
                TypeParameterConstraint.Class => argument is NamedTypeSymbol { IsStruct: false, IsStatic: false } or StringTypeSymbol or ArrayTypeSymbol or ListTypeSymbol ||
                    argument is TypeParameterSymbol { Constraint: TypeParameterConstraint.Class },
                TypeParameterConstraint.Struct => argument is NamedTypeSymbol { IsStruct: true } or EnumTypeSymbol || IsUnmanaged(argument) ||
                    argument is TypeParameterSymbol { Constraint: TypeParameterConstraint.Struct },
                TypeParameterConstraint.Unmanaged => !typeFieldsReady && argument is NamedTypeSymbol || IsUnmanaged(argument),
                _ => true
            };
            if (parameters[i].HasConstructorConstraint) valid &= HasPublicDefaultConstructor(argument);
            if (typeFieldsReady && !bindingConstraintShape && parameters[i].Interfaces.Count != 0)
            {
                var map = parameters.Zip(arguments).ToDictionary(p => p.First, p => p.Second);
                foreach (var contract in parameters[i].Interfaces)
                {
                    var required = SubstituteInterface(contract, map, site);
                    if (unfixedParameters is null || !BodyBinder.InferenceParameters(required).Any(unfixedParameters.Contains))
                        valid &= Implements(argument, required);
                }
            }
            allValid &= valid;
            if (!valid && reportErrors) diagnostics.Report("SHP3038", $"类型 {argument} 不满足 {parameters[i].Name} 的 {parameters[i].Constraint} 约束或不能用作类型实参。", site);
        }
        return allValid && !diagnostics.HasErrors;
    }

    private TypeSymbol SubstituteType(TypeSymbol type, IReadOnlyDictionary<TypeParameterSymbol, TypeSymbol> map, SyntaxNode site) => type switch
        {
            TypeParameterSymbol parameter => map.GetValueOrDefault(parameter) ?? parameter,
            DelegateTypeSymbol { IsBuiltin: true } callable => BuiltinDelegate(callable.Invoke.ReturnType == TypeSymbol.Void,
                callable.TypeArguments.Select(t => SubstituteType(t, map, site)).ToArray(), SourceLocation.At(site), callable.IsPredicate, callable.IsConverter, callable.IsComparison),
            DelegateTypeSymbol { IsSynthesized: true } callable => NaturalDelegate(callable.Invoke.Parameters.Select(parameter =>
                parameter with { Type = SubstituteType(parameter.Type, map, site) }).ToArray(),
                SubstituteType(callable.Invoke.ReturnType, map, site), SourceLocation.At(site),
                callable.ParameterDefaults.Select((value, index) => SubstituteParameterDefault(value,
                    SubstituteType(callable.Invoke.Parameters[index].Type, map, site))).ToArray()),
            DelegateTypeSymbol { TypeArguments.Count: > 0 } callable => InstantiateDelegate(genericDelegates[callable.GenericDefinition ?? callable],
                callable.TypeArguments.Select(t => SubstituteType(t, map, site)).ToArray(), site),
            NamedTypeSymbol { IsTuple: true } tuple => TupleOf(tuple.Fields.Select(f => SubstituteType(f.Type, map, site)).ToArray(), tuple.TupleNames!, SourceLocation.At(site)),
            NamedTypeSymbol named when named.TypeArguments.Count != 0 => InstantiateType(genericTypes[named.GenericDefinition ?? named], named.TypeArguments.Select(t => SubstituteType(t, map, site)).ToArray(), site),
            ArrayTypeSymbol array => ArrayOf(SubstituteType(array.ElementType, map, site)),
            SpanTypeSymbol span => SpanOf(SubstituteType(span.ElementType, map, site), span.ReadOnly),
            ListTypeSymbol list => ListOf(SubstituteType(list.ElementType, map, site)),
            IteratorTypeSymbol iterator => IteratorOf(SubstituteType(iterator.ElementType, map, site)),
            VariantTypeSymbol variant => VariantOf(SubstituteType(variant.ValueType, map, site), variant.ErrorType is { } error ? SubstituteType(error, map, site) : null, variant.IsNullable),
            _ => type
        };

    private static bool InferTypeArguments(TypeSymbol pattern, TypeSymbol actual,
        IReadOnlyList<TypeParameterSymbol> parameters, Dictionary<TypeParameterSymbol, TypeSymbol> inferred, bool spanConversions = false,
        Dictionary<TypeParameterSymbol, List<TypeSymbol>>? numericBounds = null)
    {
        if (pattern is TypeParameterSymbol parameter && parameters.Contains(parameter))
        {
            if (numericBounds is not null && NumericTypes.IsNumeric(actual))
            {
                if (!numericBounds.TryGetValue(parameter, out var values)) numericBounds.Add(parameter, values = []);
                values.Add(actual);
                return true;
            }
            if (inferred.TryGetValue(parameter, out var prior)) return TupleArrayIdentity.SameElement(prior, actual);
            inferred.Add(parameter, actual);
        }
        else if (pattern is DelegateTypeSymbol expectedDelegate && actual is DelegateTypeSymbol actualDelegate &&
            SameDelegateDefinition(expectedDelegate, actualDelegate))
        {
            for (var i = 0; i < expectedDelegate.TypeArguments.Count; i++)
                if (!InferTypeArguments(expectedDelegate.TypeArguments[i], actualDelegate.TypeArguments[i], parameters, inferred)) return false;
        }
        else if (pattern is NamedTypeSymbol { IsTuple: true } expectedTuple && actual is NamedTypeSymbol { IsTuple: true } actualTuple &&
            expectedTuple.Fields.Count == actualTuple.Fields.Count)
        {
            for (var i = 0; i < expectedTuple.Fields.Count; i++)
                if (!InferTypeArguments(expectedTuple.Fields[i].Type, actualTuple.Fields[i].Type, parameters, inferred, spanConversions, numericBounds)) return false;
        }
        else if (pattern is NamedTypeSymbol expected && actual is NamedTypeSymbol actualNamed &&
            expected.TypeArguments.Count != 0 && (expected.GenericDefinition ?? expected) == (actualNamed.GenericDefinition ?? actualNamed))
        {
            for (var i = 0; i < expected.TypeArguments.Count; i++)
                if (!InferTypeArguments(expected.TypeArguments[i], actualNamed.TypeArguments[i], parameters, inferred)) return false;
        }
        // A call may convert the outer view; its element type remains invariant.
        else if (spanConversions && pattern is SpanTypeSymbol view && actual is SequenceTypeSymbol sourceView &&
            (actual is ArrayTypeSymbol || view.ReadOnly && actual is SpanTypeSymbol { ReadOnly: false }))
            return InferTypeArguments(view.ElementType, sourceView.ElementType, parameters, inferred);
        else if (pattern is SequenceTypeSymbol sequence && actual is SequenceTypeSymbol input && pattern.GetType() == actual.GetType() &&
            (pattern is not SpanTypeSymbol expectedSpan || actual is SpanTypeSymbol actualSpan && expectedSpan.ReadOnly == actualSpan.ReadOnly))
            return InferTypeArguments(sequence.ElementType, input.ElementType, parameters, inferred);
        else if (pattern is IteratorTypeSymbol iterator && actual is IteratorTypeSymbol source)
            return InferTypeArguments(iterator.ElementType, source.ElementType, parameters, inferred);
        else if (pattern is VariantTypeSymbol variant && actual is VariantTypeSymbol value &&
            variant.IsNullable == value.IsNullable && variant.IsOption == value.IsOption)
            return InferTypeArguments(variant.ValueType, value.ValueType, parameters, inferred, spanConversions, variant.IsNullable ? numericBounds : null) &&
                (variant.ErrorType is not { } error || InferTypeArguments(error, value.ErrorType!, parameters, inferred));
        return true;
    }

    private FunctionSymbol? Instantiate(GenericMethod definition, IReadOnlyList<TypeSymbol> arguments, SyntaxNode site)
    {
        if (!CheckGenericArguments(definition.Parameters, arguments, definition.Symbol.FullName, site)) return null;
        var key = new GenericKey(definition, arguments);
        if (genericInstances.TryGetValue(key, out var existing))
            return RequestGenericBody(existing, definition, site) ? existing : null;
        if (activeGenericDepth >= 64 || genericInstances.Count >= 4096)
        {
            diagnostics.Report("SHP3039", "泛型实例化超过64层依赖或4096个实例；请检查类型不断扩张的递归调用。", site);
            return null;
        }
        var map = definition.Parameters.Zip(arguments).ToDictionary(p => p.First, p => p.Second);
        TypeSymbol Substitute(TypeSymbol type) => SubstituteType(type, map, site);
        var template = definition.Symbol;
        var name = template.Name + "<" + string.Join(",", arguments) + ">";
        var parameters = template.Parameters.Select(p => new VariableSymbol(nextVariable++, p.Name, Substitute(p.Type), p.Location, p.Mode) { IsParams = p.IsParams, IsScoped = p.IsScoped }).ToArray();
        var resultType = Substitute(template.ReturnType);
        var symbol = new FunctionSymbol(functions.Count, name, template.Container, resultType,
            parameters, template.Location, template.IsAccessibleOutsideContainer, template.ReturnMode)
            { Receiver = template.Receiver is null ? null : parameters[0],
                NoInlining = template.NoInlining, IsOverloaded = template.IsOverloaded, TypeArguments = arguments, GenericTemplate = template, IsErasedPartial = template.IsErasedPartial };
        functions.Add($"<generic:{symbol.Id}>", symbol);
        genericInstances.Add(key, symbol);
        symbol.BorrowReturnContracts.AddRange(template.BorrowReturnContracts);
        if (constraintDeclarations.TryGetValue(template, out var contract)) constraintDeclarations.Add(symbol, contract);
        var binding = new GenericBinding(definition, arguments, name, activeGenericDepth + 1);
        genericBindings.Add(symbol, binding);
        return RequestGenericBody(symbol, definition, site) ? symbol : null;
    }

    private bool RequestGenericBody(FunctionSymbol symbol, GenericMethod definition, SyntaxNode site)
    {
        if (constraintDeclarations.ContainsKey(definition.Symbol) || interfaceMethods.Contains(definition.Symbol))
            return true;
        var binding = genericBindings[symbol];
        if (binding.IsOpen || bindingOpenTemplate || requestedGenericBodies.Contains(symbol)) return true;
        if (activeGenericDepth >= 64)
        {
            diagnostics.Report("SHP3039", "泛型实例化超过64层新实例依赖。", site);
            return false;
        }
        requestedGenericBodies.Add(symbol);
        genericBindings[symbol] = binding with { Depth = activeGenericDepth + 1 };
        if (definition.Syntax is MethodDeclarationSyntax method) declarations.Add((symbol, method));
        else localFunctionInstances.Add((symbol, definition.LocalContext!));
        return true;
    }

    private sealed partial class BodyBinder
    {
        private FunctionSymbol? BindGenericTarget(FunctionSymbol target, GenericNameSyntax? explicitName,
            InvocationExpressionSyntax invocation, Dictionary<int, HirExpression> inferredValues, Dictionary<ExpressionSyntax, HirExpression> tupleElements,
            HirExpression? extensionReceiver = null)
        {
            if (!frontend.genericMethods.ContainsKey(target))
            {
                if (explicitName is not null) frontend.Unsupported(explicitName, "非泛型方法的类型实参");
                return target;
            }
            if (!target.IsAccessibleOutsideContainer && !frontend.SameTypeDefinition(function.Container, target.Container))
            {
                diagnostics.Report("SHP1006", $"无法从 {function.Container} 访问私有函数 {target.FullName}。", invocation);
                return null;
            }
            return SelectMethodOverload(target, [target], invocation, explicitName, inferredValues, tupleElements, extensionReceiver);
        }
    }
}
