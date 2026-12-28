"""Preparation must fingerprint after prerequisite builds and reject later CLI changes."""
import importlib.util
import json
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch

spec=importlib.util.spec_from_file_location('study',Path(__file__).with_name('csv-study.py'))
study=importlib.util.module_from_spec(spec);spec.loader.exec_module(study)

class CompilerIdentityTests(unittest.TestCase):
    def exercise(self,change_during_native_build):
        with tempfile.TemporaryDirectory() as temporary:
            root=Path(temporary);cli=root/'sharpest.dll';compiler=root/'Sharpest.Compiler.dll'
            for name in ['sharpest.dll','Sharpest.Compiler.dll','Sharpest.Ownership.dll']:(root/name).write_bytes(b'before prerequisite')
            seen=[]
            def command(folder,args,name):
                if name=='oracle.log':compiler.write_bytes(b'after prerequisite')
                if name=='dev/before.log':
                    identity=json.loads((folder/'source-identity.json').read_text(encoding='utf-8'))
                    self.assertEqual(study.cli_identity(cli),identity['cli']['before'])
                    self.assertEqual(study.sha(compiler),identity['compiler']['before'])
                    seen.append(name)
                    if change_during_native_build:compiler.write_bytes(b'changed during native build')
                    else:raise RuntimeError('Reached native build with current receipt')
            expected='Stable CLI after native build' if change_during_native_build else 'Reached native build with current receipt'
            error=ValueError if change_during_native_build else RuntimeError
            with patch.object(study,'command',command),patch.object(study.BASE,'matrices',return_value=([],[],[])):
                with self.assertRaisesRegex(error,expected):study.prepare(cli,cli,root/'batch','HEAD',same_reader=True,row_length=True)
            self.assertEqual(['dev/before.log'],seen)

    def test_prerequisite_rebuild_is_recorded_before_native_build(self):self.exercise(False)
    def test_native_build_cannot_change_recorded_cli(self):self.exercise(True)

if __name__=='__main__':unittest.main()
