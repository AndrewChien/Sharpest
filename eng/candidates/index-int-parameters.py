"""Select direct LIR index parameters for a separate, untimed integer-ABI candidate."""
import argparse
import importlib.util
from pathlib import Path

HERE = Path(__file__).resolve().parent
spec = importlib.util.spec_from_file_location('wide_int_parameters', HERE / 'wide-int-parameters.py')
wide = importlib.util.module_from_spec(spec)
spec.loader.exec_module(wide)


def replace_once(data, before, after):
    forms = {before.encode(), before.replace('\n', '\r\n').encode()}
    if sum(data.count(form) for form in forms) != 1:
        raise ValueError('Expected one index-ABI insertion: ' + before.splitlines()[0])
    matched = next(form for form in forms if form in data)
    end = data.index(b'\n', data.index(matched))
    newline = '\r\n' if data[end-1:end] == b'\r' else '\n'
    return data.replace(matched, after.replace('\n', newline).encode())


def patch(original):
    result = wide.patch(original)
    result = replace_once(result, '''    // Candidate only: every incoming i64 is the zero extension of an int bit pattern.
    private static bool WideInt(FunctionSymbol function, int index) =>
        function.NoInlining && function.Parameters[index].Mode == ParameterMode.Value &&
        function.Parameters[index].Type == TypeSymbol.Int;''', '''    // Candidate only: select direct element-index parameters, independent of inline hints.
    private readonly HashSet<(int Function, int Parameter)> wideIndexParameters = [];

    private bool WideInt(FunctionSymbol function, int index) =>
        wideIndexParameters.Contains((function.Id, index));

    private void SelectIndexParameters(LirProgram program)
    {
        foreach (var function in program.Functions)
        {
            var indexes = function.Blocks.SelectMany(b => b.Instructions).OfType<LirElementAddress>()
                .Where(e => e.Index.Slot is not null).Select(e => e.Index.Slot!.Id).ToHashSet();
            // LowerExpression snapshots variable reads; allow exactly that one copy, not arithmetic.
            var snapshots = function.Blocks.SelectMany(b => b.Instructions).OfType<LirCopy>()
                .Where(c => indexes.Contains(c.Target.Id) && c.Value.Slot is { IsParameter: true })
                .Select(c => c.Value.Slot!.Id).ToArray();
            indexes.UnionWith(snapshots);
            var parameters = function.Slots.Where(s => s.IsParameter).ToArray();
            for (var index = 0; index < parameters.Length; index++)
                if (function.Symbol.Parameters[index].Mode == ParameterMode.Value &&
                    function.Symbol.Parameters[index].Type == TypeSymbol.Int && indexes.Contains(parameters[index].Id))
                    wideIndexParameters.Add((function.Symbol.Id, index));
        }
    }''')
    result = replace_once(result, '        var emitter = new LlvmEmitter();',
                          '        var emitter = new LlvmEmitter();\n        emitter.SelectIndexParameters(program);')
    result = replace_once(result, ': WideInt(function, index) ? $"i64 %a{index}_wide"',
                          ': emitter.WideInt(function, index) ? $"i64 %a{index}_wide"')
    result = replace_once(result, '                if (WideInt(function, index))',
                          '                if (emitter.WideInt(function, index))')
    return result


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('original', type=Path)
    parser.add_argument('destination', type=Path)
    args = parser.parse_args()
    data = patch(args.original.read_bytes())
    with args.destination.open('xb') as target:
        target.write(data)
