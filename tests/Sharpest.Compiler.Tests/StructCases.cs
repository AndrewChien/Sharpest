namespace Sharpest.Compiler.Tests;

public static class StructCases
{
    private const string Types = """
        struct Pair { public int X; public int Y; }
        struct State { public bool Active; public Pair Point; public bool Done; }
        struct Empty { }
        struct WithEmpty { public Empty Tag; public int Value; }
        struct OnlyEmpty { public Empty First; public Empty Second; }
        """;

    public static IEnumerable<object[]> Valid()
    {
        yield return Case("zero", "Pair p = new Pair(); return p.X + p.Y;", 0);
        yield return Case("default", "State s = default(State); return s.Active || s.Done ? 1 : s.Point.X;", 0);
        yield return Case("target-new", "Pair p = new() { X=4, Y=7 }; return p.X*10+p.Y;", 47);
        yield return Case("target-default", "Pair p = default; p.X=3; p=default; return p.X;", 0);
        yield return Case("copy", "var p = new Pair { X=4, Y=7 }; var q=p; q.X=9; return p.X*10+q.X;", 49);
        yield return Case("nested-copy", "State s = new() { Point=new() { X=2, Y=5 }, Active=true }; State t=s; t.Point.X=8; return s.Point.X*10+t.Point.X;", 28);
        yield return Case("parameter-copy", "Pair p = new() { X=4 }; return Change(p)+p.X;", 13,
            "static int Change(Pair p) { p.X=9; return p.X; }");
        yield return Case("return", "Pair p=Make(6); return p.Y;", 7,
            "static Pair Make(int x) => new() { X=x, Y=x+1 };");
        yield return Case("temporary-read", "return Make().Point.X;", 6,
            "static State Make() => new() { Point=new() { X=6 } };");
        yield return Case("conditional", "bool b=false; Pair p=b ? new() { X=3 } : new() { X=8 }; return p.X;", 8);
        yield return Case("conditional-default", "bool b=true; Pair p=b ? default : new() { X=8 }; return p.X;", 0);
        yield return Case("partial-read", "Pair p; p.X=6; return p.X;", 6);
        yield return Case("full-field-init", "Pair p; p.Y=7; p.X=3; return Sum(p);", 10,
            "static int Sum(Pair p) => p.X+p.Y;");
        yield return Case("nested-partial", "State s; s.Point.X=4; s.Point.Y=5; return Sum(s.Point);", 9,
            "static int Sum(Pair p) => p.X+p.Y;");
        yield return Case("branch-fields", "Pair p; if(Test()) p.X=3; else p.X=6; p.Y=8; return p.X+p.Y;", 11,
            "static bool Test() => true;");
        yield return Case("loop-fields", "Pair p=new(); for(int i=0;i<5;i++) { p.X+=i; p.Y++; } return p.X+p.Y;", 15);
        yield return Case("loop-reinitialize", "int total=0; for(int i=0;i<3;i++) { Pair p; p.X=i; p.Y=1; total+=p.X+p.Y; } return total;", 6);
        yield return Case("compound-old-field", "Pair p=new() { X=1 }; p.X += (p.X=2); return p.X;", 3);
        yield return Case("nested-increment", "State s=new() { Point=new() { X=2 } }; int old=s.Point.X++; int next=++s.Point.X; return old*10+next;", 24);
        yield return Case("initializer-order", "int i=1; Pair p=new() { Y=i++, X=i++ }; return p.X*10+p.Y;", 21);
        yield return Case("initializer-outer-snapshot", "Pair p=new() { X=1 }; p=new Pair { X=(p.X=7), Y=p.X }; return p.X*10+p.Y;", 77);
        yield return Case("argument-snapshot", "Pair p=new() { X=2 }; return Combine(p,p=new Pair { X=9 });", 29,
            "static int Combine(Pair a,Pair b) => a.X*10+b.X;");
        yield return Case("assignment-result", "Pair p=new(); Pair q=new(); Pair r=(q=p=new Pair { X=8 }); p.X=1; return q.X+r.X;", 16);
        yield return Case("bool-padding", "State s=new() { Active=true, Done=true, Point=new() { X=7, Y=8 } }; State t=s; t.Active=false; return s.Active && !t.Active && t.Done ? t.Point.X+t.Point.Y : 0;", 15);
        yield return ["struct-bool-truth-table", """
            struct Flags { public bool A; public bool B; public bool C; }
            struct Nested { public Flags Value; public bool Enabled; }
            static class Program
            {
                static int Encode(bool a, bool b, bool c) => (a ? 1 : 0) | (b ? 2 : 0) | (c ? 4 : 0);
                static Nested Change(Nested value, bool toggle)
                {
                    value.Value.A = value.Value.A ^ toggle;
                    value.Value.B = !(value.Value.B & toggle);
                    value.Value.C = value.Value.C | toggle;
                    value.Enabled = !value.Enabled;
                    return value;
                }
                static int Main()
                {
                    for (int mask=0; mask<8; mask++)
                    {
                        Nested value = new() { Value=new() { A=(mask&1)!=0, B=(mask&2)!=0, C=(mask&4)!=0 }, Enabled=true };
                        Nested copy = Change(value, true);
                        if (Encode(value.Value.A, value.Value.B, value.Value.C) != mask || !value.Enabled) return 1;
                        if (Encode(copy.Value.A, copy.Value.B, copy.Value.C) != ((mask ^ 3) | 4) || copy.Enabled) return 2;
                        copy = Change(value, false);
                        if (Encode(copy.Value.A, copy.Value.B, copy.Value.C) != (mask | 2) || copy.Enabled) return 3;
                        for (int i=0; i<129; i++) copy = Change(copy, (i&1)==0);
                        if (!copy.Enabled) return 4;
                        copy = default;
                        if (copy.Value.A || copy.Value.B || copy.Value.C || copy.Enabled) return 5;
                    }
                    return 0;
                }
            }
            """, 0];
        yield return Case("empty-value", "Empty e=new(); Empty f=Echo(e); return Use(f);", 9,
            "static Empty Echo(Empty e) => e; static int Use(Empty e) => 9;");
        yield return Case("empty-uninitialized", "Empty e; return Use(e);", 9, "static int Use(Empty e) => 9;");
        yield return Case("nested-empty", "WithEmpty v; v.Value=4; WithEmpty copy=v; return Read(copy);", 4,
            "static int Read(WithEmpty v) => v.Value;");
        yield return Case("only-empty-fields", "OnlyEmpty e; return Use(e);", 7, "static int Use(OnlyEmpty e) => 7;");
        yield return Case("recursive-struct-call", "Pair p=Count(new Pair { X=4 }); return p.Y;", 10,
            "static Pair Count(Pair p) { if(p.X==0) return p; p.Y+=p.X; p.X--; return Count(p); }");
        yield return ["struct-private-field", """
            struct Value {
                private int number;
                public static Value Make(int x) => new() { number=x };
                public static int Read(Value v) => v.number;
            }
            static class Program { static int Main() => Value.Read(Value.Make(8)); }
            """, 8];
        yield return ["struct-forward-type", """
            namespace App;
            struct Outer { public Inner Value; }
            static class Program { static int Main() { Outer o=new() { Value=new() { Number=42 } }; return o.Value.Number; } }
            struct Inner { public int Number; }
            """, 42];
        yield return ["struct-namespace-using", """
            using Model;
            namespace Model { public struct Value { public int Number; } }
            namespace App { static class Program { static Value Make() => new() { Number=11 }; static int Main() => Make().Number; } }
            """, 11];
    }

    private static object[] Case(string name, string body, int expected, string methods = "") =>
        ["struct-" + name, Types + (string)ProgramCases.Case(name, body, expected, methods)[1], expected];
}
