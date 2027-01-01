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
            HirExpression Invalid(string message)
            {
                diagnostics.Report(code, message, syntax);
                return new HirConstant(0, TypeSymbol.Int, location);
            }
            if (member is not IdentifierNameSyntax || supplied.Any(argument => !argument.RefKindKeyword.IsKind(SyntaxKind.None)))
                return Invalid("BinarySearch 比较器重载需要两个按值参数。");
            var names = new[] { receiver.Type is ListTypeSymbol ? "item" : "value", "comparer" };
            var signature = new FunctionSymbol(-1, "BinarySearch", "", TypeSymbol.Int,
                names.Select(name => new VariableSymbol(-1, name, element, location)).ToArray(), location);
            if (!BindNamedArgumentOrder(signature, supplied, syntax, out var order, reportErrors: false))
                return Invalid("BinarySearch 的参数名、位置或数量不匹配。");
            if (!element.IsCopy || element.IsBorrowedValue)
            {
                diagnostics.Report("SHP3057", "BinarySearch 比较器重载当前需要非借用 Copy 元素。", syntax);
                return new HirConstant(0, TypeSymbol.Int, location);
            }
            order ??= [0, 1];
            var arguments = new HirExpression[2];
            for (var index = 0; index < supplied.Count; index++)
            {
                var position = order[index];
                arguments[position] = BindExpression(supplied[index].Expression, position == 0 ? element : null);
                if (position == 0) RequireType(arguments[position], element, supplied[index]);
            }
            var comparer = arguments[1];
            if (!comparer.Type.IsCopy || comparer.Type.IsBorrowedValue)
            {
                diagnostics.Report("SHP3057", "BinarySearch 当前需要非借用 Copy 结构体比较器，以按值保留独立状态。", syntax);
                return new HirConstant(0, TypeSymbol.Int, location);
            }
            var compare = ResolveSequenceCompare(comparer.Type, element);
            if (compare is null) return Invalid("BinarySearch 需要名义实现 System.Collections.Generic.IComparer<T>.Compare(T x, T y) 的结构体比较器。");
            var source = receiver.Type is SpanTypeSymbol { ReadOnly: true } ? receiver
                : MakeView(frontend.SpanOf(element, true), receiver, null, null, syntax);
            return new HirBinarySearch(source, arguments[0], location, comparer, compare, order[0] == 1);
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
