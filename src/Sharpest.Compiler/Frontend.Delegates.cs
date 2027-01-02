using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private readonly List<(DelegateTypeSymbol Type, DelegateDeclarationSyntax Syntax, string Container)> delegateDeclarations = [];
    private readonly List<DelegateTypeSymbol> builtinDelegates = [];
    private readonly List<HirFunction> nestedFunctions = [];
    private sealed record GenericDelegate(DelegateTypeSymbol Symbol, DelegateDeclarationSyntax Syntax,
        string Container, IReadOnlyList<TypeParameterSymbol> Parameters);
    private sealed record GenericDelegateKey(GenericDelegate Definition, IReadOnlyList<TypeSymbol> Arguments);
    private sealed class GenericDelegateKeyComparer : IEqualityComparer<GenericDelegateKey>
    {
        public bool Equals(GenericDelegateKey? left, GenericDelegateKey? right) => left is not null && right is not null &&
            ReferenceEquals(left.Definition, right.Definition) && left.Arguments.SequenceEqual(right.Arguments);
        public int GetHashCode(GenericDelegateKey key)
        {
            var hash = new HashCode(); hash.Add(key.Definition);
            foreach (var argument in key.Arguments) hash.Add(argument);
            return hash.ToHashCode();
        }
    }
    private readonly Dictionary<DelegateTypeSymbol, GenericDelegate> genericDelegates = [];
    private readonly Dictionary<GenericDelegateKey, DelegateTypeSymbol> genericDelegateInstances = new(new GenericDelegateKeyComparer());
    private readonly HashSet<DelegateTypeSymbol> boundDelegateSignatures = [];
    private readonly HashSet<DelegateTypeSymbol> boundDelegateConstraints = [];
    private int genericDelegateDepth;

    private void CollectDelegate(DelegateDeclarationSyntax syntax, string container)
    {
        if (syntax.AttributeLists.SelectMany(list => list.Attributes).Any(attribute => !IsBorrowedFromAttribute(syntax, attribute)) ||
            syntax.Parent is TypeDeclarationSyntax { TypeParameterList: not null })
            diagnostics.Report("SHP3058", "委托仅支持 BorrowedFrom 来源属性，泛型类型内的委托声明尚未开放。", syntax);
        CheckModifiers(syntax.Modifiers, syntax, SyntaxKind.PublicKeyword, SyntaxKind.InternalKeyword, SyntaxKind.PrivateKeyword);
        if (syntax.TypeParameterList is null && syntax.ConstraintClauses.Count != 0)
            diagnostics.Report("SHP3038", "非泛型委托不能声明类型参数约束。", syntax);
        var parameters = syntax.TypeParameterList is null ? [] : CollectTypeParameters(syntax.TypeParameterList, syntax.ConstraintClauses);
        var name = syntax.Identifier.ValueText;
        var type = new DelegateTypeSymbol(name, Join(container, name) +
            (parameters.Count == 0 ? "" : "<" + string.Join(",", parameters) + ">"))
        {
            TypeArguments = parameters,
            Owner = syntax.Parent is TypeDeclarationSyntax ? container : null,
            IsAccessibleOutsideOwner = syntax.Modifiers.Any(SyntaxKind.PublicKeyword) || syntax.Modifiers.Any(SyntaxKind.InternalKeyword)
        };
        var key = Join(container, name) + (parameters.Count == 0 ? "" : "`" + parameters.Count);
        if (!types.TryAdd(key, type)) diagnostics.Report("SHP1003", "重复的委托类型。", syntax);
        else
        {
            delegateDeclarations.Add((type, syntax, container));
            if (parameters.Count != 0)
            {
                var definition = new GenericDelegate(type, syntax, container, parameters);
                genericDelegates.Add(type, definition);
                genericDelegateInstances.Add(new(definition, parameters), type);
            }
        }
    }

    private void BindDelegateSignatures()
    {
        foreach (var (type, syntax, container) in delegateDeclarations)
            BindDelegateSignature(type, syntax, container);
    }

    private void BindDelegateConstraints(GenericDelegate definition)
    {
        if (!boundDelegateConstraints.Add(definition.Symbol)) return;
        var previous = activeTypeArguments;
        activeTypeArguments = definition.Parameters.ToDictionary(p => p.Name, p => (TypeSymbol)p);
        try { BindInterfaceConstraints(definition.Parameters, definition.Syntax.ConstraintClauses, definition.Container); }
        finally { activeTypeArguments = previous; }
    }

    private void BindDelegateSignature(DelegateTypeSymbol type, DelegateDeclarationSyntax syntax, string container)
    {
        if (!boundDelegateSignatures.Add(type)) return;
        var previous = activeTypeArguments;
        if (genericDelegates.GetValueOrDefault(type.GenericDefinition ?? type) is { } definition)
        {
            BindDelegateConstraints(definition);
            activeTypeArguments = definition.Parameters.Zip(type.TypeArguments).ToDictionary(p => p.First.Name, p => p.Second);
        }
        try
        {
            var reference = syntax.ReturnType as RefTypeSyntax;
            var returnMode = reference is null ? ParameterMode.Value : reference.ReadOnlyKeyword.IsKind(SyntaxKind.ReadOnlyKeyword)
                ? ParameterMode.In : ParameterMode.Ref;
            var result = BindType(reference?.Type ?? syntax.ReturnType, reference is null, container);
            if (result.IsBorrowedValue && returnMode != ParameterMode.Value)
                diagnostics.Report("SHP3013", "视图按值返回；ref 视图句柄返回尚未开放。", syntax.ReturnType);
            var parameters = new List<VariableSymbol>();
            var optionalSeen = false;
            foreach (var parameter in syntax.ParameterList.Parameters)
            {
                var mode = DelegateParameterMode(parameter);
                var parameterType = BindType(parameter.Type!, false, container);
                if (parameter.AttributeLists.Count != 0 ||
                    parameter.Modifiers.Any(m => !m.IsKind(SyntaxKind.InKeyword) && !m.IsKind(SyntaxKind.RefKeyword) && !m.IsKind(SyntaxKind.OutKeyword) && !m.IsKind(SyntaxKind.ParamsKeyword) && !m.IsKind(SyntaxKind.ScopedKeyword)) ||
                    parameter.Modifiers.Count(m => !m.IsKind(SyntaxKind.ScopedKeyword)) > 1 || parameterType.IsBorrowedValue && mode != ParameterMode.Value)
                    diagnostics.Report("SHP3058", "委托形参支持按值和 in/ref/out，不支持属性、其他修饰符或借用视图句柄的 in/ref/out。", parameter);
                if (parameter.Default is not null)
                {
                    optionalSeen = true;
                    if (mode is ParameterMode.Ref or ParameterMode.Out)
                        diagnostics.Report("SHP3050", "ref/out 参数不能声明默认值。", parameter);
                }
                else if (optionalSeen && !parameter.Modifiers.Any(SyntaxKind.ParamsKeyword))
                    diagnostics.Report("SHP3050", "必需参数不能出现在可选参数之后。", parameter);
                if (parameters.Any(p => p.Name == parameter.Identifier.ValueText)) diagnostics.Report("SHP1003", "委托形参名称重复。", parameter);
                parameters.Add(new(nextVariable++, parameter.Identifier.ValueText, parameterType, SourceLocation.At(parameter), mode) { IsParams = BindParamsModifier(parameter, parameterType), IsScoped = BindScopedModifier(parameter, parameterType, mode) });
            }
            type.Invoke = new(functions.Count, "Invoke", type.FullName, result, parameters, SourceLocation.At(syntax), true, returnMode)
                { IsDelegateInvoke = true, TypeArguments = type.TypeArguments };
            if (optionalSeen) optionalMethods.Add(type.Invoke, (syntax.ParameterList, null));
            BindBorrowContract(type.Invoke, syntax);
            functions.Add(type.Invoke.FullName + "#" + functions.Count, type.Invoke);
        }
        finally { activeTypeArguments = previous; }
    }

    private DelegateTypeSymbol InstantiateDelegate(GenericDelegate definition, IReadOnlyList<TypeSymbol> arguments, SyntaxNode site)
    {
        BindDelegateConstraints(definition);
        if (!CheckGenericArguments(definition.Parameters, arguments, definition.Symbol.FullName, site)) return definition.Symbol;
        var key = new GenericDelegateKey(definition, arguments);
        if (genericDelegateInstances.TryGetValue(key, out var existing)) return existing;
        if (genericDelegateDepth >= 64 || genericDelegateInstances.Count >= 4096)
        {
            diagnostics.Report("SHP3039", "泛型委托超过64层新实例依赖或4096个实例；请检查不断扩张的签名。", site);
            return definition.Symbol;
        }
        var template = definition.Symbol;
        var fullName = Join(definition.Container, template.Name) + "<" + string.Join(",", arguments) + ">";
        if (arguments.Any(ContainsTypeParameter)) fullName += "#" + types.Count;
        var type = new DelegateTypeSymbol(template.Name, fullName)
        {
            TypeArguments = arguments, GenericDefinition = template, Owner = template.Owner,
            IsAccessibleOutsideOwner = template.IsAccessibleOutsideOwner
        };
        genericDelegateInstances.Add(key, type);
        types.Add(fullName, type);
        genericDelegateDepth++;
        try { BindDelegateSignature(type, definition.Syntax, definition.Container); }
        finally { genericDelegateDepth--; }
        return type;
    }

    private static bool SameDelegateDefinition(DelegateTypeSymbol left, DelegateTypeSymbol right) =>
        left.IsSynthesized || right.IsSynthesized
            ? left.IsSynthesized && right.IsSynthesized && (left.Invoke.ReturnType == TypeSymbol.Void) == (right.Invoke.ReturnType == TypeSymbol.Void) &&
                left.Invoke.Parameters.Select(parameter => (parameter.Mode, parameter.IsParams, parameter.IsScoped)).SequenceEqual(right.Invoke.Parameters.Select(parameter => (parameter.Mode, parameter.IsParams, parameter.IsScoped))) &&
                SameNaturalDefaults(left.ParameterDefaults, right.ParameterDefaults)
            : left.IsBuiltin && right.IsBuiltin
            ? left.IsPredicate == right.IsPredicate && left.IsConverter == right.IsConverter && left.IsComparison == right.IsComparison && (left.Invoke.ReturnType == TypeSymbol.Void) == (right.Invoke.ReturnType == TypeSymbol.Void) && left.TypeArguments.Count == right.TypeArguments.Count
            : !left.IsBuiltin && !right.IsBuiltin && (left.GenericDefinition ?? left) == (right.GenericDefinition ?? right);

    private DelegateTypeSymbol BuiltinDelegate(bool action, IReadOnlyList<TypeSymbol> arguments, SourceLocation location, bool predicate = false, bool converter = false, bool comparison = false)
    {
        if (arguments.Count > (action ? 16 : 17))
            diagnostics.Report("SHP3058", "Action 最多接受 16 个类型实参，Func 最多接受 17 个类型实参。", location);
        var existing = builtinDelegates.FirstOrDefault(d => d.IsPredicate == predicate && d.IsConverter == converter && d.IsComparison == comparison && (d.Invoke.ReturnType == TypeSymbol.Void) == action && d.TypeArguments.SequenceEqual(arguments));
        if (existing is not null) return existing;
        var name = (comparison ? "Comparison" : converter ? "Converter" : predicate ? "Predicate" : action ? "Action" : "Func") + (arguments.Count == 0 ? "" : "<" + string.Join(",", arguments) + ">");
        var type = new DelegateTypeSymbol(name, "System." + name) { IsBuiltin = true, IsPredicate = predicate, IsConverter = converter, IsComparison = comparison, TypeArguments = arguments };
        IReadOnlyList<TypeSymbol> parameterTypes = comparison ? [arguments[0], arguments[0]] : action || predicate ? arguments : arguments.Take(arguments.Count - 1).ToArray();
        var result = comparison ? TypeSymbol.Int : predicate ? TypeSymbol.Bool : action ? TypeSymbol.Void : arguments[^1];
        if (result.IsBorrowedValue)
            diagnostics.Report("SHP3058", "Func／Converter 的借用返回尚未开放，请使用声明 BorrowedFrom 来源契约的用户委托。", location);
        type.Invoke = new(functions.Count, "Invoke", type.FullName, result,
            parameterTypes.Select((p, i) => new VariableSymbol(nextVariable++, comparison ? i == 0 ? "x" : "y" : converter ? "input" : predicate ? "obj" : "arg" + (i + 1), p, location)).ToArray(), location, true)
            { IsDelegateInvoke = true };
        functions.Add(type.Invoke.FullName + "#" + functions.Count, type.Invoke);
        builtinDelegates.Add(type);
        return type;
    }

    private static ParameterMode DelegateParameterMode(ParameterSyntax syntax) => syntax.Modifiers.Any(SyntaxKind.RefKeyword)
        ? ParameterMode.Ref : syntax.Modifiers.Any(SyntaxKind.OutKeyword) ? ParameterMode.Out
        : syntax.Modifiers.Any(SyntaxKind.InKeyword) ? ParameterMode.In : ParameterMode.Value;

    private sealed partial class BodyBinder
    {
        private int captureFloor = -1;

        private bool NeedsDelegateTarget(ExpressionSyntax syntax) => WithoutParentheses(syntax) switch
        {
            AnonymousFunctionExpressionSyntax or GenericNameSyntax => true,
            IdentifierNameSyntax id => scope.LookupFunction(id.Identifier.ValueText) is not null || scope.Lookup(id.Identifier.ValueText) is null && ImplicitField(id.Identifier.ValueText) is null &&
                !frontend.instanceProperties.ContainsKey(Join(function.Container, id.Identifier.ValueText)) &&
                !frontend.staticProperties.ContainsKey(Join(function.Container, id.Identifier.ValueText)),
            MemberAccessExpressionSyntax member => !IsValueReceiver(member) || IsStaticConstraintMethodGroup(member),
            _ => false
        };

        private bool IsStaticConstraintMethodGroup(MemberAccessExpressionSyntax member)
        {
            if (member.Expression is not IdentifierNameSyntax name || IsValueReceiver(name)) return false;
            var type = frontend.activeTypeArguments?.GetValueOrDefault(name.Identifier.ValueText);
            return type is TypeParameterSymbol parameter
                ? InterfaceClosure(parameter.Interfaces).Any(contract => frontend.methodGroups.GetValueOrDefault(
                    Join(contract.FullName, member.Name.Identifier.ValueText))?.Any(method => method.Receiver is null) == true)
                : type is NamedTypeSymbol && frontend.constraintCallBindings.TryGetValue(member, out var binding) &&
                    binding.Contract.Receiver is null && !binding.Contract.Name.StartsWith("<get_", StringComparison.Ordinal);
        }

        private bool Captures(VariableSymbol variable, SyntaxNode syntax)
        {
            if (captureScope?.Lookup(variable.Name) != variable && (captureFloor < 0 || variable.Id >= captureFloor)) return false;
            diagnostics.Report("SHP3058", "当前匿名函数／局部函数不能捕获外部普通局部、参数或接收者；请显式传参。", syntax);
            return true;
        }

        private bool MatchesLambdaReturnSignature(AnonymousFunctionExpressionSyntax syntax, DelegateTypeSymbol type)
        {
            if (syntax is not ParenthesizedLambdaExpressionSyntax { ReturnType: { } returnType }) return true;
            var reference = returnType as RefTypeSyntax;
            var mode = reference is null ? ParameterMode.Value : reference.ReadOnlyKeyword.IsKind(SyntaxKind.ReadOnlyKeyword)
                ? ParameterMode.In : ParameterMode.Ref;
            return mode == type.Invoke.ReturnMode &&
                frontend.BindType(reference?.Type ?? returnType, reference is null, function.Container) == type.Invoke.ReturnType;
        }

        private HirExpression BindLambda(AnonymousFunctionExpressionSyntax syntax, DelegateTypeSymbol? type)
        {
            var location = SourceLocation.At(syntax);
            if (type is null)
            {
                diagnostics.Report("SHP3058", "匿名函数需要可用的委托目标；自然类型需要完整参数列表、明确形参类型、受支持的传递方式及非借用按值结果。", syntax);
                return new HirConstant(0, TypeSymbol.Int, location);
            }
            if (syntax.Modifiers.Any(m => !m.IsKind(SyntaxKind.StaticKeyword)) || syntax is LambdaExpressionSyntax { AttributeLists.Count: > 0 })
                diagnostics.Report("SHP3058", "当前匿名函数支持同步、无捕获函数体，不支持 async 或属性。", syntax);
            var supplied = AnonymousParameters(syntax);
            if (supplied is null ? type.Invoke.Parameters.Any(parameter => parameter.Mode == ParameterMode.Out)
                : supplied.Length != type.Invoke.Parameters.Count)
            {
                diagnostics.Report("SHP1004", "匿名函数参数列表与委托签名不同；省略参数列表不能匹配 out 形参。", syntax);
                return new HirConstant(0, TypeSymbol.Int, location);
            }
            if (!MatchesLambdaReturnSignature(syntax, type))
                diagnostics.Report("SHP1004", "lambda 返回类型或传递方式与委托签名不同。", ((ParenthesizedLambdaExpressionSyntax)syntax).ReturnType!);
            lambdaInputs.TryGetValue(syntax, out var prepared);
            var floor = frontend.nextVariable;
            var parameters = supplied is null ? type.Invoke.Parameters.Select((parameter, index) =>
                new VariableSymbol(frontend.nextVariable++, "<ignored" + index + ">", parameter.Type, location, parameter.Mode) { IsScoped = parameter.IsScoped }).ToArray()
                : supplied.Select((p, i) =>
            {
                var expected = type.Invoke.Parameters[i];
                if (p.AttributeLists.Count != 0 ||
                    p.Modifiers.Count(m => !m.IsKind(SyntaxKind.ScopedKeyword)) > 1 || p.Modifiers.Any(m => !m.IsKind(SyntaxKind.InKeyword) && !m.IsKind(SyntaxKind.RefKeyword) && !m.IsKind(SyntaxKind.OutKeyword) && !m.IsKind(SyntaxKind.ParamsKeyword) && !m.IsKind(SyntaxKind.ScopedKeyword)) ||
                    p.Type is not null && frontend.BindType(p.Type, false, function.Container) != expected.Type ||
                    DelegateParameterMode(p) != expected.Mode || expected.IsScoped && !LambdaParameterScope(p, expected))
                    diagnostics.Report("SHP1004", "lambda 参数类型或传递方式与委托签名不同。", p);
                if (scope.Declares(p.Identifier.ValueText))
                    diagnostics.Report("SHP1003", "lambda 参数不能遮蔽外部局部或参数。", p);
                return prepared?.Parameters[i] ?? new VariableSymbol(frontend.nextVariable++, p.Identifier.ValueText, expected.Type, SourceLocation.At(p), expected.Mode) { IsScoped = LambdaParameterScope(p, expected) };
            }).ToArray();
            if (supplied is not null) GetLambdaDefaults(syntax, supplied, parameters);
            var symbol = new FunctionSymbol(frontend.functions.Count, "<lambda" + frontend.functions.Count + ">", function.Container,
                type.Invoke.ReturnType, parameters, location, ReturnMode: type.Invoke.ReturnMode);
            symbol.BorrowReturnContracts.Add(type.Invoke);
            frontend.functions.Add(symbol.FullName, symbol);
            if (frontend.genericBindings.TryGetValue(function, out var binding)) frontend.genericBindings.Add(symbol, binding);
            var binder = prepared?.Binder ?? CreateAnonymousBinder(symbol, floor, syntax);
            foreach (var parameter in parameters)
                if (prepared is null ? !binder.scope.Locals.TryAdd(parameter.Name, parameter) : parameters.Count(p => p.Name == parameter.Name) > 1)
                    diagnostics.Report("SHP1003", "lambda 参数名称重复。", syntax);
            HirBlock body;
            if (prepared is not null) body = binder.CompleteLambdaInput(syntax, symbol, prepared);
            else if (syntax.Body is BlockSyntax block) body = binder.BindBlock(block, false);
            else if (symbol.ReturnType == TypeSymbol.Void) body = binder.BindVoidExpressionBody((ExpressionSyntax)syntax.Body);
            else body = binder.BindExpressionBody((ExpressionSyntax)syntax.Body);
            binder.PopScope();
            frontend.nestedFunctions.Add(new(symbol, body));
            return new HirFunctionAddress(type, symbol, location);
        }

        private sealed record MethodGroupInput(FunctionSymbol? Target, GenericNameSyntax? Arguments,
            bool Rebound, HirExpression? Value = null, List<FunctionSymbol>? Candidates = null);
        private readonly Dictionary<ExpressionSyntax, MethodGroupInput?> methodGroupInputs = [];

        private MethodGroupInput? GetMethodGroupInput(ExpressionSyntax syntax)
        {
            if (methodGroupInputs.TryGetValue(syntax, out var existing)) return existing;
            var input = FindMethodGroupInput(syntax);
            methodGroupInputs.Add(syntax, input);
            return input;
        }

        private MethodGroupInput? FindMethodGroupInput(ExpressionSyntax syntax)
        {
            if (syntax is SimpleNameSyntax localName && scope.LookupFunction(localName.Identifier.ValueText) is { } local &&
                CapturesLocalFunction(local, localName)) return null;
            if (syntax is SimpleNameSyntax id && scope.LookupFunction(id.Identifier.ValueText) is null &&
                (scope.Lookup(id.Identifier.ValueText) is not null || ImplicitField(id.Identifier.ValueText) is not null)) return null;
            var name = syntax is GenericNameSyntax generic ? generic.Identifier.ValueText : QualifiedName(syntax);
            FunctionSymbol? target = null;
            var constrainedRebind = false;
            List<FunctionSymbol>? importedCandidates = null;
            GenericNameSyntax? explicitArguments = syntax as GenericNameSyntax;
            if (syntax is MemberAccessExpressionSyntax member)
            {
                if (IsValueReceiver(member.Expression)) return null;
                explicitArguments = member.Name as GenericNameSyntax;
                if (ResolveStaticConstraintMember(syntax, syntax, out var constrained, out constrainedRebind, getter: null))
                {
                    target = constrained;
                    if (target?.Name.StartsWith("<get_", StringComparison.Ordinal) == true) return new(null, explicitArguments, constrainedRebind, ReadStaticProperty(target, syntax));
                }
                else if (frontend.ResolveType(member.Expression.ToString(), function.Container, member.Expression) is NamedTypeSymbol owner)
                {
                    if (owner.IsInterface)
                    {
                        diagnostics.Report("SHP3040", "静态抽象接口方法组只能通过受接口约束的类型参数取得。", syntax);
                        return null;
                    }
                    target = frontend.functions.GetValueOrDefault(Join(owner.FullName, member.Name.Identifier.ValueText));
                }
            }
            else if (name is not null)
            {
                var last = function.Container.LastIndexOf('.');
                target = scope.LookupFunction(name) ?? frontend.functions.GetValueOrDefault(Join(function.Container, name)) ??
                    frontend.functions.GetValueOrDefault(Join(last < 0 ? "" : function.Container[..last], name)) ?? frontend.functions.GetValueOrDefault(name);
                if (target is null && syntax is SimpleNameSyntax imported)
                {
                    importedCandidates = ImportedStaticMethods(imported);
                    target = importedCandidates.FirstOrDefault();
                }
            }
            return new(target, explicitArguments, constrainedRebind, Candidates: importedCandidates);
        }

        private HirExpression? BindMethodGroup(ExpressionSyntax syntax, DelegateTypeSymbol type)
        {
            if (GetMethodGroupInput(syntax) is not { } input) return null;
            if (input.Value is { } value) return value;
            var target = input.Target;
            var explicitArguments = input.Arguments;
            var constrainedRebind = input.Rebound;
            if (!constrainedRebind && target is not null && MethodGroupOverloads(target, syntax) is not null)
            {
                target = SelectMethodGroupOverload(target, type, syntax, explicitArguments);
                explicitArguments = null;
            }
            if (target is null) return null;
            if (input.Candidates is not null && frontend.interfaceMethods.Contains(target.GenericTemplate ?? target))
            {
                diagnostics.Report("SHP3040", "静态抽象接口方法组只能通过受接口约束的类型参数取得。", syntax);
                return new HirConstant(0, TypeSymbol.Int, SourceLocation.At(syntax));
            }
            if (!constrainedRebind && frontend.genericMethods.TryGetValue(target, out var definition))
            {
                TypeSymbol[] arguments;
                if (explicitArguments is null)
                {
                    var inferred = new Dictionary<TypeParameterSymbol, TypeSymbol>();
                    var valid = target.Parameters.Count == type.Invoke.Parameters.Count;
                    for (var i = 0; i < Math.Min(target.Parameters.Count, type.Invoke.Parameters.Count); i++)
                        valid &= InferTypeArguments(target.Parameters[i].Type, type.Invoke.Parameters[i].Type, definition.Parameters, inferred);
                    if (!valid || definition.Parameters.Any(p => !inferred.ContainsKey(p)))
                    {
                        diagnostics.Report("SHP3038", "无法从目标委托的形参类型一致推断全部方法类型参数；请显式提供类型实参。", syntax);
                        return new HirFunctionAddress(type, target, SourceLocation.At(syntax));
                    }
                    arguments = definition.Parameters.Select(p => inferred[p]).ToArray();
                }
                else arguments = explicitArguments.TypeArgumentList.Arguments.Select(a => frontend.BindType(a, false, function.Container)).ToArray();
                if (arguments.Length != definition.Parameters.Count)
                    diagnostics.Report("SHP1004", "泛型方法组的类型实参数量错误。", syntax);
                else target = frontend.Instantiate(definition, arguments, syntax) ?? target;
            }
            else if (!constrainedRebind && explicitArguments is not null) diagnostics.Report("SHP1004", "非泛型方法组不能提供类型实参。", syntax);
            if (target.NativeImport is not null)
            {
                diagnostics.Report("SHP3072", "原生导入当前只支持直接调用；请提供显式 unsafe 包装方法再取得委托。", syntax);
                return new HirConstant(0, TypeSymbol.Int, SourceLocation.At(syntax));
            }
            if (target.IsErasedPartial)
            {
                diagnostics.Report("SHP3071", "没有实现的 partial 方法不能转换为委托。", syntax);
                return new HirConstant(0, TypeSymbol.Int, SourceLocation.At(syntax));
            }
            if (frontend.IsArrayAlgorithm(target))
            {
                var name = frontend.ArrayAlgorithmDeclaration(target)!.Identifier.ValueText;
                diagnostics.Report("SHP3058", $"Array.{name} 暂只支持直接调用；委托的按值数组参数不能表达保留调用者所有权的临时借用。", syntax);
                return new HirConstant(0, TypeSymbol.Int, SourceLocation.At(syntax));
            }
            if (!CompatibleParameterScopes(target, type.Invoke) || target.Receiver is not null || target.ReturnMode != type.Invoke.ReturnMode || target.ReturnType != type.Invoke.ReturnType ||
                !target.Parameters.Select(p => (p.Type, p.Mode)).SequenceEqual(type.Invoke.Parameters.Select(p => (p.Type, p.Mode))))
                diagnostics.Report("SHP3058", "方法组需要签名及返回方式完全相同的 static 方法；实例捕获与变体尚未开放。", syntax);
            if (!target.BorrowReturnContracts.Contains(type.Invoke)) target.BorrowReturnContracts.Add(type.Invoke);
            if (!target.IsAccessibleOutsideContainer && target.Container != function.Container)
                diagnostics.Report("SHP1006", "不能取得不可访问的方法组。", syntax);
            RecordConstraintBinding(target, syntax);
            return new HirFunctionAddress(type, target, SourceLocation.At(syntax));
        }

        private HirExpression? BindDelegateCall(InvocationExpressionSyntax syntax, HirExpression? receiver)
        {
            var expression = syntax.Expression;
            HirExpression? callable = null;
            if (expression is IdentifierNameSyntax id)
            {
                if (scope.LookupFunction(id.Identifier.ValueText) is not null) return null;
                if (scope.Lookup(id.Identifier.ValueText) is { } variable && Captures(variable, id)) return new HirConstant(0, TypeSymbol.Int, SourceLocation.At(id));
                if (scope.Lookup(id.Identifier.ValueText)?.Type is DelegateTypeSymbol || ImplicitField(id.Identifier.ValueText)?.Type is DelegateTypeSymbol ||
                    frontend.instanceProperties.GetValueOrDefault(Join(function.Container, id.Identifier.ValueText))?.ReturnType is DelegateTypeSymbol ||
                    frontend.staticProperties.GetValueOrDefault(Join(function.Container, id.Identifier.ValueText))?.ReturnType is DelegateTypeSymbol)
                    callable = BindExpression(expression);
                else if (scope.Lookup(id.Identifier.ValueText) is null && ImplicitField(id.Identifier.ValueText) is null &&
                    ImportedStaticGetter(id, invocation: true) is { ReturnType: DelegateTypeSymbol } importedGetter)
                    callable = ReadStaticProperty(importedGetter, id);
            }
            else if (receiver?.Type is DelegateTypeSymbol && CalledMember(syntax) is IdentifierNameSyntax { Identifier.ValueText: "Invoke" }) callable = receiver;
            else if (receiver?.Type is VariantTypeSymbol { IsNullable: true, ValueType: DelegateTypeSymbol } &&
                CalledMember(syntax) is IdentifierNameSyntax { Identifier.ValueText: "Value" } value)
                callable = BindMember(receiver, value, expression);
            else if (receiver?.Type is NamedTypeSymbol owner && CalledMember(syntax) is { } member &&
                (owner.Fields.Where((field, index) => field.Name == member.Identifier.ValueText ||
                    owner.IsTuple && owner.TupleNames![index] == member.Identifier.ValueText).Any(field => field.Type is DelegateTypeSymbol) ||
                    frontend.instanceProperties.GetValueOrDefault(Join(owner.FullName, member.Identifier.ValueText))?.ReturnType is DelegateTypeSymbol))
                callable = BindMember(receiver, member, expression);
            else if (receiver is null && expression is MemberAccessExpressionSyntax access && !IsValueReceiver(access.Expression) &&
                frontend.ResolveType(access.Expression.ToString(), function.Container, access.Expression) is NamedTypeSymbol staticOwner &&
                frontend.staticProperties.GetValueOrDefault(Join(staticOwner.FullName, access.Name.Identifier.ValueText)) is { ReturnType: DelegateTypeSymbol } getter)
                callable = ReadStaticProperty(getter, expression);
            else if (expression is ParenthesizedExpressionSyntax or ElementAccessExpressionSyntax or InvocationExpressionSyntax)
                callable = BindExpression(expression);
            return callable?.Type is DelegateTypeSymbol ? BindUserCall(syntax, callable: callable) : null;
        }

        private HirExpression BindDelegateCreation(DelegateTypeSymbol type, ArgumentListSyntax? arguments, InitializerExpressionSyntax? initializer, SyntaxNode syntax)
        {
            if (initializer is not null || arguments?.Arguments.Count != 1 ||
                arguments.Arguments.Any(a => a.NameColon is not null || !a.RefKindKeyword.IsKind(SyntaxKind.None)))
            {
                diagnostics.Report("SHP3058", "委托构造需要一个按值方法组、lambda 或同类型委托。", syntax);
                return new HirConstant(0, TypeSymbol.Int, SourceLocation.At(syntax));
            }
            var value = BindExpression(arguments.Arguments[0].Expression, type);
            RequireType(value, type, syntax);
            return value;
        }
    }
}
