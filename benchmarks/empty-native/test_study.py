import copy
from pathlib import Path
import struct
import unittest
import datetime

import pe
import study


def fixture():
    data=bytearray(1024);data[:2]=b'MZ';struct.pack_into('<I',data,60,128);data[128:132]=b'PE\0\0'
    struct.pack_into('<HH',data,132,0x8664,1);struct.pack_into('<H',data,148,240);at=152
    struct.pack_into('<H',data,at,0x20b);struct.pack_into('<I',data,at+56,8192)
    struct.pack_into('<I',data,at+60,512);struct.pack_into('<I',data,at+108,16)
    at+=240;data[at:at+8]=b'.text\0\0\0';struct.pack_into('<IIII',data,at+8,1,4096,512,512)
    struct.pack_into('<I',data,at+36,0x60000020);data[512]=0xc3
    return data


class Models(unittest.TestCase):
    def test_exact_section_accounting(self):
        actual=pe.image(fixture())
        self.assertEqual((1024,512,512,0,8192),(actual['file_bytes'],actual['headers_bytes'],actual['executable_raw_bytes'],actual['other_file_bytes'],actual['image_bytes']))
        self.assertEqual([],actual['imports'])

    def test_truncation_and_invalid_rvas_are_rejected(self):
        original=fixture()
        for length in [0,2,63,131,391,511,1023]:
            with self.subTest(length=length),self.assertRaises(ValueError):pe.image(original[:length])
        for at,fmt,value in [(60,'<I',4096),(132,'<H',0x14c),(134,'<H',97),(148,'<H',2),(152,'<H',0x10b),(212,'<I',16),(260,'<I',0),(272,'<I',0xfffffff0)]:
            data=bytearray(original);struct.pack_into(fmt,data,at,value)
            with self.subTest(at=at),self.assertRaises(ValueError):pe.image(data)

    def test_ordinary_imports_are_decoded(self):
        data=fixture();struct.pack_into('<II',data,152+120,4096,40)
        struct.pack_into('<IIIII',data,512,4144,0,0,4200,4144)
        struct.pack_into('<QQ',data,560,4224,0);data[616:629]=b'kernel32.dll\0';data[642:654]=b'ExitProcess\0'
        actual=pe.image(data)
        self.assertEqual([dict(library='kernel32.dll',symbols=[dict(name='ExitProcess')])],actual['imports'])
        struct.pack_into('<Q',data,560,1<<63|7)
        self.assertEqual([dict(ordinal=7)],pe.image(data)['imports'][0]['symbols'])

    def test_import_terminators_and_bounds_are_checked(self):
        data=fixture();struct.pack_into('<II',data,272,4096,20);struct.pack_into('<IIIII',data,512,4144,0,0,4200,4144)
        with self.assertRaises(ValueError):pe.image(data)
        data=fixture();struct.pack_into('<II',data,272,0x9000,40)
        with self.assertRaises(ValueError):pe.image(data)

    def test_each_role_order_is_preserved(self):
        rows=study.schedule();self.assertEqual(21,len(rows))
        for role in study.ROLES:self.assertEqual(list(range(7)),[r['index'] for r in rows if r['role']==role])
        self.assertEqual(7,len({r['index'] for r in rows}));self.assertEqual(set(study.ROLES),{r['role'] for r in rows})

    def test_summaries_keep_all_values_and_signed_pairs(self):
        records={}
        for row in study.schedule():
            delta={'sharpest':1,'rust':0,'aot':2}[row['role']]
            records[row['index'],row['role']]=dict(QpcFrequency=1000,Qpc=[1,2,4+delta],Memory=dict(PeakWorkingSet=10+row['index']+delta,PeakCommit=20+delta,PageFaultCount=30+delta))
        report=study.summarize(records)
        self.assertEqual(list(range(11,18)),report['roles']['sharpest']['PeakWorkingSet']['values'])
        self.assertEqual([1]*7,report['sharpest_minus_rust']['PeakWorkingSet']['values'])
        self.assertEqual([-1]*7,report['sharpest_minus_aot']['PeakWorkingSet']['values'])

    def test_non_system_dependencies_are_not_hidden(self):
        metadata=dict(SystemDirectory='C:\\Windows\\System32',WindowsDirectory='C:\\Windows')
        self.assertEqual('system',study.classify('\\\\?\\C:\\Windows\\System32\\kernel32.dll',metadata,Path('G:/empty')))
        self.assertEqual('system',study.classify('C:\\Windows\\WinSxS\\amd64_os\\kernel32.dll',metadata,Path('G:/empty')))
        self.assertEqual('external',study.classify('C:\\Tools\\runtime.dll',metadata,Path('G:/empty')))
        self.assertEqual('runtime_prerequisite',study.classify('C:\\Windows\\System32\\vcruntime140.dll',metadata,Path('G:/empty')))
        self.assertEqual('external',study.classify('C:\\Windows\\System32\\unknown.dll',metadata,Path('G:/empty')))

    def test_normal_process_identity_clock_and_counters_are_checked(self):
        host=Path('host.exe');exe=Path('empty.exe');output=Path('record.json')
        start=datetime.datetime(2026,12,29,tzinfo=datetime.timezone.utc);end=start+datetime.timedelta(seconds=1)
        ticks=int((start.timestamp()+11644473600)*1e7)
        record=dict(Revision=1,Mode='launch',Host=str(host),Executable=str(exe),HostPID=3,PID=4,TID=5,ExitCode=0,
            CreationFileTime=ticks,ExitFileTime=ticks+1000000,Qpc=[1,2,100],QpcFrequency=1000,DebugEvents=[],
            Memory=dict(PeakWorkingSet=4096,PeakCommit=4096,PageFaultCount=1,PostExitWorkingSet=0,PostExitPrivate=0))
        launch=dict(command=list(map(str,[host,'launch',exe,output])),exit_code=0,pid=3,started_utc=start.isoformat(),completed_utc=end.isoformat(),elapsed_seconds=1)
        study.check_record(record,launch,'launch',host,exe,output)
        changes=[('ExitCode',7),('PID',0),('Qpc',[3,2,1]),('Qpc',[1,2,10000]),('CreationFileTime',ticks-100000000),('Executable','other.exe'),('Memory',None)]
        for name,value in changes:
            bad=copy.deepcopy(record);bad[name]=value
            with self.subTest(field=name),self.assertRaises(ValueError):study.check_record(bad,launch,'launch',host,exe,output)
        bad=copy.deepcopy(record);bad['Memory']['PostExitWorkingSet']=8192
        with self.assertRaises(ValueError):study.check_record(bad,launch,'launch',host,exe,output)

    def test_debug_runs_do_not_supply_normal_measurements(self):
        metadata=dict(SystemDirectory='C:\\Windows\\System32',WindowsDirectory='C:\\Windows')
        self.assertEqual('deployment',study.classify('G:\\empty\\runtime.dll',metadata,Path('G:/empty')))
        self.assertEqual('external',study.classify('C:\\Windows\\System32-extra\\runtime.dll',metadata,Path('G:/empty')))


if __name__=='__main__':unittest.main()
