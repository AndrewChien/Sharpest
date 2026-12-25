using System.Runtime.InteropServices;

namespace Sharpest.Compiler;

public static partial class NativeLlvm
{
    private static bool ReuseObjectStorage(nint context, nint module)
    {
        var allocator = LLVMGetNamedFunction(module, "sharpest_alloc");
        var release = LLVMGetNamedFunction(module, "sharpest_drop");
        var allocKind = LLVMGetEnumAttributeKindForName("allockind", 9);
        // Instrumented resource observers deliberately remove these contracts.
        if (allocator == 0 || release == 0 ||
            LLVMGetEnumAttributeAtIndex(allocator, uint.MaxValue, allocKind) == 0 ||
            LLVMGetEnumAttributeAtIndex(release, uint.MaxValue, allocKind) == 0)
            return false;

        var changed = false;
        for (var function = LLVMGetFirstFunction(module); function != 0; function = LLVMGetNextFunction(function))
        {
            var entry = LLVMGetFirstBasicBlock(function);
            var allocations = new List<nint>();
            for (var block = LLVMGetFirstBasicBlock(function); block != 0; block = LLVMGetNextBasicBlock(block))
                for (var instruction = LLVMGetFirstInstruction(block); instruction != 0; instruction = LLVMGetNextInstruction(instruction))
                    if (ObjectSize(instruction) != 0) allocations.Add(instruction);

            foreach (var allocation in allocations)
            {
                var size = ObjectSize(allocation);
                var interval = new List<nint>();
                for (var next = LLVMGetNextInstruction(allocation); next != 0; next = LLVMGetNextInstruction(next))
                {
                    var opcode = LLVMGetInstructionOpcode(next);
                    if (opcode == 45 && LLVMGetCalledValue(next) == release && LLVMGetNumArgOperands(next) == 1)
                    {
                        var old = LLVMGetOperand(next, 0);
                        // The replacement pointer must already exist at the allocation.
                        // In particular, never fold an allocation followed by its own free.
                        var available = LLVMIsAInstruction(old) != 0 &&
                            (LLVMGetInstructionParent(old) != LLVMGetInstructionParent(allocation) || Precedes(old, allocation));
                        if (available && PrivateGraph(allocation, old, size, out var graph, out var includesNull))
                        {
                            var nonnullKind = LLVMGetEnumAttributeKindForName("nonnull", 7);
                            if ((!includesNull || LLVMGetEnumAttributeAtIndex(release, 1, nonnullKind) != 0) &&
                                CanOverwrite(allocation, interval, graph, size))
                            {
                                LLVMReplaceAllUsesWith(allocation, old);
                                LLVMInstructionEraseFromParent(next);
                                LLVMInstructionEraseFromParent(allocation);
                                changed = true;
                                break;
                            }
                        }
                        interval.Add(next);
                        continue;
                    }
                    // Cross only straight-line computations, payload accesses and our
                    // allocator. Arbitrary calls could observe payload or identity.
                    if (opcode is not (27 or 28) && !IsPureStorageInstruction(opcode) && ObjectSize(next) == 0) break;
                    interval.Add(next);
                }
            }
            // A closed group allocated only in the entry executes at most once
            // per invocation. Fixed stack slots cannot accumulate on loop backedges.
            allocations.Clear();
            for (var instruction = entry == 0 ? 0 : LLVMGetFirstInstruction(entry); instruction != 0; instruction = LLVMGetNextInstruction(instruction))
                if (ObjectSize(instruction) != 0) allocations.Add(instruction);
            var promoted = new HashSet<nint>();
            ulong stackBytes = 0;
            foreach (var allocation in allocations)
            {
                if (promoted.Contains(allocation)) continue;
                var size = ObjectSize(allocation);
                if (!PrivateGraph(allocation, allocation, size, out var graph, out _)) continue;
                var roots = graph.Where(p => LLVMIsAConstantPointerNull(p) == 0 && ObjectSize(p) != 0).ToArray();
                if (roots.Any(p => LLVMGetInstructionParent(p) != entry) || stackBytes + (ulong)roots.Length * 16 > 256) continue;
                var frees = new HashSet<nint>();
                foreach (var pointer in graph)
                {
                    if (LLVMIsAConstantPointerNull(pointer) != 0) continue;
                    for (var use = LLVMGetFirstUse(pointer); use != 0; use = LLVMGetNextUse(use))
                    {
                        var user = LLVMGetUser(use);
                        if (LLVMIsACallInst(user) != 0 && LLVMGetCalledValue(user) == release) frees.Add(user);
                    }
                }
                var builder = LLVMCreateBuilderInContext(context);
                try
                {
                    foreach (var root in roots)
                    {
                        LLVMPositionBuilderBefore(builder, root);
                        var integer = LLVMIntTypeInContext(context, (uint)(size * 8));
                        var storage = LLVMBuildAlloca(builder, integer, "object.storage");
                        LLVMSetAlignment(storage, 16); // Windows x64 HeapAlloc's alignment.
                        LLVMBuildStore(builder, LLVMConstInt(integer, 0, 0), storage);
                        LLVMReplaceAllUsesWith(root, storage);
                        promoted.Add(root);
                    }
                    foreach (var free in frees) LLVMInstructionEraseFromParent(free);
                    foreach (var root in roots) LLVMInstructionEraseFromParent(root);
                }
                finally { LLVMDisposeBuilder(builder); }
                stackBytes += (ulong)roots.Length * 16;
                changed = true;
            }
        }
        return changed;

        ulong ObjectSize(nint instruction)
        {
            if (LLVMIsACallInst(instruction) == 0 || LLVMGetCalledValue(instruction) != allocator) return 0;
            nint sizeValue = 0;
            if (LLVMGetNumArgOperands(instruction) == 1) sizeValue = LLVMGetOperand(instruction, 0);
            else if (LLVMGetNumArgOperands(instruction) == 0)
            {
                // IPSCCP may specialize away the allocator's constant size parameter.
                // Read that exact size from its sole HeapAlloc call, not from a
                // dereferenceable lower bound or an annotation lost during inlining.
                for (var block = LLVMGetFirstBasicBlock(allocator); block != 0; block = LLVMGetNextBasicBlock(block))
                    for (var call = LLVMGetFirstInstruction(block); call != 0; call = LLVMGetNextInstruction(call))
                        if (LLVMIsACallInst(call) != 0 && LLVMGetCalledValue(call) == LLVMGetNamedFunction(module, "HeapAlloc"))
                        {
                            if (sizeValue != 0 || LLVMGetNumArgOperands(call) != 3) return 0;
                            sizeValue = LLVMGetOperand(call, 2);
                        }
            }
            if (sizeValue == 0 || LLVMIsAConstantInt(sizeValue) == 0) return 0;
            var size = LLVMConstIntGetZExtValue(sizeValue);
            return size is 1 or 2 or 4 or 8 ? size : 0;
        }

        bool PrivateGraph(nint allocation, nint old, ulong size, out HashSet<nint> visited, out bool includesNull)
        {
            includesNull = false;
            visited = new HashSet<nint>();
            var pending = new Stack<nint>([allocation, old]);
            while (pending.TryPop(out var pointer))
            {
                if (!visited.Add(pointer)) continue;
                if (LLVMIsAConstantPointerNull(pointer) != 0) { includesNull = true; continue; }
                if (LLVMIsAInstruction(pointer) == 0) return false;
                var opcode = LLVMGetInstructionOpcode(pointer);
                if (opcode == 44) // phi
                    for (uint i = 0; i < LLVMCountIncoming(pointer); i++) pending.Push(LLVMGetIncomingValue(pointer, i));
                else if (opcode == 46) // select
                {
                    pending.Push(LLVMGetOperand(pointer, 1));
                    pending.Push(LLVMGetOperand(pointer, 2));
                }
                else if (ObjectSize(pointer) != size) return false;

                for (var use = LLVMGetFirstUse(pointer); use != 0; use = LLVMGetNextUse(use))
                {
                    var user = LLVMGetUser(use);
                    if (LLVMIsAInstruction(user) == 0) return false;
                    switch (LLVMGetInstructionOpcode(user))
                    {
                        case 44: // phi
                        case 46: // select
                            pending.Push(user);
                            break;
                        case 27: // load
                            if (!PlainIntegerAccess(user, size, full: false)) return false;
                            break;
                        case 28: // store of data, never of the object pointer
                            if (LLVMGetOperand(user, 1) != pointer || !PlainIntegerAccess(user, size, full: false)) return false;
                            break;
                        case 45: // only the matching release may consume a pointer
                            if (LLVMGetCalledValue(user) != release || LLVMGetNumArgOperands(user) != 1) return false;
                            break;
                        default: // includes returns, GEP, comparisons and ptrtoint
                            return false;
                    }
                }
            }
            return true;
        }
    }

