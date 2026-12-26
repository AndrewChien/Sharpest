using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private sealed record GenericMethod(FunctionSymbol Symbol, MethodDeclarationSyntax Syntax,
        IReadOnlyList<TypeParameterSymbol> Parameters);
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
        VariantTypeSymbol variant => ContainsTypeParameter(variant.ValueType) ||
            variant.ErrorType is { } error && ContainsTypeParameter(error),
        _ => false
    };

    private void CollectGenericMethod(MethodDeclarationSyntax syntax, NamedTypeSymbol owner)
    {
        if (!syntax.Modifiers.Any(SyntaxKind.StaticKeyword))
        {
            diagnostics.Report("SHP3038", "当前用户泛型方法需要 static；实例泛型方法与泛型类型尚未开放。", syntax);
            return;
        }
        var parameters = new List<TypeParameterSymbol>();
        foreach (var parameter in syntax.TypeParameterList!.Parameters)
        {
            var clauses = syntax.ConstraintClauses.Where(c => c.Name.Identifier.ValueText == parameter.Identifier.ValueText).ToArray();
            var constraint = TypeParameterConstraint.Any;
            if (clauses.Length == 1 && clauses[0].Constraints.Count == 1)
                constraint = clauses[0].Constraints[0] switch
                {
                    ClassOrStructConstraintSyntax c when c.ClassOrStructKeyword.IsKind(SyntaxKind.ClassKeyword) && c.QuestionToken.IsKind(SyntaxKind.None) => TypeParameterConstraint.Class,
                    ClassOrStructConstraintSyntax c when c.ClassOrStructKeyword.IsKind(SyntaxKind.StructKeyword) => TypeParameterConstraint.Struct,
                    TypeConstraintSyntax { Type: IdentifierNameSyntax name } when name.Identifier.Text == "unmanaged" => TypeParameterConstraint.Unmanaged,
                    _ => TypeParameterConstraint.Any
                };
            if (clauses.Length != 0 && constraint == TypeParameterConstraint.Any ||
                parameter.AttributeLists.Count != 0 || !parameter.VarianceKeyword.IsKind(SyntaxKind.None))
                diagnostics.Report("SHP3038", "当前泛型仅支持无约束或单一 class、struct、unmanaged 约束。", parameter);
            if (parameters.Any(p => p.Name == parameter.Identifier.ValueText))
                diagnostics.Report("SHP1003", "泛型类型参数名称重复。", parameter);
            else parameters.Add(new(parameter.Identifier.ValueText, constraint));
        }
        foreach (var clause in syntax.ConstraintClauses)
            if (!parameters.Any(p => p.Name == clause.Name.Identifier.ValueText))
                diagnostics.Report("SHP3038", "约束需要引用本方法的类型参数。", clause);
        if (diagnostics.HasErrors) return;
        activeTypeArguments = parameters.ToDictionary(p => p.Name, p => (TypeSymbol)p);
        try { CollectMethod(syntax, owner, new(null, parameters, syntax.Identifier.ValueText, 0)); }
        finally { activeTypeArguments = null; }
        if (!diagnostics.HasErrors)
        {
            var symbol = functions[Join(owner.FullName, syntax.Identifier.ValueText)];
            genericMethods.Add(symbol, new(symbol, syntax, parameters));
            timings?.RecordGenericDefinition(symbol.FullName);
        }
    }

    private HirFunction BindMethodBody(FunctionSymbol symbol, MethodDeclarationSyntax syntax)
    {
        var previous = activeTypeArguments;
        var depth = activeGenericDepth;
        var wasOpen = bindingOpenTemplate;
        var binding = genericBindings.GetValueOrDefault(symbol);
        bindingOpenTemplate = binding is { IsOpen: true };
        if (binding is not null)
        {
            var names = syntax.TypeParameterList!.Parameters.Select(p => p.Identifier.ValueText);
            activeTypeArguments = names.Zip(binding.Arguments).ToDictionary(p => p.First, p => p.Second);
            activeGenericDepth = binding.Depth;
        }
        using var timing = binding is { IsOpen: false } ? timings?.Measure($"frontend.generic-instance:{symbol.FullName}") : null;
        var start = timings is not null && binding is { IsOpen: false } ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
        try
        {
            var binder = new BodyBinder(this, diagnostics, symbol);
            return new(symbol, syntax.Body is not null ? binder.BindBlock(syntax.Body, newScope: false)
                : binder.BindExpressionBody(syntax.ExpressionBody!.Expression));
        }
        finally
        {
            if (timings is not null && binding is { IsOpen: false })
                timings.RecordGenericBinding(symbol, System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds);
            activeTypeArguments = previous; activeGenericDepth = depth; bindingOpenTemplate = wasOpen;
        }
    }

    private static bool IsUnmanaged(TypeSymbol type) => type switch
    {
        TypeParameterSymbol p => p.Constraint == TypeParameterConstraint.Unmanaged,
        EnumTypeSymbol => true,
        NamedTypeSymbol { IsStruct: true, IsRefLike: false } named => named.Fields.All(f => IsUnmanaged(f.Type)),
        _ => type == TypeSymbol.Int || type == TypeSymbol.Byte || type == TypeSymbol.Char || type == TypeSymbol.Bool
    };

    private FunctionSymbol? Instantiate(GenericMethod definition, IReadOnlyList<TypeSymbol> arguments, SyntaxNode site)
    {
        if (arguments.Count != definition.Parameters.Count)
        {
            diagnostics.Report("SHP3038", $"{definition.Symbol.FullName} 需要 {definition.Parameters.Count} 个类型实参。", site);
            return null;
        }
        var pending = new Stack<TypeSymbol>(arguments);
        for (var count = 0; pending.TryPop(out var type); count++)
        {
            if (count >= 256)
            {
                diagnostics.Report("SHP3039", "泛型实参的类型结构超过256个节点；请检查不断扩张的类型。", site);
                return null;
            }
            if (type is SequenceTypeSymbol sequence) pending.Push(sequence.ElementType);
            if (type is IteratorTypeSymbol iterator) pending.Push(iterator.ElementType);
            if (type is VariantTypeSymbol variant)
            {
                pending.Push(variant.ValueType);
                if (variant.ErrorType is { } error) pending.Push(error);
            }
        }
        for (var i = 0; i < arguments.Count; i++)
        {
            var argument = arguments[i];
            var valid = !argument.IsBorrowedValue && argument != TypeSymbol.Void && argument is not NamedTypeSymbol { IsStatic: true };
            valid &= definition.Parameters[i].Constraint switch
            {
                TypeParameterConstraint.Class => argument is NamedTypeSymbol { IsStruct: false, IsStatic: false } or StringTypeSymbol or ArrayTypeSymbol or ListTypeSymbol ||
                    argument is TypeParameterSymbol { Constraint: TypeParameterConstraint.Class },
                TypeParameterConstraint.Struct => argument is NamedTypeSymbol { IsStruct: true } or EnumTypeSymbol || IsUnmanaged(argument) ||
                    argument is TypeParameterSymbol { Constraint: TypeParameterConstraint.Struct },
                TypeParameterConstraint.Unmanaged => IsUnmanaged(argument),
                _ => true
            };
            if (!valid) diagnostics.Report("SHP3038", $"类型 {argument} 不满足 {definition.Parameters[i].Name} 的 {definition.Parameters[i].Constraint} 约束或不能用作类型实参。", site);
        }
        if (diagnostics.HasErrors) return null;
        var key = new GenericKey(definition, arguments);
        if (genericInstances.TryGetValue(key, out var existing))
            return RequestGenericBody(existing, definition, site) ? existing : null;
        if (activeGenericDepth >= 64 || genericInstances.Count >= 4096)
        {
            diagnostics.Report("SHP3039", "泛型实例化超过64层依赖或4096个实例；请检查类型不断扩张的递归调用。", site);
            return null;
        }
        var map = definition.Parameters.Zip(arguments).ToDictionary(p => p.First, p => p.Second);
        TypeSymbol Substitute(TypeSymbol type) => type switch
        {
            TypeParameterSymbol parameter => map.GetValueOrDefault(parameter) ?? parameter,
            ArrayTypeSymbol array => ArrayOf(Substitute(array.ElementType)),
            SpanTypeSymbol span => SpanOf(Substitute(span.ElementType), span.ReadOnly),
            ListTypeSymbol list => ListOf(Substitute(list.ElementType)),
            IteratorTypeSymbol iterator => IteratorOf(Substitute(iterator.ElementType)),
            VariantTypeSymbol variant => VariantOf(Substitute(variant.ValueType), variant.ErrorType is { } error ? Substitute(error) : null, variant.IsNullable),
            _ => type
        };
        var template = definition.Symbol;
        var name = template.Name + "<" + string.Join(",", arguments) + ">";
        var parameters = template.Parameters.Select(p => new VariableSymbol(nextVariable++, p.Name, Substitute(p.Type), p.Location, p.Mode)).ToArray();
        var symbol = new FunctionSymbol(functions.Count, name, template.Container, Substitute(template.ReturnType),
            parameters, template.Location, template.IsAccessibleOutsideContainer, template.ReturnMode)
            { NoInlining = template.NoInlining, TypeArguments = arguments, GenericTemplate = template };
        functions.Add($"<generic:{symbol.Id}>", symbol);
        genericInstances.Add(key, symbol);
        var binding = new GenericBinding(definition, arguments, name, activeGenericDepth + 1);
        genericBindings.Add(symbol, binding);
        return RequestGenericBody(symbol, definition, site) ? symbol : null;
    }

    private bool RequestGenericBody(FunctionSymbol symbol, GenericMethod definition, SyntaxNode site)
    {
        var binding = genericBindings[symbol];
        if (binding.IsOpen || bindingOpenTemplate || requestedGenericBodies.Contains(symbol)) return true;
        if (activeGenericDepth >= 64)
        {
            diagnostics.Report("SHP3039", "泛型实例化超过64层新实例依赖。", site);
            return false;
        }
        requestedGenericBodies.Add(symbol);
        genericBindings[symbol] = binding with { Depth = activeGenericDepth + 1 };
        declarations.Add((symbol, definition.Syntax));
        return true;
    }

    private sealed partial class BodyBinder
    {
        private FunctionSymbol? BindGenericTarget(FunctionSymbol target, GenericNameSyntax? explicitName,
            InvocationExpressionSyntax invocation, Dictionary<int, HirExpression> inferredValues)
        {
            if (!frontend.genericMethods.TryGetValue(target, out var definition))
            {
                if (explicitName is not null) frontend.Unsupported(explicitName, "非泛型方法的类型实参");
                return target;
            }
            if (explicitName is not null)
                return frontend.Instantiate(definition, explicitName.TypeArgumentList.Arguments.Select(t => frontend.BindType(t, false, function.Container)).ToArray(), invocation);
            var inferred = new Dictionary<TypeParameterSymbol, TypeSymbol>();
            var valid = true;
            var supplied = invocation.ArgumentList.Arguments;
            for (var index = 0; index < Math.Min(supplied.Count, target.Parameters.Count); index++)
            {
                var syntax = supplied[index].Expression;
                if (syntax.IsKind(SyntaxKind.DefaultLiteralExpression) || syntax.IsKind(SyntaxKind.NullLiteralExpression) || syntax is ImplicitObjectCreationExpressionSyntax)
                    continue;
                var value = BindExpression(syntax);
                inferredValues.Add(index, value);
                Infer(target.Parameters[index].Type, value.Type);
            }
            if (!valid || definition.Parameters.Any(p => !inferred.ContainsKey(p)))
            {
                diagnostics.Report("SHP3038", "无法从实参一致推断全部类型参数；请显式提供类型实参。", invocation);
                return null;
            }
            return frontend.Instantiate(definition, definition.Parameters.Select(p => inferred[p]).ToArray(), invocation);

            void Infer(TypeSymbol pattern, TypeSymbol actual)
            {
                if (pattern is TypeParameterSymbol parameter)
                {
                    if (inferred.TryGetValue(parameter, out var prior)) valid &= prior == actual;
                    else inferred.Add(parameter, actual);
                }
                else if (pattern is SequenceTypeSymbol sequence && actual is SequenceTypeSymbol input &&
                    pattern.GetType() == actual.GetType() &&
                    (pattern is not SpanTypeSymbol expectedSpan || actual is SpanTypeSymbol actualSpan && expectedSpan.ReadOnly == actualSpan.ReadOnly))
                    Infer(sequence.ElementType, input.ElementType);
                else if (pattern is IteratorTypeSymbol iterator && actual is IteratorTypeSymbol source) Infer(iterator.ElementType, source.ElementType);
                else if (pattern is VariantTypeSymbol variant && actual is VariantTypeSymbol value &&
                    variant.IsNullable == value.IsNullable && variant.IsOption == value.IsOption)
                {
                    Infer(variant.ValueType, value.ValueType);
                    if (variant.ErrorType is { } error) Infer(error, value.ErrorType!);
                }
            }
        }
    }
}
