using System.Runtime.InteropServices;

namespace Sharpest.Compiler;

// Isolated candidate only. This file is not compiled by the production project.
public static partial class NativeLlvm
{
    private static bool SpecializeDropStorePaths(nint context, nint module, nint machine, nint options, HashSet<nint> callers)
    {
        var selected = callers.Where(HasInvariantStoreCycle).ToHashSet();
        if (selected.Count == 0) return false;
        CleanupControlFlow(context, module, machine, options, selected,
            "function(instsimplify,correlated-propagation,jump-threading,simplifycfg)", "store path threading");
        var cloned = selected.Where(function => CloneInvariantStorePath(context, function)).ToHashSet();
        CleanupControlFlow(context, module, machine, options, cloned,
            "function(instcombine,correlated-propagation,simplifycfg,loop-simplify,lcssa,loop(loop-deletion),simplifycfg)", "store path cleanup");
        return true;
    }

    // This selects work, not transformation legality. Loads, calls and special
    // stores are excluded, and the SSA condition must be outside the CFG cycle.
    internal static bool HasInvariantStoreCycle(nint function)
    {
        var edges = StorePathEdges(function);
        var allowed = edges.Keys.Where(block => StorePathInstructions(block).All(StorePathInstruction)).ToHashSet();
        var stores = allowed.Where(block => StorePathInstructions(block).Any(i => LLVMGetInstructionOpcode(i) == 28)).ToHashSet();
        foreach (var (header, successors) in edges)
        {
            var branch = LLVMGetBasicBlockTerminator(header);
            if (!allowed.Contains(header) || LLVMGetInstructionOpcode(branch) != 2 || successors.Length != 2) continue;
            var condition = LLVMGetCondition(branch);
            if (LLVMIsAInstruction(condition) != 0 && StorePathReaches(edges, header, LLVMGetInstructionParent(condition))) continue;
            var pending = new Stack<(nint Block, bool Stored)>();
            var seen = new HashSet<(nint, bool)>();
            foreach (var next in successors) pending.Push((next, stores.Contains(header)));
            while (pending.TryPop(out var item))
            {
                if (!allowed.Contains(item.Block) || !seen.Add(item)) continue;
                var stored = item.Stored || stores.Contains(item.Block);
                if (item.Block == header && stored) return true;
                foreach (var next in edges[item.Block]) pending.Push((next, stored));
            }
        }
        return false;
    }

