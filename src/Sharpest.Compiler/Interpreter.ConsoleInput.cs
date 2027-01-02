namespace Sharpest.Compiler;

public sealed partial class Interpreter
{
    private RuntimeValue ReadConsoleLine(HirConsoleReadLine expression)
    {
        string? text;
        try { text = (input ?? TextReader.Null).ReadLine(); }
        catch (Exception failure) when (failure is IOException or System.Text.DecoderFallbackException)
        {
            throw new SharpestPanicException($"标准输入读取失败：{failure.Message}");
        }
        if (text is null) return new(expression.Type, Variant: new(0, null));
        byte[] bytes;
        try { bytes = new System.Text.UTF8Encoding(false, true).GetBytes(text); }
        catch (System.Text.EncoderFallbackException)
        {
            throw new SharpestPanicException("标准输入包含无效的UTF-16。");
        }
        var value = RuntimeValue.Default(TypeSymbol.String);
        var capacity = 0;
        // TextReader exposes logical lines, not OS read sizes. Model canonical 4 KiB chunks
        // with the same minimum capacity and growth rule as the native append helper.
        for (var offset = 0; offset < bytes.Length;)
        {
            var count = Math.Min(4096, bytes.Length - offset);
            var required = offset + count;
            if (required > capacity)
            {
                var grown = (int)Math.Min(int.MaxValue, Math.Max(8, Math.Max(required, (long)capacity * 2)));
                if (capacity == 0)
                    value = Allocate(TypeSymbol.String, Enumerable.Range(0, grown).Select(_ => RuntimeValue.Uninitialized(TypeSymbol.Byte)).ToArray(), grown);
                else ResizeBuffer(value, grown, TypeSymbol.Byte);
                capacity = grown;
            }
            for (var index = 0; index < count; index++)
                value.Object!.Fields[offset + index] = new(TypeSymbol.Byte, bytes[offset + index]);
            offset += count;
        }
        value = value with { TextLength = bytes.Length };
        Adopt(value);
        return new(expression.Type, Variant: new(1, value));
    }
}
