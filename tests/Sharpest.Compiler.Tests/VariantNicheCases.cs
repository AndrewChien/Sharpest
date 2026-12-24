namespace Sharpest.Compiler.Tests;

public static class VariantNicheCases
{
    public static string Source(string body) => """
        using System.Collections.Generic;
        using Sharpest;
        class Leaf { public int Value; }
        struct Owner { public Leaf Child; public int Tag; }
        struct Flags { public bool Flag; public int Value; }
        struct BoolOwner { public bool Flag; public Leaf Child; public int Value; }
        struct TailOwner { public int Prefix; public Leaf Child; public int Value; }
        struct Defaults { public Option<bool> Flag; public Option<Option<bool>> Nested; }
        struct OwnDefaults { public Leaf Child; public Defaults Value; }
        class DefaultsBox { public Defaults Value; public Option<bool> Flag; public Leaf Child; }
        static class Program
        {
            static Leaf New(int n) => new() { Value=n };
            static Owner Own(int n) => new() { Child=New(n), Tag=n+1 };
            static BoolOwner OwnBool(int n) => new() { Flag=(n&1)!=0, Child=New(n), Value=n+1 };
            static Option<bool> MakeBool(int n)
            {
                if(n==0) return Option<bool>.None;
                return Option<bool>.Some(n>0);
            }
            static void Set(out Option<bool> value,int n) { value=MakeBool(n); }
            static bool Change(ref Option<bool> value,int n)
            {
                bool old=value.IsSome; value=MakeBool(n); return old;
            }
            static Result<Owner,Leaf> Choose(int n)
            {
                if(n<0) return Result<Owner,Leaf>.Err(New(-n));
                return Result<Owner,Leaf>.Ok(Own(n));
            }
            static Result<Leaf,Owner> Reverse(int n)
            {
                if(n<0) return Result<Leaf,Owner>.Err(Own(-n));
                return Result<Leaf,Owner>.Ok(New(n));
            }
            static Result<BoolOwner,int> BoolResult(int n)
            {
                if(n<0) return Result<BoolOwner,int>.Err(n);
                return Result<BoolOwner,int>.Ok(OwnBool(n));
            }
            static Result<Owner,Leaf> Exchange(ref Result<Owner,Leaf> value,int n)
            {
                var old=value; value=Choose(n); return old;
            }
            public static int Main()
        """ + " { " + body + " }\n}";

