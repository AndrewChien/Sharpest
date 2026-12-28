public interface IScale {int Apply(int value,int scale=7);}
public struct Scale:IScale {
    public int Apply(int value,int factor=9)=>value*factor;
}
static class Program {
    static int Digits(int first=1,int second=2,int third=3)=>first*100+second*10+third;
    static T Pick<T>(T value,bool take=true,T fallback=default) where T:unmanaged=>take?value:fallback;
    static int Apply<T>(T scale,int value) where T:IScale=>scale.Apply(value);
    static int Main() {
        if(Digits(third:7)!=127)return 1;
        if(Pick(7)!=7 || Pick(7,take:false)!=0)return 2;
        Scale scale=new();
        if(Apply(scale,3)!=21 || scale.Apply(3)!=27)return 3;
        return 0;
    }
}
