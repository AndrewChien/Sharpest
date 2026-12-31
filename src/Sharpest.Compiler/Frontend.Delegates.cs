using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private readonly List<(DelegateTypeSymbol Type, DelegateDeclarationSyntax Syntax, string Container)> delegateDeclarations = [];
    private readonly List<DelegateTypeSymbol> builtinDelegates = [];
    private readonly List<HirFunction> lambdaFunctions = [];

    private void CollectDelegate(DelegateDeclarationSyntax syntax, string container)
    {
        if (syntax.TypeParameterList is not null || syntax.AttributeLists.Count != 0 ||
            syntax.Parent is TypeDeclarationSyntax { TypeParameterList: not null })
            diagnostics.Report("SHP3058", "用户泛型委托、委托属性和泛型类型内的委托声明尚未开放。", syntax);
        CheckModifiers(syntax.Modifiers, syntax, SyntaxKind.PublicKeyword, SyntaxKind.InternalKeyword, SyntaxKind.PrivateKeyword);
        var type = new DelegateTypeSymbol(syntax.Identifier.ValueText, Join(container, syntax.Identifier.ValueText))
        {
            Owner = syntax.Parent is TypeDeclarationSyntax ? container : null,
            IsAccessibleOutsideOwner = syntax.Modifiers.Any(SyntaxKind.PublicKeyword) || syntax.Modifiers.Any(SyntaxKind.InternalKeyword)
        };
        if (!types.TryAdd(type.FullName, type)) diagnostics.Report("SHP1003", "重复的委托类型。", syntax);
        else delegateDeclarations.Add((type, syntax, container));
    }

    private void BindDelegateSignatures()
    {
        foreach (var (type, syntax, container) in delegateDeclarations)
        {
            var result = BindType((syntax.ReturnType as RefTypeSyntax)?.Type ?? syntax.ReturnType, true, container);
            if (syntax.ReturnType is RefTypeSyntax || result.IsBorrowedValue)
                diagnostics.Report("SHP3058", "委托的借用返回需要独立来源契约，当前仅支持非借用的按值返回。", syntax.ReturnType);
            var parameters = new List<VariableSymbol>();
            foreach (var parameter in syntax.ParameterList.Parameters)
            {
                var mode = DelegateParameterMode(parameter);
                var parameterType = BindType(parameter.Type!, false, container);
                if (parameter.Default is not null || parameter.AttributeLists.Count != 0 ||
                    parameter.Modifiers.Any(m => !m.IsKind(SyntaxKind.InKeyword) && !m.IsKind(SyntaxKind.RefKeyword) && !m.IsKind(SyntaxKind.OutKeyword)) ||
                    parameter.Modifiers.Count > 1 || parameterType.IsBorrowedValue && mode != ParameterMode.Value)
                    diagnostics.Report("SHP3058", "委托形参支持按值和 in/ref/out，不支持可选参数或借用视图句柄的 in/ref/out。", parameter);
                if (parameters.Any(p => p.Name == parameter.Identifier.ValueText)) diagnostics.Report("SHP1003", "委托形参名称重复。", parameter);
                parameters.Add(new(nextVariable++, parameter.Identifier.ValueText, parameterType, SourceLocation.At(parameter), mode));
            }
            type.Invoke = new(functions.Count, "Invoke", type.FullName, result, parameters, SourceLocation.At(syntax), true);
            functions.TryAdd(type.Invoke.FullName, type.Invoke);
        }
    }

    private DelegateTypeSymbol BuiltinDelegate(bool action, IReadOnlyList<TypeSymbol> arguments, SourceLocation location)
    {
        if (arguments.Count > (action ? 16 : 17))
            diagnostics.Report("SHP3058", "Action 最多接受 16 个类型实参，Func 最多接受 17 个类型实参。", location);
        var existing = builtinDelegates.FirstOrDefault(d => (d.Invoke.ReturnType == TypeSymbol.Void) == action && d.TypeArguments.SequenceEqual(arguments));
        if (existing is not null) return existing;
        var name = (action ? "Action" : "Func") + (arguments.Count == 0 ? "" : "<" + string.Join(",", arguments) + ">");
        var type = new DelegateTypeSymbol(name, "System." + name) { IsBuiltin = true, TypeArguments = arguments };
        var parameterTypes = action ? arguments : arguments.Take(arguments.Count - 1).ToArray();
        var result = action ? TypeSymbol.Void : arguments[^1];
        if (result.IsBorrowedValue)
            diagnostics.Report("SHP3058", "Func 的借用返回尚未开放，请使用具有明确来源契约的普通方法。", location);
        type.Invoke = new(functions.Count, "Invoke", type.FullName, result,
            parameterTypes.Select((p, i) => new VariableSymbol(nextVariable++, "arg" + (i + 1), p, location)).ToArray(), location, true);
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

        private bool Captures(VariableSymbol variable, SyntaxNode syntax)
        {
            if (captureFloor < 0 || variable.Id >= captureFloor) return false;
            diagnostics.Report("SHP3058", "当前 lambda 不能捕获外部局部、参数或接收者；请显式传参。", syntax);
            return true;
        }

        private HirExpression BindLambda(LambdaExpressionSyntax syntax, DelegateTypeSymbol? type)
        {
            var location = SourceLocation.At(syntax);
            if (type is null)
            {
                diagnostics.Report("SHP3058", "lambda 当前需要明确的委托目标类型。", syntax);
                return new HirConstant(0, TypeSymbol.Int, location);
            }
            if (syntax.Modifiers.Any(m => !m.IsKind(SyntaxKind.StaticKeyword)) || syntax.AttributeLists.Count != 0)
                diagnostics.Report("SHP3058", "当前 lambda 支持同步、无捕获表达式体或块体，不支持 async 或属性。", syntax);
            var supplied = syntax is SimpleLambdaExpressionSyntax simple ? [simple.Parameter]
                : ((ParenthesizedLambdaExpressionSyntax)syntax).ParameterList.Parameters.ToArray();
            if (supplied.Length != type.Invoke.Parameters.Count)
            {
                diagnostics.Report("SHP1004", "lambda 参数个数与委托签名不同。", syntax);
                return new HirConstant(0, TypeSymbol.Int, location);
            }
            if (syntax is ParenthesizedLambdaExpressionSyntax { ReturnType: { } returnType } &&
                frontend.BindType(returnType, true, function.Container) != type.Invoke.ReturnType)
                diagnostics.Report("SHP1004", "lambda 返回类型与委托签名不同。", returnType);
            var floor = frontend.nextVariable;
            var parameters = supplied.Select((p, i) =>
            {
                var expected = type.Invoke.Parameters[i];
                if (p.Default is not null || p.AttributeLists.Count != 0 ||
                    p.Modifiers.Count > 1 || p.Modifiers.Any(m => !m.IsKind(SyntaxKind.InKeyword) && !m.IsKind(SyntaxKind.RefKeyword) && !m.IsKind(SyntaxKind.OutKeyword)) ||
                    p.Type is not null && frontend.BindType(p.Type, false, function.Container) != expected.Type ||
                    DelegateParameterMode(p) != expected.Mode)
                    diagnostics.Report("SHP1004", "lambda 参数类型或传递方式与委托签名不同。", p);
                if (scope.Lookup(p.Identifier.ValueText) is not null)
                    diagnostics.Report("SHP1003", "lambda 参数不能遮蔽外部局部或参数。", p);
                return new VariableSymbol(frontend.nextVariable++, p.Identifier.ValueText, expected.Type, SourceLocation.At(p), expected.Mode);
            }).ToArray();
            var symbol = new FunctionSymbol(frontend.functions.Count, "<lambda" + frontend.functions.Count + ">", function.Container,
                type.Invoke.ReturnType, parameters, location);
            frontend.functions.Add(symbol.FullName, symbol);
            if (frontend.genericBindings.TryGetValue(function, out var binding)) frontend.genericBindings.Add(symbol, binding);
            var binder = new BodyBinder(frontend, diagnostics, symbol) { captureFloor = floor, scope = new Scope(scope) };
            foreach (var parameter in parameters)
                if (!binder.scope.Locals.TryAdd(parameter.Name, parameter)) diagnostics.Report("SHP1003", "lambda 参数名称重复。", syntax);
            HirBlock body;
            if (syntax.Body is BlockSyntax block) body = binder.BindBlock(block, false);
            else if (symbol.ReturnType == TypeSymbol.Void)
            {
                var expression = (ExpressionSyntax)syntax.Body;
                if (expression is not (InvocationExpressionSyntax or AssignmentExpressionSyntax or ObjectCreationExpressionSyntax or ImplicitObjectCreationExpressionSyntax) &&
                    !expression.IsKind(SyntaxKind.PreIncrementExpression) && !expression.IsKind(SyntaxKind.PreDecrementExpression) &&
                    !expression.IsKind(SyntaxKind.PostIncrementExpression) && !expression.IsKind(SyntaxKind.PostDecrementExpression))
                    diagnostics.Report("SHP1004", "void lambda 的表达式体需要合法的语句表达式。", expression);
                body = new([new HirExpressionStatement(binder.BindExpression(expression), location)], location);
            }
            else body = binder.BindExpressionBody((ExpressionSyntax)syntax.Body);
            binder.PopScope();
            frontend.lambdaFunctions.Add(new(symbol, body));
            return new HirFunctionAddress(type, symbol, location);
        }

        private HirExpression? BindMethodGroup(ExpressionSyntax syntax, DelegateTypeSymbol type)
        {
            if (syntax is IdentifierNameSyntax id && (scope.Lookup(id.Identifier.ValueText) is not null || ImplicitField(id.Identifier.ValueText) is not null)) return null;
            var name = syntax is GenericNameSyntax generic ? generic.Identifier.ValueText : QualifiedName(syntax);
            FunctionSymbol? target = null;
            GenericNameSyntax? explicitArguments = syntax as GenericNameSyntax;
            if (syntax is MemberAccessExpressionSyntax member)
            {
                if (IsValueReceiver(member.Expression)) return null;
                explicitArguments = member.Name as GenericNameSyntax;
                if (frontend.ResolveType(member.Expression.ToString(), function.Container, member.Expression) is NamedTypeSymbol owner)
                    target = frontend.functions.GetValueOrDefault(Join(owner.FullName, member.Name.Identifier.ValueText));
            }
            else if (name is not null)
            {
                var last = function.Container.LastIndexOf('.');
                target = frontend.functions.GetValueOrDefault(Join(function.Container, name)) ??
                    frontend.functions.GetValueOrDefault(Join(last < 0 ? "" : function.Container[..last], name)) ?? frontend.functions.GetValueOrDefault(name);
            }
            if (target is null) return null;
            if (frontend.genericMethods.TryGetValue(target, out var definition))
            {
                if (explicitArguments is null)
                {
                    diagnostics.Report("SHP3058", "泛型方法组当前需要显式类型实参。", syntax);
                    return new HirFunctionAddress(type, target, SourceLocation.At(syntax));
                }
                var arguments = explicitArguments.TypeArgumentList.Arguments.Select(a => frontend.BindType(a, false, function.Container)).ToArray();
                if (arguments.Length != definition.Parameters.Count)
                    diagnostics.Report("SHP1004", "泛型方法组的类型实参数量错误。", syntax);
                else target = frontend.Instantiate(definition, arguments, syntax) ?? target;
            }
            else if (explicitArguments is not null) diagnostics.Report("SHP1004", "非泛型方法组不能提供类型实参。", syntax);
            if (target.Receiver is not null || target.HasBorrowedResult || target.ReturnType != type.Invoke.ReturnType ||
                !target.Parameters.Select(p => (p.Type, p.Mode)).SequenceEqual(type.Invoke.Parameters.Select(p => (p.Type, p.Mode))))
                diagnostics.Report("SHP3058", "方法组需要签名完全相同的 static 方法；实例捕获、变体及借用返回尚未开放。", syntax);
            if (!target.IsAccessibleOutsideContainer && target.Container != function.Container)
                diagnostics.Report("SHP1006", "不能取得不可访问的方法组。", syntax);
            return new HirFunctionAddress(type, target, SourceLocation.At(syntax));
        }

        private HirExpression? BindDelegateCall(InvocationExpressionSyntax syntax, HirExpression? receiver)
        {
            var expression = syntax.Expression;
            HirExpression? callable = null;
            if (expression is IdentifierNameSyntax id)
            {
                if (scope.Lookup(id.Identifier.ValueText) is { } variable && Captures(variable, id)) return new HirConstant(0, TypeSymbol.Int, SourceLocation.At(id));
                if (scope.Lookup(id.Identifier.ValueText)?.Type is DelegateTypeSymbol || ImplicitField(id.Identifier.ValueText)?.Type is DelegateTypeSymbol ||
                    frontend.instanceProperties.GetValueOrDefault(Join(function.Container, id.Identifier.ValueText))?.ReturnType is DelegateTypeSymbol ||
                    frontend.staticProperties.GetValueOrDefault(Join(function.Container, id.Identifier.ValueText))?.ReturnType is DelegateTypeSymbol)
                    callable = BindExpression(expression);
            }
            else if (receiver?.Type is DelegateTypeSymbol && CalledMember(syntax) is IdentifierNameSyntax { Identifier.ValueText: "Invoke" }) callable = receiver;
            else if (receiver?.Type is VariantTypeSymbol { IsNullable: true, ValueType: DelegateTypeSymbol } &&
                CalledMember(syntax) is IdentifierNameSyntax { Identifier.ValueText: "Value" } value)
                callable = BindMember(receiver, value, expression);
            else if (receiver?.Type is NamedTypeSymbol owner && CalledMember(syntax) is { } member &&
                (owner.Fields.Any(f => f.Name == member.Identifier.ValueText && f.Type is DelegateTypeSymbol) ||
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
