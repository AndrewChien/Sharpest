readonly record struct NativeMessage(int Column,string Value)
{
    public override string ToString()=>$"Error at Column {Column}: {Value}";
}

public static class OwnedRecordKernels
{
    public static int Value(int column)
    {
        NativeMessage message=new(column,"");
        return message.Column;
    }

    public static int Format(int column,int index)
    {
        NativeMessage message=new(column,$"value={column}");
        string text=message.ToString();
        return index<0?text.ByteLength:text.AsBytes()[index];
    }

    public static int Equal(int left,int right)
    {
        NativeMessage a=new(left,$"{left}"),b=new(right,$"{right}");
        return a==b&&a.Value.ByteLength>0&&b.Value.ByteLength>0?1:0;
    }

    public static int Hash(int column)
    {
        NativeMessage message=new(column,$"A中😀\0:{column}");
        return message.GetHashCode();
    }
}
