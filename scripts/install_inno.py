"""Install the pinned signed compiler into dev-tools, including on CI (no PATH change)."""
from pathlib import Path
import hashlib,subprocess,urllib.request
ROOT=Path(__file__).resolve().parents[1]
VERSION='7.1.1'
SHA='8a5a6711c3766a6e5fb74f280ba0e3551e719ce94538d901fdbd1f8f9920b3f0'
if __name__=='__main__':
    target=ROOT/f'dev-tools/inno-setup-{VERSION}';cache=ROOT/f'dev-tools/downloads/inno-setup-{VERSION}';cache.mkdir(parents=True,exist_ok=True)
    if not (target/'ISCC.exe').is_file():
        installer=cache/f'innosetup-{VERSION}-x64.exe'
        if not installer.exists():urllib.request.urlretrieve(f'https://github.com/jrsoftware/issrc/releases/download/is-7_1_1/{installer.name}',installer)
        assert hashlib.sha256(installer.read_bytes()).hexdigest()==SHA,'Unexpected Inno Setup download'
        subprocess.run([str(installer),'/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART','/CURRENTUSER','/NOICONS','/TASKS=',f'/DIR={target}',f'/LOG={cache / "install.log"}'],check=True)
    print(target/'ISCC.exe')
