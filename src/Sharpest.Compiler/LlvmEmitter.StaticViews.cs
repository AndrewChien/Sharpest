namespace Sharpest.Compiler;

internal sealed partial class LlvmEmitter
{
    private readonly Dictionary<string, int> staticViewData = [];

    private static string StaticViewKey(LirStaticView view) =>
        $"{TargetLayout.Get(((SpanTypeSymbol)view.Target.Type).ElementType).Alignment}:{Convert.ToHexString(view.Data)}";

    private void EmitStaticViewData(LirProgram program)
    {
        foreach (var view in program.Functions.SelectMany(function => function.Blocks).SelectMany(block => block.Instructions).OfType<LirStaticView>())
        {
            var key = StaticViewKey(view);
            if (staticViewData.ContainsKey(key)) continue;
            var id = staticViewData.Count;
            staticViewData.Add(key, id);
            var bytes = string.Concat(view.Data.Select(value => $"\\{value:X2}"));
            var alignment = TargetLayout.Get(((SpanTypeSymbol)view.Target.Type).ElementType).Alignment;
            Line($"@sharpest_view{id} = private unnamed_addr constant [{view.Data.Length} x i8] c\"{bytes}\", align {alignment}");
        }
    }

    private void EmitStaticView(LirStaticView view) =>
        Store(view.Target, $"{{ ptr @sharpest_view{staticViewData[StaticViewKey(view)]}, i32 {view.Length} }}");
}
