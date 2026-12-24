namespace Sharpest.Compiler.Tests;

public static class VariantCases
{
    public static string Source(string body, string helpers = "") => """
        using System;
        using System.Collections.Generic;
        using Sharpest;
        class Leaf { public int Value; }
        struct Owner { public Leaf Child; public int Tag; }
        struct Flags { public bool Flag; public int Value; }
        struct Numbers { public int First; public int Second; }
        struct Wide { public int A; public int B; public int C; }
        class Tree { public int Value; public Option<Tree> Next; }
        class Shelf { public Option<Owner> Item; public Result<Leaf,Leaf> Outcome; }
        struct Stored { public Option<Leaf> Item; public Result<Owner,int> Outcome; }
        static class Program
        {
            static Leaf New(int value) => new() { Value=value };
            static Owner Own(int value) => new() { Child=New(value), Tag=value+1 };
            static Option<Leaf> Find(int value)
            {
                if(value<0) return Option<Leaf>.None;
                return Option<Leaf>.Some(New(value));
            }
            static Result<List<Leaf>,Leaf> Build(int count,int fail)
            {
                List<Leaf> values=new(count);
                for(int i=0;i<count;i++)
                {
                    if(i==fail) return Result<List<Leaf>,Leaf>.Err(New(i));
                    values.Add(New(i+1));
                }
                return Result<List<Leaf>,Leaf>.Ok(values);
            }
            static int Read(in Option<Leaf> value) => value.IsSome ? 1 : 0;
            static Leaf Replace(ref Option<Leaf> value,int number)
            {
                Leaf old=value.Unwrap(); value=Option<Leaf>.Some(New(number)); return old;
            }
            static void Make(out Result<Leaf,int> value,int number)
            {
                if(number<0) value=Result<Leaf,int>.Err(number);
                else value=Result<Leaf,int>.Ok(New(number));
            }
        """ + helpers + "\n public static int Main() { " + body + " }\n}";

