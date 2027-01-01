using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private readonly HashSet<FunctionSymbol> nonStaticLocalFunctions = new(ReferenceEqualityComparer.Instance);

    private sealed partial class BodyBinder
    {
        private Scope? staticFunctionCaptureScope;

        private bool CapturesLocalFunction(FunctionSymbol target, SimpleNameSyntax syntax)
        {
            if (!frontend.nonStaticLocalFunctions.Contains(target) ||
                staticFunctionCaptureScope?.LookupFunction(syntax.Identifier.ValueText) != target) return false;
            diagnostics.Report("SHP3058", "显式 static 函数不能引用静态边界之外的普通局部函数；请将目标声明为 static 或移入该函数体。", syntax);
            return true;
        }

        private void InheritLocalConstants(LocalFunctionContext context)
        {
            var location = SourceLocation.At(context.Syntax);
            for (BodyBinder? source = context.Binder; source is not null; source = source.declarationContext?.Binder)
                foreach (var (variable, value) in source.localConstants)
                    if (variable.Location.Line < location.Line || variable.Location.Line == location.Line && variable.Location.Column < location.Column)
                        localConstants.TryAdd(variable, value);
        }
    }
}
