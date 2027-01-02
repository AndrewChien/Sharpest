using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private readonly HashSet<NamedTypeSymbol> checkedPartialMethods = [];
    private readonly Dictionary<MethodDeclarationSyntax, MethodDeclarationSyntax?> partialMethodBodies = [];
    private readonly HashSet<MethodDeclarationSyntax> partialImplementations = [];

    private void PreparePartialMethods(NamedTypeSymbol owner)
    {
        owner = owner.GenericDefinition ?? owner;
        if (!checkedPartialMethods.Add(owner)) return;
        InTypeContext(owner, () =>
        {
            var parts = TypeMembers(owner).OfType<MethodDeclarationSyntax>()
                .Where(method => method.Modifiers.Any(SyntaxKind.PartialKeyword)).ToArray();
            var shapes = parts.ToDictionary(method => method, method => PartialMethodShape(method, owner));
            foreach (var method in parts)
            {
                if (owner.IsInterface || method.Parent is not TypeDeclarationSyntax type || !type.Modifiers.Any(SyntaxKind.PartialKeyword))
                    diagnostics.Report("SHP3071", "partial 方法需要位于 partial class、struct 或受支持的 record 中。", method);
                if (method.Body is not null || method.ExpressionBody is not null) partialImplementations.Add(method);
            }
            var used = new HashSet<MethodDeclarationSyntax>();
            foreach (var definition in parts.Where(method => !partialImplementations.Contains(method)))
            {
                var shape = shapes[definition];
                var matches = parts.Where(method => partialImplementations.Contains(method) &&
                    method.Identifier.ValueText == definition.Identifier.ValueText &&
                    SameMethodSignature(shape, shapes[method].Parameters, 0, shapes[method].TypeArguments)).ToArray();
                var implementation = matches.Length == 1 ? matches[0] : null;
                partialMethodBodies.Add(definition, implementation);
                if (matches.Length > 1 || implementation is not null && !used.Add(implementation))
                    diagnostics.Report("SHP3071", "partial 方法只能有一个定义声明和一个实现。", definition);
                if (implementation is null)
                {
                    if (matches.Length == 0 && !CanErasePartialMethod(definition, shape))
                        diagnostics.Report("SHP3071", "带显式访问修饰符、非 void 返回或 out 参数的 partial 方法必须提供实现。", definition);
                    continue;
                }
                var actual = shapes[implementation];
                if (!InterfaceMethodSignatureMatches(shape, actual) ||
                    definition.Modifiers.Any(SyntaxKind.StaticKeyword) != implementation.Modifiers.Any(SyntaxKind.StaticKeyword) ||
                    definition.Modifiers.Any(SyntaxKind.ReadOnlyKeyword) != implementation.Modifiers.Any(SyntaxKind.ReadOnlyKeyword) ||
                    definition.Modifiers.Any(SyntaxKind.UnsafeKeyword) != implementation.Modifiers.Any(SyntaxKind.UnsafeKeyword) ||
                    Access(definition) != Access(implementation) ||
                    !definition.ParameterList.Parameters.Zip(implementation.ParameterList.Parameters).All(pair =>
                        pair.First.Modifiers.Any(SyntaxKind.ThisKeyword) == pair.Second.Modifiers.Any(SyntaxKind.ThisKeyword)) ||
                    !PartialTupleNamesMatch(shape.ReturnType, actual.ReturnType) ||
                    !shape.Parameters.Zip(actual.Parameters).All(pair => PartialTupleNamesMatch(pair.First.Type, pair.Second.Type)) ||
                    !shape.Parameters.Zip(actual.Parameters).All(pair => pair.First.IsParams == pair.Second.IsParams && pair.First.IsScoped == pair.Second.IsScoped))
                    diagnostics.Report("SHP3071", "partial 方法定义与实现的类型、返回方式、参数模式、约束或修饰符不一致。", implementation);
            }
            foreach (var implementation in parts.Where(partialImplementations.Contains))
                if (!used.Contains(implementation))
                    diagnostics.Report("SHP3071", "partial 方法实现缺少唯一匹配的定义声明。", implementation);
        });

        static string Access(MethodDeclarationSyntax method) => string.Join(" ", method.Modifiers
            .Where(modifier => modifier.Kind() is SyntaxKind.PublicKeyword or SyntaxKind.InternalKeyword or SyntaxKind.PrivateKeyword)
            .Select(modifier => modifier.ValueText));
    }

    private FunctionSymbol PartialMethodShape(MethodDeclarationSyntax method, NamedTypeSymbol owner)
    {
        CheckModifiers(method.Modifiers, method, SyntaxKind.PublicKeyword, SyntaxKind.PrivateKeyword, SyntaxKind.InternalKeyword,
            SyntaxKind.StaticKeyword, SyntaxKind.ReadOnlyKeyword);
        if (method.ExplicitInterfaceSpecifier is not null) Unsupported(method, "partial 显式接口实现");
        if (method.TypeParameterList is null && method.ConstraintClauses.Count != 0)
            diagnostics.Report("SHP3038", "非泛型方法不能声明类型参数约束。", method);
        var parameters = method.TypeParameterList is null ? [] : CollectTypeParameters(method.TypeParameterList, method.ConstraintClauses);
        var previous = activeTypeArguments;
        var map = previous is null ? new Dictionary<string, TypeSymbol>() : new(previous);
        foreach (var parameter in parameters) map[parameter.Name] = parameter;
        activeTypeArguments = map;
        try
        {
            BindInterfaceConstraints(parameters, method.ConstraintClauses, owner.FullName);
            var result = method.ReturnType as RefTypeSyntax;
            var mode = result is null ? ParameterMode.Value : result.ReadOnlyKeyword.IsKind(SyntaxKind.ReadOnlyKeyword) ? ParameterMode.In : ParameterMode.Ref;
            var inputs = method.ParameterList.Parameters.Select((parameter, index) =>
            {
                var modifiers = parameter.Modifiers.Where(modifier => modifier.Kind() is not
                    (SyntaxKind.ThisKeyword or SyntaxKind.ParamsKeyword or SyntaxKind.ScopedKeyword)).ToArray();
                var passing = modifiers.Length == 1 && modifiers[0].IsKind(SyntaxKind.OutKeyword) ? ParameterMode.Out
                    : modifiers.Length == 1 && modifiers[0].IsKind(SyntaxKind.RefKeyword) ? ParameterMode.Ref
                    : modifiers.Length == 1 && modifiers[0].IsKind(SyntaxKind.InKeyword) ? ParameterMode.In : ParameterMode.Value;
                var type = BindType(parameter.Type!, false, owner.FullName);
                if (parameter.AttributeLists.Count != 0 || modifiers.Length != 0 && passing == ParameterMode.Value)
                    Unsupported(parameter, "partial 方法参数属性或修饰符");
                if (parameter.Modifiers.Any(SyntaxKind.ThisKeyword) &&
                    (index != 0 || parameter.Modifiers.Count(modifier => modifier.IsKind(SyntaxKind.ThisKeyword)) != 1 ||
                        passing == ParameterMode.Out || parameter.Default is not null))
                    diagnostics.Report("SHP3054", "扩展接收者只允许首个非可选的按值、in 或 ref 参数。", parameter);
                return new VariableSymbol(index, parameter.Identifier.ValueText, type, SourceLocation.At(parameter), passing)
                    { IsParams = BindParamsModifier(parameter, type), IsScoped = BindScopedModifier(parameter, type, passing) };
            }).ToArray();
            var symbol = new FunctionSymbol(-1, method.Identifier.ValueText, owner.FullName,
                BindType(result?.Type ?? method.ReturnType, result is null, owner.FullName), inputs, SourceLocation.At(method), ReturnMode: mode)
                { TypeArguments = parameters };
            if ((symbol.ReturnType != TypeSymbol.Void || symbol.ReturnMode != ParameterMode.Value || inputs.Any(input => input.Mode == ParameterMode.Out)) &&
                !method.Modifiers.Any(modifier => modifier.Kind() is SyntaxKind.PublicKeyword or SyntaxKind.InternalKeyword or SyntaxKind.PrivateKeyword))
                diagnostics.Report("SHP3071", "非 void 返回、引用返回或 out 参数的 partial 方法必须声明显式访问修饰符。", method);
            if (method.Body is not null || method.ExpressionBody is not null)
            {
                // Implementation defaults do not change the callable declaration,
                // but still bind in their own lexical and generic environment.
                var binder = new BodyBinder(this, diagnostics, symbol);
                bool optionalSeen = false;
                foreach (var (syntax, input) in method.ParameterList.Parameters.Zip(inputs))
                {
                    if (syntax.Default is { } fallback)
                    {
                        optionalSeen = true;
                        if (input.Mode is ParameterMode.Ref or ParameterMode.Out)
                            diagnostics.Report("SHP3050", "ref/out 参数不能声明默认值。", syntax);
                        _ = binder.BindParameterDefault(input.Type, fallback.Value);
                    }
                    else if (optionalSeen && !input.IsParams)
                        diagnostics.Report("SHP3050", "必需参数不能出现在可选参数之后。", syntax);
                }
                if (inputs.Select(input => input.Name).Distinct().Count() != inputs.Length)
                    diagnostics.Report("SHP1003", "partial 方法实现的参数名称重复。", method);
            }
            return symbol;
        }
        finally { activeTypeArguments = previous; }
    }

    // Signature identity ignores tuple names; partial declarations must retain them.
    private static bool PartialTupleNamesMatch(TypeSymbol left, TypeSymbol right) => (left, right) switch
    {
        (NamedTypeSymbol a, NamedTypeSymbol b) =>
            (a.TupleNames is null || b.TupleNames is not null && a.TupleNames.SequenceEqual(b.TupleNames)) &&
            a.TypeArguments.Zip(b.TypeArguments).All(pair => PartialTupleNamesMatch(pair.First, pair.Second)),
        (DelegateTypeSymbol a, DelegateTypeSymbol b) => a.TypeArguments.Zip(b.TypeArguments).All(pair => PartialTupleNamesMatch(pair.First, pair.Second)),
        (SequenceTypeSymbol a, SequenceTypeSymbol b) => PartialTupleNamesMatch(a.ElementType, b.ElementType),
        (IteratorTypeSymbol a, IteratorTypeSymbol b) => PartialTupleNamesMatch(a.ElementType, b.ElementType),
        (VariantTypeSymbol a, VariantTypeSymbol b) => PartialTupleNamesMatch(a.ValueType, b.ValueType) &&
            (a.ErrorType is null || b.ErrorType is not null && PartialTupleNamesMatch(a.ErrorType, b.ErrorType)),
        _ => true
    };

    private static bool CanErasePartialMethod(MethodDeclarationSyntax method, FunctionSymbol shape) =>
        shape.ReturnType == TypeSymbol.Void && shape.ReturnMode == ParameterMode.Value &&
        !method.Modifiers.Any(modifier => modifier.Kind() is SyntaxKind.PublicKeyword or SyntaxKind.InternalKeyword or SyntaxKind.PrivateKeyword) &&
        shape.Parameters.All(parameter => parameter.Mode != ParameterMode.Out);

    private bool IsErasedPartial(MethodDeclarationSyntax syntax) =>
        partialMethodBodies.TryGetValue(syntax, out var implementation) && implementation is null;

    private sealed partial class BodyBinder
    {
        public void UsePartialParameterNames(MethodDeclarationSyntax implementation)
        {
            scope.Locals.Clear();
            if (function.Receiver is { } receiver) scope.Locals.Add("this", receiver);
            var offset = function.Receiver is null ? 0 : 1;
            foreach (var (syntax, parameter) in implementation.ParameterList.Parameters.Zip(function.Parameters.Skip(offset)))
                scope.Locals.TryAdd(syntax.Identifier.ValueText, parameter);
        }
    }
}
