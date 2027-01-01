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
                LirBinary { IsChecked: true, Operator: BinaryOperator.Add or BinaryOperator.Subtract or BinaryOperator.Multiply } binary => CheckedIntrinsic(binary.Operator, IntegerTypes.IsUInt(binary.Left.Type)),
                LirUnary { IsChecked: true, Operator: UnaryOperator.Negate } => CheckedIntrinsic(BinaryOperator.Subtract),
                _ => null
            }).OfType<string>().Distinct();
        foreach (var op in operations)
            Line($"declare {{ i32, i1 }} @llvm.{op}.with.overflow.i32(i32, i32)");
    }

    private void EmitCheckedArithmetic(Slot target, BinaryOperator op, string left, string right)
    {
        var pair = Register($"call {{ i32, i1 }} @llvm.{CheckedIntrinsic(op, IntegerTypes.IsUInt(target.Type))}.with.overflow.i32(i32 {left}, i32 {right})");
        EmitOverflowGuard(Register($"extractvalue {{ i32, i1 }} {pair}, 1"));
        Store(target, Register($"extractvalue {{ i32, i1 }} {pair}, 0"));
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
