using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private readonly Dictionary<string, FunctionSymbol> staticProperties = new(StringComparer.Ordinal);
    private readonly List<(FunctionSymbol Symbol, PropertyDeclarationSyntax Syntax)> propertyDeclarations = [];

    private void CollectStaticProperty(PropertyDeclarationSyntax syntax, NamedTypeSymbol owner)
    {
        CheckModifiers(syntax.Modifiers, syntax, SyntaxKind.PublicKeyword, SyntaxKind.PrivateKeyword,
            SyntaxKind.InternalKeyword, SyntaxKind.StaticKeyword);
        var accessor = syntax.AccessorList?.Accessors;
        bool expression = syntax.ExpressionBody is not null && accessor is null;
        bool getter = syntax.ExpressionBody is null && accessor is { Count: 1 } &&
            accessor.Value[0].IsKind(SyntaxKind.GetAccessorDeclaration) &&
            accessor.Value[0].AttributeLists.Count == 0 && accessor.Value[0].Modifiers.Count == 0 &&
            (accessor.Value[0].Body is not null ^ accessor.Value[0].ExpressionBody is not null);
        if (!syntax.Modifiers.Any(SyntaxKind.StaticKeyword) || syntax.Type is RefTypeSyntax ||
            syntax.AttributeLists.Count != 0 || syntax.ExplicitInterfaceSpecifier is not null || syntax.Initializer is not null ||
            !expression && !getter)
        {
            Unsupported(syntax, "当前用户属性支持 static 按值只读 getter；实例、自动、set/init、ref 与属性初始化尚未开放");
            return;
        }
        string name = syntax.Identifier.ValueText;
        var result = BindType(syntax.Type, false, owner.FullName);
        if (name == owner.Name || functions.ContainsKey(Join(owner.FullName, name)) ||
            !staticProperties.TryAdd(Join(owner.FullName, name), new(functions.Count, "<get_"+name+">", owner.FullName,
                result, [], SourceLocation.At(syntax), syntax.Modifiers.Any(SyntaxKind.PublicKeyword) || syntax.Modifiers.Any(SyntaxKind.InternalKeyword))))
        {
            diagnostics.Report("SHP1003", "属性与类型或已有成员同名。", syntax);
            return;
        }
        var symbol = staticProperties[Join(owner.FullName, name)];
        functions.Add(symbol.FullName, symbol);
        propertyDeclarations.Add((symbol, syntax));
    }

    private void BindRecordDefaults()
    {
        foreach (var (type, syntax) in typeDeclarations.Where(t => t.Symbol.IsReadOnlyRecord))
        {
            var parameters = ((RecordDeclarationSyntax)syntax).ParameterList?.Parameters ?? default;
            var context = new FunctionSymbol(-1, "<defaults>", type.FullName, TypeSymbol.Void, [], type.Location);
            var binder = new BodyBinder(this, diagnostics, context);
            for (int i = 0; i < parameters.Count; i++)
                if (parameters[i].Default is { } fallback)
                    recordDefaults.Add(type.Fields[i], binder.BindRecordDefault(type.Fields[i].Type, fallback.Value));
        }
    }

    private sealed partial class BodyBinder
    {
        private HirExpression ReadStaticProperty(FunctionSymbol getter, SyntaxNode syntax)
        {
            if (getter.Container != function.Container && !getter.IsAccessibleOutsideContainer)
                diagnostics.Report("SHP1006", $"无法访问私有属性 {getter.FullName}。", syntax);
            return new HirCall(getter, [], SourceLocation.At(syntax));
        }

        public HirExpression BindRecordDefault(TypeSymbol type, ExpressionSyntax syntax)
        {
            HirExpression value;
            if (Constant(syntax) is { } number)
            {
                value = number;
                if (type is VariantTypeSymbol { IsNullable: true } nullable) value = LiftNullable(value, nullable, syntax);
                else if (type == TypeSymbol.Int) value = PromoteByte(value);
                else if (type == TypeSymbol.Byte && number.Type == TypeSymbol.Int && number.Value is >= 0 and <= 255)
                    value = ConvertScalar(value, type, value.Location);
                else if (type is EnumTypeSymbol && EnumOperations.IsZero(number)) value = ConvertScalar(value, type, value.Location);
            }
            else if (syntax is DefaultExpressionSyntax || syntax.IsKind(SyntaxKind.DefaultLiteralExpression) ||
                syntax is LiteralExpressionSyntax literal && literal.IsKind(SyntaxKind.StringLiteralExpression) || IsNull(syntax))
                value = BindExpression(syntax, type);
            else
            {
                diagnostics.Report("SHP3032", "位置参数默认值需要受支持的常量、字符串字面量、null 或 default；不能调用 getter/函数或构造拥有资源。", syntax);
                return new HirConstant(0, TypeSymbol.Int, SourceLocation.At(syntax));
            }
            RequireType(value, type, syntax);
            return value;
        }
    }
}
