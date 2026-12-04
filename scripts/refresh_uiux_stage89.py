"""Refresh only the workspace skill; keep historical extra references."""
from pathlib import Path
import json,urllib.request,zipfile,hashlib,shutil
root=Path(__file__).resolve().parents[1];target=root.parent/'ui-ux-pro-max-skill'
head='5b829a25718a9156c809403bc09d259ca87e89b7'
archive=root/'dev-tools/downloads'/f'ui-ux-pro-max-{head[:7]}.zip'
request=urllib.request.Request(f'https://codeload.github.com/nextlevelbuilder/ui-ux-pro-max-skill/zip/{head}',headers={'User-Agent':'MediaHub-development'})
archive.write_bytes(urllib.request.urlopen(request,timeout=45).read())
backup=root/'dev-tools/skill-backups/ui-ux-pro-max-20261202-ec59711-stage89'
if not backup.exists():shutil.copytree(target,backup)
with zipfile.ZipFile(archive) as z:
 names=[n for n in z.namelist() if '/.claude/skills/ui-ux-pro-max/' in n and not n.endswith('/')]
 if not names:raise RuntimeError('Upstream layout changed; inspect before install')
 for name in names:
  relative=name.split('/.claude/skills/ui-ux-pro-max/',1)[1]
  if '..' in Path(relative).parts:raise ValueError('Unsafe archive')
  destination=target/relative;destination.parent.mkdir(parents=True,exist_ok=True);destination.write_bytes(z.read(name))
 license=next(n for n in z.namelist() if n.count('/')==1 and n.endswith('/LICENSE'))
 (target/'LICENSE').write_bytes(z.read(license))
report={'name':'UI/UX Pro Max stages8–9 refresh','version':head,'path':str(target),'source':'https://github.com/nextlevelbuilder/ui-ux-pro-max-skill','download_cache':str(archive.relative_to(root)),'zipSha256':hashlib.sha256(archive.read_bytes()).hexdigest(),'backup':str(backup),'mappedFiles':len(names),'uninstall':'When unused remove only workspace skill; restore recorded backup for rollback. No global installation.'}
registry=root/'docs/installed-tools.json';entries=json.loads(registry.read_text(encoding='utf-8-sig'));entries.append(report);registry.write_text(json.dumps(entries,ensure_ascii=False,indent=2)+'\n',encoding='utf-8')
with (root/'docs/TOOLCHAIN.md').open('a',encoding='utf-8') as f:f.write('\n\n## UIUX refresh stages8–9 —02.12.2026\n'+json.dumps(report,ensure_ascii=False,indent=2)+'\n')
print(json.dumps(report,ensure_ascii=False))