    public static IEnumerable<object[]> All()
    {
        yield return Case("copy_some", "Option<int> a=Option<int>.Some(17); Option<int> b=a; return a.Unwrap()+b.Unwrap();", 34, 0);
        yield return Case("copy_none", "Option<int> a=Option<int>.None; return a.IsNone && !a.IsSome ? 7 : 0;", 7, 0);
        yield return Case("default_owned_none", "Option<Owner> a=default; return a.IsNone ? 7 : 0;", 7, 0);
        yield return Case("copy_bool", "var a=Option<bool>.Some(true); return a.Unwrap() && a.IsSome ? 7 : 0;", 7, 0);
        yield return Case("copy_result", "var a=Result<int,bool>.Ok(13); var b=a; return a.IsOk && !b.IsErr ? a.Unwrap()+b.Unwrap() : 0;", 26, 0);
        yield return Case("copy_error", "var a=Result<int,bool>.Err(true); return a.IsErr && !a.IsOk && a.UnwrapErr() ? 9 : 0;", 9, 0);
        yield return Case("class_niche", "var a=Find(17); int tag=Read(a); Leaf b=a.Unwrap(); return tag+b.Value;", 18, 1);
        yield return Case("none_return", "var a=Find(-1); return a.IsNone ? 7 : 0;", 7, 0);
        yield return Case("owned_struct", "var a=Option<Owner>.Some(Own(7)); Owner b=a.Unwrap(); return b.Child.Value+b.Tag;", 15, 1);
        yield return Case("both_owned_ok", "var a=Result<Owner,Leaf>.Ok(Own(7)); Owner b=a.Unwrap(); return b.Child.Value;", 7, 1);
        yield return Case("both_owned_error", "var a=Result<Owner,Leaf>.Err(New(9)); Leaf b=a.UnwrapErr(); return b.Value;", 9, 1);
        yield return Case("move", "var a=Find(7); Option<Leaf> b=a; return b.Unwrap().Value;", 7, 1);
        yield return Case("overwrite", "var a=Find(1); a=Find(7); return a.Unwrap().Value;", 7, 2);
        yield return Case("self_move", "var a=Find(7); a=a; return a.Unwrap().Value;", 7, 1);
        yield return Case("to_none", "var a=Find(7); a=Option<Leaf>.None; return a.IsNone ? 7 : 0;", 7, 1);
        yield return Case("switch_arms", "var a=Result<Owner,Leaf>.Ok(Own(1)); a=Result<Owner,Leaf>.Err(New(7)); return a.UnwrapErr().Value;", 7, 2);
        yield return Case("temporary_some", "Option<Owner>.Some(Own(7)); return 7;", 7, 1);
        yield return Case("temporary_query", "bool ok=Option<Owner>.Some(Own(7)).IsSome; return ok ? 7 : 0;", 7, 1);
        yield return Case("discard_extracted", "Option<Owner>.Some(Own(7)).Unwrap(); return 7;", 7, 1);
        yield return Case("nested", "var a=Option<Result<Owner,Leaf>>.Some(Result<Owner,Leaf>.Err(New(7))); var b=a.Unwrap(); return b.UnwrapErr().Value;", 7, 1);
        yield return Case("nested_none", "var a=Option<Option<Leaf>>.Some(Option<Leaf>.None); return a.IsSome && a.Unwrap().IsNone ? 7 : 0;", 7, 0);
        yield return Case("replace_ref", "var a=Find(1); Leaf b=Replace(ref a,7); int n=b.Value; return a.Unwrap().Value+n;", 8, 2);
        yield return Case("output", "Result<Leaf,int> a; Make(out a,7); return a.Unwrap().Value;", 7, 1);
        yield return Case("output_replace", "Result<Leaf,int> a; Make(out a,7); Make(out a,-3); return -a.UnwrapErr();", 3, 1);
        yield return Case("move_field", "Shelf a=new() { Item=Option<Owner>.Some(Own(7)), Outcome=Result<Leaf,Leaf>.Err(New(9)) }; var b=a.Item; return b.Unwrap().Child.Value;", 7, 3);
        yield return Case("field_defaults", "Shelf a=new() { Outcome=Result<Leaf,Leaf>.Ok(New(7)) }; return a.Item.IsNone ? 7 : 0;", 7, 2);
        yield return Case("embedded", "Stored a=new() { Item=Find(7), Outcome=Result<Owner,int>.Ok(Own(9)) }; var b=a.Outcome.Unwrap(); return a.Item.Unwrap().Value+b.Child.Value;", 16, 2);
        yield return Case("recursive", "Tree a=new() { Value=1, Next=Option<Tree>.Some(new() { Value=7 }) }; Tree b=a.Next.Unwrap(); return b.Value+a.Value;", 8, 2);
        yield return Case("early_return", "for(int i=0;i<3;i++) { var a=Result<Owner,Leaf>.Ok(Own(7)); if(i==1) return 7; } return 0;", 7, 2);
        yield return Case("branch_move", "var a=Find(7); if(a.IsSome) return a.Unwrap().Value; return 0;", 7, 1);
        yield return Case("conditional", "bool ok=false; var a=ok ? Option<Leaf>.Some(New(1)) : Option<Leaf>.Some(New(7)); return a.Unwrap().Value;", 7, 1);
        yield return Case("build_success", "var a=Build(3,-1); var b=a.Unwrap(); return b[0].Value+b[1].Value+b[2].Value;", 6, 4);
        yield return Case("build_failure", "var a=Build(4,2); return a.UnwrapErr().Value;", 2, 4);
        yield return Case("array_defaults", "Option<Leaf>[] a=new Option<Leaf>[3]; a[1]=Find(7); return a[0].IsNone && a[1].IsSome ? 7 : 0;", 7, 2);
        yield return Case("array_results", "Result<Owner,Leaf>[] a={ Result<Owner,Leaf>.Ok(Own(1)), Result<Owner,Leaf>.Err(New(7)) }; return a[0].IsOk && a[1].IsErr ? 7 : 0;", 7, 3);
        yield return Case("list_conversion", "List<Option<Owner>> a=new(1); a.Add(Option<Owner>.Some(Own(1))); a.Add(Option<Owner>.None); Option<Owner>[] b=a.IntoArray(); return b[0].IsSome && b[1].IsNone ? 7 : 0;", 7, 2);
        yield return Case("consume_iteration", "List<Result<Owner,Leaf>> a=new(2); a.Add(Result<Owner,Leaf>.Ok(Own(1))); a.Add(Result<Owner,Leaf>.Err(New(7))); foreach(var x in a.IntoIter()) { if(x.IsErr) return x.UnwrapErr().Value; } return 0;", 7, 3);
        yield return Case("iterator_payload", "Leaf[] a={ New(7),New(9) }; var r=Result<OwnedIterator<Leaf>,int>.Ok(a.IntoIter()); foreach(var x in r.Unwrap()) return x.Value; return 0;", 7, 3);
        yield return Case("array_payload", "var a=Option<int[]>.Some(new int[] { 1,7 }); int[] b=a.Unwrap(); return b[1];", 7, 1);
        yield return Case("lossless_overlay", "var a=Result<Flags,Numbers>.Err(new() { First=123456789,Second=7 }); var b=a; var c=b.UnwrapErr(); return c.First==123456789 ? c.Second : 0;", 7, 0);
        yield return Case("wide_overlay", "var a=Result<Leaf,Wide>.Err(new() { A=123456789,B=-123456789,C=7 }); var b=a; Wide c=b.UnwrapErr(); return c.A+c.B+c.C;", 7, 0);
        yield return Case("qualified", "Sharpest.Option<int> a=Sharpest.Option<int>.Some(7); Sharpest.Result<int,bool> b=Sharpest.Result<int,bool>.Ok(a.Unwrap()); return b.Unwrap();", 7, 0);
        foreach (var test in VariantNicheCases.All()) yield return test;
    }

