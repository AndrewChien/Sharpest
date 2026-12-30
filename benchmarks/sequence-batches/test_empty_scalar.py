"""Reject corrupt instruction evidence and paths outside the supported bounded model."""
import sys,types,unittest
from pathlib import Path
sys.dont_write_bytecode=True
import study as S
M=S.load('empty_scalar_tests',Path(__file__).with_name('empty-scalar.py'))


class Models(unittest.TestCase):
    def test_instruction_bytes_and_addresses_are_checked(self):
        image=types.SimpleNamespace(data=bytes.fromhex('31 C0 C3'),offset=lambda x:x)
        text='  0000000000001000: 31 C0              xor eax,eax\n  0000000000001002: C3                 ret'
        rows=M.instructions(image,text,0x1000)
        self.assertEqual(M.trace(rows,0x1000)['instructions'],2)
        for bad in [text.replace('31 C0','31 C9'),text+text,'empty']:
            with self.assertRaises(ValueError):M.instructions(image,bad,0x1000)

    def test_unknown_flags_effects_and_nonzero_returns_are_not_guessed(self):
        for text,reason in [('je 1000','branch flags'),('call 1000','Unsupported'),('ret','zero result')]:
            with self.assertRaisesRegex(ValueError,reason):M.trace({0:dict(address=0,hex='74 00',assembly=text,bytes=2)},0)
        rows={i:dict(address=i,hex=raw,assembly=asm,bytes=len(bytes.fromhex(raw))) for i,raw,asm in [
            (0,'31 C0','xor eax,eax'),(2,'58','pop rax'),(3,'C3','ret')]}
        with self.assertRaisesRegex(ValueError,'zero result'):M.trace(rows,0)
        rows={i:dict(address=i,hex=raw,assembly=asm,bytes=len(bytes.fromhex(raw))) for i,raw,asm in [
            (0,'45 31 C0','xor r8d,r8d'),(3,'41 58','pop r8'),(5,'44 89 C0','mov eax,r8d'),(8,'C3','ret')]}
        with self.assertRaisesRegex(ValueError,'Known empty scalar register'):M.trace(rows,0)

    def test_back_edges_are_bounded_and_unknown_targets_rejected(self):
        with self.assertRaisesRegex(ValueError,'Bounded'):M.trace({0:dict(address=0,hex='EB FE',assembly='jmp 0',bytes=2)},0)
        with self.assertRaisesRegex(ValueError,'checked instructions'):M.trace({0:dict(address=0,hex='EB 00',assembly='jmp 2',bytes=2)},0)


if __name__=='__main__':unittest.main()
