namespace Sharpest.Compiler;

internal sealed partial class Lowering
{
    private void StoreSwitchResult(Slot target, HirExpression expression, List<Place>? sources)
    {
        if (sources is null)
        {
            Transfer(target, LowerExpression(expression), expression.Location);
            return;
        }
        var view = LowerView(expression);
        current.Instructions.Add(new LirViewCopy(target, Operand.From(view.Value), expression.Location));
        sources.Add(view.Source);
    }

    private ViewValue LowerSwitchView(HirExpression expression)
    {
        // Isolate every loan introduced by the selection, including its input and guards.
        var entry = NewBlock();
        Goto(entry, expression.Location);
        current = entry;
        var choices = new List<Place>();
        var result = expression switch
        {
            HirSwitch selection => LowerSwitch(selection, choices),
            HirVariantSwitch selection => LowerVariantSwitch(selection, choices),
            _ => throw new InvalidOperationException()
        };
        var sources = ConditionalSources(choices, entry.Id);
        return BorrowView(result.Slot!, sources[0] with { ThroughLoan = null, Alternatives = sources },
            expression.Type, expression.Location);
    }
}
