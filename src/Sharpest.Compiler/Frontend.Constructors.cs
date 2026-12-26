using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private readonly Dictionary<NamedTypeSymbol, FunctionSymbol> constructors = [];
    private readonly List<(FunctionSymbol Symbol, ConstructorDeclarationSyntax Syntax)> constructorDeclarations = [];

    private static bool IsAutoGetter(PropertyDeclarationSyntax property) =>
        property.ExpressionBody is null && property.AccessorList?.Accessors is { Count: 1 } accessors &&
        accessors[0].IsKind(SyntaxKind.GetAccessorDeclaration) && accessors[0].Body is null && accessors[0].ExpressionBody is null;

    private void CollectAutoGetter(NamedTypeSymbol owner, PropertyDeclarationSyntax syntax, List<FieldSymbol> fields)
    {
        CheckModifiers(syntax.Modifiers, syntax, SyntaxKind.PublicKeyword, SyntaxKind.PrivateKeyword, SyntaxKind.InternalKeyword);
        var getter = syntax.AccessorList!.Accessors[0];
        BindMemberAttributes(syntax, isStatic: false);
        if (!owner.IsStruct || owner.IsStatic || syntax.Initializer is not null ||
            syntax.ExplicitInterfaceSpecifier is not null || syntax.Type is RefTypeSyntax ||
            getter.AttributeLists.Count != 0 || getter.Modifiers.Count != 0)
            Unsupported(syntax, "自动属性当前仅支持 struct 中无初始值、按值且仅有 get 的实例属性");
        var name = syntax.Identifier.ValueText;
        var members = ((TypeDeclarationSyntax)syntax.Parent!).Members;
        if (name == owner.Name || members.Count(m => m switch
            {
                PropertyDeclarationSyntax p => p.Identifier.ValueText == name,
                MethodDeclarationSyntax mth => mth.Identifier.ValueText == name,
                _ => false
            }) != 1)
            diagnostics.Report("SHP1003", "自动属性与类型或已有成员同名。", syntax);
        var type = BindType(syntax.Type, false, owner.FullName);
        if (type.IsBorrowedValue && !owner.IsRefLike)
            diagnostics.Report("SHP3013", "普通 struct 自动属性不能存储借用值。", syntax);
        fields.Add(new(fields.Count, name, type, owner,
            syntax.Modifiers.Any(SyntaxKind.PublicKeyword) || syntax.Modifiers.Any(SyntaxKind.InternalKeyword),
            SourceLocation.At(syntax), IsInitOnlyProperty: true, IsReadOnly: true));
    }

    private void CollectConstructor(ConstructorDeclarationSyntax syntax, NamedTypeSymbol owner)
    {
        CheckModifiers(syntax.Modifiers, syntax, SyntaxKind.PublicKeyword, SyntaxKind.PrivateKeyword, SyntaxKind.InternalKeyword);
        if (!owner.IsStruct || owner.IsReadOnlyRecord || syntax.Identifier.ValueText != owner.Name ||
            syntax.AttributeLists.Count != 0 || syntax.Initializer is not null || syntax.Body is null && syntax.ExpressionBody is null)
        {
            Unsupported(syntax, "显式构造函数当前支持普通 struct；类、记录、构造链、属性与无方法体形式尚未开放");
            return;
        }
        var parameters = new List<VariableSymbol>();
        foreach (var parameter in syntax.ParameterList.Parameters)
        {
            if (parameter.Modifiers.Count != 0 || parameter.Default is not null || parameter.AttributeLists.Count != 0)
                Unsupported(parameter, "构造参数当前按值传递，不支持修饰符、属性或默认参数");
            var name = parameter.Identifier.ValueText;
            if (parameters.Any(p => p.Name == name)) diagnostics.Report("SHP1003", "构造参数名称重复。", parameter);
            parameters.Add(new(nextVariable++, name, BindType(parameter.Type!, false, owner.FullName), SourceLocation.At(parameter)));
        }
        if (owner.IsRefLike && !parameters.Any(p => p.Type.IsBorrowedValue))
            diagnostics.Report("SHP3034", "借用聚合构造函数需要按值视图或借用聚合输入。", syntax);
        if (parameters.Count == 0 && !syntax.Modifiers.Any(SyntaxKind.PublicKeyword))
            diagnostics.Report("SHP3033", "显式无参数 struct 构造函数必须为 public。", syntax);
        var function = new FunctionSymbol(functions.Count, "<new>", owner.FullName, owner, parameters, SourceLocation.At(syntax),
            syntax.Modifiers.Any(SyntaxKind.PublicKeyword) || syntax.Modifiers.Any(SyntaxKind.InternalKeyword));
        if (!constructors.TryAdd(owner, function)) diagnostics.Report("SHP1003", "当前每个 struct 只支持一个显式构造函数，不支持重载。", syntax);
        else
        {
            functions.Add(function.FullName, function);
            LinkTypeMember(function, owner);
            constructorDeclarations.Add((function, syntax));
        }
    }

    private sealed partial class BodyBinder
    {
        public HirBlock BindConstructor(ConstructorDeclarationSyntax syntax)
        {
            var location = SourceLocation.At(syntax);
            constructorReceiver = new(frontend.nextVariable++, "this", function.ReturnType, location);
            function.ConstructorReceiver = constructorReceiver;
            var receiver = new HirVariable(constructorReceiver, location);
            var statements = new List<HirStatement> { new HirDeclare(constructorReceiver, null, location) };
            InitializeDefaults(receiver);
            if (syntax.Body is not null) statements.Add(BindBlock(syntax.Body, newScope: false));
            else statements.Add(new HirExpressionStatement(BindExpression(syntax.ExpressionBody!.Expression), location));
            statements.Add(new HirReturn(receiver, location));
            return new(statements, location);

            // Defaultable storage is valid at entry. Non-defaultable owned leaves still
            // require initialization on every normal return, checked by ordinary DA.
            void InitializeDefaults(HirExpression place)
            {
                if (place.Type.HasDefaultValue)
                    statements.Add(new HirExpressionStatement(new HirAssign(place, new HirDefault(place.Type, location), location), location));
                else if (place.Type is NamedTypeSymbol { IsStruct: true } named)
                    foreach (var field in named.Fields)
                        InitializeDefaults(new HirField(place, field, location, IsConstructorTarget: true));
            }
        }

        private HirExpression? BindConstructorTarget(ExpressionSyntax syntax)
        {
            if (constructorReceiver is null) return null;
            var name = syntax switch
            {
                IdentifierNameSyntax id when scope.Lookup(id.Identifier.ValueText) is null => id.Identifier.ValueText,
                MemberAccessExpressionSyntax { Expression: ThisExpressionSyntax, Name: IdentifierNameSyntax id } => id.Identifier.ValueText,
                _ => null
            };
            if (name is null || ImplicitField(name) is not { } field) return null;
            return new HirField(new HirVariable(constructorReceiver, SourceLocation.At(syntax)), field, SourceLocation.At(syntax), IsConstructorTarget: true);
        }

        private HirCall? BindConstructorCall(NamedTypeSymbol type, ArgumentListSyntax? arguments, SyntaxNode context)
        {
            var supplied = arguments?.Arguments ?? default;
            if (!frontend.constructors.TryGetValue(type, out var target) || supplied.Count == 0 && target.Parameters.Count != 0)
            {
                if (supplied.Count != 0) frontend.Unsupported(context, "没有匹配的用户构造函数");
                return null;
            }
            if (!frontend.SameTypeDefinition(function.Container, target.Container) && !target.IsAccessibleOutsideContainer)
                diagnostics.Report("SHP1006", $"无法访问私有构造函数 {type}。", context);
            if (supplied.Count != target.Parameters.Count)
                diagnostics.Report("SHP1004", $"{type} 构造需要 {target.Parameters.Count} 个参数。", context);
            var values = new List<HirExpression>();
            for (int i = 0; i < supplied.Count; i++)
            {
                var argument = supplied[i];
                if (argument.NameColon is not null || !argument.RefKindKeyword.IsKind(SyntaxKind.None))
                    frontend.Unsupported(argument, "构造实参当前需要按源码顺序的无名称按值参数");
                var expected = i < target.Parameters.Count ? target.Parameters[i].Type : null;
                var value = BindExpression(argument.Expression, expected);
                if (expected is not null) RequireType(value, expected, argument);
                values.Add(value);
            }
            return new(target, values, SourceLocation.At(context));
        }
    }
}
