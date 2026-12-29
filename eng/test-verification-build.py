"""Exercise verify.ps1's build step with backdated inputs in a new SDK fixture."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import shutil
import subprocess
import time


def require(value, message):
    if not value:
        raise ValueError(message)


def run(output, configuration):
    root = Path(__file__).resolve().parents[1]
    script = root / 'eng/verify.ps1'
    lines = [line.strip() for line in script.read_text(encoding='utf-8-sig').splitlines()
             if line.strip().startswith('dotnet build ')]
    require(len(lines) == 1, 'Exactly one verification build command')
    build = lines[0].replace('$Configuration', configuration).split()
    require(build[:3] == ['dotnet', 'build', 'Sharpest.sln'] and
            all('"' not in arg and "'" not in arg and '$' not in arg for arg in build),
            'Verification build must use directly executable arguments')
    output.mkdir(parents=True, exist_ok=False)
    fixture = output / 'fixture'
    fixture.mkdir()
    report = dict(configuration=configuration, build_command=build,
                  verify_sha256=hashlib.sha256(script.read_bytes()).hexdigest(),
                  steps=[], checks=[], passed=False)

    def command(args, name):
        started = time.monotonic()
        result = subprocess.run(args, cwd=fixture, stdout=subprocess.PIPE,
                                stderr=subprocess.STDOUT, timeout=300)
        (output / (name + '.log')).write_bytes(result.stdout)
        report['steps'].append(dict(name=name, command=args, exit_code=result.returncode,
                                    seconds=time.monotonic() - started))
        require(result.returncode == 0, 'Command failed; see ' + name + '.log')
        return result.stdout

    def execute(name, expected):
        assembly = fixture / f'App/bin/{configuration}/net10.0/Fixture.App.dll'
        actual = json.loads(command(['dotnet', str(assembly)], name))
        check = dict(name=name, expected=dict(expected), actual=actual)
        report['checks'].append(check)
        require(actual == dict(**expected, Runtime='10.0.10'),
                'Actual execution does not match source and resource: ' + name)

    def binaries():
        return {str(p.relative_to(fixture)): dict(
                    sha256=hashlib.sha256(p.read_bytes()).hexdigest(),
                    mtime_ns=p.stat().st_mtime_ns)
                for p in (fixture / f'App/bin/{configuration}/net10.0').glob('Fixture.*.dll')}

    try:
        for name in ['global.json', 'Directory.Build.props']:
            shutil.copyfile(root / name, fixture / name)
        (fixture / 'Library').mkdir()
        (fixture / 'App').mkdir()
        (fixture / 'Library/Fixture.Library.csproj').write_text('''<Project Sdk="Microsoft.NET.Sdk">
  <ItemGroup><EmbeddedResource Include="fixture.txt" LogicalName="fixture.txt" /></ItemGroup>
</Project>
''', encoding='utf-8')
        (fixture / 'App/Fixture.App.csproj').write_text('''<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><OutputType>Exe</OutputType><RuntimeFrameworkVersion>10.0.10</RuntimeFrameworkVersion></PropertyGroup>
  <ItemGroup><ProjectReference Include="../Library/Fixture.Library.csproj" /></ItemGroup>
</Project>
''', encoding='utf-8')
        sources = {
            'Library/Marker.cs': b'namespace Fixture; public static class Marker { public static int Value() => 1; }\n',
            'Library/fixture.txt': b'resource-1',
            'App/Program.cs': b'''using System.Text.Json;
using Fixture;
using var stream = typeof(Marker).Assembly.GetManifestResourceStream("fixture.txt")!;
using var reader = new StreamReader(stream);
Console.WriteLine(JsonSerializer.Serialize(new { App=1, Library=Marker.Value(), Resource=reader.ReadToEnd(), Runtime=Environment.Version.ToString() }));
'''}
        timestamp = 946684800000000000  # 2000-01-01: older than every build output.

        def write(name, data):
            path = fixture / name
            path.write_bytes(data)
            os.utime(path, ns=(timestamp, timestamp))
            require(path.stat().st_mtime_ns == timestamp, 'Exact restored timestamp')

        for name, data in sources.items():
            write(name, data)
        command(['dotnet', 'new', 'sln', '--format', 'sln', '-n', 'Sharpest'], '01-solution')
        command(['dotnet', 'sln', 'Sharpest.sln', 'add', 'App/Fixture.App.csproj',
                 'Library/Fixture.Library.csproj'], '02-projects')
        command(['dotnet', 'restore', 'Sharpest.sln'], '03-restore')
        command(build, '04-initial-build')
        expected = dict(App=1, Library=1, Resource='resource-1')
        execute('05-initial-execution', expected)
        before = binaries()
        require(len(before) == 2, 'App and referenced library outputs')
        command(['dotnet', 'build', 'Sharpest.sln', '-c', configuration, '--no-restore'],
                '06-ordinary-noop-build')
        require(binaries() == before, 'Ordinary unchanged build preserves binaries and timestamps')
        report['ordinary_noop_preserved'] = True

        mutations = [
            ('app', 'App/Program.cs', sources['App/Program.cs'].replace(b'App=1', b'App=2'), dict(App=2)),
            ('reference', 'Library/Marker.cs', sources['Library/Marker.cs'].replace(b'=> 1', b'=> 2'), dict(Library=2)),
            ('resource', 'Library/fixture.txt', b'resource-2', dict(Resource='resource-2')),
            ('reference-restore', 'Library/Marker.cs', sources['Library/Marker.cs'], dict(Library=1)),
        ]
        for index, (name, path, data, change) in enumerate(mutations, 7):
            require(len(data) == len(sources[path]), 'Changed content retains exact length')
            write(path, data)
            require(all(timestamp < value['mtime_ns'] for value in binaries().values()),
                    'Changed input remains older than every app and library output')
            expected.update(change)
            command(build, f'{index:02}-{name}-build')
            execute(f'{index:02}-{name}-execution', expected)
        for name, data in sources.items():
            write(name, data)
        expected = dict(App=1, Library=1, Resource='resource-1')
        command(build, '11-all-restored-build')
        execute('11-all-restored-execution', expected)
        restored = binaries()
        command(['dotnet', 'clean', 'Sharpest.sln', '-c', configuration], '12-clean')
        command(build, '13-clean-build')
        execute('13-clean-execution', expected)
        require({n: v['sha256'] for n, v in binaries().items()} ==
                {n: v['sha256'] for n, v in restored.items()},
                'Restored and clean builds emit identical app and library bytes')
        report['clean_and_restored_binaries_equal'] = True
        report['passed'] = True
    finally:
        (output / 'report.json').write_text(json.dumps(report, ensure_ascii=False, indent=2), encoding='utf-8')
    print(json.dumps(report, ensure_ascii=False, indent=2))


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('output', type=Path, help='New directory for the isolated fixture and evidence')
    parser.add_argument('--configuration', choices=['Debug', 'Release'], default='Release')
    args = parser.parse_args()
    run(args.output.resolve(), args.configuration)