    internal static bool CloneInvariantStorePath(nint context, nint function)
    {
        var edges = StorePathEdges(function);
        foreach (var (header, successors) in edges)
        {
            var branch = LLVMGetBasicBlockTerminator(header);
            var head = StorePathInstructions(header).ToArray();
            if (LLVMGetInstructionOpcode(branch) != 2 || successors.Length != 2 ||
                !head.All(i => LLVMGetInstructionOpcode(i) != 28 && StorePathInstruction(i))) continue;
            var condition = LLVMGetCondition(branch);
            if (LLVMIsAInstruction(condition) != 0 && StorePathReaches(edges, header, LLVMGetInstructionParent(condition))) continue;
            for (var side = 0; side < 2; side++)
            {
                var latch = successors[side];
                var body = StorePathInstructions(latch).ToArray();
                var finish = LLVMGetBasicBlockTerminator(latch);
                if (latch == header || LLVMGetInstructionOpcode(finish) != 2 || edges[latch].Length != 2 ||
                    edges[latch].Count(b => b == header) != 1 || !body.All(StorePathInstruction) ||
                    !body.Any(i => LLVMGetInstructionOpcode(i) == 28)) continue;
                var exit = edges[latch].Single(b => b != header);
                if (StorePathReaches(edges, exit, header) || StorePathReaches(edges, exit, latch)) continue;
                var predecessors = edges.Where(pair => pair.Value.Contains(header)).Select(pair => pair.Key).ToArray();
                if (predecessors.Length != 2 || !predecessors.Contains(latch)) continue;
                var preheader = predecessors.Single(b => b != latch);
                if (edges[preheader].Length != 1 || LLVMGetInstructionOpcode(LLVMGetBasicBlockTerminator(preheader)) != 2) continue;
                var phis = head.Where(i => LLVMGetInstructionOpcode(i) == 44).ToArray();
                if (phis.Any(phi => LLVMCountIncoming(phi) != 2 ||
                    !Enumerable.Range(0, 2).Select(i => LLVMGetIncomingBlock(phi, (uint)i)).ToHashSet().SetEquals([preheader, latch]))) continue;
                var bodyPhis = body.Where(i => LLVMGetInstructionOpcode(i) == 44).ToArray();
                if (bodyPhis.Any(phi => Enumerable.Range(0, (int)LLVMCountIncoming(phi)).Count(i => LLVMGetIncomingBlock(phi, (uint)i) == header) != 1)) continue;
                var exitPhis = StorePathInstructions(exit).TakeWhile(i => LLVMGetInstructionOpcode(i) == 44).ToArray();
                if (exitPhis.Any(phi => Enumerable.Range(0, (int)LLVMCountIncoming(phi)).Count(i => LLVMGetIncomingBlock(phi, (uint)i) == latch) != 1)) continue;
                // Values escaping to the common continuation need an explicit phi.
                // Other uses in the original work arm stay dominated by the header.
                if (head.Concat(body).Any(instruction => Escapes(instruction))) continue;

                var builder = LLVMCreateBuilderInContext(context);
                try
                {
                    var newHeader = LLVMAppendBasicBlockInContext(context, function, "store.path.header");
                    var newLatch = LLVMAppendBasicBlockInContext(context, function, "store.path.latch");
                    var map = new Dictionary<nint, nint>();
                    var copies = new List<(nint Original, nint Copy)>();
                    LLVMPositionBuilderAtEnd(builder, newHeader);
                    foreach (var phi in phis) map.Add(phi, LLVMBuildPhi(builder, LLVMTypeOf(phi), "store.path.iv"));
                    foreach (var instruction in head.Where(i => LLVMGetInstructionOpcode(i) != 44 && i != branch)) Copy(instruction);
                    LLVMBuildBr(builder, newLatch);
                    LLVMPositionBuilderAtEnd(builder, newLatch);
                    foreach (var phi in bodyPhis) map.Add(phi, Remap(Incoming(phi, header)));
                    foreach (var instruction in body.Where(i => LLVMGetInstructionOpcode(i) != 44 && i != finish)) Copy(instruction);
                    foreach (var (original, copy) in copies)
                        for (uint i = 0; i < LLVMGetNumOperands(original); i++) LLVMSetOperand(copy, i, Remap(LLVMGetOperand(original, i)));
                    LLVMBuildCondBr(builder, Remap(LLVMGetCondition(finish)),
                        edges[latch][0] == header ? newHeader : exit, edges[latch][1] == header ? newHeader : exit);
                    foreach (var phi in phis)
                        LLVMAddIncoming(map[phi], [Remap(Incoming(phi, preheader)), Remap(Incoming(phi, latch))], [preheader, newLatch], 2);
                    foreach (var phi in exitPhis) LLVMAddIncoming(phi, [Remap(Incoming(phi, latch))], [newLatch], 1);
                    var old = LLVMGetBasicBlockTerminator(preheader);
                    LLVMPositionBuilderBefore(builder, old);
                    // A newly evaluated branch must not multiply undef choices.
                    // This is reached only where the original header was entered.
                    var frozen = LLVMBuildFreeze(builder, condition, "store.path.condition");
                    LLVMSetOperand(branch, 0, frozen);
                    LLVMBuildCondBr(builder, frozen, side == 0 ? newHeader : header, side == 1 ? newHeader : header);
                    LLVMInstructionEraseFromParent(old);
                    return true; // One short path per function; never clone the work arm.

                    nint Remap(nint value) => map.GetValueOrDefault(value, value);
                    void Copy(nint instruction)
                    {
                        var copy = LLVMInstructionClone(instruction);
                        LLVMInsertIntoBuilder(builder, copy);
                        map.Add(instruction, copy);
                        copies.Add((instruction, copy));
                    }
                }
                finally { LLVMDisposeBuilder(builder); }

                bool Escapes(nint instruction)
                {
                    for (var use = LLVMGetFirstUse(instruction); use != 0; use = LLVMGetNextUse(use))
                    {
                        var user = LLVMGetUser(use);
                        if (LLVMIsAInstruction(user) == 0) return true;
                        var block = LLVMGetInstructionParent(user);
                        if (block != header && block != latch && !exitPhis.Contains(user) && StorePathReaches(edges, exit, block)) return true;
                    }
                    return false;
                }
            }
        }
        return false;

        static nint Incoming(nint phi, nint block)
        {
            for (uint i = 0; i < LLVMCountIncoming(phi); i++)
                if (LLVMGetIncomingBlock(phi, i) == block) return LLVMGetIncomingValue(phi, i);
            throw new InvalidOperationException("Missing proven store-path phi edge.");
        }
    }

