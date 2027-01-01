using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private sealed partial class BodyBinder
    {
        private HirExpression? BindListConvertAll(InvocationExpressionSyntax syntax, HirExpression? receiver)
        {
            if (receiver?.Type is not ListTypeSymbol list || CalledMember(syntax) is not { Identifier.ValueText: "ConvertAll" } member)
                return null;
            var arguments = syntax.ArgumentList.Arguments;
            var location = SourceLocation.At(syntax);
            if (arguments.Count != 1 || arguments[0].NameColon is { Name.Identifier.ValueText: not "converter" } ||
                !arguments[0].RefKindKeyword.IsKind(SyntaxKind.None) || member is GenericNameSyntax { TypeArgumentList.Arguments.Count: not 1 })
            {
                diagnostics.Report("SHP3015", "List.ConvertAll 需要单个按值 converter 参数及可选的单个输出类型实参。", syntax);
                return new HirConstant(0, TypeSymbol.Int, location);
            }
            if (!list.ElementType.IsCopy)
            {
                diagnostics.Report("SHP3057", "List.ConvertAll 当前仅支持 Copy 输入，不能隐式复制拥有元素供按值回调使用。", syntax);
                return new HirConstant(0, TypeSymbol.Int, location);
            }
            var expression = arguments[0].Expression;
            HirExpression? value = null;
            TypeSymbol? output;
            if (member is GenericNameSyntax generic)
                output = frontend.BindType(generic.TypeArgumentList.Arguments[0], false, function.Container);
            else if (NeedsDelegateTarget(expression))
            {
                var signature = new FunctionSymbol(-1, "<converter-input>", function.Container, TypeSymbol.Void,
                    [new VariableSymbol(-1, "input", list.ElementType, location)], location);
                if (WithoutParentheses(expression) is AnonymousFunctionExpressionSyntax lambda)
                {
                    if (lambda is ParenthesizedLambdaExpressionSyntax { ReturnType: { } result } && MatchesLambdaReturnMode(lambda, ParameterMode.Value))
                        output = frontend.BindType(result, true, function.Container);
                    else
                    {
                        PrepareLambdaInput(lambda, [signature]);
                        output = lambdaInputs.TryGetValue(lambda, out var input) ? input.Binder.InferLambdaReturnType(input) : null;
                    }
                }
                else output = InferMethodGroupResult(expression, signature);
            }
            else
            {
                value = BindExpression(expression);
                output = value.Type is DelegateTypeSymbol { IsConverter: true } callable && callable.TypeArguments[0] == list.ElementType
                    ? callable.Invoke.ReturnType : null;
            }
            if (output is null || output == TypeSymbol.Void)
            {
                diagnostics.Report("SHP3038", "无法从 converter 推断 ConvertAll 的输出类型，请提供有效 Converter 或显式类型实参。", syntax);
                return new HirConstant(0, TypeSymbol.Int, location);
            }
            if (!frontend.CheckGenericArguments([new TypeParameterSymbol("TOutput", TypeParameterConstraint.Any)], [output], "List.ConvertAll", syntax))
                return new HirConstant(0, TypeSymbol.Int, location);
            var target = frontend.BuiltinDelegate(false, [list.ElementType, output], location, converter: true);
            value ??= BindExpression(expression, target);
            RequireType(value, target, expression);
            return new HirListConvertAll(receiver, value, frontend.ListOf(output), location);
        }
    }
}
