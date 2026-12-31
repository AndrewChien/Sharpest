namespace Sharpest.Compiler;

internal sealed partial class Lowering
{
    private static bool HasPatternBindings(HirExpression expression) => expression switch
    {
        HirIsPattern => true,
        HirVariantIsPattern => true,
        HirPatternQuery => true,
        HirUnary { Operator: UnaryOperator.Not } unary => HasPatternBindings(unary.Operand),
        HirBinary { Operator: BinaryOperator.LogicalAnd or BinaryOperator.LogicalOr } binary =>
            HasPatternBindings(binary.Left) || HasPatternBindings(binary.Right),
        HirBinary { Operator: BinaryOperator.Equal or BinaryOperator.NotEqual, Right: HirConstant { Type: var type } } binary
            when type == TypeSymbol.Bool => HasPatternBindings(binary.Left),
        HirBinary { Operator: BinaryOperator.Equal or BinaryOperator.NotEqual, Left: HirConstant { Type: var type } } binary
            when type == TypeSymbol.Bool => HasPatternBindings(binary.Right),
        HirConditional choice => HasPatternBindings(choice.Condition) || HasPatternBindings(choice.WhenTrue) || HasPatternBindings(choice.WhenFalse),
        _ => false
    };

    private void LowerFullCondition(HirExpression expression, LirBlock whenTrue, LirBlock whenFalse)
    {
        if (!HasPatternBindings(expression))
        {
            var value = FullExpression(expression);
            current.Terminator = new LirBranch(value, whenTrue.Id, whenFalse.Id, expression.Location);
            return;
        }
        var passed = NewBlock();
        var failed = NewBlock();
        LowerCondition(expression, passed, failed);
        // Both outcomes end the same full expression, before either body runs.
        // Slots constructed on just one path are already safe to drop empty.
        foreach (var (exit, target) in new[] { (passed, whenTrue), (failed, whenFalse) })
        {
            current = exit;
            foreach (var owner in expressionOwners.AsEnumerable().Reverse())
                current.Instructions.Add(new LirDrop(owner, expression.Location));
            Goto(target, expression.Location);
        }
        expressionOwners.Clear();
    }

    private Operand LowerBoolean(HirExpression expression)
    {
        var result = Temporary(TypeSymbol.Bool, expression.Location);
        var whenTrue = NewBlock();
        var whenFalse = NewBlock();
        var join = NewBlock();
        LowerCondition(expression, whenTrue, whenFalse);
        current = whenTrue;
        Transfer(result, Operand.Bool(true), expression.Location);
        Goto(join, expression.Location);
        current = whenFalse;
        Transfer(result, Operand.Bool(false), expression.Location);
        Goto(join, expression.Location);
        current = join;
        return Operand.From(result);
    }

    private void LowerCondition(HirExpression expression, LirBlock whenTrue, LirBlock whenFalse)
    {
        if (!HasPatternBindings(expression))
        {
            var value = LowerExpression(expression);
            current.Terminator = new LirBranch(value, whenTrue.Id, whenFalse.Id, expression.Location);
            return;
        }
        var location = expression.Location;
        switch (expression)
        {
            case HirPatternQuery query:
                LowerPatternCondition(query, whenTrue, whenFalse);
                break;
            case HirIsPattern pattern:
                var input = LowerExpression(pattern.Input);
                var matched = NewBlock();
                var test = pattern.IsIrrefutable ? Operand.Bool(true) : LowerScalarMembership(input, pattern.Matches, location);
                current.Terminator = new LirBranch(test, matched.Id, whenFalse.Id, location);
                current = matched;
                foreach (var binding in pattern.Bindings) Transfer(variables[binding.Id], input, binding.Location);
                Goto(whenTrue, location);
                break;
            case HirVariantIsPattern variant:
                LowerVariantCondition(variant, whenTrue, whenFalse);
                break;
            case HirUnary unary:
                LowerCondition(unary.Operand, whenFalse, whenTrue);
                break;
            case HirBinary { Operator: BinaryOperator.LogicalAnd or BinaryOperator.LogicalOr } binary:
                var right = NewBlock();
                var and = binary.Operator == BinaryOperator.LogicalAnd;
                LowerCondition(binary.Left, and ? right : whenTrue, and ? whenFalse : right);
                current = right;
                LowerCondition(binary.Right, whenTrue, whenFalse);
                break;
            case HirBinary binary:
                var constant = binary.Right as HirConstant ?? (HirConstant)binary.Left;
                var operand = binary.Right is HirConstant ? binary.Left : binary.Right;
                var same = (constant.Value != 0) == (binary.Operator == BinaryOperator.Equal);
                LowerCondition(operand, same ? whenTrue : whenFalse, same ? whenFalse : whenTrue);
                break;
            case HirConditional choice:
                var trueChoice = NewBlock();
                var falseChoice = NewBlock();
                LowerCondition(choice.Condition, trueChoice, falseChoice);
                current = trueChoice;
                LowerCondition(choice.WhenTrue, whenTrue, whenFalse);
                current = falseChoice;
                LowerCondition(choice.WhenFalse, whenTrue, whenFalse);
                break;
            default: throw new InvalidOperationException($"Unhandled pattern condition {expression.GetType().Name}.");
        }
    }

    private void LowerVariantCondition(HirVariantIsPattern pattern, LirBlock whenTrue, LirBlock whenFalse)
    {
        var location = pattern.Location;
        var source = LowerBorrowPlace(pattern.Input);
        var sourceLoan = $"variant{loan++}";
        current.Instructions.Add(new LirBorrowStart(sourceLoan, source, location));
        source = source with { ThroughLoan = sourceLoan };
        var matched = NewBlock();
        var rejected = NewBlock();
        var type = (VariantTypeSymbol)pattern.Input.Type;
        ScalarPatternRange Domain(int tag)
        {
            if (tag == 0) return new(0, 0);
            var payload = tag == 1 ? type.ValueType : type.ErrorType!;
            if (payload is EnumTypeSymbol enumeration) payload = enumeration.UnderlyingType;
            return payload == TypeSymbol.Bool ? new(0, 1) : payload == TypeSymbol.Byte ? new(0, 255)
                : payload == TypeSymbol.Char ? new(0, 65535) : new(int.MinValue, int.MaxValue);
        }
        var tags = type.IsOption ? new[] { 0, 1 } : new[] { 1, 2 };
        var exhaustive = tags.All(tag => pattern.Cases.Any(item => item.Tag == tag &&
            item.Matches.Count == 1 && item.Matches[0] == Domain(tag)));
        // Valid initialized variants have no other source states. Omitting the
        // last test also preserves assignment facts for irrefutable captures.
        LowerVariantMembership(source, exhaustive ? pattern.Cases.Take(pattern.Cases.Count - 1).ToArray() : pattern.Cases,
            matched, exhaustive ? matched : rejected, location);
        current = matched;
        foreach (var binding in pattern.Bindings)
            current.Instructions.Add(new LirVariantPeek(variables[binding.Variable.Id], source, binding.Tag, binding.Variable.Location));
        current.Instructions.Add(new LirBorrowEnd(sourceLoan, location));
        Goto(whenTrue, location);
        current = rejected;
        current.Instructions.Add(new LirBorrowEnd(sourceLoan, location));
        Goto(whenFalse, location);
    }
}
