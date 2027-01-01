using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private sealed partial class BodyBinder
    {
        private HirExpression BindComparerBinarySearch(InvocationExpressionSyntax syntax, HirExpression receiver,
            SimpleNameSyntax member, TypeSymbol element)
        {
            var supplied = syntax.ArgumentList.Arguments;
            var location = SourceLocation.At(syntax);
            var code = receiver.Type is ListTypeSymbol ? "SHP3015" : "SHP3045";
            var range = supplied.Count == 4;
            var valuePosition = range ? 2 : 0;
            var comparerPosition = valuePosition + 1;
            HirExpression Invalid(string message)
            {
                diagnostics.Report(code, message, syntax);
                return new HirConstant(0, TypeSymbol.Int, location);
            }
            if (member is not IdentifierNameSyntax || supplied.Any(argument => !argument.RefKindKeyword.IsKind(SyntaxKind.None)))
                return Invalid("BinarySearch 需要按值 item/value、comparer，或 List 的 index、count、item、comparer 参数。");
            var names = range ? new[] { "index", "count", "item", "comparer" }
                : new[] { receiver.Type is ListTypeSymbol ? "item" : "value", "comparer" };
            var signature = new FunctionSymbol(-1, "BinarySearch", "", TypeSymbol.Int,
                names.Select(name => new VariableSymbol(-1, name, element, location)).ToArray(), location);
            if (!BindNamedArgumentOrder(signature, supplied, syntax, out var order, reportErrors: false))
                return Invalid("BinarySearch 的参数名、位置或数量不匹配。");
            if (!element.IsCopy || element.IsBorrowedValue)
            {
                diagnostics.Report("SHP3057", "BinarySearch 比较器重载当前需要非借用 Copy 元素。", syntax);
                return new HirConstant(0, TypeSymbol.Int, location);
            }
            order ??= Enumerable.Range(0, supplied.Count).ToArray();
            var comparerSyntax = supplied[Array.IndexOf(order, comparerPosition)].Expression;
            while (comparerSyntax is ParenthesizedExpressionSyntax parentheses) comparerSyntax = parentheses.Expression;
            var useDefault = receiver.Type is ListTypeSymbol &&
                (comparerSyntax.IsKind(SyntaxKind.NullLiteralExpression) || comparerSyntax.IsKind(SyntaxKind.DefaultLiteralExpression));
            var arguments = new HirExpression?[supplied.Count];
            for (var index = 0; index < supplied.Count; index++)
            {
                var position = order[index];
                if (position == comparerPosition && useDefault) continue;
                var target = position == comparerPosition ? null : position == valuePosition ? element : TypeSymbol.Int;
                arguments[position] = BindExpression(supplied[index].Expression, target);
                if (target is not null) RequireType(arguments[position]!, target, supplied[index]);
            }
            var comparer = arguments[comparerPosition];
            if (comparer is not null && (!comparer.Type.IsCopy || comparer.Type.IsBorrowedValue))
            {
                diagnostics.Report("SHP3057", "BinarySearch 当前需要非借用 Copy 结构体比较器，以按值保留独立状态。", syntax);
                return new HirConstant(0, TypeSymbol.Int, location);
            }
            var compare = comparer is null ? null : ResolveSequenceCompare(comparer.Type, element);
            var comparable = useDefault ? ResolveComparable(element) : null;
            if (useDefault ? !IsNumeric(ScalarStorage(element)) && element != TypeSymbol.Bool && comparable is null : compare is null)
                return Invalid("BinarySearch 需要元素默认顺序或名义实现 System.Collections.Generic.IComparer<T>.Compare(T x, T y) 的结构体比较器。");
            var source = receiver.Type is SpanTypeSymbol { ReadOnly: true } ? receiver
                : MakeView(frontend.SpanOf(element, true), receiver, null, null, syntax);
            return new HirBinarySearch(source, arguments[valuePosition]!, location, comparer, compare,
                !range && !useDefault && order[0] == comparerPosition, Comparable: comparable,
                Index: range ? arguments[0] : null, Count: range ? arguments[1] : null,
                ArgumentEvaluationOrder: range ? order : null);
        }

        private FunctionSymbol? ResolveSequenceCompare(TypeSymbol comparerType, TypeSymbol element) =>
            ResolveSequenceMethod(comparerType, element, "System.Collections.Generic.IComparer`1", "Compare", 2);

        private FunctionSymbol? ResolveEquality(TypeSymbol element) =>
            ResolveSequenceMethod(element, element, "System.IEquatable`1", "Equals", 1, TypeSymbol.Bool);

        private FunctionSymbol? ResolveComparable(TypeSymbol element) =>
            ResolveSequenceMethod(element, element, "System.IComparable`1", "CompareTo", 1);

        private FunctionSymbol? ResolveSequenceMethod(TypeSymbol comparerType, TypeSymbol element,
            string interfaceName, string methodName, int arity, TypeSymbol? resultType = null)
        {
            var interfaces = comparerType switch
            {
                NamedTypeSymbol { IsStruct: true } named => named.Interfaces,
                TypeParameterSymbol parameter => parameter.Interfaces,
                _ => Array.Empty<NamedTypeSymbol>()
            };
            var definition = frontend.types.GetValueOrDefault(interfaceName);
            var contract = InterfaceClosure(interfaces).FirstOrDefault(candidate => candidate.IsInterface &&
                ReferenceEquals(candidate.GenericDefinition ?? candidate, definition) &&
                candidate.TypeArguments.Count == 1 && candidate.TypeArguments[0] == element);
            var required = contract is null ? null : frontend.functions.Values.FirstOrDefault(method =>
                method.Container == contract.FullName && method.SourceName == methodName && method.Receiver is not null &&
                method.TypeArguments.Count == 0 && method.ReturnMode == ParameterMode.Value && method.ReturnType == (resultType ?? TypeSymbol.Int) &&
                method.Parameters.Count == arity + 1 && method.Parameters.Skip(1).All(parameter => parameter.Type == element && parameter.Mode == ParameterMode.Value));
            return required is null ? null : comparerType is NamedTypeSymbol namedComparer
                ? frontend.FindInterfaceImplementation(namedComparer, required)
                : frontend.ConstraintMethod((TypeParameterSymbol)comparerType, required);
        }
    }
}
