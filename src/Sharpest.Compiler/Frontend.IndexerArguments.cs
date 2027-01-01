using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private readonly Dictionary<BracketedArgumentListSyntax, int[]> indexerArgumentOrders = [];

    private sealed partial class BodyBinder
    {
        private (IndexerSymbol Symbol, HirExpression[] Values, int[] Order)? BindIndexer(NamedTypeSymbol owner,
            BracketedArgumentListSyntax syntax)
            => BindIndexer(frontend.indexers[owner], syntax);

        private (IndexerSymbol Symbol, HirExpression[] Values, int[] Order)? BindIndexer(List<IndexerSymbol> overloads,
            BracketedArgumentListSyntax syntax, bool constrained = false)
        {
            if (overloads.Count == 0) return null;
            var inferred = new Dictionary<int, HirExpression>();
            var tuples = new Dictionary<ExpressionSyntax, HirExpression>();
            var signature = SelectOverload("this[]", overloads.Select(indexer => indexer.Signature).ToList(),
                syntax.Arguments, syntax, inferred, tuples, constructor: false);
            if (signature is null) return null;
            if (!constrained && frontend.IsOpenFunction(function)) frontend.overloadBindings.TryAdd(syntax, signature.Name);
            if (BindIndexerArguments(signature, syntax, inferred, tuples) is not { } arguments) return null;
            return (overloads.Single(indexer => ReferenceEquals(indexer.Signature, signature)), arguments.Values, arguments.Order);
        }

        private (HirExpression[] Values, int[] Order)? BindIndexerArguments(FunctionSymbol signature,
            BracketedArgumentListSyntax syntax, Dictionary<int, HirExpression>? inferred = null,
            Dictionary<ExpressionSyntax, HirExpression>? tuples = null)
        {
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
                var argument = syntax.Arguments[index];
                var parameter = signature.Parameters[position + 1];
                var input = inferred?.GetValueOrDefault(index);
                if (input is null && tuples is not null && WithoutParentheses(argument.Expression) is TupleExpressionSyntax or CollectionExpressionSyntax)
                    input = BindConstructorTupleExpression(argument.Expression, parameter.Type, tuples);
                values[position] = BindCallArgument(argument, parameter, input);
            }
            return (values, order);
        }
    }
}
