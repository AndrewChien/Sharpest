namespace Sharpest.Compiler;

public sealed class Compilation
{
    public HirProgram? Hir { get; }
    public LirProgram? Lir { get; }
    public IReadOnlyList<CompilerDiagnostic> Diagnostics { get; }
    public bool Success => Diagnostics.Count == 0 && Hir is not null && Lir is not null;
    internal BuildTimings? Timings { get; }

    private Compilation(HirProgram? hir, LirProgram? lir, IReadOnlyList<CompilerDiagnostic> diagnostics, BuildTimings? timings)
    {
        Hir = hir;
        Lir = lir;
        Diagnostics = diagnostics;
        Timings = timings;
    }

    public static Compilation Create(params SourceFile[] sources) => CreateCore(sources, requireEntryPoint: true);

    public static Compilation CreateLibrary(params SourceFile[] sources) => CreateCore(sources, requireEntryPoint: false);

    public static Compilation CreateWithTimings(BuildTimings? timings, params SourceFile[] sources) => CreateCore(sources, true, timings);

    public static Compilation CreateLibraryWithTimings(BuildTimings? timings, params SourceFile[] sources) => CreateCore(sources, false, timings);

    private static Compilation CreateCore(SourceFile[] sources, bool requireEntryPoint, BuildTimings? timings = null)
    {
        var diagnostics = new DiagnosticBag();
        HirProgram? hir;
        using (timings?.Measure("frontend"))
            hir = new Frontend(diagnostics, timings).Bind(sources, requireEntryPoint);
        if (hir is null) return new(null, null, diagnostics.Items, timings);
        using (timings?.Measure("analysis.borrow-returns")) BorrowReturns.Check(hir, diagnostics);
        if (diagnostics.HasErrors) return new(hir, null, diagnostics.Items, timings);
        LirProgram lir;
        using (timings?.Measure("lowering")) lir = Lowering.Lower(hir, diagnostics);
        using (timings?.Measure("analysis.definite-assignment")) DefiniteAssignment.Check(lir, diagnostics);
        using (timings?.Measure("analysis.ownership")) SourceOwnership.Check(lir, diagnostics);
        return new(hir, lir, diagnostics.Items, timings);
    }

    public string EmitLlvm()
    {
        if (!Success) throw new InvalidOperationException("有编译错误，不能生成 LLVM IR。");
        using var timing = Timings?.Measure("emit.ir");
        var ir = LlvmEmitter.Emit(Lir!);
        Timings?.RecordGenericIr(ir);
        return ir;
    }

    public void ValidateNativeExports(IReadOnlyList<NativeExport> exports)
    {
        if (!Success) throw new InvalidOperationException("有编译错误，不能验证原生导出。");
        NativeExport.Resolve(Lir!, exports);
    }

    public string EmitLibraryLlvm(IReadOnlyList<NativeExport> exports)
    {
        if (!Success) throw new InvalidOperationException("有编译错误，不能生成 LLVM IR。");
        using var timing = Timings?.Measure("emit.ir");
        var ir = LlvmEmitter.EmitLibrary(Lir!, exports);
        Timings?.RecordGenericIr(ir);
        return ir;
    }

    public int Interpret(int stepLimit = 1_000_000, TextWriter? output = null, TextWriter? error = null, TextReader? input = null)
    {
        if (!Success) throw new InvalidOperationException("有编译错误，不能执行。");
        return new Interpreter(Hir!, stepLimit, output, error, input).Run();
    }

    public InterpretationResult InterpretWithResources(int stepLimit = 1_000_000, TextWriter? output = null, TextWriter? error = null, TextReader? input = null)
    {
        if (!Success) throw new InvalidOperationException("有编译错误，不能执行。");
        return new Interpreter(Hir!, stepLimit, output, error, input).RunWithResources();
    }

    public int Interpret(IReadOnlyList<string> arguments, int stepLimit = 1_000_000, TextWriter? output = null, TextWriter? error = null, TextReader? input = null)
    {
        if (!Success) throw new InvalidOperationException("有编译错误，不能执行。");
        return new Interpreter(Hir!, stepLimit, output, error, input).Run(arguments);
    }

    public InterpretationResult InterpretWithResources(IReadOnlyList<string> arguments, int stepLimit = 1_000_000, TextWriter? output = null, TextWriter? error = null, TextReader? input = null)
    {
        if (!Success) throw new InvalidOperationException("有编译错误，不能执行。");
        return new Interpreter(Hir!, stepLimit, output, error, input).RunWithResources(arguments);
    }
}
