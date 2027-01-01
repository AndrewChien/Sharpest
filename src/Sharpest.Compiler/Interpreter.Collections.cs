namespace Sharpest.Compiler;

public sealed partial class Interpreter
{
    private RuntimeValue EvaluateCollection(HirCollection collection, Frame frame)
    {
        var elements = new List<(RuntimeValue Value, bool Spread)>();
        var count = collection.Elements.Count(element => !element.Spread);
        foreach (var element in collection.Elements)
        {
            var value = Evaluate(element.Value, frame);
            if (element.Spread)
            {
                var length = value.View!.Length;
                if ((long)count + length > int.MaxValue) throw new SharpestPanicException("集合表达式总长度溢出。");
                count += length;
            }
            elements.Add((value, element.Spread));
        }
        var type = collection.CollectionType;
        RuntimeValue result;
        RuntimeValue[]? fields = null;
        if (type is ListTypeSymbol list)
            result = new(type, List: new(AllocateListBuffer(list, count)));
        else
        {
            fields = Enumerable.Range(0, count).Select(_ => RuntimeValue.Default(type.ElementType)).ToArray();
            if (type is SpanTypeSymbol)
            {
                var storage = new OwnedObject(0, type, fields, 0);
                frame.StackBuffers.Add(storage);
                result = new(type, View: new(new(type, Object: storage), 0, count));
            }
            else result = count == 0 ? new(type, Fields: fields) : Allocate(type, fields, (long)count * TargetLayout.Get(type.ElementType).Size);
        }
        var offset = 0;
        foreach (var (value, spread) in elements)
        {
            if (!spread) Append(value);
            else
                for (var i = 0; i < value.View!.Length; i++)
                {
                    Step();
                    var item = value.View.Storage.ReadField(value.View.Offset + i);
                    Append(NumericTypes.IsFloating(item.Type) || NumericTypes.IsFloating(type.ElementType)
                        ? new(type.ElementType, NumericTypes.Convert(item.Scalar, item.Type, type.ElementType)) : item with { Type = type.ElementType });
                }
        }
        return result;

        void Append(RuntimeValue value)
        {
            if (type is ListTypeSymbol list) AddToList(list, result.List!, value);
            else { Adopt(value); fields![offset++] = value; }
        }
    }
}
