using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private sealed partial class BodyBinder
    {
        private HirExpression BindPropertyUpdate(HirPropertyTarget target, ExpressionSyntax syntax,
            Func<HirExpression, HirExpression> bindUpdate)
        {
            if (!target.Type.IsCopy || target.Type.IsBorrowedValue)
            {
                frontend.Unsupported(syntax, "用户属性的复合赋值／增减当前需要 Copy 类型；拥有结果不能隐式复制给 setter");
                return new HirConstant(0, TypeSymbol.Int, SourceLocation.At(syntax));
            }
            var name = target.Setter.Name[5..^1];
            var getter = target.Index is not null && target.Receiver?.Type is NamedTypeSymbol indexed
                ? frontend.indexers.GetValueOrDefault(indexed)
                : (target.Setter.Receiver is null ? frontend.staticProperties : frontend.instanceProperties)
                    .GetValueOrDefault(Join(target.Setter.Container, name));
            if (getter is null)
            {
                diagnostics.Report("SHP3003", "复合赋值／增减需要可读取的 getter，set-only 属性不能读取旧值。", syntax);
                return new HirConstant(0, TypeSymbol.Int, SourceLocation.At(syntax));
            }
            // PropertyTarget has already diagnosed an instance member used without this.
            if (getter.Receiver is not null && target.Receiver is null)
                return new HirConstant(0, TypeSymbol.Int, SourceLocation.At(syntax));
            var location = SourceLocation.At(syntax);
            var receiver = target.Receiver is null ? null : new VariableSymbol(frontend.nextVariable++, "<receiver>", target.Receiver.Type, location, ParameterMode.Ref);
            var index = target.Index is null ? null : new VariableSymbol(frontend.nextVariable++, "<index>", TypeSymbol.Int, location);
            var captured = target with
            {
                Receiver = receiver is null ? null : new HirVariable(receiver, location),
                Index = index is null ? null : new HirVariable(index, location)
            };
            var arguments = new List<HirExpression>();
            if (captured.Index is not null) arguments.Add(captured.Index);
            var read = getter.Receiver is null ? ReadStaticProperty(getter, syntax)
                : ReadInstanceProperty(getter, captured.Receiver!, arguments, syntax);
            var previous = new VariableSymbol(frontend.nextVariable++, "<property-value>", target.Type, location);
            var local = new HirVariable(previous, location);
            var update = bindUpdate(local);
            var setterArguments = new List<HirExpression>();
            if (captured.Receiver is not null) setterArguments.Add(new HirBorrowArgument(captured.Receiver, ParameterMode.Ref, location));
            if (captured.Index is not null) setterArguments.Add(captured.Index);
            setterArguments.Add(local);
            return new HirPropertyUpdate(target, receiver, index, new(previous, read, location), update,
                new HirCall(target.Setter, setterArguments, location), location);
        }
    }
}
