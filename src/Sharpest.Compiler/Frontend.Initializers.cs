using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private readonly Dictionary<FieldSymbol, ExpressionSyntax> memberInitializerSyntax = [];
    private readonly Dictionary<FieldSymbol, FunctionSymbol> memberInitializers = [];
    private readonly List<(FunctionSymbol Symbol, ExpressionSyntax Syntax)> initializerDeclarations = [];
    private readonly HashSet<NamedTypeSymbol> collectedInitializers = [];

    private void CollectMemberInitializers(NamedTypeSymbol owner)
    {
        if (!collectedInitializers.Add(owner)) return;
        foreach (var field in owner.Fields)
        {
            if (!memberInitializerSyntax.TryGetValue(field, out var syntax)) continue;
            if (owner.IsStruct && !constructors.ContainsKey(owner))
                diagnostics.Report("SHP3052", "有实例成员声明初值的 struct 需要显式构造函数；default 和数组零初始化不执行声明初值。", syntax);
            if (field.Type.IsBorrowedValue)
                diagnostics.Report("SHP3052", "借用成员需要通过显式构造输入建立来源，当前不支持声明初值。", syntax);
            // A receiver-free function checks the declaration in its own type context,
            // including unused open templates, without constructor or caller locals.
            var function = new FunctionSymbol(functions.Count, $"<init_{field.Name}>", owner.FullName,
                field.Type, [], SourceLocation.At(syntax));
            functions.Add(function.FullName, function);
            LinkTypeMember(function, owner);
            memberInitializers.Add(field, function);
            initializerDeclarations.Add((function, syntax));
        }
    }
}
