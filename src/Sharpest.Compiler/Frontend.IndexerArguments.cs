using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private readonly Dictionary<BracketedArgumentListSyntax, int[]> indexerArgumentOrders = [];

    private sealed partial class BodyBinder
    {
        private (HirExpression[] Values, int[] Order)? BindIndexerArguments(FunctionSymbol accessor,
            BracketedArgumentListSyntax syntax, bool setter = false)
        {
            var signature = setter ? accessor with { Parameters = accessor.Parameters.SkipLast(1).ToArray() } : accessor;
            int[]? order;
            if (frontend.IsConcreteGenericFunction(function) && frontend.indexerArgumentOrders.TryGetValue(syntax, out var original))
                order = original;
            else if (!BindNamedArgumentOrder(signature, syntax.Arguments, syntax, out order)) return null;
            order ??= Enumerable.Range(0, syntax.Arguments.Count).ToArray();
            if (frontend.IsOpenFunction(function)) frontend.indexerArgumentOrders.TryAdd(syntax, order);
            var values = new HirExpression[syntax.Arguments.Count];
            for (var index = 0; index < syntax.Arguments.Count; index++)
            {
                var position = order[index];
                values[position] = BindCallArgument(syntax.Arguments[index], accessor.Parameters[position + 1]);
            }
            return (values, order);
        }
    }
}
