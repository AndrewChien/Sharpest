using System.Runtime.InteropServices;

namespace Sharpest.Compiler;

public static partial class NativeLlvm
{
    // Select work after drop inlining. LLVM still proves transformation legality;
    // a positive result does not assert that a loop is removable or effect-free.
    internal static bool HasInvariantPureCycle(nint function)
    {
        var edges = new Dictionary<nint, nint[]>();
        var pure = new HashSet<nint>();
        for (var block = LLVMGetFirstBasicBlock(function); block != 0; block = LLVMGetNextBasicBlock(block))
        {
            var terminator = LLVMGetBasicBlockTerminator(block);
            var successors = new nint[LLVMGetNumSuccessors(terminator)];
            for (uint i = 0; i < successors.Length; i++) successors[i] = LLVMGetSuccessor(terminator, i);
            edges.Add(block, successors);
            var isPure = true;
            for (var instruction = LLVMGetFirstInstruction(block); instruction != 0; instruction = LLVMGetNextInstruction(instruction))
            {
                var opcode = LLVMGetInstructionOpcode(instruction);
                // Branch, arithmetic, casts/comparisons/phi and select only.
                // Exclude memory operations and all calls, including intrinsics.
                if (opcode is not (2 or >= 8 and <= 25 or >= 30 and <= 44 or 46))
                {
                    isPure = false;
                    break;
                }
            }
            if (isPure) pure.Add(block);
        }
        foreach (var (block, successors) in edges)
        {
            var terminator = LLVMGetBasicBlockTerminator(block);
            if (!pure.Contains(block) || LLVMGetInstructionOpcode(terminator) != 2 || successors.Length != 2) continue;
            var condition = LLVMGetCondition(terminator);
            // An SSA condition defined in the same CFG cycle may vary each turn.
            if (LLVMIsAInstruction(condition) != 0 && Reaches(block, LLVMGetInstructionParent(condition), null)) continue;
            if (successors.Any(next => Reaches(next, block, pure))) return true;
        }
        return false;

        bool Reaches(nint start, nint target, HashSet<nint>? allowed)
        {
            var pending = new Stack<nint>();
            var seen = new HashSet<nint>();
            pending.Push(start);
            while (pending.TryPop(out var block))
            {
                if (allowed is not null && !allowed.Contains(block) || !seen.Add(block)) continue;
                if (block == target) return true;
                foreach (var next in edges[block]) pending.Push(next);
            }
            return false;
        }
    }

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern nint LLVMGetBasicBlockTerminator(nint block);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern uint LLVMGetNumSuccessors(nint terminator);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern nint LLVMGetSuccessor(nint terminator, uint index);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern nint LLVMGetCondition(nint branch);
}