    private static object[] Case(string name, string body, int expected, int allocations) => [name, Source(body), expected, allocations];
    public static IEnumerable<object[]> Native() => All().SelectMany(c => new[] { c.Append(false).ToArray(), c.Append(true).ToArray() });

    // Independent C# value reference for the shared syntax and task outputs only.
    // Its storage, GC and copy behavior do not model Sharpest ownership or layout.
    public const string CSharpAdapter = """
        namespace Sharpest
        {
            public struct Option<T>
            {
                private bool some;
                private T value;
                public static Option<T> Some(T value) => new() { some=true,value=value };
                public static Option<T> None => default;
                public bool IsSome => some;
                public bool IsNone => !some;
                public T Unwrap() => some ? value : throw new System.InvalidOperationException();
            }
            public struct Result<T,E>
            {
                private int tag;
                private T value;
                private E error;
                public static Result<T,E> Ok(T value) => new() { tag=1,value=value };
                public static Result<T,E> Err(E error) => new() { tag=2,error=error };
                public bool IsOk => tag==1;
                public bool IsErr => tag==2;
                public T Unwrap() => IsOk ? value : throw new System.InvalidOperationException();
                public E UnwrapErr() => IsErr ? error : throw new System.InvalidOperationException();
            }
        }
        public sealed class OwnedIterator<T> : System.Collections.Generic.IEnumerable<T>
        {
            private readonly System.Collections.Generic.IEnumerable<T> values;
            public OwnedIterator(System.Collections.Generic.IEnumerable<T> values) { this.values=values; }
            public System.Collections.Generic.IEnumerator<T> GetEnumerator() => values.GetEnumerator();
            System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
        }
        public static class VariantReferenceExtensions
        {
            public static OwnedIterator<T> IntoIter<T>(this System.Collections.Generic.IEnumerable<T> values) => new(values);
            public static T[] IntoArray<T>(this System.Collections.Generic.List<T> values) => values.ToArray();
        }
        """;
}
