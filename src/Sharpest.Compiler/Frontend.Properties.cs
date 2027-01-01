using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private readonly HashSet<NamedTypeSymbol> boundRecordDefaults = [];
    private readonly Dictionary<string, FunctionSymbol> staticProperties = new(StringComparer.Ordinal);
    private readonly Dictionary<string, FunctionSymbol> instanceProperties = new(StringComparer.Ordinal);
    private sealed record IndexerSymbol(FunctionSymbol Signature, FunctionSymbol? Getter, FunctionSymbol? Setter);
    private readonly Dictionary<NamedTypeSymbol, List<IndexerSymbol>> indexers = [];
    private readonly Dictionary<FunctionSymbol, FunctionSymbol?> setterGetters = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<string, FunctionSymbol> propertySetters = new(StringComparer.Ordinal);
    private readonly HashSet<FunctionSymbol> initSetters = new(ReferenceEqualityComparer.Instance);
    private readonly List<(FunctionSymbol Symbol, BasePropertyDeclarationSyntax Syntax)> propertyDeclarations = [];

    private static ArrowExpressionClauseSyntax? GetterExpression(BasePropertyDeclarationSyntax syntax) => syntax switch
    {
        PropertyDeclarationSyntax property => property.ExpressionBody,
        IndexerDeclarationSyntax indexer => indexer.ExpressionBody,
        _ => null
    };

    private void CollectGetter(BasePropertyDeclarationSyntax syntax, NamedTypeSymbol owner)
    {
        if (!owner.IsInterface && syntax is PropertyDeclarationSyntax auto && IsAutoPropertySyntax(auto))
        {
            if (owner.IsReadOnlyRecord) Unsupported(syntax, "位置记录中的显式自动属性");
            return;
        }
        CheckModifiers(syntax.Modifiers, syntax, owner.IsInterface
            ? [SyntaxKind.PublicKeyword, SyntaxKind.AbstractKeyword, SyntaxKind.StaticKeyword, SyntaxKind.NewKeyword]
            : [SyntaxKind.PublicKeyword, SyntaxKind.PrivateKeyword, SyntaxKind.InternalKeyword, SyntaxKind.StaticKeyword, SyntaxKind.ReadOnlyKeyword]);
        var accessors = syntax.AccessorList?.Accessors;
        bool expression = GetterExpression(syntax) is not null && accessors is null;
        var getter = accessors?.FirstOrDefault(a => a.IsKind(SyntaxKind.GetAccessorDeclaration));
        var setter = accessors?.FirstOrDefault(a => a.IsKind(SyntaxKind.SetAccessorDeclaration) || a.IsKind(SyntaxKind.InitAccessorDeclaration));
        bool initOnly = setter?.IsKind(SyntaxKind.InitAccessorDeclaration) == true;
        bool validAccessors = GetterExpression(syntax) is null && accessors is { Count: 1 or 2 } &&
            accessors.Value.Count == (getter is null ? 0 : 1) + (setter is null ? 0 : 1) &&
            accessors.Value.All(a => a.AttributeLists.Count == 0 && (owner.IsInterface
                ? a.Body is null && a.ExpressionBody is null : a.Body is not null ^ a.ExpressionBody is not null)) &&
            (getter is null || getter.Modifiers.Count == 0) &&
            (setter is null || setter.Modifiers.Count == 0 || !owner.IsInterface && getter is not null && setter.Modifiers.Count == 1 &&
                (setter.Modifiers[0].IsKind(SyntaxKind.PrivateKeyword) &&
                    syntax.Modifiers.Any(m => m.IsKind(SyntaxKind.PublicKeyword) || m.IsKind(SyntaxKind.InternalKeyword)) ||
                 setter.Modifiers[0].IsKind(SyntaxKind.InternalKeyword) && syntax.Modifiers.Any(SyntaxKind.PublicKeyword)));
        bool isStatic = syntax.Modifiers.Any(SyntaxKind.StaticKeyword);
        if (owner.IsInterface && isStatic && !syntax.Modifiers.Any(SyntaxKind.AbstractKeyword))
            diagnostics.Report("SHP3040", "静态接口属性须声明为无函数体的 static abstract getter。", syntax);
        var (receiverReadOnly, _) = BindMemberAttributes(syntax, isStatic);
        bool readOnly = receiverReadOnly || syntax.Modifiers.Any(SyntaxKind.ReadOnlyKeyword);
        var indexer = syntax as IndexerDeclarationSyntax;
        if (syntax.ExplicitInterfaceSpecifier is not null ||
            syntax is PropertyDeclarationSyntax { Initializer: not null } || !expression && !validAccessors ||
            syntax.Modifiers.Any(SyntaxKind.ReadOnlyKeyword) && (isStatic || !owner.IsStruct) ||
            !isStatic && owner.IsStatic || indexer is not null && isStatic || owner.IsInterface && (expression || setter is not null && (initOnly || isStatic)) ||
            setter is not null && (readOnly || owner.IsReadOnly && !isStatic && !initOnly || syntax.Type is RefTypeSyntax || initOnly && isStatic))
        {
            Unsupported(syntax, "用户属性需要 get/set/init 函数体或单个表达式 getter；接口 init／静态 setter、readonly setter、ref 属性 setter、静态 init 和静态索引器尚未开放");
            return;
        }
        if (indexer is not null && (indexer.ParameterList.Parameters.Count == 0 ||
            indexer.ParameterList.Parameters.Any(parameter => parameter.Type is null || parameter.Modifiers.Count != 0 ||
                parameter.AttributeLists.Count != 0 || parameter.Default is not null ||
                setter is not null && parameter.Identifier.ValueText == "value")))
        {
            Unsupported(indexer.ParameterList, "索引器需要一个或多个无修饰符、属性及默认值的按值参数；setter 下标参数不能命名为 value");
            return;
        }
        if (indexer is not null && indexer.ParameterList.Parameters.Select(parameter => parameter.Identifier.ValueText).Distinct().Count() != indexer.ParameterList.Parameters.Count)
            diagnostics.Report("SHP1003", "索引器参数名称重复。", indexer.ParameterList);
        string name = syntax is PropertyDeclarationSyntax property ? property.Identifier.ValueText : "Item";
        var key = Join(owner.FullName, name);
        var reference = syntax.Type as RefTypeSyntax;
        var returnMode = reference is null ? ParameterMode.Value :
            reference.ReadOnlyKeyword.IsKind(SyntaxKind.ReadOnlyKeyword) ? ParameterMode.In : ParameterMode.Ref;
        var result = BindType(reference?.Type ?? syntax.Type, false, owner.FullName);
        if (result.IsBorrowedValue && returnMode != ParameterMode.Value)
            diagnostics.Report("SHP3013", "视图按值返回；ref 视图句柄返回尚未开放。", syntax);
        if (setter is not null && result.IsBorrowedValue)
            diagnostics.Report("SHP3013", "用户 setter 的借用值参数尚未开放。", syntax);
        if (indexer is null && name == owner.Name || functions.ContainsKey(key) || staticProperties.ContainsKey(key) || instanceProperties.ContainsKey(key) ||
            propertySetters.ContainsKey(key) || indexer is null && name == "Item" && indexers.ContainsKey(owner) || indexer is not null && owner.Fields.Any(f => f.Name == "Item"))
        {
            diagnostics.Report("SHP1003", "属性/索引器与类型或已有成员同名。", syntax);
            return;
        }
        List<IndexerSymbol>? overloads = null;
        if (indexer is not null)
        {
            if (!indexers.TryGetValue(owner, out overloads)) indexers.Add(owner, overloads = []);
            var inputs = indexer.ParameterList.Parameters.Select(parameter => BindType(parameter.Type!, false, owner.FullName)).ToArray();
            if (owner.GenericDefinition is null && overloads.Any(existing => existing.Signature.Parameters.Count == inputs.Length + 1 &&
                existing.Signature.Parameters.Skip(1).Zip(inputs).All(pair => SameConstructorParameterType(pair.First.Type, pair.Second))))
            {
                diagnostics.Report("SHP1003", "索引器签名重复；参数名称、返回类型和访问器不能区分签名。", syntax);
                return;
            }
        }
        bool accessible = owner.IsInterface || syntax.Modifiers.Any(SyntaxKind.PublicKeyword) || syntax.Modifiers.Any(SyntaxKind.InternalKeyword);
        FunctionSymbol? declaredGetter = null, declaredSetter = null;
        if (expression || getter is not null)
        {
            var symbol = CreateAccessor("get", result, returnMode, readOnly || owner.IsReadOnly, accessible);
            if (owner.IsInterface)
            {
                interfaceMethods.Add(symbol);
                BindBorrowContract(symbol, syntax);
            }
            declaredGetter = symbol;
            if (indexer is null) (isStatic ? staticProperties : instanceProperties).Add(key, symbol);
        }
        if (setter is not null)
        {
            bool setterAccessible = accessible && !setter.Modifiers.Any(SyntaxKind.PrivateKeyword);
            var symbol = CreateAccessor("set", TypeSymbol.Void, ParameterMode.Value, false, setterAccessible);
            declaredSetter = symbol;
            if (owner.IsInterface) interfaceMethods.Add(symbol);
            if (indexer is null) propertySetters.Add(key, symbol);
            if (initOnly) initSetters.Add(symbol);
        }
        if (overloads is not null)
        {
            var accessor = (declaredGetter ?? declaredSetter)!;
            var signature = accessor with
            {
                Name = $"<indexer:{overloads.Count}>", SourceName = "Item", IsAccessibleOutsideContainer = accessible,
                Parameters = accessor.Parameters.Take(indexer!.ParameterList.Parameters.Count + 1).ToArray()
            };
            overloads.Add(new(signature, declaredGetter, declaredSetter));
        }
        if (declaredSetter is not null) setterGetters.Add(declaredSetter, declaredGetter);

        FunctionSymbol CreateAccessor(string kind, TypeSymbol returnType, ParameterMode mode, bool readOnlyReceiver, bool isAccessible)
        {
            var parameters = new List<VariableSymbol>();
            var receiver = isStatic ? null : new VariableSymbol(nextVariable++, "this", owner, SourceLocation.At(syntax),
                readOnlyReceiver ? ParameterMode.In : ParameterMode.Ref);
            if (receiver is not null) parameters.Add(receiver);
            if (indexer is not null)
                foreach (var parameter in indexer.ParameterList.Parameters)
                    parameters.Add(new(nextVariable++, parameter.Identifier.ValueText,
                        BindType(parameter.Type!, false, owner.FullName), SourceLocation.At(parameter)));
            if (kind == "set") parameters.Add(new(nextVariable++, "value", result, SourceLocation.At(setter!)));
            var sourceName = "<"+kind+"_"+name+">";
            var internalName = overloads is { Count: > 0 } ? $"<{kind}_{name}:{overloads.Count}>" : sourceName;
            var symbol = new FunctionSymbol(functions.Count, internalName, owner.FullName, returnType, parameters,
                SourceLocation.At(syntax), isAccessible, mode) { Receiver = receiver, SourceName = sourceName };
            functions.Add(symbol.FullName, symbol);
            if (indexer is not null)
            {
                var groupKey = Join(owner.FullName, symbol.SourceName);
                if (!methodGroups.TryGetValue(groupKey, out var group)) methodGroups.Add(groupKey, group = []);
                group.Add(symbol);
            }
            LinkTypeMember(symbol, owner);
            if (!owner.IsInterface) propertyDeclarations.Add((symbol, syntax));
            return symbol;
        }
    }

    private void BindRecordDefaults()
    {
        foreach (var (type, syntax) in typeDeclarations.Where(t => t.Symbol.IsReadOnlyRecord).ToArray())
            BindRecordDefaults(type, (RecordDeclarationSyntax)syntax);
    }

    private void BindRecordDefaults(NamedTypeSymbol type, RecordDeclarationSyntax syntax)
    {
        if (!boundRecordDefaults.Add(type)) return;
        InTypeContext(type, () =>
        {
            var parameters = syntax.ParameterList?.Parameters ?? default;
            var context = new FunctionSymbol(-1, "<defaults>", type.FullName, TypeSymbol.Void, [], type.Location);
            var binder = new BodyBinder(this, diagnostics, context);
            for (int i = 0; i < parameters.Count; i++)
                if (parameters[i].Default is { } fallback)
                    recordDefaults.Add(type.Fields[i], binder.BindParameterDefault(type.Fields[i].Type, fallback.Value));
        });
    }

    private sealed partial class BodyBinder
    {
        private HirExpression BindAutoPropertyTarget(HirExpression expression, SyntaxNode syntax)
        {
            while (syntax is ParenthesizedExpressionSyntax parenthesized) syntax = parenthesized.Expression;
            if (syntax is not (IdentifierNameSyntax or MemberAccessExpressionSyntax)) return expression;
            var value = expression is HirUnary { Operator: UnaryOperator.Identity, Operand: HirField } snapshot
                ? snapshot.Operand : expression;
            if (value is not HirField field || !field.Field.HasSetter && !field.Field.HasInitSetter) return expression;
            CheckSetterAccessibility(field.Field, syntax);
            if (field.Field.HasInitSetter)
                diagnostics.Report("SHP3051", "init 自动属性只能在对象初始化器、本类型构造函数或 init 体的直接 this 目标中赋值。", syntax);
            if (field.Receiver.Type is NamedTypeSymbol { IsStruct: true } && !IsPlace(field.Receiver))
                diagnostics.Report("SHP3004", "结构体属性 setter 需要稳定可写接收者，不能修改结构体临时值。", syntax);
            return field with { IsPropertySetTarget = true };
        }

        private void CheckSetterAccessibility(FieldSymbol field, SyntaxNode syntax)
        {
            if (!field.IsSetterAccessibleOutsideType && !frontend.SameTypeDefinition(field.DeclaringType.FullName, function.Container))
                diagnostics.Report("SHP1006", $"无法访问属性 {field.DeclaringType}.{field.Name} 的私有 setter。", syntax);
        }

        private HirExpression ReadStaticProperty(FunctionSymbol getter, SyntaxNode syntax)
        {
            if (!frontend.SameTypeDefinition(getter.Container, function.Container) && !getter.IsAccessibleOutsideContainer)
                diagnostics.Report("SHP1006", $"无法访问私有属性 {getter.FullName}。", syntax);
            if (frontend.interfaceMethods.Contains(getter))
                diagnostics.Report("SHP3040", "静态抽象接口属性只能通过受接口约束的类型参数读取。", syntax);
            RecordConstraintBinding(getter, syntax);
            return new HirCall(getter, [], SourceLocation.At(syntax));
        }

        private HirExpression ReadInstanceProperty(FunctionSymbol getter, HirExpression receiver, IReadOnlyList<HirExpression> arguments, SyntaxNode syntax)
        {
            if (!frontend.SameTypeDefinition(getter.Container, function.Container) && !getter.IsAccessibleOutsideContainer)
                diagnostics.Report("SHP1006", $"无法访问私有 getter {getter.FullName}。", syntax);
            var mode = getter.Receiver!.Mode;
            if (mode == ParameterMode.Ref && !IsBorrowPlace(receiver))
                diagnostics.Report("SHP3004", "可写 getter 接收者需要稳定位置；请先保存临时值。", syntax);
            if (mode == ParameterMode.Ref && (IsReadOnlyPlace(receiver) || IsIterationStorage(receiver)))
                diagnostics.Report("SHP3006", "不能通过只读接收者调用可写 getter。", syntax);
            return new HirCall(getter, [new HirBorrowArgument(receiver, mode, receiver.Location), .. arguments], SourceLocation.At(syntax));
        }

        private HirExpression ReadIndexer(FunctionSymbol? getter, HirExpression receiver,
            (HirExpression[] Values, int[] Order) indices, SyntaxNode syntax)
        {
            if (getter is null)
            {
                diagnostics.Report("SHP3003", "选中的索引器没有可读取的 getter。", syntax);
                return new HirConstant(0, TypeSymbol.Int, SourceLocation.At(syntax));
            }
            var call = (HirCall)ReadInstanceProperty(getter, receiver, indices.Values, syntax);
            return call with { ArgumentEvaluationOrder = new[] { 0 }.Concat(indices.Order.Select(index => index + 1)).ToArray() };
        }

        public HirExpression BindParameterDefault(TypeSymbol type, ExpressionSyntax syntax)
        {
            HirExpression value;
            if (Constant(syntax) is { } number)
            {
                value = number;
                if (type is VariantTypeSymbol { IsNullable: true } nullable) value = LiftNullable(value, nullable, syntax);
                else if (IntegerTypes.ConstantConversion(number, type))
                    value = ConvertScalar(value, type, value.Location);
                else if (type is EnumTypeSymbol && EnumOperations.IsZero(number)) value = ConvertScalar(value, type, value.Location);
            }
            else if (StringConstant(syntax) is { } text)
                value = ConvertExpression(text, syntax, type);
            else if (syntax is DefaultExpressionSyntax || syntax.IsKind(SyntaxKind.DefaultLiteralExpression) ||
                syntax is LiteralExpressionSyntax literal && literal.IsKind(SyntaxKind.StringLiteralExpression) || IsNull(syntax))
                value = BindExpression(syntax, type);
            else
            {
                diagnostics.Report("SHP3032", "参数默认值需要受支持的常量、null 或 default；不能调用 getter/函数或构造拥有资源。", syntax);
                return new HirConstant(0, TypeSymbol.Int, SourceLocation.At(syntax));
            }
            RequireType(value, type, syntax);
            return value;
        }
    }
}
