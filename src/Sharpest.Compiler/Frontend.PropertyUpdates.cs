using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private sealed partial class BodyBinder
    {
        private HirExpression BindPropertyUpdate(HirPropertyTarget target, ExpressionSyntax syntax,
            Func<HirExpression, HirExpression> bindUpdate, bool onlyWhenNull = false)
        {
            if (!target.Type.IsCopy && !onlyWhenNull || target.Type.IsBorrowedValue)
            {
                frontend.Unsupported(syntax, "用户属性的复合赋值／增减当前需要 Copy 类型；拥有结果不能隐式复制给 setter");
                return new HirConstant(0, TypeSymbol.Int, SourceLocation.At(syntax));
            }
            if (target.Indices.Any(index => !index.Type.IsCopy || index.Type.IsBorrowedValue))
            {
                diagnostics.Report("SHP3014", "索引器的读取后更新需要 Copy 下标，不能将拥有或借用下标隐式重复传给 getter 和 setter。", syntax);
                return new HirConstant(0, TypeSymbol.Int, SourceLocation.At(syntax));
            }
            var name = target.Setter.Name[5..^1];
            var getter = target.Indices.Count != 0 && target.Receiver?.Type is NamedTypeSymbol indexed
                ? frontend.indexers.GetValueOrDefault(indexed)
                : (target.Setter.Receiver is null ? frontend.staticProperties : frontend.instanceProperties)
                    .GetValueOrDefault(Join(target.Setter.Container, name));
            if (getter is null)
            {
                diagnostics.Report("SHP3003", "属性更新需要可读取的 getter，set-only 属性不能读取旧值。", syntax);
                return new HirConstant(0, TypeSymbol.Int, SourceLocation.At(syntax));
            }
            // PropertyTarget has already diagnosed an instance member used without this.
            if (getter.Receiver is not null && target.Receiver is null)
                return new HirConstant(0, TypeSymbol.Int, SourceLocation.At(syntax));
            var location = SourceLocation.At(syntax);
            var receiver = target.Receiver is null ? null : new VariableSymbol(frontend.nextVariable++, "<receiver>", target.Receiver.Type, location, ParameterMode.Ref);
            var indices = target.Indices.Select(index => new VariableSymbol(frontend.nextVariable++, "<index>", index.Type, location)).ToArray();
            var captured = target with
            {
                Receiver = receiver is null ? null : new HirVariable(receiver, location),
                Indices = indices.Select(index => (HirExpression)new HirVariable(index, location)).ToArray()
            };
            var arguments = new List<HirExpression>(captured.Indices);
            var read = getter.Receiver is null ? ReadStaticProperty(getter, syntax)
                : ReadInstanceProperty(getter, captured.Receiver!, arguments, syntax);
            var previous = new VariableSymbol(frontend.nextVariable++, "<property-value>", target.Type, location);
            var local = new HirVariable(previous, location);
            var update = bindUpdate(local);
            if (onlyWhenNull && !update.Type.IsCopy && !IsDiscarded(syntax))
                diagnostics.Report("SHP3014", "拥有值可能已转交用户 setter；??= 的拥有结果只能整体丢弃，不能隐式复制。", syntax);
            var setterArguments = new List<HirExpression>();
            if (captured.Receiver is not null) setterArguments.Add(new HirBorrowArgument(captured.Receiver, ParameterMode.Ref, location));
            setterArguments.AddRange(captured.Indices);
            setterArguments.Add(local);
            return new HirPropertyUpdate(target, receiver, indices, new(previous, read, location), update,
                new HirCall(target.Setter, setterArguments, location), location, OnlyWhenNull: onlyWhenNull);
        }
    }
}
