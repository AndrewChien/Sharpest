namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private void CheckRefStructFields()
    {
        foreach (var (type, _) in typeDeclarations.Where(t => t.Symbol.IsRefLike))
        {
            if (!type.Fields.Any(f => f.Type.IsBorrowedValue))
                diagnostics.Report("SHP3034", "借用聚合需要至少一个 ReadOnlySpan 或嵌套借用聚合字段。", type.Location);
            foreach (var field in type.Fields)
                if (field.Type.IsBorrowedValue && !field.IsReadOnly)
                    diagnostics.Report("SHP3034", "借用聚合的借用字段必须固定为 readonly 或仅 get 自动属性；只允许修改普通 Copy 状态。", field.Location);
                else if (!field.Type.IsCopy)
                    diagnostics.Report("SHP3034", "借用聚合只允许 ReadOnlySpan、嵌套借用聚合与普通 Copy 字段；拥有值和可写视图尚未开放。", field.Location);
        }
    }
}
