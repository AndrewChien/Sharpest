static class Program
{
    static int Mark(ref int trace,int digit){trace=trace*10+digit;return digit;}
    static int Digits(int first,int second,int third)=>first*100+second*10+third;
    static T Pick<T>(T first,T second,bool left)=>left?first:second;
    static void Put<T>(T value,out T output){output=value;}

    static int Main()
    {
        int trace=0;
        int value=Digits(third:Mark(ref trace,1),first:Mark(ref trace,2),second:Mark(ref trace,3));
        if(trace!=123 || value!=231)return 1;
        Put(output:out var result,value:Pick(second:3,first:7,left:true));
        return result==7?0:2;
    }
}
