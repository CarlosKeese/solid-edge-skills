"""Empacota cada skill do marketplace num .skill (zip) para subir no claude.ai.

Layout de cada pacote, o mesmo da pasta da skill no repositório:

    <skill>/SKILL.md
    <skill>/references/...
    <skill>/scripts/...
    <skill>/CHANGELOG.md, forbidden.json...

Ficam de fora bin/, obj/, __pycache__/, inventory/ (gerado por máquina) e os próprios .skill.
Saída em dist/<skill>-<versão>.skill (dist/ não vai para o git).

    python tools/pack_skills.py                 # todas
    python tools/pack_skills.py solid-edge-draft solid-edge-com

No claude.ai a skill é só conhecimento: não há Solid Edge nem a ponte MCP lá, e os scripts só
rodam no computador do usuário. Suba também a solid-edge-com, que as skills de domínio mandam
carregar primeiro.
"""
import json
import os
import sys
import zipfile

ROOT = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), '..'))
SKIP_DIRS = {'bin', 'obj', '__pycache__', 'inventory', '.git'}
SKIP_EXT = {'.skill', '.pyc'}


def plugins():
    with open(os.path.join(ROOT, '.claude-plugin', 'marketplace.json'), encoding='utf-8') as f:
        market = json.load(f)
    for p in market['plugins']:
        pdir = os.path.normpath(os.path.join(ROOT, p['source']))
        with open(os.path.join(pdir, '.claude-plugin', 'plugin.json'), encoding='utf-8') as f:
            version = json.load(f).get('version', '0')
        skills = os.path.join(pdir, 'skills')
        for name in sorted(os.listdir(skills)):
            if os.path.isfile(os.path.join(skills, name, 'SKILL.md')):
                yield name, version, os.path.join(skills, name)


def pack(name, version, src, out_dir):
    out = os.path.join(out_dir, f'{name}-{version}.skill')
    count = 0
    with zipfile.ZipFile(out, 'w', zipfile.ZIP_DEFLATED) as z:
        for dirpath, dirnames, filenames in os.walk(src):
            dirnames[:] = sorted(d for d in dirnames if d not in SKIP_DIRS)
            for fn in sorted(filenames):
                if os.path.splitext(fn)[1].lower() in SKIP_EXT:
                    continue
                full = os.path.join(dirpath, fn)
                arc = name + '/' + os.path.relpath(full, src).replace(os.sep, '/')
                z.write(full, arc)
                count += 1
    print(f'{os.path.relpath(out, ROOT)}  {count} arquivos  {os.path.getsize(out) // 1024} KB')


def main(wanted):
    out_dir = os.path.join(ROOT, 'dist')
    os.makedirs(out_dir, exist_ok=True)
    found = {n: (v, s) for n, v, s in plugins()}
    unknown = [w for w in wanted if w not in found]
    if unknown:
        raise SystemExit('skill desconhecida: ' + ', '.join(unknown) + ' (existem: ' + ', '.join(found) + ')')
    for name in (wanted or found):
        version, src = found[name]
        pack(name, version, src, out_dir)


if __name__ == '__main__':
    main(sys.argv[1:])
