using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private readonly Dictionary<NamedTypeSymbol, List<FunctionSymbol>> constructors = [];
    private readonly List<(FunctionSymbol Symbol, ConstructorDeclarationSyntax Syntax)> constructorDeclarations = [];
    private readonly Dictionary<FunctionSymbol, FunctionSymbol> constructorChains = new(ReferenceEqualityComparer.Instance);

    private static bool IsAutoPropertySyntax(PropertyDeclarationSyntax property) =>
        property.ExpressionBody is null && property.AccessorList?.Accessors is { Count: 1 or 2 } accessors &&
        accessors.All(a => a.Body is null && a.ExpressionBody is null) &&
        accessors.Count(a => a.IsKind(SyntaxKind.GetAccessorDeclaration)) == 1 &&
        (accessors.Count == 1 || accessors.Count(a => a.IsKind(SyntaxKind.SetAccessorDeclaration) || a.IsKind(SyntaxKind.InitAccessorDeclaration)) == 1);

    private void CollectAutoProperty(NamedTypeSymbol owner, PropertyDeclarationSyntax syntax, List<FieldSymbol> fields)
    {
        CheckModifiers(syntax.Modifiers, syntax, SyntaxKind.PublicKeyword, SyntaxKind.PrivateKeyword, SyntaxKind.InternalKeyword);
        var accessors = syntax.AccessorList!.Accessors;
        var getter = accessors.Single(a => a.IsKind(SyntaxKind.GetAccessorDeclaration));
        var setter = accessors.FirstOrDefault(a => a.IsKind(SyntaxKind.SetAccessorDeclaration) || a.IsKind(SyntaxKind.InitAccessorDeclaration));
        bool initOnly = setter?.IsKind(SyntaxKind.InitAccessorDeclaration) == true;
        BindMemberAttributes(syntax, isStatic: false);
        if (owner.IsStatic ||
            syntax.ExplicitInterfaceSpecifier is not null || syntax.Type is RefTypeSyntax ||
            accessors.Any(a => a.AttributeLists.Count != 0) || getter.Modifiers.Count != 0 ||
            setter is not null && (owner.IsReadOnly && !initOnly || setter.Modifiers.Count > 1 ||
                setter.Modifiers.Count == 1 && !(setter.Modifiers[0].IsKind(SyntaxKind.PrivateKeyword) &&
                    syntax.Modifiers.Any(m => m.IsKind(SyntaxKind.PublicKeyword) || m.IsKind(SyntaxKind.InternalKeyword)) ||
                    setter.Modifiers[0].IsKind(SyntaxKind.InternalKeyword) && syntax.Modifiers.Any(SyntaxKind.PublicKeyword))))
            Unsupported(syntax, "自动属性需要按值实例 get、get/set 或 get/init；setter 可省略访问修饰符，或以 private/internal 收窄访问范围");
        var name = syntax.Identifier.ValueText;
        var members = TypeMembers((TypeDeclarationSyntax)syntax.Parent!);
        if (name == owner.Name || members.Count(m => m switch
            {
                PropertyDeclarationSyntax p => p.Identifier.ValueText == name,
                MethodDeclarationSyntax mth => mth.Identifier.ValueText == name,
                _ => false
            }) != 1)
            diagnostics.Report("SHP1003", "自动属性与类型或已有成员同名。", syntax);
        var type = BindType(syntax.Type, false, owner.FullName);
        if (type.IsBorrowedValue && !owner.IsRefLike)
            diagnostics.Report("SHP3013", "非借用聚合的自动属性不能存储借用值。", syntax);
        fields.Add(new(fields.Count, name, type, owner,
            syntax.Modifiers.Any(SyntaxKind.PublicKeyword) || syntax.Modifiers.Any(SyntaxKind.InternalKeyword),
            SourceLocation.At(syntax), IsInitOnlyProperty: setter is null, IsReadOnly: setter is null || initOnly)
        {
            HasSetter = setter is not null && !initOnly,
            HasInitSetter = initOnly,
            IsSetterAccessibleOutsideType = setter is not null && (setter.Modifiers.Count == 0
                ? syntax.Modifiers.Any(SyntaxKind.PublicKeyword) || syntax.Modifiers.Any(SyntaxKind.InternalKeyword)
                : setter.Modifiers.Any(SyntaxKind.InternalKeyword))
        });
        if (syntax.Initializer is not null) memberInitializerSyntax.Add(fields[^1], syntax.Initializer.Value);
    }

    private void CollectConstructor(ConstructorDeclarationSyntax syntax, NamedTypeSymbol owner)
    {
        CheckModifiers(syntax.Modifiers, syntax, SyntaxKind.PublicKeyword, SyntaxKind.PrivateKeyword, SyntaxKind.InternalKeyword);
        if (owner.IsStatic || owner.IsInterface || owner.IsReadOnlyRecord || syntax.Identifier.ValueText != owner.Name ||
            syntax.AttributeLists.Count != 0 || syntax.Initializer is { } initializer && !initializer.IsKind(SyntaxKind.ThisConstructorInitializer) ||
            syntax.Body is null && syntax.ExpressionBody is null)
        {
            Unsupported(syntax, "显式构造函数当前支持普通 class／struct；静态类型、接口、记录、base 构造链、属性与无方法体形式尚未开放");
            return;
        }
        var parameters = new List<VariableSymbol>();
        bool optionalSeen = false;
        foreach (var parameter in syntax.ParameterList.Parameters)
        {
            var mode = DelegateParameterMode(parameter);
            if (parameter.Modifiers.Count(m => !m.IsKind(SyntaxKind.ScopedKeyword)) > 1 || parameter.Modifiers.Any(m => !m.IsKind(SyntaxKind.ScopedKeyword)) && mode == ParameterMode.Value && !parameter.Modifiers.Any(SyntaxKind.ParamsKeyword) || parameter.AttributeLists.Count != 0)
                Unsupported(parameter, "构造参数只支持按值或单个 in/ref/out 修饰符，不支持属性");
            if (parameter.Default is not null)
            {
                optionalSeen = true;
                if (mode is ParameterMode.Ref or ParameterMode.Out)
                    diagnostics.Report("SHP3050", "ref/out 参数不能声明默认值。", parameter);
            }
            else if (optionalSeen && !parameter.Modifiers.Any(SyntaxKind.ParamsKeyword)) diagnostics.Report("SHP3050", "必需参数不能出现在可选参数之后。", parameter);
            var name = parameter.Identifier.ValueText;
            if (parameters.Any(p => p.Name == name)) diagnostics.Report("SHP1003", "构造参数名称重复。", parameter);
            var type = BindType(parameter.Type!, false, owner.FullName);
            if (type.IsBorrowedValue && mode != ParameterMode.Value)
                diagnostics.Report("SHP3013", "借用值构造参数按值重借用；in/ref/out 借用句柄尚未开放。", parameter);
            parameters.Add(new(nextVariable++, name, type, SourceLocation.At(parameter), mode) { IsParams = BindParamsModifier(parameter, type), IsScoped = BindScopedModifier(parameter, type, mode) });
        }
        if (owner.IsRefLike && !parameters.Any(p => p.Type.IsBorrowedValue || p.Mode is ParameterMode.In or ParameterMode.Ref))
            diagnostics.Report("SHP3034", "借用聚合构造函数需要按值借用值或 in/ref 输入。", syntax);
        if (owner.IsStruct && parameters.Count == 0 && !syntax.Modifiers.Any(SyntaxKind.PublicKeyword))
            diagnostics.Report("SHP3033", "显式无参数 struct 构造函数必须为 public。", syntax);
        if (!constructors.TryGetValue(owner, out var overloads)) constructors.Add(owner, overloads = []);
        // Check signatures on the declaration, before generic substitution can merge types.
        if (owner.GenericDefinition is null && overloads.Any(existing => existing.Parameters.Count == parameters.Count &&
            existing.Parameters.Zip(parameters).All(pair => SameConstructorParameterType(pair.First.Type, pair.Second.Type) &&
                (pair.First.Mode == ParameterMode.Value) == (pair.Second.Mode == ParameterMode.Value))))
        {
            diagnostics.Report("SHP1003", "构造函数签名重复；参数名称、默认值及 in/ref/out 之间的差异不能区分签名。", syntax);
            return;
        }
        // The ordinal is shared with the open generic owner by LinkTypeMember.
        var constructorName = overloads.Count == 0 ? "<new>" : $"<new:{overloads.Count}>";
        var function = new FunctionSymbol(functions.Count, constructorName, owner.FullName, owner, parameters, SourceLocation.At(syntax),
            syntax.Modifiers.Any(SyntaxKind.PublicKeyword) || syntax.Modifiers.Any(SyntaxKind.InternalKeyword));
        overloads.Add(function);
        functions.Add(function.FullName, function);
        LinkTypeMember(function, owner);
        constructorDeclarations.Add((function, syntax));
        if (optionalSeen) optionalMethods.Add(function, (syntax.ParameterList, null));
    }

    private static bool SameConstructorParameterType(TypeSymbol left, TypeSymbol right, IReadOnlyDictionary<TypeParameterSymbol, TypeSymbol>? renaming = null)
    {
        if (left == right) return true;
        if (left is TypeParameterSymbol parameter && renaming?.TryGetValue(parameter, out var replacement) == true) return replacement == right;
        if (left.GetType() != right.GetType()) return false;
        return (left, right) switch
        {
            (NamedTypeSymbol a, NamedTypeSymbol b) =>
                (a.IsTuple && b.IsTuple || (a.GenericDefinition ?? a) == (b.GenericDefinition ?? b)) &&
                a.TypeArguments.Count == b.TypeArguments.Count &&
                a.TypeArguments.Zip(b.TypeArguments).All(pair => SameConstructorParameterType(pair.First, pair.Second, renaming)),
            (DelegateTypeSymbol a, DelegateTypeSymbol b) =>
                SameDelegateDefinition(a, b) && a.TypeArguments.Count == b.TypeArguments.Count &&
                a.TypeArguments.Zip(b.TypeArguments).All(pair => SameConstructorParameterType(pair.First, pair.Second, renaming)),
            (SequenceTypeSymbol a, SequenceTypeSymbol b) =>
                (a is not SpanTypeSymbol sa || sa.ReadOnly == ((SpanTypeSymbol)b).ReadOnly) &&
                SameConstructorParameterType(a.ElementType, b.ElementType, renaming),
            (IteratorTypeSymbol a, IteratorTypeSymbol b) => SameConstructorParameterType(a.ElementType, b.ElementType, renaming),
            (VariantTypeSymbol a, VariantTypeSymbol b) => a.IsNullable == b.IsNullable &&
                SameConstructorParameterType(a.ValueType, b.ValueType, renaming) &&
                (a.ErrorType is null ? b.ErrorType is null : b.ErrorType is not null && SameConstructorParameterType(a.ErrorType, b.ErrorType, renaming)),
            _ => false
        };
    }

    private sealed partial class BodyBinder
    {
        public HirBlock BindConstructor(ConstructorDeclarationSyntax syntax)
        {
            var location = SourceLocation.At(syntax);
            var owner = (NamedTypeSymbol)function.ReturnType;
            var statements = new List<HirStatement>();
            HirCall? chained = null;
            // The current instance is unavailable while binding initializer arguments.
            if (syntax.Initializer is { } initializer)
            {
                chained = BindOutputLocals(() => BindConstructorCall(owner, initializer.ArgumentList, initializer), out var outputs);
                statements.AddRange(outputs.Select(OutputDeclaration));
                if (chained is not null)
                {
                    frontend.constructorChains[function] = chained.Function;
                    var seen = new HashSet<FunctionSymbol>(ReferenceEqualityComparer.Instance);
                    for (var target = function; frontend.constructorChains.TryGetValue(target, out var next); target = next)
                        if (!seen.Add(target))
                        {
                            diagnostics.Report("SHP3061", "this 构造链不能直接或间接调用自身。", initializer);
                            break;
                        }
                }
            }
            constructorReceiver = new(frontend.nextVariable++, "this", owner, location);
            function.ConstructorReceiver = constructorReceiver;
            var receiver = new HirVariable(constructorReceiver, location);
            HirExpression? allocation = chained;
            if (allocation is null && !owner.IsStruct) allocation = new HirNewObject(owner, [], location);
            statements.Add(new HirDeclare(constructorReceiver, allocation, location));
            if (chained is null)
            {
                InitializeDefaults(receiver);
                foreach (var field in owner.Fields)
                    if (frontend.memberInitializers.TryGetValue(field, out var fieldInitializer))
                        statements.Add(new HirExpressionStatement(new HirAssign(
                            new HirField(receiver, field, location, IsConstructorTarget: true),
                            new HirCall(fieldInitializer, [], fieldInitializer.Location), fieldInitializer.Location), fieldInitializer.Location));
            }
            if (syntax.Body is not null) statements.Add(BindBlock(syntax.Body, newScope: false));
            else statements.Add(BindOutputStatement(() => new HirExpressionStatement(BindExpression(syntax.ExpressionBody!.Expression), location)));
            statements.Add(new HirReturn(receiver, location));
            return new(statements, location);

            // Defaultable storage is valid at entry. Non-defaultable owned leaves still
            // require initialization on every normal return, checked by ordinary DA.
            void InitializeDefaults(HirExpression place)
            {
                // A nested borrowed aggregate is installed as a whole; do not
                // observe its uninitialized handle to initialize scalar leaves.
                if (place is HirField { Type: NamedTypeSymbol { IsRefLike: true } }) return;
                if (place.Type.HasDefaultValue)
                    statements.Add(new HirExpressionStatement(new HirAssign(place, new HirDefault(place.Type, location), location), location));
                else if (place.Type is NamedTypeSymbol named && (named.IsStruct || place == receiver))
                    foreach (var field in named.Fields)
                        InitializeDefaults(new HirField(place, field, location, IsConstructorTarget: true));
            }
        }

        private HirExpression? BindInitializationTarget(ExpressionSyntax syntax)
        {
            if (InitializationReceiver is not { } receiver) return null;
            while (syntax is ParenthesizedExpressionSyntax parentheses) syntax = parentheses.Expression;
            string? name = null;
            if (syntax is IdentifierNameSyntax id && scope.Lookup(id.Identifier.ValueText) is null)
                name = id.Identifier.ValueText;
            else if (syntax is MemberAccessExpressionSyntax { Name: IdentifierNameSyntax memberName } member)
            {
                var targetReceiver = member.Expression;
                while (targetReceiver is ParenthesizedExpressionSyntax parentheses) targetReceiver = parentheses.Expression;
                if (targetReceiver is ThisExpressionSyntax) name = memberName.Identifier.ValueText;
            }
            if (name is null || ImplicitField(name) is not { } field ||
                constructorReceiver is null && field.IsInitOnlyProperty) return null;
            return new HirField(new HirVariable(receiver, SourceLocation.At(syntax)), field, SourceLocation.At(syntax), IsConstructorTarget: true) { IsPropertySetTarget = field.HasSetter || field.HasInitSetter };
        }

        private HirCall? BindConstructorCall(NamedTypeSymbol type, ArgumentListSyntax? arguments, SyntaxNode context)
        {
            var supplied = arguments?.Arguments ?? default;
            if (!frontend.constructors.TryGetValue(type, out var overloads) ||
                type.IsStruct && supplied.Count == 0 && overloads.All(candidate => candidate.Parameters.Count != 0))
            {
                if (supplied.Count != 0) frontend.Unsupported(context, "没有匹配的用户构造函数");
                return null;
            }
            var inferred = new Dictionary<int, HirExpression>();
            var tupleElements = new Dictionary<ExpressionSyntax, HirExpression>();
            var target = SelectOverload(type.ToString(), overloads, supplied, context, inferred, tupleElements);
            if (target is null) return null;
            if (!frontend.SameTypeDefinition(function.Container, target.Container) && !target.IsAccessibleOutsideContainer)
                diagnostics.Report("SHP1006", $"无法访问私有构造函数 {type}。", context);
            if (frontend.argumentShapes.ContainsKey(context))
            {
                if (frontend.IsOpenFunction(function)) frontend.overloadBindings.TryAdd(context, target.Name);
                var packed = BindParamsArguments(target, supplied, context, frontend.GetMethodDefaults(target), inferred, tupleElements, 0);
                return new HirCall(target, packed.Values, SourceLocation.At(context)) { ArgumentEvaluationOrder = packed.Order };
            }
            if (!BindNamedArgumentOrder(target, supplied, context, out var order)) return null;
            if (frontend.IsOpenFunction(function)) frontend.overloadBindings.TryAdd(context, target.Name);
            var values = new HirExpression[target.Parameters.Count];
            var evaluationOrder = new List<int>();
            for (int i = 0; i < supplied.Count; i++)
            {
                var argument = supplied[i];
                var position = order?[i] ?? i;
                var input = inferred.GetValueOrDefault(i);
                if (input is null && argument.RefKindKeyword.IsKind(SyntaxKind.None) &&
                    WithoutParentheses(argument.Expression) is TupleExpressionSyntax or CollectionExpressionSyntax)
                    input = BindConstructorTupleExpression(argument.Expression, target.Parameters[position].Type, tupleElements);
                values[position] = BindCallArgument(argument, target.Parameters[position], input);
                evaluationOrder.Add(position);
            }
            if (supplied.Count < target.Parameters.Count)
            {
                var defaults = frontend.GetMethodDefaults(target);
                for (int i = 0; i < values.Length; i++)
                    if (values[i] is null && defaults[i] is { } fallback)
                    {
                        var mode = target.Parameters[i].Mode;
                        values[i] = mode == ParameterMode.Value ? fallback : new HirBorrowArgument(fallback, mode, fallback.Location);
                        evaluationOrder.Add(i);
                    }
            }
            return new(target, values, SourceLocation.At(context))
            {
                ArgumentEvaluationOrder = evaluationOrder.Where((position,index)=>position!=index).Any() ? evaluationOrder : null
            };
        }
    }
}
