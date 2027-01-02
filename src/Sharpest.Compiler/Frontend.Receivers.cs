using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private (bool ReadOnly, bool NoInlining) BindMemberAttributes(MemberDeclarationSyntax method, bool isStatic)
    {
        var readOnly = false;
        var noInlining = false;
        foreach (var list in method.AttributeLists)
        foreach (var attribute in list.Attributes)
        {
            if (method.Parent is InterfaceDeclarationSyntax && IsBorrowedFromAttribute(method, attribute)) continue;
            var name = ExpandUsingNamespaceAlias(attribute.Name.ToString(), method);
            if (name.StartsWith("global::", StringComparison.Ordinal)) name = name[8..];
            if (method is MethodDeclarationSyntax declaration && IsMethodImplAttribute(declaration, name))
            {
                if (list.Target is not null || noInlining ||
                    attribute.ArgumentList is not { Arguments.Count: 1 } arguments ||
                    arguments.Arguments[0] is not { NameColon: null, NameEquals: null } argument ||
                    !IsNoInliningOption(declaration, argument.Expression))
                    Unsupported(attribute, "MethodImpl 仅支持一次无目标的 MethodImplOptions.NoInlining 参数");
                else noInlining = true;
                continue;
            }
            var shortName = name is "ReadOnlyReceiver" or "ReadOnlyReceiverAttribute";
            var imported = ImportsNamespace(method, "Sharpest.CompilerServices");
            var recognized = name is "Sharpest.CompilerServices.ReadOnlyReceiver" or "Sharpest.CompilerServices.ReadOnlyReceiverAttribute" ||
                shortName && (imported || DeclaredNamespace(method) == "Sharpest.CompilerServices");
            if (!recognized || list.Target is not null || attribute.ArgumentList is { Arguments.Count: > 0 } || readOnly || isStatic)
                Unsupported(attribute, "仅实例方法或 getter 可声明一次无参数的 Sharpest.CompilerServices.ReadOnlyReceiver 属性");
            else readOnly = true;
        }
        return (readOnly, noInlining);
    }

    private sealed partial class BodyBinder
    {
        private FieldSymbol? ImplicitField(string name) => Receiver?.Type is NamedTypeSymbol type
            ? type.Fields.FirstOrDefault(field => field.Name == name) : null;

        private HirExpression BindIdentifier(IdentifierNameSyntax identifier)
        {
            if (scope.Lookup(identifier.Identifier.ValueText) is null) scope.NonlocalUses.Add(identifier.Identifier.ValueText);
            var location = SourceLocation.At(identifier);
            if (scope.Lookup(identifier.Identifier.ValueText) is { } variable)
                return localConstants.TryGetValue(variable, out var constant)
                    ? constant with { Location = location } : new HirVariable(variable, location);
            if (ResolveConstantValue(identifier) is { } memberConstant) return memberConstant;
            if (ImplicitField(identifier.Identifier.ValueText) is { } field)
                return ReadField(new HirVariable(Receiver!, location), field, location);
            if (frontend.instanceProperties.TryGetValue(Join(function.Container, identifier.Identifier.ValueText), out var instanceGetter))
            {
                if (Receiver is { } receiver)
                    return ReadInstanceProperty(instanceGetter, new HirVariable(receiver, location), [], identifier);
                diagnostics.Report("SHP1004", "实例属性需要对象接收者。", identifier);
                return new HirConstant(0, TypeSymbol.Int, location);
            }
            if (frontend.staticProperties.TryGetValue(Join(function.Container, identifier.Identifier.ValueText), out var getter))
                return ReadStaticProperty(getter, identifier);
            if (ImportedStaticGetter(identifier) is { } importedGetter) return ReadStaticProperty(importedGetter, identifier);
            return new HirVariable(Lookup(identifier), location);
        }

        private HirExpression BindThis(ThisExpressionSyntax syntax)
        {
            if (Receiver is { } receiver) return new HirVariable(receiver, SourceLocation.At(syntax));
            diagnostics.Report("SHP1002", "static 方法中没有 this 接收者。", syntax);
            return new HirConstant(0, TypeSymbol.Int, SourceLocation.At(syntax));
        }

        private bool IsClassReceiver(HirExpression expression) => expression switch
        {
            HirVariable variable => variable.Variable == Receiver && variable.Type is NamedTypeSymbol { IsStruct: false },
            HirConditionalReference choice => IsClassReceiver(choice.WhenTrue) || IsClassReceiver(choice.WhenFalse),
            _ => false
        };

        private HirExpression BindUserCall(InvocationExpressionSyntax invocation, HirExpression? receiver = null,
            List<FunctionSymbol>? extensionCandidates = null, HirExpression? callable = null)
        {
            var delegateTarget = (callable?.Type as DelegateTypeSymbol)?.Invoke;
            var localTarget = callable is null && receiver is null && invocation.Expression is SimpleNameSyntax localName
                ? scope.LookupFunction(localName.Identifier.ValueText) : null;
            if (localTarget is not null && invocation.Expression is SimpleNameSyntax local && CapturesLocalFunction(localTarget, local))
                return new HirConstant(0, TypeSymbol.Int, SourceLocation.At(invocation));
            FunctionSymbol? target = delegateTarget ?? localTarget ?? extensionCandidates?.FirstOrDefault();
            var extension = extensionCandidates is not null || receiver is not null && frontend.IsConcreteGenericFunction(function) &&
                frontend.extensionBindings.TryGetValue(invocation, out target);
            if (invocation.Expression is SimpleNameSyntax calledName && scope.Lookup(calledName.Identifier.ValueText) is null)
                scope.NonlocalUses.Add(calledName.Identifier.ValueText);
            var explicitName = invocation.Expression as GenericNameSyntax ??
                CalledMember(invocation) as GenericNameSyntax;
            var constrainedRebind = false;
            List<FunctionSymbol>? importedCandidates = null;
            if (receiver is null && callable is null && ResolveStaticConstraintMember(invocation.Expression, invocation, out var staticTarget, out constrainedRebind, getter: null))
            {
                if (staticTarget?.Name.StartsWith("<get_", StringComparison.Ordinal) == true)
                {
                    callable = ReadStaticProperty(staticTarget, invocation);
                    if (callable.Type is not DelegateTypeSymbol callableType)
                    {
                        diagnostics.Report("SHP1004", "属性返回值不是委托，不能调用。", invocation);
                        return new HirConstant(0, TypeSymbol.Int, SourceLocation.At(invocation));
                    }
                    delegateTarget = callableType.Invoke;
                    target = delegateTarget;
                    constrainedRebind = false;
                }
                else target = staticTarget;
                if (target is null) return new HirConstant(0, TypeSymbol.Int, SourceLocation.At(invocation));
            }
            else if (delegateTarget is not null || localTarget is not null) { }
            else if (!extension && receiver?.Type is NamedTypeSymbol concrete && frontend.IsConcreteGenericFunction(function) &&
                frontend.constraintCallBindings.TryGetValue(invocation, out var binding))
            {
                target = frontend.ResolveConstraintImplementation(concrete, binding, ConstraintTypeContext(), invocation);
                constrainedRebind = true;
            }
            else if (!extension && receiver?.Type is TypeParameterSymbol parameterType && CalledMember(invocation) is { } constrained)
            {
                target = frontend.ResolveConstraintMethod(parameterType, constrained.Identifier.ValueText, invocation);
            }
            else if (!extension && receiver?.Type is NamedTypeSymbol type && CalledMember(invocation) is { } member)
            {
                target = frontend.functions.GetValueOrDefault(Join(type.FullName, member.Identifier.ValueText));
            }
            else if (!extension && invocation.Expression is MemberAccessExpressionSyntax staticMember && !IsValueReceiver(staticMember.Expression) &&
                frontend.ResolveType(staticMember.Expression.ToString(), function.Container, staticMember.Expression) is NamedTypeSymbol owner)
            {
                if (owner.IsInterface)
                {
                    diagnostics.Report("SHP3040", "静态抽象接口方法只能通过受接口约束的类型参数调用。", invocation);
                    return new HirConstant(0, TypeSymbol.Int, SourceLocation.At(invocation));
                }
                target = frontend.functions.GetValueOrDefault(Join(owner.FullName, staticMember.Name.Identifier.ValueText));
            }
            else if (!extension && (invocation.Expression is GenericNameSyntax generic ? generic.Identifier.ValueText : QualifiedName(invocation.Expression)) is { } name &&
                !(invocation.Expression is SimpleNameSyntax id &&
                    (scope.Lookup(id.Identifier.ValueText) is not null || ImplicitField(id.Identifier.ValueText) is not null)))
            {
                var nsIndex = function.Container.LastIndexOf('.');
                var ns = nsIndex < 0 ? "" : function.Container[..nsIndex];
                target = frontend.functions.GetValueOrDefault(Join(function.Container, name)) ??
                    frontend.functions.GetValueOrDefault(Join(ns, name)) ?? frontend.functions.GetValueOrDefault(name);
                if (target is null && invocation.Expression is SimpleNameSyntax imported)
                {
                    importedCandidates = ImportedStaticMethods(imported, invocation: true);
                    target = importedCandidates.FirstOrDefault();
                }
            }
            if (target is null && receiver is not null)
            {
                extensionCandidates = ResolveExtensionMethods(invocation, receiver.Type);
                target = extensionCandidates.FirstOrDefault();
                extension = target is not null;
            }
            Dictionary<int, HirExpression>? inferredValues = null;
            Dictionary<ExpressionSyntax, HirExpression>? tupleElements = null;
            var overloaded = false;
            if (extension && target is not null)
            {
                if (frontend.IsConcreteGenericFunction(function) && frontend.overloadBindings.ContainsKey(invocation)) extensionCandidates = [target];
                if (extensionCandidates is { Count: > 1 } || target.IsOverloaded || frontend.overloadBindings.ContainsKey(invocation))
                {
                    inferredValues = []; tupleElements = [];
                    target = SelectMethodOverload(target, extensionCandidates ?? [target], invocation, explicitName,
                        inferredValues, tupleElements, receiver);
                    overloaded = true;
                    if (target is null) return new HirConstant(0, TypeSymbol.Int, SourceLocation.At(invocation));
                }
                else if (frontend.IsOpenFunction(function)) frontend.extensionBindings.TryAdd(invocation, target);
            }
            if (!extension && !constrainedRebind && delegateTarget is null && localTarget is null && target is not null &&
                (importedCandidates ?? frontend.MethodOverloads(target)) is { } group)
            {
                inferredValues = []; tupleElements = [];
                target = SelectMethodOverload(target, group, invocation, explicitName, inferredValues, tupleElements);
                overloaded = true;
                if (target is null) return new HirConstant(0, TypeSymbol.Int, SourceLocation.At(invocation));
            }
            if (importedCandidates is not null && target is not null && frontend.interfaceMethods.Contains(target.GenericTemplate ?? target))
            {
                diagnostics.Report("SHP3040", "静态抽象接口方法只能通过受接口约束的类型参数调用。", invocation);
                return new HirConstant(0, TypeSymbol.Int, SourceLocation.At(invocation));
            }
            if (!extension && target?.Receiver is not null && receiver is null &&
                invocation.Expression is SimpleNameSyntax && Receiver is not null)
                receiver = new HirVariable(Receiver, SourceLocation.At(invocation.Expression));

            if (!overloaded && !constrainedRebind && target is not null && (explicitName is not null || frontend.genericMethods.ContainsKey(target)))
            {
                inferredValues = []; tupleElements = [];
                target = BindGenericTarget(target, explicitName, invocation, inferredValues, tupleElements, extension ? receiver : null);
            }
            if (!constrainedRebind && target?.Parameters.LastOrDefault()?.IsParams == true && !frontend.argumentShapes.ContainsKey(invocation))
            {
                inferredValues ??= []; tupleElements ??= [];
                target = SelectOverload(target.FullName, [target], invocation.ArgumentList.Arguments, invocation,
                    inferredValues, tupleElements, constructor: false, extension ? receiver : null);
                if (target is null) return new HirConstant(0, TypeSymbol.Int, SourceLocation.At(invocation));
            }
            int[]? parameterOrder = null;
            if (target is not null && !BindNamedArgumentOrder(target, invocation, out parameterOrder, extension))
                return new HirConstant(0, TypeSymbol.Int, SourceLocation.At(invocation));
            if (target is not null) RecordConstraintBinding(target, invocation);
            if (target is not null && frontend.IsArrayAlgorithm(target))
                return BindArrayAlgorithm(target, invocation, parameterOrder, inferredValues, tupleElements);
            if (extension && target is null) return new HirConstant(0, TypeSymbol.Int, SourceLocation.At(invocation));
            if (target?.Receiver is not null && receiver is null)
            {
                diagnostics.Report("SHP1004", "实例方法需要对象接收者。", invocation.Expression);
                return new HirConstant(0, TypeSymbol.Int, SourceLocation.At(invocation));
            }
            if (target is { Receiver: null } && receiver is not null && !extension)
                diagnostics.Report("SHP1004", "static 方法必须通过类型或非限定名称调用。", invocation.Expression);

            var offset = target?.Receiver is not null || extension ? 1 : 0;
            var arguments = new List<HirExpression>();
            if (offset != 0 && receiver is not null)
            {
                var parameter = extension ? target!.Parameters[0] : target!.Receiver!;
                var mode = parameter.Mode;
                if (extension && mode == ParameterMode.Value)
                    receiver = ConvertExpression(receiver, invocation.Expression, parameter.Type);
                if (extension) RequireType(receiver, parameter.Type, invocation.Expression);
                if (mode == ParameterMode.Ref && !IsBorrowPlace(receiver) && !frontend.IsResourceDisposal(target!))
                    diagnostics.Report("SHP3004", "可写实例接收者需要变量、字段、数组元素或 ref 返回位置；请先保存临时值。", invocation.Expression);
                if (mode == ParameterMode.Ref && (IsReadOnlyPlace(receiver) || IsIterationStorage(receiver) || extension && (IsClassReceiver(receiver) || IsUsingBinding(receiver))))
                    diagnostics.Report("SHP3006", "不能通过只读接收者调用可写实例方法。", invocation.Expression);
                arguments.Add(mode == ParameterMode.Value ? receiver : new HirBorrowArgument(receiver, mode, receiver.Location));
            }
            var supplied = invocation.ArgumentList.Arguments;
            if (target is not null && frontend.argumentShapes.ContainsKey(invocation))
            {
                var packed = BindParamsArguments(target, supplied, invocation, frontend.GetCallDefaults(target, invocation, function), inferredValues, tupleElements, offset);
                return new HirCall(target, arguments.Concat(packed.Values).ToArray(), SourceLocation.At(invocation))
                {
                    ArgumentEvaluationOrder = Enumerable.Range(0, offset).Concat(packed.Order.Select(index => index + offset)).ToArray(), Callable = callable
                };
            }
            for (var index = 0; index < supplied.Count; index++)
            {
                var argument = supplied[index];
                var parameterIndex = (parameterOrder?[index] ?? index) + offset;
                var parameter = target is not null && parameterIndex < target.Parameters.Count ? target.Parameters[parameterIndex] : null;
                var input = inferredValues?.GetValueOrDefault(index);
                if (input is null && tupleElements is not null && parameter is not null &&
                    argument.RefKindKeyword.IsKind(SyntaxKind.None) && WithoutParentheses(argument.Expression) is TupleExpressionSyntax or CollectionExpressionSyntax)
                    input = BindConstructorTupleExpression(argument.Expression, parameter.Type, tupleElements);
                arguments.Add(BindCallArgument(argument, parameter, input));
            }
            if (target is null)
            {
                diagnostics.Report("SHP1002", $"找不到函数 {invocation.Expression}。", invocation);
                return new HirConstant(0, TypeSymbol.Int, SourceLocation.At(invocation));
            }
            if (target.NativeImport is not null && !IsUnsafeContext(invocation))
                diagnostics.Report("SHP3072", "原生导入调用需要 unsafe 词法范围；外部实现须符合声明的 ABI 和无跨界展开契约。", invocation);
            if (target.Container != function.Container && !target.IsAccessibleOutsideContainer)
                diagnostics.Report("SHP1006", $"无法从 {function.Container} 访问私有函数 {target.FullName}。", invocation);
            if (callable is null && !extension && arguments.Count == 1 && frontend.IsResourceDisposal(target) && receiver is not null)
                return BindDispose(receiver, invocation);
            if (arguments.Count == target.Parameters.Count &&
                (parameterOrder is null || !parameterOrder.Where((position,index)=>position!=index).Any()))
                return new HirCall(target, arguments, SourceLocation.At(invocation)) { Callable = callable };
            var evaluationOrder = Enumerable.Range(0,offset).Concat(Enumerable.Range(0,supplied.Count)
                .Select(index=>(parameterOrder?[index] ?? index)+offset)).ToList();
            if (arguments.Count < target.Parameters.Count)
            {
                var defaults = frontend.GetCallDefaults(target,invocation,function);
                for (int index = offset; index < target.Parameters.Count; index++)
                    if (!evaluationOrder.Contains(index) && defaults[index] is { } fallback)
                    {
                        var mode = target.Parameters[index].Mode;
                        arguments.Add(mode == ParameterMode.Value ? fallback : new HirBorrowArgument(fallback,mode,fallback.Location));
                        evaluationOrder.Add(index);
                    }
            }
            if (arguments.Count != target.Parameters.Count)
                diagnostics.Report("SHP1004", $"{target.FullName} 缺少必需参数。", invocation);
            if (evaluationOrder.Where((position,index)=>position!=index).Any())
            {
                var ordered = new HirExpression[arguments.Count];
                for (int index = 0; index < arguments.Count; index++) ordered[evaluationOrder[index]]=arguments[index];
                return new HirCall(target, ordered, SourceLocation.At(invocation)){ArgumentEvaluationOrder=evaluationOrder, Callable=callable};
            }
            return new HirCall(target, arguments, SourceLocation.At(invocation)) { Callable = callable };
        }

        private static bool MatchesArgumentMode(ParameterMode mode, SyntaxKind modifier) => mode switch
        {
            ParameterMode.Ref => modifier == SyntaxKind.RefKeyword,
            ParameterMode.Out => modifier == SyntaxKind.OutKeyword,
            ParameterMode.In => modifier is SyntaxKind.None or SyntaxKind.InKeyword,
            _ => modifier == SyntaxKind.None
        };

        private HirExpression BindCallArgument(ArgumentSyntax argument, VariableSymbol? parameter, HirExpression? inferred = null)
        {
            var mode = parameter?.Mode ?? ParameterMode.Value;
            var modifier = argument.RefKindKeyword.Kind();
            if (!MatchesArgumentMode(mode, modifier)) diagnostics.Report("SHP1004", $"实参修饰符与 {mode} 参数不匹配。", argument);
            var explicitReference = mode is ParameterMode.Ref or ParameterMode.Out || modifier == SyntaxKind.InKeyword;
            var expected = explicitReference ? null : parameter?.Type;
            if (expected?.IsBorrowedValue == true && WithoutParentheses(argument.Expression) is ConditionalExpressionSyntax) inferred = null;
            var value = inferred is not null ? ConvertExpression(inferred, argument.Expression, expected)
                : mode == ParameterMode.Out && modifier == SyntaxKind.OutKeyword
                    ? BindOutputArgument(argument, parameter) : BindExpression(argument.Expression, expected);
            var source = argument.Expression;
            while (source is ParenthesizedExpressionSyntax or CheckedExpressionSyntax)
                source = source is ParenthesizedExpressionSyntax parentheses ? parentheses.Expression : ((CheckedExpressionSyntax)source).Expression;
            if (explicitReference && (source is CastExpressionSyntax || !IsBorrowPlace(value)))
                diagnostics.Report("SHP3004", "显式 in/ref/out 实参需要变量、字段或借用调用位置。", argument);
            if (mode is ParameterMode.Ref or ParameterMode.Out &&
                (IsReadOnlyPlace(value) || IsIterationStorage(value) || IsClassReceiver(value) || IsUsingBinding(value)))
                diagnostics.Report("SHP3006", "不能将只读借用或 class this 再借用为 ref/out。", argument);
            if (parameter is not null) RequireType(value, parameter.Type, argument);
            return mode == ParameterMode.Value ? value : new HirBorrowArgument(value, mode, SourceLocation.At(argument));
        }
    }
}
