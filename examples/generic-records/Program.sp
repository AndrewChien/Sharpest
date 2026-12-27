using System;

readonly record struct Field<T>(int Column,T Value);
readonly record struct Pair<T>(T First,T Second) where T:unmanaged {
    public Pair<T> Replace(T value)=>this with {First=value};
}

static class Program {
    static Field<T> Make<T>(T value)=>new(7,value);
    static int Main() {
        Field<int> number=Make(7);
        Pair<int> pair=new(3,4);Pair<int> changed=pair.Replace(number.Value);
        if(changed.First!=7||pair.First!=3)return 1;
        Field<string> text=Make($"{number.Value}");
        Field<string> same=Make($"{7}");
        return text==same&&text.GetHashCode()==same.GetHashCode()?0:2;
    }
}
