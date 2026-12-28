public interface IMap {int Read(int contractFirst=7,int contractSecond=3);}
public struct Mapper:IMap {
    public int Bias;
    public int Read(int actualFirst=9,int actualSecond=8)=>Bias+actualFirst*10+actualSecond;
}
public static class Api {
    static int Mark(ref int trace,int value){trace=trace*17+value;return value;}
    static int Mix(int first,int second=7,int third=3)=>first*31+second*7+third;
    static T Pick<T>(T value,bool take=true,T fallback=default) where T:unmanaged=>take?value:fallback;
    static void Assign(ref int target,int value,int salt=7){target=value^salt;}
    static int Apply<T>(T mapper,int value) where T:IMap=>mapper.Read(contractSecond:value,contractFirst:7);
    public static int Order(int a,int b,int c) {
        int trace=0;
        int result=Mix(third:Mark(ref trace,a),first:Mark(ref trace,b),second:7);
        return result^trace^c;
    }
    public static int Generic(int a,int b,int c)=>Pick(a,take:c!=0,fallback:0)^b;
    public static int Ref(int a,int b,int c){Assign(value:b,target:ref a,salt:7);return (a*31)^b^c;}
    public static int Contract(int a,int b,int c){Mapper mapper=new(){Bias=a};return Apply(mapper,b)^c;}
}
