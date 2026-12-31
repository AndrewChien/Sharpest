namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private void CheckRefStructFields()
    {
        foreach (var (type, _) in typeDeclarations.Where(t => t.Symbol.IsRefLike))
        {
            if (!type.Fields.Any(f => f.Type.IsBorrowedValue))
                diagnostics.Report("SHP3034", "借用聚合需要至少一个 ReadOnlySpan 或嵌套只读借用聚合字段。", type.Location);
            foreach (var field in type.Fields)
                if (!field.Type.IsCopy)
                    diagnostics.Report("SHP3034", "借用聚合只允许 ReadOnlySpan、嵌套只读借用聚合与普通 Copy 字段；拥有值和可写视图尚未开放。", field.Location);
        }
    }
}
