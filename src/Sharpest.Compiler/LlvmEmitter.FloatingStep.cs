namespace Sharpest.Compiler;

internal sealed partial class LlvmEmitter
{
    private void EmitFloatingStepHelper(TypeSymbol type)
    {
        var single = type == TypeSymbol.Float;
        var scalar = Type(type);
        var bits = single ? "i32" : "i64";
        var sign = single ? 0x80000000UL : 0x8000000000000000UL;
        var infinity = single ? 0x7f800000UL : 0x7ff0000000000000UL;
        Line($"define internal {scalar} @sharpest_step_{scalar}({scalar} %value, i1 %decrement) alwaysinline nounwind willreturn memory(none) {{");
        Line("entry:");
        Line($"  %bits = bitcast {scalar} %value to {bits}");
        Line($"  %magnitude = and {bits} %bits, {sign - 1}");
        Line($"  %nan = icmp ugt {bits} %magnitude, {infinity}");
        Line($"  %limit = select i1 %decrement, {bits} {sign | infinity}, {bits} {infinity}");
        Line($"  %at_limit = icmp eq {bits} %bits, %limit");
        Line("  %unchanged = or i1 %nan, %at_limit");
        Line($"  %negative = icmp slt {bits} %bits, 0");
        Line("  %subtract = xor i1 %negative, %decrement");
        Line($"  %delta = select i1 %subtract, {bits} -1, {bits} 1");
        Line($"  %adjacent = add {bits} %bits, %delta");
        Line($"  %zero = icmp eq {bits} %magnitude, 0");
        Line($"  %epsilon = select i1 %decrement, {bits} {sign | 1}, {bits} 1");
        Line($"  %stepped = select i1 %zero, {bits} %epsilon, {bits} %adjacent");
        Line($"  %result_bits = select i1 %unchanged, {bits} %bits, {bits} %stepped");
        Line($"  %result = bitcast {bits} %result_bits to {scalar}");
        Line($"  ret {scalar} %result");
        Line("}");
    }
}
