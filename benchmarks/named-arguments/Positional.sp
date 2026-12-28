public static class Api
{
    static int Mark(ref int trace,int value){trace=trace*17+value;return value;}
    static int Mix(int first,int second,int third)=>first*31+second*7+third;
    static T Pick<T>(T first,T second,bool left)=>left?first:second;
    static void Swap<T>(ref T first,ref T second){T saved=first;first=second;second=saved;}
    public static int Order(int a,int b,int c)
    {
        int trace=0;
        int third=Mark(ref trace,a),first=Mark(ref trace,b),second=Mark(ref trace,c);
        int result=Mix(first,second,third);
        return result^trace;
    }
    public static int Generic(int a,int b,int c)=>Pick(a,b,c!=0);
    public static int Ref(int a,int b,int c)
    {
        Swap(ref a,ref b);
        return (a*31)^b^c;
    }
}
