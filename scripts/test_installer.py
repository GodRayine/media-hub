"""Exercise the exact installer/update/uninstaller in an isolated owned workspace directory.

No existing installed Media Hub or Start-menu shortcut may be replaced by this test.
Windows Sandbox is a separate, optional clean-OS qualification.
"""
from pathlib import Path
import ctypes,hashlib,json,os,shutil,sqlite3,subprocess,tempfile,winreg
ROOT=Path(__file__).resolve().parents[1]
KEY=r'Software\Microsoft\Windows\CurrentVersion\Uninstall\{B97DA40A-10DA-4B6D-BE79-14F44E97A80B}_is1'
def sha(path):return hashlib.sha256(path.read_bytes()).hexdigest()
def registered():
    try:
        with winreg.OpenKey(winreg.HKEY_CURRENT_USER,KEY) as key:return winreg.QueryValueEx(key,'InstallLocation')[0]
    except FileNotFoundError:return None
def progress(profile):
    with sqlite3.connect(profile/'profile.db') as db:return dict(db.execute("SELECT key,json FROM settings WHERE owner='playback'"))
def run(exe,args):
    result=subprocess.run([str(exe),*map(str,args)],cwd=exe.parent,timeout=120,capture_output=True)
    assert result.returncode==0,(str(exe),result.returncode,result.stderr[-500:]);return result
def test():
    assert registered() is None,'An installed Media Hub exists; do not overwrite it'
    shortcut=Path(os.environ['APPDATA'])/'Microsoft/Windows/Start Menu/Programs/Media Hub.lnk'
    assert not shortcut.exists(),'An existing Media Hub shortcut must be preserved'
    qa=ROOT/'validation/stage6-complete';case=Path(tempfile.mkdtemp(prefix='installer-local-',dir=qa));app=case/'app';profile=case/'profile';profile.mkdir()
    source=qa/'native-profile'
    with sqlite3.connect(source/'profile.db') as old,sqlite3.connect(profile/'profile.db') as new:old.backup(new);new.execute("UPDATE host_state SET value='1' WHERE key='clean_shutdown'")
    def install(version):
        setup=ROOT/f'artifacts/MediaHub-{version}-win-x64-setup.exe'
        run(setup,['/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART','/NOICONS',f'/DIR={app}',f'/LOG={case / (version+"-setup.log")}'])
        assert Path(registered()).resolve()==app.resolve()
    install('2026.4.9.22')
    (app/'Media/Keep').mkdir(parents=True,exist_ok=True)
    shutil.copy2(ROOT/'validation/stage6/fixture/Stage6.S01E01.mp4',app/'Media/Keep/keep.mp4')
    (profile/'covers').mkdir(exist_ok=True);(profile/'subtitles').mkdir(exist_ok=True)
    (profile/'covers/keep.txt').write_text('Owned cover sentinel',encoding='utf-8');shutil.copy2(qa/'external.srt',profile/'subtitles/keep.srt')
    keep={str(p):sha(p) for p in [app/'Media/Keep/keep.mp4',profile/'covers/keep.txt',profile/'subtitles/keep.srt']}
    expected=progress(profile);assert expected and any(json.loads(v)['Completed'] for v in expected.values())
    def smoke(version,name,gui=False):
        report=case/(name+'.json');args=['--profile',profile,'--report',report]
        args+=['--no-tray','--exit-after-startup'] if gui else ['--smoke-profile'];run(app/'MediaHub.Desktop.exe',args)
        value=json.loads(report.read_text(encoding='utf-8-sig'));assert value['passed'] and value['version']==version and not value.get('recoveredUnclean',False)
        assert Path(value['runtimeDirectory']).resolve()==app.resolve();return report
    smoke('2026.4.9.22','installed22')
    install('2026.4.9.23')
    kernel=ctypes.WinDLL('kernel32');kernel.CreateMutexW.restype=ctypes.c_void_p;kernel.CreateMutexW.argtypes=[ctypes.c_void_p,ctypes.c_int,ctypes.c_wchar_p];kernel.CloseHandle.argtypes=[ctypes.c_void_p]
    lease=kernel.CreateMutexW(None,False,r'Local\MediaHub.Desktop.Runtime');assert lease
    try:
        blocked=subprocess.run([str(ROOT/'artifacts/MediaHub-2026.4.9.23-win-x64-setup.exe'),'/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART',f'/DIR={app}',f'/LOG={case / "blocked.log"}'],timeout=30)
        assert blocked.returncode!=0,'Setup ignored the runtime mutex'
    finally:kernel.CloseHandle(lease)
    smoke('2026.4.9.23','updated23');smoke('2026.4.9.23','gui23',True);smoke('2026.4.9.23','reopened23')
    assert progress(profile)==expected,'Playback progress changed during update'
    for path,h in keep.items():assert sha(Path(path))==h
    host=sha(app/'MediaHub.Desktop.dll');manifest=sha(app/'publish-manifest.json')
    run(app/'unins000.exe',['/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART',f'/LOG={case / "uninstall.log"}'])
    assert not (app/'MediaHub.Desktop.exe').exists() and registered() is None
    assert progress(profile)==expected
    for path,h in keep.items():assert sha(Path(path))==h
    result={'passed':True,'version':'2026.4.9.23','case':case.relative_to(ROOT).as_posix(),'hostSha256':host,'manifestSha256':manifest,'runningAppBlocked':True,'blockedExitCode':blocked.returncode,'preservedMedia':True,'preservedProfile':True,'preservedBookmarks':True,'uninstallPreservedData':True,'preservedFiles':keep,'progress':expected,'scope':'Real per-user install22/update23/native GUI startup/reopen/uninstall in owned workspace on this host. Not clean Windows Sandbox evidence.'}
    (qa/'installer-local.json').write_text(json.dumps(result,indent=2)+'\n',encoding='utf-8');return result
if __name__=='__main__':print(json.dumps(test(),indent=2))
