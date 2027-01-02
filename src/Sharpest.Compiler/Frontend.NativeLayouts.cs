using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private void CheckNativeLayouts()
    {
        foreach (var (symbol, syntax) in typeDeclarations)
        {
            var layouts = new List<(TypeDeclarationSyntax Part, AttributeListSyntax List, AttributeSyntax Attribute)>();
            foreach (var part in TypeParts(syntax))
            foreach (var list in part.AttributeLists)
            foreach (var attribute in list.Attributes)
            {
                if (IsFrameworkName(part, attribute.Name.ToString(), InteropNamespace, "StructLayout") ||
                    IsFrameworkName(part, attribute.Name.ToString(), InteropNamespace, "StructLayoutAttribute"))
                    layouts.Add((part, list, attribute));
                else Unsupported(attribute, "类型属性");
            }
            if (layouts.Count == 0) continue;
            var (owner, target, layout) = layouts[0];
            if (layouts.Count != 1 || target.Target is not null || syntax is not StructDeclarationSyntax ||
                symbol.TypeArguments.Count != 0 || symbol.IsRefLike ||
                layout.ArgumentList is not { Arguments.Count: 1 } arguments ||
                arguments.Arguments[0] is not { NameEquals: null, NameColon: null,
                    Expression: MemberAccessExpressionSyntax { Name: IdentifierNameSyntax { Identifier.ValueText: "Sequential" } } kind } ||
                !IsFrameworkName(owner, kind.Expression.ToString(), InteropNamespace, "LayoutKind"))
            {
                diagnostics.Report("SHP3073", "原生布局需要非泛型、非 ref struct 上唯一无目标的 StructLayout(LayoutKind.Sequential)；Pack、Size 和其他布局选项尚未开放。", layout);
                continue;
            }
            // All stored fields must have one source order, independent of partial input order.
            if (TypeParts(syntax).Count(part => part.Members.OfType<FieldDeclarationSyntax>().Any(field => !IsConstantField(field))) > 1)
                diagnostics.Report("SHP3073", "Sequential 原生结构的实例字段必须声明在同一个 partial 部分；其他部分可声明方法。", syntax);
            symbol.HasSequentialNativeLayout = true;
        }
        // Mark every declaration before checking nested fields, including forward references.
        foreach (var (symbol, syntax) in typeDeclarations.Where(type => type.Symbol.HasSequentialNativeLayout))
        {
            if (symbol.Fields.Count == 0)
                diagnostics.Report("SHP3073", "Sequential 原生结构至少需要一个实例字段。", syntax);
            foreach (var field in symbol.Fields)
                if (field.IsAutoProperty || !NativeAbi.IsStorage(field.Type))
                    diagnostics.Report("SHP3073", "Sequential 原生结构只支持显式数值／枚举字段及同样标注的嵌套结构；自动属性、bool、可空、拥有或借用字段尚未开放。", field.Location);
        }
    }
}