    public static IEnumerable<object[]> All()
    {
        yield return Case("niche_bool_default", "Option<bool> a=default; return a.IsNone && !a.IsSome ? 7 : 0;", 7, 0);
        yield return Case("niche_bool_false", "var a=MakeBool(-1); return a.IsSome && !a.Unwrap() ? 7 : 0;", 7, 0);
        yield return Case("niche_bool_states", "int n=0; for(int i=-1;i<2;i++) { var a=MakeBool(i); n+=a.IsNone ? 1 : a.Unwrap() ? 4 : 2; } return n;", 7, 0);
        yield return Case("niche_nested_states", "var a=Option<Option<bool>>.None; var b=Option<Option<bool>>.Some(Option<bool>.None); var c=Option<Option<bool>>.Some(MakeBool(-1)); var d=Option<Option<bool>>.Some(MakeBool(1)); return a.IsNone && b.IsSome && b.Unwrap().IsNone && !c.Unwrap().Unwrap() && d.Unwrap().Unwrap() ? 7 : 0;", 7, 0);
        yield return Case("niche_struct_default", "Defaults a=default; Defaults b=new(); return a.Flag.IsNone && a.Nested.IsNone && b.Flag.IsNone && b.Nested.IsNone ? 7 : 0;", 7, 0);
        yield return Case("niche_object_default", "DefaultsBox a=new() { Child=New(7) }; return a.Value.Flag.IsNone && a.Value.Nested.IsNone && a.Flag.IsNone ? a.Child.Value : 0;", 7, 2);
        yield return Case("niche_owned_default_fields", "OwnDefaults a=new() { Child=New(7) }; return a.Value.Flag.IsNone && a.Value.Nested.IsNone ? a.Child.Value : 0;", 7, 1);
        yield return Case("niche_array_default", "int count=3; Option<bool>[] a=new Option<bool>[count]; bool empty=a[0].IsNone && a[1].IsNone && a[2].IsNone; a[1]=MakeBool(-1); a[2]=MakeBool(1); return empty && a[0].IsNone && !a[1].Unwrap() && a[2].Unwrap() ? 7 : 0;", 7, 1);
        yield return Case("niche_struct_array_default", "Defaults[] a=new Defaults[3]; a[1].Flag=MakeBool(-1); return a[0].Flag.IsNone && a[2].Nested.IsNone && !a[1].Flag.Unwrap() ? 7 : 0;", 7, 1);
        yield return Case("niche_empty_array", "Option<bool>[] a=new Option<bool>[0]; return a.Length+7;", 7, 0);
        yield return Case("niche_list_states", "List<Option<bool>> a=new(1); a.Add(MakeBool(0)); a.Add(MakeBool(-1)); a.Add(MakeBool(1)); var b=a.IntoArray(); return b[0].IsNone && b[1].IsSome && !b[1].Unwrap() && b[2].Unwrap() ? 7 : 0;", 7, 1);
        yield return Case("niche_ref_out", "Option<bool> a; Set(out a,-1); bool old=Change(ref a,0); return old && a.IsNone ? 7 : 0;", 7, 0);
        yield return Case("niche_bool_owner_none", "Option<BoolOwner> a=default; return a.IsNone ? 7 : 0;", 7, 0);
        yield return Case("niche_bool_owner_false", "var a=Option<BoolOwner>.Some(OwnBool(6)); var b=a.Unwrap(); return !b.Flag ? b.Child.Value+1 : 0;", 7, 1);
        yield return Case("niche_bool_owner_true", "var a=Option<BoolOwner>.Some(OwnBool(7)); return a.Unwrap().Child.Value;", 7, 1);
        yield return Case("niche_pointer_ok", "var a=Choose(7); Owner b=a.Unwrap(); return b.Child.Value;", 7, 1);
        yield return Case("niche_pointer_err", "var a=Choose(-7); return a.UnwrapErr().Value;", 7, 1);
        yield return Case("niche_reverse_ok", "var a=Reverse(7); return a.Unwrap().Value;", 7, 1);
        yield return Case("niche_reverse_err", "var a=Reverse(-7); return a.UnwrapErr().Child.Value;", 7, 1);
        yield return Case("niche_replace_result", "var a=Choose(1); var b=Exchange(ref a,-7); int n=b.Unwrap().Child.Value; return a.UnwrapErr().Value+n-1;", 7, 2);
        yield return Case("niche_error_before_scalar", "var a=Result<TailOwner,int>.Err(-2147483648); var b=a; return b.UnwrapErr()==-2147483648 ? 7 : 0;", 7, 0);
        yield return Case("niche_pointer_offset", "var a=Option<TailOwner>.Some(new() { Prefix=123456789,Child=New(7),Value=-123456789 }); var b=a.Unwrap(); return b.Prefix+b.Value+b.Child.Value;", 7, 1);
        yield return Case("niche_byte_overlay", "var a=Result<Flags,int>.Err(-2147483648); var b=a; a=Result<Flags,int>.Ok(new() { Flag=false,Value=7 }); return b.UnwrapErr()==-2147483648 && !a.Unwrap().Flag ? a.Unwrap().Value : 0;", 7, 0);
        yield return Case("niche_byte_reverse", "var a=Result<int,Flags>.Err(new() { Flag=true,Value=7 }); var b=a; a=Result<int,Flags>.Ok(123456789); return b.UnwrapErr().Flag && a.Unwrap()==123456789 ? b.UnwrapErr().Value : 0;", 7, 0);
        yield return Case("niche_nested_result_none", "Option<Result<BoolOwner,int>> a=default; return a.IsNone ? 7 : 0;", 7, 0);
        yield return Case("niche_nested_result_err", "var a=Option<Result<BoolOwner,int>>.Some(BoolResult(-7)); return -a.Unwrap().UnwrapErr();", 7, 0);
        yield return Case("niche_nested_result_ok", "var a=Option<Result<BoolOwner,int>>.Some(BoolResult(6)); return a.Unwrap().Unwrap().Child.Value+1;", 7, 1);
        yield return Case("niche_nested_tag", "var a=Option<Result<Leaf,Leaf>>.Some(Result<Leaf,Leaf>.Err(New(7))); return a.Unwrap().UnwrapErr().Value;", 7, 1);
        yield return Case("niche_nonzero_owned_none", "Option<OwnDefaults> a=default; return a.IsNone ? 7 : 0;", 7, 0);
        yield return Case("niche_nonzero_owned_some", "var a=Option<OwnDefaults>.Some(new() { Child=New(7) }); var b=a.Unwrap(); return b.Value.Flag.IsNone && b.Value.Nested.IsNone ? b.Child.Value : 0;", 7, 1);
        yield return Case("niche_discriminant_at_end", "var a=Result<OwnDefaults,Leaf>.Err(New(7)); return a.UnwrapErr().Value;", 7, 1);
        yield return Case("niche_result_array", "Result<Owner,Leaf>[] a={ Choose(1),Choose(-7) }; foreach(var x in a.IntoIter()) { if(x.IsErr) return x.UnwrapErr().Value; } return 0;", 7, 3);
    }

    private static object[] Case(string name, string body, int expected, int allocations) => [name, Source(body), expected, allocations];
}
