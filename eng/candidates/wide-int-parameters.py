"""Patch a separate emitter for the untimed internal integer-ABI experiment."""
import argparse
from pathlib import Path


def patch(original):
    changes = [
        ('    private readonly StringBuilder text = new();', '''    // Candidate only: every incoming i64 is the zero extension of an int bit pattern.
    private static bool WideInt(FunctionSymbol function, int index) =>
        function.NoInlining && function.Parameters[index].Mode == ParameterMode.Value &&
        function.Parameters[index].Type == TypeSymbol.Int;

    private readonly StringBuilder text = new();'''),
        (': $"i32 %a{index}"));', ': WideInt(function, index) ? $"i64 %a{index}_wide" : $"i32 %a{index}"));'),
        ('            emitter.Line($"  {(function.ReturnType == TypeSymbol.Void ? "" : "%result = ")}call {type}', '''            for (var index = 0; index < function.Parameters.Count; index++)
                if (WideInt(function, index))
                    emitter.Line($"  %a{index}_wide = zext i32 %a{index} to i64");
            emitter.Line($"  {(function.ReturnType == TypeSymbol.Void ? "" : "%result = ")}call {type}'''),
        ('            _ => Type(p.Type)\n        })} %a{i}" });', '''            _ => WideInt(symbol, i) ? "i64 range(i64 0, 4294967296)" : Type(p.Type)
        })} %a{i}" });'''),
        ('            Store(parameters[i], $"%a{i}");', '''            Store(parameters[i], WideInt(symbol, i) ? Register($"trunc i64 %a{i} to i32") : $"%a{i}");'''),
        (': $"{Type(a.Type)} {Read(a.Value!.Value)}" }).ToArray();', ''': WideInt(call.Function, i) ? $"i64 {Register($"zext i32 {Read(a.Value!.Value)} to i64")}"
                    : $"{Type(a.Type)} {Read(a.Value!.Value)}" }).ToArray();''')]
    result = original
    for before, after in changes:
        forms = {before.encode(), before.replace('\n', '\r\n').encode()}
        if sum(result.count(b) for b in forms) != 1:
            raise ValueError('Expected one emitter insertion: ' + before.splitlines()[0])
        matched = next(b for b in forms if b in result)
        end = result.index(b'\n', result.index(matched))
        newline = '\r\n' if result[end-1:end] == b'\r' else '\n'
        result = result.replace(matched, after.replace('\n', newline).encode())
    return result


def metadata_test(original):
    before = b'Assert.Contains($"@s{method.Id}(i32 %a0) noinline {{",c.EmitLlvm());'
    after = b'Assert.Contains($"@s{method.Id}(i64 range(i64 0, 4294967296) %a0) noinline {{",c.EmitLlvm());'
    if original.count(before) != 1:
        raise ValueError('Expected one MethodImpl signature assertion')
    return original.replace(before, after)


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('original', type=Path)
    parser.add_argument('destination', type=Path)
    parser.add_argument('--metadata-test', action='store_true', help='Adapt only the isolated MethodImpl ABI assertion')
    args = parser.parse_args()
    data = (metadata_test if args.metadata_test else patch)(args.original.read_bytes())
    with args.destination.open('xb') as target:
        target.write(data)
