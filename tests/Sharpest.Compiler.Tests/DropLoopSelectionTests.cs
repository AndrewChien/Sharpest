using System.Runtime.InteropServices;
using System.Text;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class DropLoopSelectionTests
{
    public static IEnumerable<object[]> ControlFlowCases()
    {
        yield return ["argument", Loop(), true];
        yield return ["entry-compare", Loop(entry: "%condition = icmp ne i32 %n, 0", condition: "%condition"), true];
        yield return ["captured-load", Loop(entry: "%condition = load i1, ptr %p", condition: "%condition"), true];
        yield return ["pure-calculation", Loop(cycle: "%value = add i32 %n, 1"), true];
        yield return ["call-in-cycle", Loop(cycle: "call void @effect()"), false];
        yield return ["load-in-cycle", Loop(cycle: "%value = load i32, ptr %p"), false];
        yield return ["store-in-cycle", Loop(cycle: "store i32 %n, ptr %p"), false];
        yield return ["effectful-header", Loop(header: "call void @effect()"), false];
        yield return ["varying-header-load", Loop(header: "%condition = load i1, ptr %p", condition: "%condition"), false];
        yield return ["acyclic", Loop().Replace("  br label %header\nexit:", "  br label %exit\nexit:"), false];
        yield return ["induction-condition", Loop(header: "%i = phi i32 [0, %entry], [%next, %cycle]\n  %condition = icmp slt i32 %i, %n", condition: "%condition", cycle: "%next = add i32 %i, 1"), false];
        yield return ["pure-multiple-blocks", Loop(cycle: "%value = xor i32 %n, 7\n  br label %more\nmore:\n  %other = add i32 %value, 1"), true];
    }

    [WindowsTheory]
    [MemberData(nameof(ControlFlowCases))]
    public void Selects_invariant_pure_cycles_without_rewriting_IR(string name, string input, bool expected)
    {
        var context = LLVMContextCreate();
        nint module = 0;
        try
        {
            var bytes = Encoding.UTF8.GetBytes("declare void @effect()\n" + input);
            var buffer = LLVMCreateMemoryBufferWithMemoryRangeCopy(bytes, (nuint)bytes.Length, name);
            var status = LLVMParseIRInContext(context, buffer, out module, out var error);
            var message = Message(error);
            Assert.True(status == 0, message);
            status = LLVMVerifyModule(module, 2, out error);
            message = Message(error);
            Assert.True(status == 0, message);
            var original = Message(LLVMPrintModuleToString(module));
            Assert.Equal(expected, NativeLlvm.HasInvariantPureCycle(LLVMGetNamedFunction(module, "test")));
            Assert.Equal(original, Message(LLVMPrintModuleToString(module)));
        }
        finally
        {
            if (module != 0) LLVMDisposeModule(module);
            LLVMContextDispose(context);
        }
    }

    private static string Loop(string entry = "", string header = "", string condition = "%captured", string cycle = "") =>
        "define void @test(i1 %captured, i32 %n, ptr %p) {\nentry:\n  " + entry +
        "\n  br label %header\nheader:\n  " + header + "\n  br i1 " + condition +
        ", label %cycle, label %exit\ncycle:\n  " + cycle + "\n  br label %header\nexit:\n  ret void\n}\n";

    private static string Message(nint message)
    {
        try { return Marshal.PtrToStringUTF8(message) ?? ""; }
        finally { if (message != 0) LLVMDisposeMessage(message); }
    }

    [DllImport("libLLVM", CallingConvention = CallingConvention.Cdecl)] private static extern nint LLVMContextCreate();
    [DllImport("libLLVM", CallingConvention = CallingConvention.Cdecl)] private static extern void LLVMContextDispose(nint context);
    [DllImport("libLLVM", CallingConvention = CallingConvention.Cdecl)] private static extern nint LLVMCreateMemoryBufferWithMemoryRangeCopy(byte[] data, nuint size, [MarshalAs(UnmanagedType.LPUTF8Str)] string name);
    [DllImport("libLLVM", CallingConvention = CallingConvention.Cdecl)] private static extern int LLVMParseIRInContext(nint context, nint buffer, out nint module, out nint error);
    [DllImport("libLLVM", CallingConvention = CallingConvention.Cdecl)] private static extern int LLVMVerifyModule(nint module, int action, out nint error);
    [DllImport("libLLVM", CallingConvention = CallingConvention.Cdecl)] private static extern nint LLVMPrintModuleToString(nint module);
    [DllImport("libLLVM", CallingConvention = CallingConvention.Cdecl)] private static extern nint LLVMGetNamedFunction(nint module, [MarshalAs(UnmanagedType.LPUTF8Str)] string name);
    [DllImport("libLLVM", CallingConvention = CallingConvention.Cdecl)] private static extern void LLVMDisposeMessage(nint message);
    [DllImport("libLLVM", CallingConvention = CallingConvention.Cdecl)] private static extern void LLVMDisposeModule(nint module);
}
