namespace Sharpest.Compiler;

internal sealed partial class LlvmEmitter
{
    private static string CheckedIntrinsic(BinaryOperator op, bool unsigned = false) => (unsigned ? "u" : "s") + (op switch
    {
        BinaryOperator.Add => "add", BinaryOperator.Subtract => "sub", BinaryOperator.Multiply => "mul",
        _ => throw new InvalidOperationException("非溢出算术运算。")
    });

    private void EmitCheckedDeclarations(LirProgram program)
    {
        var operations = program.Functions.SelectMany(function => function.Blocks).SelectMany(block => block.Instructions)
            .Select(instruction => instruction switch
            {
                LirBinary { IsChecked: true, Operator: BinaryOperator.Add or BinaryOperator.Subtract or BinaryOperator.Multiply } binary when !NumericTypes.IsFloating(binary.Left.Type) => CheckedIntrinsic(binary.Operator, IntegerTypes.IsUnsigned(binary.Left.Type)) + ".with.overflow." + Type(binary.Left.Type),
                LirUnary { IsChecked: true, Operator: UnaryOperator.Negate } unary when !NumericTypes.IsFloating(unary.Operand.Type) => CheckedIntrinsic(BinaryOperator.Subtract) + ".with.overflow." + Type(unary.Operand.Type),
                _ => null
            }).OfType<string>().Distinct();
        foreach (var op in operations)
        {
            var type = op[(op.LastIndexOf('.') + 1)..];
            Line($"declare {{ {type}, i1 }} @llvm.{op}({type}, {type})");
        }
    }

    private void EmitCheckedArithmetic(Slot target, BinaryOperator op, string left, string right)
    {
        var type = Type(target.Type);
        var pair = Register($"call {{ {type}, i1 }} @llvm.{CheckedIntrinsic(op, IntegerTypes.IsUnsigned(target.Type))}.with.overflow.{type}({type} {left}, {type} {right})");
        EmitOverflowGuard(Register($"extractvalue {{ {type}, i1 }} {pair}, 1"));
        Store(target, Register($"extractvalue {{ {type}, i1 }} {pair}, 0"));
    }

    private void EmitOverflowGuard(string overflow)
    {
        var id = guard++;
        Line($"  br i1 {overflow}, label %overflow{id}, label %overflow_ok{id}");
        Line($"overflow{id}:");
        Line("  call void @ExitProcess(i32 70)");
        Line("  unreachable");
        Line($"overflow_ok{id}:");
    }
}
