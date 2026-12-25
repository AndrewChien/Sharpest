static class Program
{
    static int Main()
    {
        byte[] data={65,9,55,13,10,228,184,173,9,45,50,10};
        int sum,count,error;
        if (!Sharpest.Text.Int32Records.TrySum(data,out sum,out count,out error)) return 1;
        if (sum!=5 || count!=2 || error!=-1) return 2;
        data[2]=120;
        if (Sharpest.Text.Int32Records.TrySum(data,out sum,out count,out error)) return 3;
        if (sum!=0 || count!=0 || error!=0) return 4;
        return 0;
    }
}
