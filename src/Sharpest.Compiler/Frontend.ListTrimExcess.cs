using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private sealed partial class BodyBinder
    {
        private HirExpression? BindListTrimExcess(InvocationExpressionSyntax syntax, HirExpression? receiver)
        {
            if (receiver?.Type is not ListTypeSymbol || CalledMember(syntax) is not { Identifier.ValueText: "TrimExcess" } member)
                return null;
            var location = SourceLocation.At(syntax);
            if (member is not IdentifierNameSyntax || syntax.ArgumentList.Arguments.Count != 0)
            {
                diagnostics.Report("SHP3015", "List.TrimExcess 不接受参数或方法类型实参。", syntax);
                return new HirConstant(0, TypeSymbol.Int, location);
            }
            if (IsReadOnlyPlace(receiver))
                diagnostics.Report("SHP3006", "不能通过只读借用收缩 List 容量。", syntax);
            return new HirListTrimExcess(receiver, location);
        }
    }
}
