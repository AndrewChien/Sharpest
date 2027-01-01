using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private sealed partial class BodyBinder
    {
        private HirExpression? BindNumericClamp(InvocationExpressionSyntax syntax)
        {
            if (syntax.Expression is not MemberAccessExpressionSyntax access || access.Name.Identifier.ValueText != "Clamp" ||
                access.Expression is not PredefinedTypeSyntax && IsValueReceiver(access.Expression)) return null;
            var type = access.Expression is PredefinedTypeSyntax primitive ? NumericTypes.FromKeyword(primitive.Keyword.Kind())
                : frontend.ResolveType(access.Expression.ToString(), function.Container, access.Expression) ?? frontend.NativeIntegerType(access.Expression);
            if (!NumericTypes.IsNumeric(type) || type == TypeSymbol.Char) return null;
            var location = SourceLocation.At(syntax);
            var supplied = syntax.ArgumentList.Arguments;
            if (access.Name is not IdentifierNameSyntax || supplied.Count != 3 ||
                supplied.Any(argument => !argument.RefKindKeyword.IsKind(SyntaxKind.None)))
            {
                diagnostics.Report("SHP1004", "数值 Clamp 需要 value、min、max 三个按值实参。", syntax);
                return new HirConstant(0, type!, location);
            }
            var parameters = new[] { "value", "min", "max" }.Select(name => new VariableSymbol(-1, name, type!, location)).ToArray();
            var signature = new FunctionSymbol(-1, "Clamp", type!.ToString(), type, parameters, location);
            if (!BindNamedArgumentOrder(signature, supplied, syntax, out var order)) return new HirConstant(0, type, location);
            var snapshots = new List<HirDeclare>();
            var values = new HirExpression[3];
            for (int index = 0; index < supplied.Count; index++)
            {
                var argument = BindExpression(supplied[index].Expression, type);
                RequireType(argument, type, supplied[index]);
                var variable = new VariableSymbol(frontend.nextVariable++, "<clamp>", type, location);
                snapshots.Add(new(variable, argument, location));
                values[order?[index] ?? index] = new HirVariable(variable, location);
            }
            var invalid = new HirBinary(values[1], BinaryOperator.Greater, values[2], TypeSymbol.Bool, location);
            var check = new VariableSymbol(frontend.nextVariable++, "<clamp-range>", TypeSymbol.Bool, location);
            snapshots.Add(new(check, new HirUnary(UnaryOperator.PanicIfTrue, invalid, TypeSymbol.Bool, location), location));
            var above = new HirConditional(new HirBinary(values[0], BinaryOperator.Greater, values[2], TypeSymbol.Bool, location), values[2], values[0], location);
            var result = new HirConditional(new HirBinary(values[0], BinaryOperator.Less, values[1], TypeSymbol.Bool, location), values[1], above, location);
            return new HirLiftedOperation(snapshots, result, location);
        }
    }
}
