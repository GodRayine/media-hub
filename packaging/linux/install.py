#!/usr/bin/env python3
"""Per-user versioned installation. No root, services, firewall or data deletion."""
import argparse, fcntl, hashlib, json, os, re, shlex, shutil, sys, tempfile
from pathlib import Path

def sha(path): return hashlib.sha256(path.read_bytes()).hexdigest()
def verify(payload):
    manifest=json.loads((payload/'publish-manifest.json').read_text(encoding='utf-8'))
    for relative,digest in manifest['files'].items():
        path=payload/relative
        if path.is_symlink() or not path.resolve().is_relative_to(payload.resolve()) or sha(path)!=digest:
            raise ValueError('Повреждён файл пакета: '+relative)
    return manifest

def main():
    p=argparse.ArgumentParser(description='Media Hub user install/update/rollback; Media/profile are preserved')
    p.add_argument('--root',type=Path,default=Path(os.environ.get('XDG_DATA_HOME',Path.home()/'.local/share'))/'media-hub')
    p.add_argument('--rollback',metavar='VERSION');p.add_argument('--uninstall',action='store_true');args=p.parse_args()
    root=args.root.expanduser().absolute()
    if root==Path('/') or root==Path.home() or root.is_symlink():raise ValueError('Нужен отдельный каталог Media Hub')
    for parent in root.parents:
        if parent.is_symlink():raise ValueError('Каталог установки не должен проходить через ссылку')
    root.mkdir(parents=True,exist_ok=True)
    with (root/'.run.lock').open('a') as lock:
        try:fcntl.flock(lock,fcntl.LOCK_EX|fcntl.LOCK_NB)
        except BlockingIOError:raise RuntimeError('Полностью закройте Media Hub перед обновлением/удалением')
        # Also refuse a direct executable launch that bypassed the installed wrapper.
        for proc in Path('/proc').glob('[0-9]*/exe'):
            try:running=proc.resolve(strict=True)
            except (OSError,RuntimeError):continue
            if running.name=='MediaHub.Desktop' and running.is_relative_to(root/'releases'):
                raise RuntimeError('Полностью закройте Media Hub перед обновлением/удалением')
        desktop=Path(os.environ.get('XDG_DATA_HOME',Path.home()/'.local/share'))/'applications/media-hub.desktop'
        link=Path.home()/'.local/bin/media-hub'
        launch=root/'launch'
        if not args.uninstall:
            if (link.exists() or link.is_symlink()) and (not link.is_symlink() or link.readlink()!=launch):
                raise RuntimeError('Существующая ~/.local/bin/media-hub сохранена; выберите свободное имя вручную')
            if desktop.exists() and 'X-MediaHub-Root='+str(root) not in desktop.read_text(encoding='utf-8'):
                raise RuntimeError('Существующий ярлык другого приложения сохранён')
            if launch.exists() and str(root/'.run.lock') not in launch.read_text(encoding='utf-8'):
                raise RuntimeError('Неизвестный файл launch сохранён')
        if args.uninstall:
            if desktop.exists() and 'X-MediaHub-Root='+str(root) in desktop.read_text(encoding='utf-8'):desktop.unlink()
            if link.is_symlink() and link.readlink()==root/'launch':link.unlink()
            current=root/'current'
            if current.is_symlink():current.unlink()
            releases=root/'releases'
            if releases.exists():
                if releases.is_symlink() or releases.resolve().parent!=root.resolve():raise ValueError('Unsafe release directory')
                # Remove only verified payload files. Unknown/user-created files stay.
                owned=[]
                for release in releases.iterdir():
                    if release.is_dir() and not release.is_symlink() and (release/'publish-manifest.json').is_file():
                        manifest=verify(release)
                        if manifest.get('rid')=='linux-x64' and 'MediaHub.Desktop' in manifest['files']:owned.append((release,manifest))
                for release,manifest in owned:
                    for relative in [*manifest['files'],'publish-manifest.json']:(release/relative).unlink()
                    for folder in sorted((p for p in release.rglob('*') if p.is_dir() and not p.is_symlink()),key=lambda p:len(p.parts),reverse=True):
                        if not any(folder.iterdir()):folder.rmdir()
                    if not any(release.iterdir()):release.rmdir()
                if not any(releases.iterdir()):releases.rmdir()
            if launch.exists() and str(root/'.run.lock') in launch.read_text(encoding='utf-8'):launch.unlink()
            print('Программа удалена. Media и отдельный профиль сохранены: '+str(root/'Media'));return
        if args.rollback:
            if not re.fullmatch(r'\d{4}\.\d\.\d{1,2}\.\d+',args.rollback):raise ValueError('Invalid version')
            destination=root/'releases'/args.rollback;manifest=verify(destination)
        else:
            source=Path(__file__).resolve().parent;manifest=verify(source)
            version=manifest['version']
            if not re.fullmatch(r'\d{4}\.\d\.\d{1,2}\.\d+',version):raise ValueError('Invalid version')
            releases=root/'releases';releases.mkdir(exist_ok=True)
            if releases.is_symlink():raise ValueError('Unsafe release directory')
            destination=releases/version
            if destination.exists():
                if destination.is_symlink():raise ValueError('Unsafe release directory')
                if (destination/'publish-manifest.json').exists():
                    existing=verify(destination)
                    if existing['files']!=manifest['files']:raise RuntimeError('Эта версия уже установлена с другим содержимым')
                else:
                    # Uninstall intentionally retains unknown/user files. Restore
                    # payload beside them, without overwriting conflicting data.
                    for relative,digest in manifest['files'].items():
                        target=destination/relative
                        if target.exists() and (target.is_symlink() or not target.is_file() or sha(target)!=digest):
                            raise RuntimeError('Пользовательский файл сохранён; конфликт повторной установки: '+relative)
                        if not target.resolve().is_relative_to(destination.resolve()):raise ValueError('Unsafe retained path')
                    for relative in manifest['files']:
                        target=destination/relative
                        if not target.exists():
                            target.parent.mkdir(parents=True,exist_ok=True);shutil.copy2(source/relative,target)
                    shutil.copy2(source/'publish-manifest.json',destination/'publish-manifest.json');verify(destination)
            else:
                stage=Path(tempfile.mkdtemp(prefix='.install-',dir=releases))
                try:
                    for relative in [*manifest['files'],'publish-manifest.json']:
                        target=stage/relative;target.parent.mkdir(parents=True,exist_ok=True);shutil.copy2(source/relative,target)
                    verify(stage);stage.rename(destination)
                except BaseException:
                    shutil.rmtree(stage);raise
        # All data stays outside versioned binaries; switching current is atomic.
        (root/'Media').mkdir(exist_ok=True)
        temporary=root/('.current-'+str(os.getpid()));temporary.symlink_to(destination.relative_to(root));temporary.replace(root/'current')
        launch.write_text('#!/bin/sh\nset -eu\nexec flock --shared '+shlex.quote(str(root/'.run.lock'))+' '+shlex.quote(str(root/'current/media-hub'))+' --media-root '+shlex.quote(str(root/'Media'))+' "$@"\n',encoding='utf-8');launch.chmod(0o755)
        desktop.parent.mkdir(parents=True,exist_ok=True);link.parent.mkdir(parents=True,exist_ok=True)
        if link.exists() or link.is_symlink():
            if not link.is_symlink() or link.readlink()!=launch:raise RuntimeError('Существующая ~/.local/bin/media-hub сохранена; выберите свободное имя вручную')
        else:link.symlink_to(launch)
        escaped=str(launch).replace('\\','\\\\').replace('"','\\"').replace('`','\\`').replace('$','\\$').replace('%','%%')
        desktop.write_text('[Desktop Entry]\nType=Application\nName=Media Hub\nComment=Local media library and torrent downloads\nExec="'+escaped+'"\nIcon='+str(root/'current/assets/icons/movie.svg')+'\nTerminal=false\nCategories=AudioVideo;Video;\nStartupWMClass=MediaHub.Desktop\nX-MediaHub-Root='+str(root)+'\n',encoding='utf-8')
        print('Media Hub '+manifest['version']+' установлен: '+str(launch))

if __name__=='__main__':
    try:main()
    except (OSError,ValueError,RuntimeError,KeyError) as error:print(str(error),file=sys.stderr);sys.exit(2)
