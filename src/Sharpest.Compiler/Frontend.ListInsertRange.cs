using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private readonly HashSet<InvocationExpressionSyntax> listPatternInsertions = [];

    private sealed partial class BodyBinder
    {
        private HirExpression BindListInsertRange(HirExpression receiver, ListTypeSymbol list, InvocationExpressionSyntax syntax)
        {
            var args = syntax.ArgumentList.Arguments;
            var location = SourceLocation.At(syntax);
            var sourceFirst = args.Count == 2 && args[0].NameColon?.Name.Identifier.ValueText == "collection" &&
                args[1].NameColon?.Name.Identifier.ValueText == "index";
            if (args.Count != 2 || args.Any(a => !a.RefKindKeyword.IsKind(SyntaxKind.None)) ||
                !sourceFirst && args.Where((a, i) => a.NameColon is not null &&
                    a.NameColon.Name.Identifier.ValueText != (i == 0 ? "index" : "collection")).Any())
            {
                diagnostics.Report("SHP3015", "List.InsertRange 需要按值 int index、collection 来源。", syntax);
                return new HirConstant(0, TypeSymbol.Int, location);
            }
            if (IsReadOnlyPlace(receiver)) diagnostics.Report("SHP3006", "不能通过只读借用向 List 批量插入元素。", syntax);
            HirExpression BindIndex(ExpressionSyntax value) => PromoteByte(BindExpression(value, TypeSymbol.Int));
            HirExpression BindSource(ExpressionSyntax value) => BindExpressionCore(value, frontend.SpanOf(list.ElementType, true));
            var first = sourceFirst ? BindSource(args[0].Expression) : BindIndex(args[0].Expression);
            var second = sourceFirst ? BindIndex(args[1].Expression) : BindSource(args[1].Expression);
            var index = sourceFirst ? second : first;
            var source = sourceFirst ? first : second;
            RequireType(index, TypeSymbol.Int, args[sourceFirst ? 1 : 0]);
            var preserved = frontend.IsConcreteGenericFunction(function) && frontend.listPatternInsertions.Contains(syntax);
            if (preserved || source.Type is not SequenceTypeSymbol && IsCollectionIterationType(source.Type))
            {
                if (frontend.IsOpenFunction(function) && source.Type is not IteratorTypeSymbol) frontend.listPatternInsertions.Add(syntax);
                return BindPatternListRange(receiver, list, source, args[sourceFirst ? 0 : 1], location, index, sourceFirst, preserved);
            }
            if (source.Type == TypeSymbol.String)
                diagnostics.Report("SHP3024", "InsertRange 的 string 来源需要显式选择编码视图。", syntax);
            else if (source.Type is not SequenceTypeSymbol sequence)
                diagnostics.Report("SHP3015", "List.InsertRange 仅接受数组、List、Span 或 ReadOnlySpan 连续来源。", syntax);
            else if (sequence.ElementType != list.ElementType)
                diagnostics.Report("SHP1004", "List.InsertRange 来源与目标元素类型必须相同。", syntax);
            if (!list.ElementType.IsCopy)
                diagnostics.Report("SHP3057", "List.InsertRange 仅复制 Copy 元素，不能隐式克隆拥有值。", syntax);
            return new HirListInsertRange(receiver, index, source, sourceFirst, SameStablePlace(receiver, source), location);
        }
    }
}