    private static bool StorePathInstruction(nint instruction)
    {
        var opcode = LLVMGetInstructionOpcode(instruction);
        return opcode is 2 or >= 8 and <= 25 or 29 or >= 30 and <= 44 or 46 or 68 ||
            opcode == 28 && LLVMGetVolatile(instruction) == 0 && LLVMGetOrdering(instruction) == 0;
    }

    private static IEnumerable<nint> StorePathInstructions(nint block)
    {
        for (var i = LLVMGetFirstInstruction(block); i != 0; i = LLVMGetNextInstruction(i)) yield return i;
    }

    private static Dictionary<nint, nint[]> StorePathEdges(nint function)
    {
        var edges = new Dictionary<nint, nint[]>();
        for (var block = LLVMGetFirstBasicBlock(function); block != 0; block = LLVMGetNextBasicBlock(block))
        {
            var terminator = LLVMGetBasicBlockTerminator(block);
            var successors = new nint[LLVMGetNumSuccessors(terminator)];
            for (uint i = 0; i < successors.Length; i++) successors[i] = LLVMGetSuccessor(terminator, i);
            edges.Add(block, successors);
        }
        return edges;
    }

    private static bool StorePathReaches(Dictionary<nint, nint[]> edges, nint start, nint target)
    {
        var pending = new Stack<nint>();
        var seen = new HashSet<nint>();
        pending.Push(start);
        while (pending.TryPop(out var block))
        {
            if (!seen.Add(block)) continue;
            if (block == target) return true;
            foreach (var next in edges[block]) pending.Push(next);
        }
        return false;
    }

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern nint LLVMGetIncomingBlock(nint phi, uint index);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern int LLVMGetNumOperands(nint instruction);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern void LLVMSetOperand(nint instruction, uint index, nint value);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern nint LLVMInstructionClone(nint instruction);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern nint LLVMAppendBasicBlockInContext(nint context, nint function, [MarshalAs(UnmanagedType.LPUTF8Str)] string name);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern void LLVMPositionBuilderAtEnd(nint builder, nint block);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern void LLVMInsertIntoBuilder(nint builder, nint instruction);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern nint LLVMBuildPhi(nint builder, nint type, [MarshalAs(UnmanagedType.LPUTF8Str)] string name);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern void LLVMAddIncoming(nint phi, nint[] values, nint[] blocks, uint count);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern nint LLVMBuildBr(nint builder, nint destination);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern nint LLVMBuildCondBr(nint builder, nint condition, nint onTrue, nint onFalse);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern nint LLVMBuildFreeze(nint builder, nint value, [MarshalAs(UnmanagedType.LPUTF8Str)] string name);
}
