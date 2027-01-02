using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private CompilationUnitSyntax? topLevelRoot;
    private StatementSyntax[] topLevelStatements = [];
    private FunctionSymbol? topLevelEntry;

    private static bool IsTopLevelStatement(SyntaxNode syntax) =>
        syntax.Parent is GlobalStatementSyntax { Parent: CompilationUnitSyntax };

    private void CollectTopLevelStatements(IReadOnlyList<CompilationUnitSyntax> roots, bool requireEntryPoint)
    {
        foreach (var root in roots)
        {
            var statements = root.Members.OfType<GlobalStatementSyntax>().Select(global => global.Statement).ToArray();
            if (statements.Length == 0) continue;
            if (statements.All(statement => statement is EmptyStatementSyntax))
                diagnostics.Report("SHP1001", "至少一个顶层语句必须非空。", statements[0]);
            if (!requireEntryPoint)
                diagnostics.Report("SHP1001", "顶层语句只能用于可执行程序，不能用于 Library。", statements[0]);
            if (topLevelRoot is not null)
                diagnostics.Report("SHP1001", "同次编译只能有一个文件包含顶层语句。", statements[0]);
            else { topLevelRoot = root; topLevelStatements = statements; }
            var typeSeen = false;
            foreach (var member in root.Members)
                if (member is GlobalStatementSyntax global)
                {
                    if (typeSeen) diagnostics.Report("SHP1001", "顶层语句必须位于类型与命名空间声明之前。", global);
                }
                else typeSeen = true;
            foreach (var node in TopLevelNodes(statements))
                if (node is AwaitExpressionSyntax or YieldStatementSyntax ||
                    node is CommonForEachStatementSyntax loop && !loop.AwaitKeyword.IsKind(SyntaxKind.None) ||
                    node is UsingStatementSyntax resource && !resource.AwaitKeyword.IsKind(SyntaxKind.None) ||
                    node is LocalDeclarationStatementSyntax local && !local.AwaitKeyword.IsKind(SyntaxKind.None))
                    Unsupported(node, "异步或迭代器顶层入口");
        }
    }

    private static IEnumerable<SyntaxNode> TopLevelNodes(IEnumerable<StatementSyntax> statements) =>
        statements.SelectMany(statement => statement.DescendantNodesAndSelf(node =>
            node is not LocalFunctionStatementSyntax and not AnonymousFunctionExpressionSyntax));

    private void CollectTopLevelType()
    {
        if (topLevelRoot is null) return;
        if (types.TryGetValue("Program", out var existing))
        {
            if (existing is NamedTypeSymbol { IsStruct: false, IsInterface: false } owner &&
                typeDeclarations.FirstOrDefault(declaration => declaration.Symbol == owner).Syntax is ClassDeclarationSyntax syntax &&
                TypeParts(syntax).All(part => part.Modifiers.Any(SyntaxKind.PartialKeyword))) return;
            diagnostics.Report("SHP1003", "顶层入口的 Program 只能与全局 partial class Program 合并。", topLevelStatements[0]);
        }
        else if (nameOfNamespaces.Contains("Program"))
            diagnostics.Report("SHP1003", "顶层入口的 Program 与同名命名空间冲突。", topLevelStatements[0]);
        else
            types.Add("Program", new NamedTypeSymbol(types.Count, "Program", "Program", false, false,
                SourceLocation.At(topLevelStatements[0])));
    }

    private FunctionSymbol DeclareTopLevelEntry()
    {
        var location = SourceLocation.At(topLevelStatements[0]);
        var result = TopLevelNodes(topLevelStatements).OfType<ReturnStatementSyntax>().Any(statement => statement.Expression is not null)
            ? TypeSymbol.Int : TypeSymbol.Void;
        var args = new VariableSymbol(nextVariable++, "args", ArrayOf(TypeSymbol.String), location);
        topLevelEntry = new(functions.Count, "<Main>$", "Program", result, [args], location);
        functions.Add(topLevelEntry.FullName, topLevelEntry);
        return topLevelEntry;
    }

    private sealed partial class BodyBinder
    {
        public HirBlock BindTopLevel()
        {
            var statements = frontend.topLevelStatements;
            var localFunctions = CollectLocalFunctions(statements);
            var body = statements.Select(BindStatement).ToList();
            foreach (var (symbol, syntax) in localFunctions) BindLocalFunction(symbol, syntax);
            var end = SourceLocation.At(frontend.topLevelRoot!.EndOfFileToken.GetLocation());
            return new(body, SourceLocation.At(statements[0]), end);
        }
    }
}
