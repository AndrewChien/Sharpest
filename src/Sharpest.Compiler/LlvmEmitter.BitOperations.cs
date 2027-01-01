namespace Sharpest.Compiler;

internal sealed partial class LlvmEmitter
{
    private void EmitBitOperationDeclarations(LirProgram program)
    {
        var instructions = program.Functions.SelectMany(f => f.Blocks).SelectMany(b => b.Instructions).ToArray();
        foreach (var (name, type) in instructions.OfType<LirUnary>()
            .Select(i => (Name: IntegerBitOperations.CountIntrinsic(i.Operator), Type: Type(i.Operand.Type)))
            .Where(i => i.Name is not null)
            .Concat(instructions.OfType<LirIndexOfAny>().Where(search => search.Equality is null)
                .Select(search => (Name: (string?)(search.Reverse ? "ctlz" : "cttz"), Type: "i32")))
            .Concat(instructions.OfType<LirIndexOfAnyValues>().Where(search => search.Equality is null)
                .Select(search => (Name: (string?)(search.Reverse ? "ctlz" : "cttz"), Type: "i32"))).Distinct())
            Line($"declare {type} @llvm.{name}.{type}({type}{(name == "ctpop" ? "" : ", i1 immarg")})");
        foreach (var (name, type) in instructions.OfType<LirBinary>()
            .Select(i => (Name: IntegerBitOperations.RotateIntrinsic(i.Operator), Type: Type(i.Left.Type)))
            .Where(i => i.Name is not null).Distinct())
            Line($"declare {type} @llvm.{name}.{type}({type}, {type}, {type})");
    }

    private bool EmitBitCount(LirUnary unary, string operand)
    {
        if (IntegerBitOperations.CountIntrinsic(unary.Operator) is not { } name) return false;
        var type = Type(unary.Operand.Type);
        // false defines ctlz/cttz(0) as the operand width instead of poison.
        var result = Register($"call {type} @llvm.{name}.{type}({type} {operand}{(name == "ctpop" ? "" : ", i1 false")})");
        Store(unary.Target, type == "i32" ? result : Register($"trunc {type} {result} to i32"));
        return true;
    }

    private bool EmitBitRotation(LirBinary binary, string value, string offset)
    {
        if (IntegerBitOperations.RotateIntrinsic(binary.Operator) is not { } name) return false;
        var type = Type(binary.Left.Type);
        // Extending the i32 bit pattern preserves its residue modulo 32/64, including negative offsets.
        if (type == "i64") offset = Register($"zext i32 {offset} to i64");
        Store(binary.Target, Register($"call {type} @llvm.{name}.{type}({type} {value}, {type} {value}, {type} {offset})"));
        return true;
    }
}
