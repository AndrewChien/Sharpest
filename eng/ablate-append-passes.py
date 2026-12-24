"""Compare late append pass subsets using the pinned production LLVM C API."""
import argparse
import ctypes as C
import hashlib
import json
from pathlib import Path

STEPS = ('loop-mssa(simple-loop-unswitch<nontrivial>)', 'instsimplify',
         'correlated-propagation', 'sccp', 'simplifycfg', 'loop(loop-deletion)', 'simplifycfg')


def require(condition, message):
    if not condition: raise ValueError(message)


def sha(path): return hashlib.sha256(path.read_bytes()).hexdigest().upper()


class Llvm:
    def __init__(self, path):
        self.dll = C.CDLL(str(path.resolve()))
        p, u, s, z = C.c_void_p, C.c_uint, C.c_char_p, C.c_size_t
        signatures = {
            'GetVersion': (None, C.POINTER(u), C.POINTER(u), C.POINTER(u)),
            'ContextCreate': (p,), 'ContextDispose': (None, p),
            'CreateMemoryBufferWithMemoryRangeCopy': (p, s, z, s),
            'ParseIRInContext': (C.c_int, p, p, C.POINTER(p), C.POINTER(p)),
            'VerifyModule': (C.c_int, p, C.c_int, C.POINTER(p)),
            'DisposeModule': (None, p), 'DisposeMessage': (None, p),
            'GetTargetFromTriple': (C.c_int, s, C.POINTER(p), C.POINTER(p)),
            'CreateTargetMachine': (p, p, s, s, s, C.c_int, C.c_int, C.c_int),
            'DisposeTargetMachine': (None, p), 'CreateTargetDataLayout': (p, p),
            'SetModuleDataLayout': (None, p, p), 'DisposeTargetData': (None, p),
            'CreatePassBuilderOptions': (p,), 'DisposePassBuilderOptions': (None, p),
            'RunPasses': (p, p, s, p, p), 'GetErrorMessage': (p, p),
            'DisposeErrorMessage': (None, p),
            'GetMDKindIDInContext': (u, p, s, u),
            'GetFirstFunction': (p, p), 'GetNextFunction': (p, p),
            'CountBasicBlocks': (u, p),
            'GetFirstBasicBlock': (p, p), 'GetNextBasicBlock': (p, p),
            'GetFirstInstruction': (p, p), 'GetNextInstruction': (p, p),
            'GetMetadata': (p, p, u),
            'GetEnumAttributeKindForName': (u, s, z),
            'CreateEnumAttribute': (p, p, u, C.c_ulonglong),
            'GetEnumAttributeAtIndex': (p, p, u, u),
            'AddAttributeAtIndex': (None, p, u, p),
            'RemoveEnumAttributeAtIndex': (None, p, u, u),
            'PrintModuleToFile': (C.c_int, p, s, C.POINTER(p)),
            'TargetMachineEmitToFile': (C.c_int, p, p, s, C.c_int, C.POINTER(p)),
        }
        for name in ('TargetInfo', 'Target', 'TargetMC', 'AsmPrinter'):
            signatures['InitializeX86' + name] = (None,)
        for name, (result, *arguments) in signatures.items():
            function = getattr(self.dll, 'LLVM' + name)
            function.restype, function.argtypes = result, arguments
            setattr(self, name, function)
        version = [u(), u(), u()]
        self.GetVersion(*(C.byref(v) for v in version))
        require([v.value for v in version] == [20, 1, 2], 'pinned LLVM 20.1.2')
        for name in ('TargetInfo', 'Target', 'TargetMC', 'AsmPrinter'):
            getattr(self, 'InitializeX86' + name)()

    def check(self, status, message):
        try:
            if status: raise ValueError(C.string_at(message).decode('utf-8'))
        finally:
            if message: self.DisposeMessage(message)

    def run(self, module, passes, machine, options):
        error = self.RunPasses(module, passes.encode(), machine, options)
        if error:
            message = self.GetErrorMessage(error)
            try: raise ValueError(C.string_at(message).decode('utf-8'))
            finally: self.DisposeErrorMessage(message)

    @staticmethod
    def values(first, next_value, parent):
        value = first(parent)
        while value:
            yield value
            value = next_value(value)

    def late(self, context, module, machine, options, steps):
        marker = b'sharpest.dynamic.append'
        kind = self.GetMDKindIDInContext(context, marker, len(marker))
        functions, selected = [], set()
        for function in self.values(self.GetFirstFunction, self.GetNextFunction, module):
            if not self.CountBasicBlocks(function): continue
            functions.append(function)
            for block in self.values(self.GetFirstBasicBlock, self.GetNextBasicBlock, function):
                if any(self.GetMetadata(i, kind) for i in self.values(self.GetFirstInstruction, self.GetNextInstruction, block)):
                    selected.add(function); break
        if not selected or not steps: return len(selected)
        index = 2 ** 32 - 1
        kinds = [self.GetEnumAttributeKindForName(name, len(name)) for name in (b'alwaysinline', b'noinline', b'optnone')]
        attributes = [self.CreateEnumAttribute(context, kind, 0) for kind in kinds]
        protected = []
        try:
            for function in functions:
                if function in selected: continue
                original = [self.GetEnumAttributeAtIndex(function, index, kind) for kind in kinds]
                protected.append((function, original))
                if original[0]: self.RemoveEnumAttributeAtIndex(function, index, kinds[0])
                for n in (1, 2):
                    if not original[n]: self.AddAttributeAtIndex(function, index, attributes[n])
            self.run(module, 'function(' + ','.join(STEPS[n] for n in steps) + ')', machine, options)
        finally:
            for function, original in protected:
                for n in (2, 1):
                    if not original[n]: self.RemoveEnumAttributeAtIndex(function, index, kinds[n])
                if original[0]: self.AddAttributeAtIndex(function, index, original[0])
        return len(selected)

    def emit(self, source, destination, steps):
        context, module, machine, options = self.ContextCreate(), C.c_void_p(), None, None
        error = C.c_void_p()
        try:
            data = source.read_bytes()
            buffer = self.CreateMemoryBufferWithMemoryRangeCopy(data, len(data), b'sharpest.ll')
            status = self.ParseIRInContext(context, buffer, C.byref(module), C.byref(error)); self.check(status, error)
            error = C.c_void_p()
            status = self.VerifyModule(module, 2, C.byref(error)); self.check(status, error)
            error, target = C.c_void_p(), C.c_void_p()
            status = self.GetTargetFromTriple(b'x86_64-pc-windows-msvc', C.byref(target), C.byref(error)); self.check(status, error)
            machine = self.CreateTargetMachine(target, b'x86_64-pc-windows-msvc', b'x86-64', b'', 2, 0, 0)
            require(machine, 'target machine')
            layout = self.CreateTargetDataLayout(machine)
            try: self.SetModuleDataLayout(module, layout)
            finally: self.DisposeTargetData(layout)
            options = self.CreatePassBuilderOptions()
            self.run(module, 'default<O2>', machine, options)
            count = self.late(context, module, machine, options, steps)
            error = C.c_void_p()
            status = self.VerifyModule(module, 2, C.byref(error)); self.check(status, error)
            destination.parent.mkdir(parents=True, exist_ok=True)
            error = C.c_void_p()
            status = self.PrintModuleToFile(module, str(destination.with_suffix('.codegen.ll').resolve()).encode(), C.byref(error)); self.check(status, error)
            error = C.c_void_p()
            status = self.TargetMachineEmitToFile(machine, module, str(destination.with_suffix('.obj').resolve()).encode(), 1, C.byref(error)); self.check(status, error)
            return count
        finally:
            if options: self.DisposePassBuilderOptions(options)
            if machine: self.DisposeTargetMachine(machine)
            if module: self.DisposeModule(module)
            self.ContextDispose(context)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('baseline', type=Path); parser.add_argument('output', type=Path)
    parser.add_argument('--llvm', type=Path, default=Path('src/Sharpest.Cli/bin/Release/net10.0/runtimes/win-x64/native/libLLVM.dll'))
    args = parser.parse_args()
    require(not args.output.exists(), 'output already exists')
    args.output.mkdir(parents=True)
    llvm = Llvm(args.llvm)
    modules = []
    for suite in ('shared', 'independent'):
        for source in sorted((args.baseline / suite / 'backend-inputs').glob('*.ll')):
            current = args.baseline / suite / 'backend/-1-Current'
            modules.append((suite + '/' + source.stem, source, current / (source.stem + '.codegen.ll'), current / (source.stem + '-0.obj')))
    for suite, stem in (('fixed', 'append'), ('dynamic', 'length'), ('varying', 'render')):
        directory = args.baseline / 'runtime' / suite / 'native/Candidate/O2'
        modules.append(('runtime/' + suite, directory / (stem + '.ll'), directory / (stem + '.codegen.ll'), directory / (stem + '.obj')))
    require(len(modules) == 15, 'input coverage')
    result = dict(PrimaryBaseline='Rust', FullAcceptance=False, TimingUsed=False, LLVM_SHA256=sha(args.llvm), Steps=STEPS, Inputs={}, Variants=[])
    for key, source, ir, obj in modules:
        result['Inputs'][key] = dict(Source=str(source), SHA256=sha(source), ReferenceIR=sha(ir), ReferenceObject=sha(obj))
    def compare(label, steps):
        row = dict(Name=label, Indices=list(steps), Pipeline='function(' + ','.join(STEPS[n] for n in steps) + ')' if steps else None, Modules={})
        for key, source, ir, obj in modules:
            destination = args.output / label / key
            selected = llvm.emit(source, destination, steps)
            actual_ir, actual_obj = sha(destination.with_suffix('.codegen.ll')), sha(destination.with_suffix('.obj'))
            row['Modules'][key] = dict(SelectedFunctions=selected, IR=actual_ir, Object=actual_obj, IRIdentical=actual_ir == sha(ir), ObjectIdentical=actual_obj == sha(obj))
        row['AllIRIdentical'] = all(r['IRIdentical'] for r in row['Modules'].values())
        row['AllObjectsIdentical'] = all(r['ObjectIdentical'] for r in row['Modules'].values())
        result['Variants'].append(row)
        (args.output / 'analysis.json').write_bytes(json.dumps(result, indent=2).encode())
        print(label, 'IR:', row['AllIRIdentical'], 'COFF:', row['AllObjectsIdentical'], flush=True)
        return row['AllObjectsIdentical']
    all_steps = list(range(7))
    require(compare('full', all_steps), 'diagnostic runner must reproduce production bytes')
    require(result['Variants'][0]['AllIRIdentical'], 'diagnostic runner must reproduce production IR')
    compare('none', [])
    for index in all_steps: compare('omit-' + str(index), [n for n in all_steps if n != index])
    retained = all_steps[:]
    for index in all_steps:
        candidate = [n for n in retained if n != index]
        if compare('greedy-' + str(index), candidate): retained = candidate
    result['RetainedIndices'] = retained
    (args.output / 'analysis.json').write_bytes(json.dumps(result, indent=2).encode())


if __name__ == '__main__': main()
