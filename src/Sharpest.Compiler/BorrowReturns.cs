namespace Sharpest.Compiler;

// Whole-source inference for the current single-input, fixed-path return contract.
internal static class BorrowReturns
{
    public static void Check(HirProgram program, DiagnosticBag diagnostics)
    {

        var aliases = new Dictionary<int, HirExpression>();
        var returns = new Dictionary<int, List<HirReturn>>();
        var calls = new List<HirCall>();
        var views = new List<HirDeclare>();
        foreach (var function in program.Functions)
        {
            returns[function.Symbol.Id] = [];
            Statement(function.Body, returns[function.Symbol.Id]);
            if (function.Symbol.HasBorrowedResult && function.Symbol.Parameters.Count(p => p.Mode is ParameterMode.In or ParameterMode.Ref || p.Type is SpanTypeSymbol) != 1)
                diagnostics.Report("SHP3010", "当前借用返回必须有且只有一个 in/ref 或视图输入来源；多来源契约尚未开放。", function.Symbol.Location);
        }

        bool changed;
        do
        {
            changed = false;
            foreach (var function in program.Functions.Where(f => f.Symbol.HasBorrowedResult && f.Symbol.BorrowReturn is null))
                foreach (var ret in returns[function.Symbol.Id])
                    if (ret.Value is not null && Origin(ret.Value, function.Symbol) is { } source)
                    {
                        function.Symbol.BorrowReturn = source;
                        changed = true;
                        break;
                    }
        } while (changed);

        foreach (var function in program.Functions.Where(f => f.Symbol.HasBorrowedResult))
        {
            if (function.Symbol.BorrowReturn is null)
                diagnostics.Report("SHP3010", "不能证明返回地址来自唯一借用输入；局部、值参数、临时地址和无锚点的递归来源不能逃逸。", function.Symbol.Location);
            foreach (var ret in returns[function.Symbol.Id])
                if (ret.Value is not null)
                {
                    var source = Origin(ret.Value, function.Symbol);
                    if (source is null)
                        diagnostics.Report("SHP3010", "返回地址必须来自借用输入或它的固定字段路径，不能返回本函数拥有的存储。", ret.Location);
                    else if (function.Symbol.BorrowReturn is { } expected &&
                        (source.ParameterIndex != expected.ParameterIndex || !source.Fields.SequenceEqual(expected.Fields)))
                        diagnostics.Report("SHP3011", "当前借用返回的所有路径必须指向同一输入的同一固定字段；动态路径尚未开放。", ret.Location);
                }
        }
        foreach (var call in calls.Where(c => c.Function.HasBorrowedResult && c.Function.BorrowReturn is not null))
        {
            var input = Input(call, call.Function.BorrowReturn!.ParameterIndex);
            if (!Stable(input))
                diagnostics.Report("SHP3010", "借用返回调用的来源必须是已有局部、参数、字段或同样稳定的借用调用，不能依赖临时存储。", input.Location);
        }

        foreach (var view in views)
            if (!Stable(view.Initializer!))
                diagnostics.Report("SHP3013", "视图局部来源必须有稳定的拥有者；临时数组不能在表达式清理后继续被借用。", view.Location);

        static HirExpression Input(HirCall call, int index) => call.Arguments[index] is HirBorrowArgument borrowed ? borrowed.Value : call.Arguments[index];

        BorrowReturnSource? Origin(HirExpression expression, FunctionSymbol function)
        {
            switch (expression)
            {
                case HirVariable variable:
                    if (aliases.TryGetValue(variable.Variable.Id, out var source)) return Origin(source, function);
                    for (var i = 0; i < function.Parameters.Count; i++)
                        if (function.Parameters[i].Id == variable.Variable.Id && (variable.Variable.Mode is ParameterMode.In or ParameterMode.Ref || variable.Type is SpanTypeSymbol))
                            return new(i, []);
                    return null;
                case HirView view: return Origin(view.Receiver, function);
                case HirField field:
                    return Origin(field.Receiver, function) is { } owner ? owner with { Fields = [.. owner.Fields, field.Field] } : null;
                case HirCall { Function.BorrowReturn: { } contract } call:
                    return Origin(Input(call, contract.ParameterIndex), function) is { } input
                        ? input with { Fields = [.. input.Fields, .. contract.Fields] } : null;
                default: return null;
            }
        }

        bool Stable(HirExpression expression) => expression switch
        {
            HirVariable variable => !aliases.TryGetValue(variable.Variable.Id, out var source) || Stable(source),
            HirView view => Stable(view.Receiver),
            HirField field => Stable(field.Receiver),
            HirIndex index => Stable(index.Receiver),
            HirCall { Function.BorrowReturn: { } contract } call => Stable(Input(call, contract.ParameterIndex)),
            _ => false
        };

        void Statement(HirStatement statement, List<HirReturn> result)
        {
            switch (statement)
            {
                case HirBlock block: foreach (var child in block.Statements) Statement(child, result); break;
                case HirDeclare declaration:
                    if (declaration.Initializer is HirBorrowArgument borrowed) aliases.Add(declaration.Variable.Id, borrowed.Value);
                    else if (declaration.Variable.Type is SpanTypeSymbol && declaration.Initializer is not null)
                    {
                        aliases.Add(declaration.Variable.Id, declaration.Initializer);
                        views.Add(declaration);
                    }
                    if (declaration.Initializer is not null) Expression(declaration.Initializer);
                    break;
                case HirReturn ret: result.Add(ret); if (ret.Value is not null) Expression(ret.Value); break;
                case HirExpressionStatement expression: Expression(expression.Expression); break;
                case HirIf branch:
                    Expression(branch.Condition); Statement(branch.Then, result); if (branch.Else is not null) Statement(branch.Else, result);
                    break;
                case HirForEach loop: Expression(loop.Source); Statement(loop.Body, result); break;
                case HirWhile loop: Expression(loop.Condition); Statement(loop.Body, result); break;
                case HirFor loop:
                    if (loop.Initializer is not null) Statement(loop.Initializer, result);
                    if (loop.Condition is not null) Expression(loop.Condition);
                    foreach (var incrementor in loop.Incrementors) Expression(incrementor);
                    Statement(loop.Body, result); break;
            }
        }

        void Expression(HirExpression expression)
        {
            switch (expression)
            {
                case HirCall call: calls.Add(call); foreach (var argument in call.Arguments) Expression(argument); break;
                case HirBorrowArgument borrowed: Expression(borrowed.Value); break;
                case HirField field: Expression(field.Receiver); break;
                case HirIndex index: Expression(index.Receiver); Expression(index.Index); break;
                case HirView view: Expression(view.Receiver); if (view.Start is not null) Expression(view.Start); if (view.Length is not null) Expression(view.Length); break;
                case HirArrayLength length: Expression(length.Receiver); break;
                case HirNewList list: Expression(list.Capacity); break;
                case HirListAdd add: Expression(add.Receiver); Expression(add.Value); break;
                case HirListCapacity capacity: Expression(capacity.Receiver); break;
                case HirVariant variant: if (variant.Payload is not null) Expression(variant.Payload); break;
                case HirVariantTest test: Expression(test.Receiver); break;
                case HirVariantUnwrap unwrap: Expression(unwrap.Receiver); break;
                case HirIntoIterator iteration: Expression(iteration.Receiver); break;
                case HirIntoArray conversion: Expression(conversion.Receiver); break;
                case HirNewArray array: Expression(array.Length); foreach (var value in array.Initializers) Expression(value); break;
                case HirStringFromUtf8 text: Expression(text.Bytes); break;
                case HirAssign assign: Expression(assign.Target); Expression(assign.Value); break;
                case HirIncrement increment: Expression(increment.Target); break;
                case HirBinary binary: Expression(binary.Left); Expression(binary.Right); break;
                case HirUnary unary: Expression(unary.Operand); break;
                case HirConditional conditional: Expression(conditional.Condition); Expression(conditional.WhenTrue); Expression(conditional.WhenFalse); break;
                case HirVariantSwitch variantSelection:
                    Expression(variantSelection.Input);
                    foreach (var arm in variantSelection.Arms)
                    {
                        if (arm.Guard is not null) Expression(arm.Guard);
                        Expression(arm.Value);
                    }
                    break;
                case HirSwitch selection:
                    Expression(selection.Input);
                    foreach (var arm in selection.Arms)
                    {
                        if (arm.Guard is not null) Expression(arm.Guard);
                        Expression(arm.Value);
                    }
                    break;
                case HirNewStruct created: foreach (var field in created.Initializers) Expression(field.Value); break;
                case HirNewObject created: foreach (var field in created.Initializers) Expression(field.Value); break;
            }
        }
    }
}
