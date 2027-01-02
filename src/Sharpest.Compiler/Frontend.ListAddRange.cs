using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private sealed partial class BodyBinder
    {
        private HirExpression BindListAddRange(HirExpression receiver, ListTypeSymbol list, InvocationExpressionSyntax syntax)
        {
            var args = syntax.ArgumentList.Arguments;
            var location = SourceLocation.At(syntax);
            if (args.Count != 1 || args.Any(a => a.NameColon is not null && a.NameColon.Name.Identifier.ValueText != "collection" ||
                !a.RefKindKeyword.IsKind(SyntaxKind.None)))
            {
                diagnostics.Report("SHP3015", "List.AddRange 需要一个按值 collection 连续来源。", syntax);
                return new HirConstant(0, TypeSymbol.Int, location);
            }
            if (IsReadOnlyPlace(receiver)) diagnostics.Report("SHP3006", "不能通过只读借用向 List 批量追加元素。", syntax);
            var source = BindExpressionCore(args[0].Expression, frontend.SpanOf(list.ElementType, true));
            if (source.Type == TypeSymbol.String)
                diagnostics.Report("SHP3024", "AddRange 的 string 来源需要显式选择编码视图。", args[0]);
            else if (source.Type is not SequenceTypeSymbol sequence)
                diagnostics.Report("SHP3015", "List.AddRange 仅接受数组、List、Span 或 ReadOnlySpan 连续来源。", args[0]);
            else if (sequence.ElementType != list.ElementType)
                diagnostics.Report("SHP1004", "List.AddRange 来源与目标元素类型必须相同。", args[0]);
            if (!list.ElementType.IsCopy)
                diagnostics.Report("SHP3057", "List.AddRange 仅复制 Copy 元素，不能隐式克隆拥有值。", syntax);
            return new HirListAddRange(receiver, source, SameStablePlace(receiver, source), location);
        }

        private static bool SameStablePlace(HirExpression left, HirExpression right) => (left, right) switch
        {
            (HirVariable a, HirVariable b) => a.Variable == b.Variable,
            (HirField a, HirField b) => a.Field == b.Field && SameStablePlace(a.Receiver, b.Receiver),
            _ => false
        };
    }
}
