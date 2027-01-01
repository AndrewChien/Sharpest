using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private sealed partial class BodyBinder
    {
        private readonly Dictionary<LambdaExpressionSyntax, HirExpression?[]> lambdaDefaults = [];

        private HirExpression?[] GetLambdaDefaults(LambdaExpressionSyntax syntax, IReadOnlyList<ParameterSyntax> supplied,
            IReadOnlyList<VariableSymbol> parameters)
        {
            if (lambdaDefaults.TryGetValue(syntax, out var existing)) return existing;
            var values = new HirExpression?[parameters.Count];
            lambdaDefaults.Add(syntax, values);
            var optionalSeen = false;
            for (int index = 0; index < supplied.Count; index++)
            {
                var parameter = supplied[index];
                if (parameter.Default is { } fallback)
                {
                    optionalSeen = true;
                    if (parameter.Type is null || parameters[index].Mode is ParameterMode.Ref or ParameterMode.Out)
                        diagnostics.Report("SHP3050", "lambda 可选参数需要明确类型，且不能使用 ref/out。", parameter);
                    values[index] = BindParameterDefault(parameters[index].Type, fallback.Value);
                }
                else if (optionalSeen)
                    diagnostics.Report("SHP3050", "必需参数不能出现在可选参数之后。", parameter);
            }
            return values;
        }
    }
}
