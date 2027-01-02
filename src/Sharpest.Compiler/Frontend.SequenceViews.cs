using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private sealed partial class BodyBinder
    {
        private HirExpression BindSequenceView(InvocationExpressionSyntax syntax, HirExpression receiver, string method)
        {
            var supplied = syntax.ArgumentList.Arguments;
            var location = SourceLocation.At(syntax);
            var array = method == "AsSpan";
            if (!(array ? receiver.Type is ArrayTypeSymbol && supplied.Count is 0 or 1 or 2
                    : receiver.Type is SpanTypeSymbol && supplied.Count is 1 or 2) ||
                supplied.Any(argument => !argument.RefKindKeyword.IsKind(SyntaxKind.None)))
                return Invalid();
            var sequence = (SequenceTypeSymbol)receiver.Type;
            var type = frontend.SpanOf(sequence.ElementType, receiver.Type is SpanTypeSymbol { ReadOnly: true });
            string[] names = supplied.Count switch { 0 => [], 1 => ["start"], _ => ["start", "length"] };
            var signatures = new List<FunctionSymbol> { Signature("Int", names.Select(name => new VariableSymbol(-1, name, TypeSymbol.Int, location)).ToArray()) };
            if (array && supplied.Count == 1)
            {
                if (frontend.indexValueType is { } index)
                    signatures.Add(Signature("Index", [new(-1, "startIndex", index, location)]));
                if (frontend.rangeValueType is { } range)
                    signatures.Add(Signature("Range", [new(-1, "range", range, location)]));
            }
            var inferred = new Dictionary<int, HirExpression>();
            var target = SelectOverload(method, signatures, supplied, syntax, inferred, [], constructor: false);
            if (target is null) return new HirConstant(0, TypeSymbol.Int, location);
            if (!BindNamedArgumentOrder(target, supplied, syntax, out var order, reportErrors: false)) return Invalid();
            order ??= Enumerable.Range(0, supplied.Count).ToArray();
            var values = new HirExpression[supplied.Count];
            for (var index = 0; index < supplied.Count; index++)
                values[order[index]] = BindCallArgument(supplied[index], target.Parameters[order[index]], inferred.GetValueOrDefault(index));
            if (array && values.Length == 1)
            {
                if (frontend.indexValueType is { } index && values[0].Type == index)
                {
                    var whole = MakeView(type, receiver, null, null, syntax);
                    return new HirRange(whole.ViewType, whole.Receiver, new HirField(values[0], index.Fields[0], values[0].Location),
                        null, false, false, location) { StartEncoded = true };
                }
                if (frontend.rangeValueType is { } range && values[0].Type == range)
                {
                    var whole = MakeView(type, receiver, null, null, syntax);
                    return new HirRange(whole.ViewType, whole.Receiver, null, null, false, false, location) { RangeValue = values[0] };
                }
            }
            return MakeView(type, receiver, values.ElementAtOrDefault(0), values.ElementAtOrDefault(1), syntax)
                with { LengthFirst = order.Length == 2 && order[0] == 1 };

            FunctionSymbol Signature(string suffix, VariableSymbol[] parameters) =>
                new(-1, method + "$" + suffix, "<SequenceView>", type, parameters, location, IsAccessibleOutsideContainer: true);

            HirExpression Invalid()
            {
                diagnostics.Report("SHP3013", "Slice 需要视图和 start[,length]；数组 AsSpan 接受可选 start[,length]、Index startIndex 或 Range range，参数须按值且名称匹配。", syntax);
                return new HirConstant(0, TypeSymbol.Int, location);
            }
        }
    }
}
