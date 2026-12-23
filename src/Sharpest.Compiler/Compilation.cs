namespace Sharpest.Compiler;

public sealed class Compilation
{
    public HirProgram? Hir { get; }
    public LirProgram? Lir { get; }
    public IReadOnlyList<CompilerDiagnostic> Diagnostics { get; }
    public bool Success => Diagnostics.Count == 0 && Hir is not null && Lir is not null;

    private Compilation(HirProgram? hir, LirProgram? lir, IReadOnlyList<CompilerDiagnostic> diagnostics)
    {
        Hir = hir;
        Lir = lir;
        Diagnostics = diagnostics;
    }

    public static Compilation Create(params SourceFile[] sources) => CreateCore(sources, requireEntryPoint: true);

    public static Compilation CreateLibrary(params SourceFile[] sources) => CreateCore(sources, requireEntryPoint: false);

    private static Compilation CreateCore(SourceFile[] sources, bool requireEntryPoint)
    {
        var diagnostics = new DiagnosticBag();
        var hir = new Frontend(diagnostics).Bind(sources, requireEntryPoint);
        if (hir is null) return new(null, null, diagnostics.Items);
        BorrowReturns.Check(hir, diagnostics);
        if (diagnostics.HasErrors) return new(hir, null, diagnostics.Items);
        var lir = Lowering.Lower(hir);
        DefiniteAssignment.Check(lir, diagnostics);
        SourceOwnership.Check(lir, diagnostics);
        return new(hir, lir, diagnostics.Items);
    }

    public string EmitLlvm()
    {
        if (!Success) throw new InvalidOperationException("有编译错误，不能生成 LLVM IR。");
        return LlvmEmitter.Emit(Lir!);
    }

    public string EmitLibraryLlvm(IReadOnlyList<NativeExport> exports)
    {
        if (!Success) throw new InvalidOperationException("有编译错误，不能生成 LLVM IR。");
        return LlvmEmitter.EmitLibrary(Lir!, exports);
    }

    public int Interpret(int stepLimit = 1_000_000)
    {
        if (!Success) throw new InvalidOperationException("有编译错误，不能执行。");
        return new Interpreter(Hir!, stepLimit).Run();
    }

    public InterpretationResult InterpretWithResources(int stepLimit = 1_000_000)
    {
        if (!Success) throw new InvalidOperationException("有编译错误，不能执行。");
        return new Interpreter(Hir!, stepLimit).RunWithResources();
    }
}
