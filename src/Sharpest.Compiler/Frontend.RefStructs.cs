namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private void CheckRefStructFields()
    {
        foreach (var (type, _) in typeDeclarations.Where(t => t.Symbol.IsRefLike))
        {
            if (!type.Fields.Any(f => f.Type is SpanTypeSymbol { ReadOnly: true }))
                diagnostics.Report("SHP3034", "当前借用聚合需要至少一个 ReadOnlySpan 字段。", type.Location);
            foreach (var field in type.Fields)
                if (!field.Type.IsCopy || field.Type is NamedTypeSymbol { IsRefLike: true })
                    diagnostics.Report("SHP3034", "当前借用聚合只允许 ReadOnlySpan 与普通 Copy 字段；拥有值、可写视图和嵌套借用聚合尚未开放。", field.Location);
        }
    }
}
