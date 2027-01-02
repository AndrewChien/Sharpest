using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private sealed partial class BodyBinder
    {
        private HirExpression BindForEachConversion(HirExpression input, TypeSymbol target, TypeSyntax syntax)
        {
            // The header type has its own stable template key and lexical checked
            // context, independently of conversions or checked expressions in the source.
            HirExpression result;
            if (!PreserveUserConversion(input, syntax, explicitCast: true) && HasStandardCast(input.Type, target, syntax))
                result = ConvertStandardCast(input, target, syntax, checkConstant: false);
            else if (BindUserConversion(input, target, syntax, explicitCast: true) is { } converted)
                result = converted;
            else
            {
                diagnostics.Report("SHP1004", $"foreach 元素不能从 {input.Type} 转换为 {target}。", syntax);
                return input;
            }
            RequireType(result, target, syntax);
            return result;
        }
    }
}
