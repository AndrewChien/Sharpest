using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private sealed partial class BodyBinder
    {
        private sealed record UserOperatorCandidate(FunctionSymbol Function, FunctionSymbol Signature, bool Lifted = false);

        private IEnumerable<UserOperatorCandidate> UserOperatorForms(FunctionSymbol function, SyntaxKind token)
        {
            yield return new(function, function);
            if (token is SyntaxKind.TrueKeyword or SyntaxKind.FalseKeyword) yield break;
            var comparison = token is SyntaxKind.EqualsEqualsToken or SyntaxKind.ExclamationEqualsToken or SyntaxKind.LessThanToken or
                SyntaxKind.LessThanEqualsToken or SyntaxKind.GreaterThanToken or SyntaxKind.GreaterThanEqualsToken;
            if (!function.Parameters.All(parameter => ConversionValueType(parameter.Type)) ||
                (comparison ? function.ReturnType != TypeSymbol.Bool : !ConversionValueType(function.ReturnType))) yield break;
            var signature = function with
            {
                Parameters = function.Parameters.Select(parameter => parameter with
                    { Type = frontend.VariantOf(parameter.Type, null, nullable: true) }).ToArray(),
                ReturnType = comparison ? TypeSymbol.Bool : frontend.VariantOf(function.ReturnType, null, nullable: true)
            };
            yield return new(function, signature, true);
        }

        private HirExpression BindLiftedUserOperator(FunctionSymbol function, SyntaxKind token,
            IReadOnlyList<HirExpression> operands, IReadOnlyList<ExpressionSyntax> expressions, string bindingPath)
        {
            var location = operands[0].Location;
            var snapshots = new List<HirDeclare>();
            var tests = new List<HirExpression>();
            var arguments = new List<HirExpression>();
            for (int index = 0; index < operands.Count; index++)
            {
                var parameter = function.Parameters[index];
                var type = frontend.VariantOf(parameter.Type, null, nullable: true);
                var inputType = !IsNull(expressions[index]) && HasStandardArgumentConversion(operands[index].Type, parameter.Type, expressions[index])
                    ? parameter.Type : type;
                var input = IsNull(expressions[index]) ? BindNull(type, expressions[index]) : ConvertExpression(operands[index], expressions[index], inputType, bindingPath + "/operand/" + index);
                RequireType(input, inputType, expressions[index]);
                var borrowed = parameter.Mode == ParameterMode.In && !input.Type.IsCopy;
                var variable = new VariableSymbol(frontend.nextVariable++, "<lifted>", input.Type, location, borrowed ? ParameterMode.In : ParameterMode.Value);
                snapshots.Add(new(variable, borrowed ? new HirBorrowArgument(input, ParameterMode.In, location) : input, location));
                var value = new HirVariable(variable, location);
                var nullable = input.Type is VariantTypeSymbol { IsNullable: true };
                tests.Add(nullable ? new HirVariantTest(value, 1, location) : new HirConstant(1, TypeSymbol.Bool, location));
                HirExpression payload = nullable
                    ? parameter.Mode == ParameterMode.In ? new HirVariantPeek(value, 1, location) : new HirVariantUnwrap(value, 1, location)
                    : value;
                if (parameter.Mode == ParameterMode.In) payload = new HirBorrowArgument(payload, ParameterMode.In, location);
                arguments.Add(payload);
            }
            var both = tests.Skip(1).Aggregate(tests[0], (first, second) => new HirBinary(first, BinaryOperator.LogicalAnd, second, TypeSymbol.Bool, location));
            var call = new HirCall(function, arguments, location);
            HirExpression result;
            if (token is SyntaxKind.EqualsEqualsToken or SyntaxKind.ExclamationEqualsToken)
                result = new HirConditional(both, call, new HirBinary(tests[0],
                    token == SyntaxKind.EqualsEqualsToken ? BinaryOperator.Equal : BinaryOperator.NotEqual, tests[1], TypeSymbol.Bool, location), location);
            else if (token is SyntaxKind.LessThanToken or SyntaxKind.LessThanEqualsToken or SyntaxKind.GreaterThanToken or SyntaxKind.GreaterThanEqualsToken)
                result = new HirBinary(both, BinaryOperator.LogicalAnd, call, TypeSymbol.Bool, location);
            else
            {
                var type = frontend.VariantOf(function.ReturnType, null, nullable: true);
                result = new HirConditional(both, new HirVariant(type, 1, call, location), new HirVariant(type, 0, null, location), location);
            }
            return new HirLiftedOperation(snapshots, result, location);
        }
    }
}