    private static bool CanOverwrite(nint allocation, List<nint> interval, HashSet<nint> graph, ulong size)
    {
        var initialized = false;
        foreach (var instruction in interval)
        {
            var opcode = LLVMGetInstructionOpcode(instruction);
            if (opcode == 28)
            {
                var destination = LLVMGetOperand(instruction, 1);
                if (destination == allocation)
                {
                    if (initialized || !PlainIntegerAccess(instruction, size, full: true)) return false;
                    initialized = true;
                }
                else if (graph.Contains(destination) || LLVMGetVolatile(instruction) != 0 || LLVMGetOrdering(instruction) != 0)
                    return false;
            }
            else if (opcode == 27 && (graph.Contains(LLVMGetOperand(instruction, 0)) ||
                LLVMGetVolatile(instruction) != 0 || LLVMGetOrdering(instruction) != 0)) return false;
            else if (opcode == 45 && LLVMGetNumArgOperands(instruction) == 1 &&
                graph.Contains(LLVMGetOperand(instruction, 0))) return false;
        }
        return initialized;
    }

    private static bool Precedes(nint first, nint second)
    {
        for (var instruction = LLVMGetNextInstruction(first); instruction != 0; instruction = LLVMGetNextInstruction(instruction))
            if (instruction == second) return true;
        return false;
    }

