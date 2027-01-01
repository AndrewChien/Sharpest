namespace Sharpest.Compiler;

public sealed record NativeExport(string Name, string Function)
{
    internal static IReadOnlyList<FunctionSymbol> Resolve(LirProgram program, IReadOnlyList<NativeExport> exports)
    {
        if (exports.Count == 0) throw new ArgumentException("原生库至少需要一个导出函数。", nameof(exports));
        var names = new HashSet<string>(StringComparer.Ordinal);
        var functions = new List<FunctionSymbol>();
        foreach (var export in exports)
        {
            if (string.IsNullOrEmpty(export.Name) || !IsFirst(export.Name[0]) ||
                export.Name.Any(c => !IsFirst(c) && c is not (>= '0' and <= '9')))
                throw new ArgumentException($"导出名必须是 ASCII 标识符：{export.Name}", nameof(exports));
            if (!names.Add(export.Name)) throw new ArgumentException($"重复的导出名：{export.Name}", nameof(exports));
            var candidates = program.Functions.Select(f => f.Symbol)
                .Where(f => $"{f.Container}.{f.SourceName}" == export.Function).ToArray();
            if (candidates.Length > 1 || candidates.Any(candidate => candidate.IsOverloaded))
                throw new ArgumentException($"导出目标是重载方法组，请提供名称唯一的 static C ABI 包装函数：{export.Function}", nameof(exports));
            var function = candidates.SingleOrDefault()
                ?? throw new ArgumentException($"找不到导出函数：{export.Function}", nameof(exports));
            if (!function.IsAccessibleOutsideContainer)
                throw new ArgumentException($"导出函数必须是 public 或 internal：{export.Function}", nameof(exports));
            if (function.Receiver is not null)
                throw new ArgumentException($"实例方法不能直接导出；请提供 static C ABI 包装函数：{export.Function}", nameof(exports));
            if (function.ReturnMode != ParameterMode.Value || function.Parameters.Any(p =>
                    p.Mode == ParameterMode.Out ? p.Type != TypeSymbol.Int : p.Mode != ParameterMode.Value ||
                    !NumericTypes.IsNumeric(p.Type) && (p.Type is not SpanTypeSymbol span ||
                        span.ElementType != TypeSymbol.Byte && span.ElementType != TypeSymbol.Char && span.ElementType != TypeSymbol.Int)) ||
                (!NumericTypes.IsNumeric(function.ReturnType) && function.ReturnType != TypeSymbol.Void))
                throw new ArgumentException($"当前 C ABI 只支持按值数值标量、Span<byte/char/int>、ReadOnlySpan<byte/char/int> 或复制输出的 out int 参数及数值标量/void 返回值：{export.Function}", nameof(exports));
            functions.Add(function);
        }
        return functions;
    }

    private static bool IsFirst(char c) => c is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or '_';
}
