using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private NamedTypeSymbol? disposableInterface;

    private void CollectDisposer(NamedTypeSymbol type)
    {
        if (type.IsInterface || disposableInterface is null || !Implements(type, disposableInterface)) return;
        if (type.IsStruct)
        {
            diagnostics.Report("SHP3070", "原生 IDisposable 当前支持唯一拥有 class；struct 释放钩子需要独立的初始化／移动状态支持。", type.Location);
            return;
        }
        var required = functions.GetValueOrDefault(Join(disposableInterface.FullName, "Dispose"));
        if (required is not null) type.Disposer = FindInterfaceImplementation(type, required);
    }

    private bool IsResourceType(TypeSymbol type) => disposableInterface is not null &&
        (type is VariantTypeSymbol { IsNullable: true } nullable ? IsResourceType(nullable.ValueType) : Implements(type, disposableInterface));

    private bool IsResourceDisposal(FunctionSymbol target) =>
        target.SourceName == "Dispose" && (types.GetValueOrDefault(target.Container) is NamedTypeSymbol { Disposer: { } hook } && hook.Id == target.Id ||
            IsDisposalContract(constraintDeclarations.GetValueOrDefault(target) ?? target));

    private bool IsDisposalContract(FunctionSymbol target) => disposableInterface is not null && target.SourceName == "Dispose" &&
        target.Receiver is not null && target.Parameters.Count == 1 && target.TypeArguments.Count == 0 &&
        target.ReturnMode == ParameterMode.Value && target.ReturnType == TypeSymbol.Void &&
        types.GetValueOrDefault(target.Container) is NamedTypeSymbol { IsInterface: true } owner &&
        (owner == disposableInterface || InterfaceClosure(owner.Interfaces).Contains(disposableInterface));

    private sealed partial class BodyBinder
    {
        private HirExpression BindDispose(HirExpression value, SyntaxNode syntax)
        {
            if (IsClassReceiver(value)) diagnostics.Report("SHP3070", "释放钩子不能消费 this；拥有字段由统一 drop 自动清理。", syntax);
            return new HirDispose(value, SourceLocation.At(syntax));
        }

        private HirStatement BindUsingDeclaration(VariableDeclarationSyntax declaration)
        {
            if (declaration.Parent is LocalDeclarationStatementSyntax local &&
                (local.Parent is not BlockSyntax && !IsTopLevelStatement(local) || local.Modifiers.Count != 0))
                diagnostics.Report("SHP3070", "using 声明需要显式块或顶层程序，且不能带 const 或其他局部修饰符。", declaration);
            var statement = BindDeclaration(declaration);
            foreach (var variable in declaration.Variables)
            {
                var symbol = scope.Lookup(variable.Identifier.ValueText);
                if (variable.Initializer is null || declaration.Type is RefTypeSyntax || symbol is null || !frontend.IsResourceType(symbol.Type))
                    diagnostics.Report("SHP3070", "using 需要带初始值的原生 IDisposable 拥有资源，不能使用 ref 绑定。", variable);
            }
            return statement;
        }

        private HirStatement BindUsing(UsingStatementSyntax syntax)
        {
            if (!syntax.AwaitKeyword.IsKind(SyntaxKind.None)) frontend.Unsupported(syntax, "await using");
            scope = new(scope);
            HirStatement declaration;
            var location = SourceLocation.At(syntax);
            if (syntax.Declaration is { } variables) declaration = BindUsingDeclaration(variables);
            else
            {
                var value = BindExpression(syntax.Expression!);
                if (!frontend.IsResourceType(value.Type)) diagnostics.Report("SHP3070", "using 表达式需要原生 IDisposable 拥有资源。", syntax);
                var resource = new VariableSymbol(frontend.nextVariable++, "<using>", value.Type, location);
                declaration = new HirDeclare(resource, value, location);
            }
            var body = BindEmbedded(syntax.Statement);
            PopScope();
            return new HirBlock([declaration, body], location);
        }

        private static bool IsUsingBinding(HirExpression value) => value switch
        {
            HirVariable { Variable.IsUsingVariable: true } => true,
            HirConditionalReference choice => IsUsingBinding(choice.WhenTrue) || IsUsingBinding(choice.WhenFalse),
            _ => false
        };
    }
}
