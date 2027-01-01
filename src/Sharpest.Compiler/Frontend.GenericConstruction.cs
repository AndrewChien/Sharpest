using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private bool HasPublicDefaultConstructor(TypeSymbol type) => type switch
    {
        TypeParameterSymbol parameter => parameter.CanConstruct,
        NamedTypeSymbol { IsStruct: true, IsRefLike: false } => true,
        NamedTypeSymbol { IsStatic: false, IsInterface: false } named => HasClassConstructor(named),
        ListTypeSymbol or EnumTypeSymbol => true,
        VariantTypeSymbol { IsNullable: true } nullable => IsConstructorValueType(nullable.ValueType),
        _ => IsConstructorValueType(type)
    };

    private static bool IsConstructorValueType(TypeSymbol type) =>
        NumericTypes.IsNumeric(type) || type == TypeSymbol.Bool ||
        type is EnumTypeSymbol or NamedTypeSymbol { IsStruct: true, IsRefLike: false } or
            TypeParameterSymbol { Constraint: TypeParameterConstraint.Struct or TypeParameterConstraint.Unmanaged };

    private bool HasClassConstructor(NamedTypeSymbol type)
    {
        // Check the declaration shape even before constructors have been bound.
        // Internal/private or optional-argument constructors do not satisfy new().
        var syntax = typeDeclarations.FirstOrDefault(declaration => declaration.Symbol == (type.GenericDefinition ?? type)).Syntax;
        if (syntax is null) return false;
        var declared = TypeMembers(syntax).OfType<ConstructorDeclarationSyntax>().ToArray();
        return declared.Length == 0 || declared.Any(constructor => constructor.ParameterList.Parameters.Count == 0 &&
            constructor.Modifiers.Any(SyntaxKind.PublicKeyword));
    }

    private sealed partial class BodyBinder
    {
        private HirExpression BindTypeParameterConstruction(TypeParameterSymbol type, ArgumentListSyntax? arguments,
            InitializerExpressionSyntax? initializer, SyntaxNode syntax)
        {
            if (!type.CanConstruct)
                diagnostics.Report("SHP3038", $"构造类型参数 {type} 需要 new()、struct 或 unmanaged 约束。", syntax);
            if (arguments is { Arguments.Count: > 0 })
                diagnostics.Report("SHP3038", "类型参数构造只支持零实参。", syntax);
            // This value exists only during open-template safety analysis. Concrete
            // bodies are rebound from source and select the real constructor; it
            // does not claim that a constructed T has the value default(T).
            var location = SourceLocation.At(syntax);
            HirExpression creation = new HirDefault(type, location);
            if (initializer is null) return creation;
            var receiver = new VariableSymbol(frontend.nextVariable++, "<initialized-object>", type, location);
            var operations = new List<HirExpression>();
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var item in initializer.Expressions)
            {
                if (item is not AssignmentExpressionSyntax assignment || !assignment.IsKind(SyntaxKind.SimpleAssignmentExpression))
                {
                    frontend.Unsupported(item, "类型参数初始化项需要简单接口属性或索引器赋值");
                    continue;
                }
                FunctionSymbol? setter;
                IReadOnlyList<HirExpression>? indices = null;
                IReadOnlyList<int>? order = null;
                SyntaxNode site = assignment;
                if (assignment.Left is ImplicitElementAccessSyntax element)
                {
                    site = element.ArgumentList;
                    if (BindIndexer(frontend.ConstraintIndexers(type, site), element.ArgumentList, constrained: true) is not { } selected)
                        continue;
                    setter = selected.Symbol.Setter;
                    indices = selected.Values;
                    order = selected.Order;
                }
                else if (assignment.Left is IdentifierNameSyntax name)
                {
                    if (!names.Add(name.Identifier.ValueText)) diagnostics.Report("SHP1003", $"重复的成员初始值 {name}。", item);
                    setter = frontend.ResolveConstraintSetter(type, name.Identifier.ValueText, item);
                }
                else
                {
                    frontend.Unsupported(item, "类型参数初始化项需要简单接口属性名或已有索引器");
                    continue;
                }
                if (setter is null)
                {
                    diagnostics.Report("SHP3003", $"类型参数 {type} 缺少可初始化的接口 set 或 init。", item);
                    continue;
                }
                RecordConstraintSetter(setter, site);
                var target = PropertyTarget(setter, new HirVariable(receiver, location), indices, assignment,
                    initializing: true, indexEvaluationOrder: order);
                operations.Add(BindPropertyWrite(target, assignment, discardResult: true));
            }
            return new HirObjectInitialization(creation, receiver, operations, location);
        }
    }
}
