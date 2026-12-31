using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private static bool IsBorrowedFromAttribute(MemberDeclarationSyntax member, AttributeSyntax attribute)
    {
        var name = attribute.Name.ToString();
        if (name.StartsWith("global::", StringComparison.Ordinal)) name = name[8..];
        if (name is "Sharpest.CompilerServices.BorrowedFrom" or "Sharpest.CompilerServices.BorrowedFromAttribute") return true;
        if (name is not ("BorrowedFrom" or "BorrowedFromAttribute")) return false;
        return member.Ancestors().Any(node => node switch
        {
            CompilationUnitSyntax root => root.Usings.Any(u => u.Name?.ToString() == "Sharpest.CompilerServices"),
            BaseNamespaceDeclarationSyntax ns => ns.Usings.Any(u => u.Name?.ToString() == "Sharpest.CompilerServices"),
            _ => false
        }) || string.Join(".", member.Ancestors().OfType<BaseNamespaceDeclarationSyntax>()
            .Reverse().Select(ns => ns.Name.ToString())) == "Sharpest.CompilerServices";
    }

    private void BindBorrowContract(FunctionSymbol symbol, MemberDeclarationSyntax member)
    {
        var attributes = member.AttributeLists.SelectMany(list => list.Attributes
            .Where(attribute => IsBorrowedFromAttribute(member, attribute)).Select(attribute => (list, attribute))).ToArray();
        if (attributes.Length == 0)
        {
            if (symbol.HasBorrowedResult)
                diagnostics.Report("SHP3040", "接口方法／运算符或委托的借用返回需要显式的 [return: Sharpest.CompilerServices.BorrowedFrom(...)] 来源契约；属性或索引器不写 return 目标。", member);
            return;
        }
        if (!symbol.HasBorrowedResult || attributes.Length != 1 ||
            (member is MethodDeclarationSyntax or DelegateDeclarationSyntax or OperatorDeclarationSyntax or ConversionOperatorDeclarationSyntax
                ? attributes[0].list.Target?.Identifier.IsKind(SyntaxKind.ReturnKeyword) != true
                : attributes[0].list.Target is not null))
        {
            diagnostics.Report("SHP3043", "BorrowedFrom 仅在接口或委托借用返回上使用一次；方法、运算符和委托使用 return 目标，属性或索引器不写目标。", member);
            return;
        }
        var sources = new List<BorrowReturnSource>();
        foreach (var argument in attributes[0].attribute.ArgumentList?.Arguments ?? default)
        {
            if (argument is not { NameColon: null, NameEquals: null, Expression: LiteralExpressionSyntax literal } ||
                !literal.IsKind(SyntaxKind.StringLiteralExpression))
            {
                diagnostics.Report("SHP3043", "BorrowedFrom 参数必须是借用输入名或 this 的字符串字面量。", argument);
                continue;
            }
            var index = 0;
            while (index < symbol.Parameters.Count && symbol.Parameters[index].Name != literal.Token.ValueText) index++;
            if (index == symbol.Parameters.Count || symbol.Parameters[index].Mode == ParameterMode.Out ||
                symbol.Parameters[index] is not ({ Mode: ParameterMode.In or ParameterMode.Ref } or { Type.IsBorrowedValue: true }))
                diagnostics.Report("SHP3043", "借用来源需要 this、in/ref 输入或按值借用视图；out 和普通值参数不能成为来源。", argument);
            else if (sources.Any(s => s.ParameterIndex == index))
                diagnostics.Report("SHP3043", "BorrowedFrom 不能重复列出同一来源。", argument);
            else sources.Add(new(index, [], IsWholeSource: true));
        }
        if (sources.Count > 64)
            diagnostics.Report("SHP3043", "BorrowedFrom 最多声明64个来源。", member);
        // No named inputs promises independent static storage. A nonempty
        // list is a conservative lifetime bound; static implementations
        // are valid refinements and do not require borrowing another input.
        symbol.BorrowReturnSources = sources.Count == 0 ? [new(-1, [])] : sources.OrderBy(s => s.ParameterIndex).ToArray();
    }
}
