using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private sealed partial class BodyBinder
    {
        private bool IsDiscardAssignment(AssignmentExpressionSyntax syntax) =>
            syntax.IsKind(SyntaxKind.SimpleAssignmentExpression) &&
            syntax.Left is IdentifierNameSyntax { Identifier.Text: "_" } name &&
            !IsValueReceiver(name) && scope.LookupFunction("_") is null &&
            !frontend.HasEnclosingMember("_", function.Container, name) && ImportedStaticMethods(name).Count == 0 &&
            frontend.ResolveType("_", function.Container, name) is null && frontend.ResolveNamespaceName("_", name) is null;

        private HirExpression BindDiscardAssignment(AssignmentExpressionSyntax syntax)
        {
            scope.NonlocalUses.Add("_");
            if (WithoutParentheses(syntax.Right) is AnonymousFunctionExpressionSyntax)
            {
                diagnostics.Report("SHP3058", "丢弃赋值不能为匿名函数提供委托目标；请先声明委托或显式转换。", syntax.Right);
                return new HirConstant(0, TypeSymbol.Int, SourceLocation.At(syntax));
            }
            var value = BindExpression(syntax.Right);
            if (value.Type == TypeSymbol.Void)
                diagnostics.Report("SHP1004", "丢弃赋值的右侧需要一个有类型的值，不能为 void。", syntax.Right);
            return new HirDiscardAssignment(value, SourceLocation.At(syntax));
        }
    }
}
