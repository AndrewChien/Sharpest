using Microsoft.CodeAnalysis;

namespace Sharpest.Compiler;

public sealed record SourceFile(string Path, string Text);

public readonly record struct SourceLocation(string Path, int Line, int Column)
{
    internal static SourceLocation At(SyntaxNode node) => At(node.GetLocation());

    internal static SourceLocation At(Location location)
    {
        var span = location.GetLineSpan();
        return new(span.Path, span.StartLinePosition.Line + 1, span.StartLinePosition.Character + 1);
    }

    public override string ToString() => $"{Path}({Line},{Column})";
}

public sealed record CompilerDiagnostic(string Code, string Message, SourceLocation Location)
{
    public override string ToString() => $"{Location}: error {Code}: {Message}";
}

internal sealed class DiagnosticBag
{
    private readonly List<CompilerDiagnostic> items = [];
    public IReadOnlyList<CompilerDiagnostic> Items => items;
    public bool HasErrors => items.Count != 0;

    public void Report(string code, string message, SyntaxNode node) =>
        Report(code, message, SourceLocation.At(node));

    public void Report(string code, string message, SourceLocation location) =>
        items.Add(new(code, message, location));
}
