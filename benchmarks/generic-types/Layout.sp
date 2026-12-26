public static class Program
{
    static int Main()
    {
        Pair<int,int> integers=new(3,7);
        Pair<byte,char> codes=new((byte)3,(char)7);
        Slot<int> slot=new(7);
        return integers.Second==codes.Second && slot.Value==7?0:1;
    }
}