    private static bool PlainIntegerAccess(nint instruction, ulong size, bool full)
    {
        if (LLVMGetVolatile(instruction) != 0 || LLVMGetOrdering(instruction) != 0) return false;
        var type = LLVMTypeOf(LLVMGetInstructionOpcode(instruction) == 28 ? LLVMGetOperand(instruction, 0) : instruction);
        if (LLVMGetTypeKind(type) != 8) return false; // integer
        var bits = LLVMGetIntTypeWidth(type);
        // A byte-sized bool still must overwrite all bits before zeroed storage
        // can be reused. Partial-width stores cannot establish this proof.
        return bits <= size * 8 && (!full || bits == size * 8);
    }

    private static bool IsPureStorageInstruction(int opcode) => opcode is >= 8 and <= 25 or
        >= 29 and <= 44 or 46 or >= 50 and <= 54 or 60 or 66 or 68;

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern nint LLVMGetNamedFunction(nint module, [MarshalAs(UnmanagedType.LPUTF8Str)] string name);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern nint LLVMIsACallInst(nint value);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern nint LLVMIsAInstruction(nint value);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern nint LLVMIsAConstantInt(nint value);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern nint LLVMIsAConstantPointerNull(nint value);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern nint LLVMGetCalledValue(nint instruction);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern uint LLVMGetNumArgOperands(nint instruction);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern ulong LLVMConstIntGetZExtValue(nint value);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern int LLVMGetInstructionOpcode(nint instruction);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern nint LLVMGetInstructionParent(nint instruction);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern nint LLVMGetOperand(nint value, uint index);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern uint LLVMCountIncoming(nint phi);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern nint LLVMGetIncomingValue(nint phi, uint index);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern nint LLVMGetFirstUse(nint value);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern nint LLVMGetNextUse(nint use);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern nint LLVMGetUser(nint use);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern void LLVMReplaceAllUsesWith(nint old, nint replacement);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern void LLVMInstructionEraseFromParent(nint instruction);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern int LLVMGetVolatile(nint instruction);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern int LLVMGetOrdering(nint instruction);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern nint LLVMTypeOf(nint value);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern int LLVMGetTypeKind(nint type);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern uint LLVMGetIntTypeWidth(nint type);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern nint LLVMCreateBuilderInContext(nint context);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern void LLVMDisposeBuilder(nint builder);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern void LLVMPositionBuilderBefore(nint builder, nint instruction);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern nint LLVMIntTypeInContext(nint context, uint bits);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern nint LLVMBuildAlloca(nint builder, nint type, [MarshalAs(UnmanagedType.LPUTF8Str)] string name);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern nint LLVMConstInt(nint type, ulong value, int signExtend);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern nint LLVMBuildStore(nint builder, nint value, nint pointer);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern void LLVMSetAlignment(nint value, uint alignment);
}
