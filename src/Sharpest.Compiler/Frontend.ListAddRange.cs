using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private readonly HashSet<InvocationExpressionSyntax> listPatternAppends = [];

    private sealed partial class BodyBinder
    {
        private HirExpression BindListAddRange(HirExpression receiver, ListTypeSymbol list, InvocationExpressionSyntax syntax)
        {
            var args = syntax.ArgumentList.Arguments;
            var location = SourceLocation.At(syntax);
            if (args.Count != 1 || args.Any(a => a.NameColon is not null && a.NameColon.Name.Identifier.ValueText != "collection" ||
                !a.RefKindKeyword.IsKind(SyntaxKind.None)))
            {
                diagnostics.Report("SHP3015", "List.AddRange 需要一个按值 collection 来源。", syntax);
                return new HirConstant(0, TypeSymbol.Int, location);
            }
            if (IsReadOnlyPlace(receiver)) diagnostics.Report("SHP3006", "不能通过只读借用向 List 批量追加元素。", syntax);
            var source = BindExpressionCore(args[0].Expression, frontend.SpanOf(list.ElementType, true));
            var preserved = frontend.IsConcreteGenericFunction(function) && frontend.listPatternAppends.Contains(syntax);
            if (preserved || source.Type is not SequenceTypeSymbol && IsCollectionIterationType(source.Type))
            {
                if (frontend.IsOpenFunction(function) && source.Type is not IteratorTypeSymbol) frontend.listPatternAppends.Add(syntax);
                return BindPatternListRange(receiver, list, source, args[0], location, preservePattern: preserved);
            }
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

        private HirPatternListRange BindPatternListRange(HirExpression receiver, ListTypeSymbol list,
            HirExpression source, ArgumentSyntax argument, SourceLocation location, HirExpression? index = null, bool sourceFirst = false, bool preservePattern = false)
        {
            var target = new VariableSymbol(frontend.nextVariable++, "<range-target>", list, location, ParameterMode.Ref);
            var mode = !source.Type.IsBorrowedValue && (IsReadOnlyPlace(source) || IsIterationStorage(source))
                ? ParameterMode.In : ParameterMode.Value;
            var input = new VariableSymbol(frontend.nextVariable++, "<range-source>", source.Type, source.Location, mode);
            var destination = new HirVariable(target, location);
            var body = BindCollectionIteration(argument, argument.Expression, new HirVariable(input, source.Location), destination,
                current => BindPatternListItem(destination, current, argument), preservePattern);
            return new HirPatternListRange(receiver, target, source, input, body, location, index, sourceFirst);
        }

        private HirStatement BindPatternListItem(HirExpression receiver, HirExpression current, ArgumentSyntax argument)
        {
            var site = current.Location;
            var list = (ListTypeSymbol)receiver.Type;
            if (!TupleArrayIdentity.SameElement(current.Type, list.ElementType))
            {
                diagnostics.Report("SHP1004", "List 枚举来源的 Current 与目标元素类型必须相同；需要元素转换时请使用集合表达式展开。", argument);
                return new HirEmpty(site);
            }
            var returnedMode = current is HirCall call ? call.Function.ReturnMode : ParameterMode.Value;
            var mode = returnedMode != ParameterMode.Value && !current.Type.IsCopy ? ParameterMode.In : ParameterMode.Value;
            var item = new VariableSymbol(frontend.nextVariable++, "<current>", current.Type, site, mode);
            var initial = mode == ParameterMode.Value ? current : new HirBorrowArgument(current, mode, site);
            var value = ConvertExpression(new HirVariable(item, site), argument.Expression, list.ElementType, userConversions:false);
            RequireType(value, list.ElementType, argument);
            return new HirBlock([
                new HirDeclare(item, initial, site),
                new HirExpressionStatement(new HirListAdd(receiver, value, site), site)
            ], site);
        }

        private static bool SameStablePlace(HirExpression left, HirExpression right) => (left, right) switch
        {
            (HirVariable a, HirVariable b) => a.Variable == b.Variable,
            (HirField a, HirField b) => a.Field == b.Field && SameStablePlace(a.Receiver, b.Receiver),
            _ => false
        };
    }
}
