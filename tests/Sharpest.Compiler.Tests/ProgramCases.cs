namespace Sharpest.Compiler.Tests;

public static class ProgramCases
{
    public static IEnumerable<object[]> Valid()
    {
        yield return Case("precedence", "return 2 + 3 * 4 - 5;", 9);
        yield return Case("variables", "int x; x = 9; bool ok = x > 3; return ok ? x : 0;", 9);
        yield return Case("for", "int n = 0; for (int i = 1; i <= 10; i++) n += i; return n;", 55);
        yield return Case("while-break-continue", "int n = 0; int i = 0; while (i < 20) { i++; if (i % 2 != 0) continue; if (i > 10) break; n += i; } return n;", 30);
        yield return Case("nested-loops", "int n = 0; for(int i=0;i<4;i++) { for(int j=0;j<4;j++) { if(j==1) continue; if(i==2) break; n++; } } return n;", 9);
        yield return Case("postfix", "int x = 3; int y = x++; return y * 10 + x;", 34);
        yield return Case("prefix", "int x = 3; int y = ++x; return y * 10 + x;", 44);
        yield return Case("left-to-right-binary", "int x = 1; return x + (x = 2);", 3);
        yield return Case("left-to-right-call", "int x = 1; return Combine(x++, x++);", 12,
            "static int Combine(int a, int b) => a * 10 + b;");
        yield return Case("compound-old-value", "int x = 1; x += (x = 2); return x;", 3);
        yield return Case("short-circuit-and", "int x = 0; bool b = false && (++x > 0); return x;", 0);
        yield return Case("short-circuit-or", "int x = 0; bool b = true || (++x > 0); return x;", 0);
        yield return Case("nested-short-circuit", "int x = 0; bool b = true && (false || ((x = 7) == 7)); return b ? x : 99;", 7);
        yield return Case("nested-conditional", "int x = 1; return x > 0 ? (x == 1 ? 7 : 8) : (x == 0 ? 9 : 10);", 7);
        yield return Case("conditional-side-effects", "int x = 1; int n = x == 1 ? (x = 7) : (x = 8); return x + n;", 14);
        yield return Case("bool-bitwise", "bool b = (true & false) | (true ^ false); return b && !false ? 1 : 0;", 1);
        yield return Case("integer-bitwise", "int x = 53; x &= 15; x |= 16; x ^= 2; return x;", 23);
        yield return Case("shifts-mask-count", "int x = 1; return (x << 33) + (-8 >> 33);", -2);
        yield return Case("negative-shift-count", "int x = -1; return x >> -1;", -1);
        yield return Case("wrap-add", "int x = 2147483647; return x + 1;", int.MinValue);
        yield return Case("wrap-multiply", "int x = 65536; return x * x;", 0);
        yield return Case("wrap-negation", "int x = -2147483648; return -x;", int.MinValue);
        yield return Case("negative-division", "int x = -23; return x / 5;", -4);
        yield return Case("negative-remainder", "int x = -23; return x % 5;", -3);
        yield return Case("complement", "int x = 17; return ~x;", -18);
        yield return Case("factorial", "return Factorial(5);", 120,
            "static int Factorial(int x) { if(x <= 1) return 1; return x * Factorial(x - 1); }");
        yield return Case("fibonacci", "return Fib(10);", 55,
            "static int Fib(int x) { if(x < 2) return x; return Fib(x-1) + Fib(x-2); }");
        yield return Case("void-function", "Noop(); return 4;", 4, "static void Noop() { return; }");
        yield return Case("void-expression-body", "Noop(); return 4;", 4,
            "static void Noop() => Other(); static void Other() { }");
        yield return Case("both-branches-assign", "int x; if(Test()) x=4; else x=9; return x;", 4,
            "static bool Test() => true;");
        yield return Case("both-branches-return", "return Read(true)+Read(false);", 11,
            "static int Read(bool choice) { int outer=4; if(choice) { int first=outer+1; return first; } else { int second=outer+2; return second; } }");
        yield return Case("for-multiple-incrementors", "int x=0; int n=0; for(x=0; x<4; x++,n+=2) { } return n;", 8);
        yield return Case("for-no-condition", "int x=0; for(;;) { if(x==7) break; x++; } return x;", 7);
        yield return Case("for-continue-increments", "int n=0; for(int i=0;i<5;i++) { if(i<3) continue; n+=i; } return n;", 7);
        yield return Case("repeated-sibling-local-name", "int n=0; {int x=3; n+=x;} {int x=4; n+=x;} return n;", 7);
        yield return Case("constant-true-return", "while(true) { return 9; }", 9);
        yield return ["void-main", "static class Program { static void Main() { int x=0; x++; } }", 0];
        foreach (var item in StructCases.Valid()) yield return item;
    }

    public static IEnumerable<object[]> Native()
    {
        foreach (var item in Valid())
            foreach (var optimize in new[] { false, true }) yield return [.. item, optimize];
    }

    public static object[] Case(string name, string body, int expected, string methods = "") =>
        [name, $"static class Program {{ {methods} static int Main() {{ {body} }} }}", expected];
}
