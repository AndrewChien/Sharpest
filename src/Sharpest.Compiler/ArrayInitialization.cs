namespace Sharpest.Compiler;

// A deliberately closed region: a fresh scalar buffer, one counted write loop,
// and an optional constant-size suffix. Nothing can observe the default values.
internal static class ArrayInitialization
{
    public static IEnumerable<(HirExpression Allocation, HirIndex LoopIndex)> Prove(HirBlock block)
    {
        var statements = block.Statements;
        for (var at = 0; at + 1 < statements.Count; at++)
        {
            if (Single(statements[at]) is not HirDeclare { Variable.Mode: ParameterMode.Value,
                    Initializer: { } allocation } declaration ||
                allocation is not (HirNewArray { Initializers.Count: 0 } or HirStackAlloc { Initializers.Count: 0 }) ||
                !Scalar(((SequenceTypeSymbol)allocation.Type).ElementType) || statements[at + 1] is not HirFor loop ||
                Single(loop.Initializer) is not HirDeclare { Initializer: HirConstant { Value: 0 } } index ||
                index.Variable.Type != TypeSymbol.Int || index.Variable.Mode != ParameterMode.Value ||
                loop.Condition is not HirBinary { Operator: BinaryOperator.Less } condition ||
                !Variable(condition.Left, index.Variable) ||
                Single(loop.Body) is not HirExpressionStatement { Expression: HirAssign { CompoundOperator: null, Previous: null,
                    Target: HirIndex { FromEnd: false, EncodedIndex: false } target } assignment } ||
                !Variable(target.Receiver, declaration.Variable) || !Variable(target.Index, index.Variable) ||
                !AdvancesOnce(loop, assignment.Value, index.Variable)) continue;

            // Reading this fresh array's Length is also an exact full-coverage bound.
            if (condition.Right is HirArrayLength length && Variable(length.Receiver, declaration.Variable))
            {
                yield return (allocation, target);
                continue;
            }
            var bound = allocation is HirNewArray array ? array.Length : ((HirStackAlloc)allocation).Length;
            var suffix = 0;
            if (bound is HirBinary { Operator: BinaryOperator.Add, Right: HirConstant { Value: > 0 } extra } add)
            {
                bound = add.Left;
                if (extra.Value > int.MaxValue) continue;
                suffix = (int)extra.Value;
            }
            if (!StableBound(bound) || !Same(bound, condition.Right) || suffix > statements.Count - at - 2) continue;
            var complete = true;
            for (var offset = 0; offset < suffix; offset++)
            {
                if (statements[at + 2 + offset] is not HirExpressionStatement { Expression: HirAssign {
                        CompoundOperator: null, Previous: null, Target: HirIndex { FromEnd: false, EncodedIndex: false } tail } write } ||
                    !Variable(tail.Receiver, declaration.Variable) || !Offset(tail.Index, bound, offset) || !Pure(write.Value))
                {
                    complete = false;
                    break;
                }
            }
            // If bound is negative but bound+suffix is a valid allocation length,
            // the first suffix store panics before any read or escape. Scalar drop
            // only releases storage. Overflowed/negative lengths keep their guard.
            // A successful allocation has length >= 0. If n >= 0, n+k cannot
            // wrap to another nonnegative int for positive k, so i<n implies
            // 0<=i<n<=length. If n<0 the loop is never entered. Only this
            // exact loop target is proven; suffix stores keep their guards.
            if (complete) yield return (allocation, target);
        }
    }

    private static bool AdvancesOnce(HirFor loop, HirExpression value, VariableSymbol index) =>
        loop.Incrementors.Count == 1 && loop.Incrementors[0] is HirIncrement { Delta: 1 } step &&
        Variable(step.Target, index) && Pure(value) ||
        // Assignment lowering captures a[i]'s address before evaluating the RHS.
        // Both ++i and i++ advance once; neither can overflow before i reaches
        // the nonnegative int bound. No other RHS effect is admitted here.
        loop.Incrementors.Count == 0 && value is HirIncrement { Delta: 1 } writeStep &&
        Variable(writeStep.Target, index);

    private static HirStatement? Single(HirStatement? statement)
    {
        while (statement is HirBlock { Statements.Count: 1 } block) statement = block.Statements[0];
        return statement;
    }

    private static bool Scalar(TypeSymbol type) => IntegerTypes.IsInteger(type) || type == TypeSymbol.Bool;

    private static bool Variable(HirExpression expression, VariableSymbol variable) =>
        expression is HirVariable value && value.Variable.Id == variable.Id;

    private static bool StableBound(HirExpression expression) => expression is HirConstant ||
        expression is HirVariable { Variable.Mode: ParameterMode.Value, Type: var type } && type == TypeSymbol.Int;

    private static bool Same(HirExpression left, HirExpression right) => (left, right) switch
    {
        (HirConstant a, HirConstant b) => a.Value == b.Value && a.Type == b.Type,
        (HirVariable a, HirVariable b) => a.Variable.Id == b.Variable.Id,
        _ => false
    };

    private static bool Offset(HirExpression expression, HirExpression bound, int offset) =>
        offset == 0 && Same(expression, bound) ||
        expression is HirBinary { Operator: BinaryOperator.Add, Right: HirConstant delta } add &&
        delta.Value == offset && Same(add.Left, bound);

    private static bool Pure(HirExpression expression) => expression switch
    {
        HirConstant => true,
        HirVariable variable => Scalar(variable.Type),
        HirUnary unary => Pure(unary.Operand),
        HirBinary binary => Pure(binary.Left) && Pure(binary.Right),
        _ => false
    };
}
