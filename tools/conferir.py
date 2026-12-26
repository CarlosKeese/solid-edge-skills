"""Confere o repositório antes de publicar: o que está errado aqui só apareceria no computador de quem instalou.

    python tools/conferir.py                     # a árvore inteira
    python tools/conferir.py --base origin/main  # também: skill mudada tem de ter versão nova

Só usa a biblioteca padrão. Sai com 1 e lista todos os problemas de uma vez.
"""
import json
import os
import re
import subprocess
import sys

ROOT = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), '..'))
MAX_DESCRIPTION = 1024   # limite do Claude para o campo description
problems = []


def bad(where, what):
    problems.append(f'{where}: {what}')


def path(*parts):
    return os.path.join(ROOT, *parts)


def read(rel):
    with open(path(rel), encoding='utf-8') as f:   # utf-8 inválido estoura aqui, com o nome do arquivo no erro
        return f.read()


def load(rel):
    try:
        return json.loads(read(rel))
    except (OSError, ValueError) as e:
        bad(rel, e)
        return {}


def git(*args):
    return subprocess.run(['git', '-c', 'core.quotepath=off', *args], cwd=ROOT, check=True, capture_output=True,
                          text=True, encoding='utf-8').stdout


def version_key(text):
    return tuple(int(n) for n in text.split('.')) if re.fullmatch(r'\d+(\.\d+){2}', text or '') else None


def check_plugins():
    """Devolve {plugin: versão}. Marketplace, plugin.json, SKILL.md e CHANGELOG têm de contar a mesma história."""
    versions = {}
    listed = load('.claude-plugin/marketplace.json').get('plugins', [])
    on_disk = {d for d in os.listdir(path('plugins')) if os.path.isdir(path('plugins', d))}
    for extra in sorted(on_disk ^ {p['name'] for p in listed}):
        bad('.claude-plugin/marketplace.json', f'"{extra}" está só na lista ou só na pasta plugins/')
    for p in listed:
        name = p['name']
        if name not in on_disk:
            continue
        rel = f'plugins/{name}/.claude-plugin/plugin.json'
        plugin = load(rel)
        if p.get('source') != f'./plugins/{name}':
            bad('.claude-plugin/marketplace.json', f'{name}: source é {p.get("source")}')
        for field in ('name', 'description'):
            if plugin.get(field) != p.get(field):
                bad(rel, f'"{field}" diferente do marketplace.json')
        versions[name] = plugin.get('version')
        if not version_key(versions[name]):
            bad(rel, f'versão fora do formato AAAA.M.D: {versions[name]}')
        check_skill(name, versions[name])
    return versions


def check_skill(name, version):
    base = f'plugins/{name}/skills/{name}'
    text = read(f'{base}/SKILL.md').replace('\r\n', '\n')
    head = re.match(r'---\n(.*?)\n---\n', text, re.S)
    if not head:
        return bad(f'{base}/SKILL.md', 'sem o cabeçalho entre ---')
    got = re.search(r'^name:\s*(\S+)', head[1], re.M)
    if not got or got[1] != name:
        bad(f'{base}/SKILL.md', f'name tem de ser {name}')
    field = re.search(r'^description:[ \t]*(.*(?:\n[ \t]+.*)*)', head[1], re.M)
    description = re.sub(r'\s+', ' ', re.sub(r'^[>|][+-]?\s', '', field[1])).strip() if field else ''
    if not 0 < len(description) <= MAX_DESCRIPTION:
        bad(f'{base}/SKILL.md', f'description com {len(description)} caracteres (de 1 a {MAX_DESCRIPTION})')
    top = re.search(r'^## (\S+)', read(f'{base}/CHANGELOG.md'), re.M)
    if not top or top[1] != version:
        bad(f'{base}/CHANGELOG.md', f'a primeira entrada é {top and top[1]}, e o plugin.json diz {version}')


def check_links(files):
    """Todo references/x.md e scripts/x citado existe na própria skill ou em outra da família; nenhuma referência fica sem citação."""
    skills = sorted({f.split('/')[1] for f in files if f.startswith('plugins/')})
    known = {s: {f.split('/', 4)[4] for f in files if f.startswith(f'plugins/{s}/skills/{s}/')} for s in skills}

    def exists(have, target):
        target = target.rstrip('/')
        return target in have or any(h.startswith(target + '/') for h in have)

    for f in files:
        parts = f.split('/')
        if not f.endswith('.md') or parts[2:3] != ['skills'] or parts[-1] == 'CHANGELOG.md':   # o histórico cita o que já saiu
            continue
        for n, line in enumerate(read(f).splitlines(), 1):
            for target in re.findall(r'(?<![\w/.-])(?:references|scripts)/[\w./-]*\w/?', line):
                if not any(exists(have, target) for have in known.values()):
                    bad(f'{f}:{n}', f'cita {target}, que não existe')
    for s in skills:
        text = read(f'plugins/{s}/skills/{s}/SKILL.md')
        for ref in sorted(k for k in known[s] if re.fullmatch(r'references/[^/]+\.md', k)):
            if ref not in text:
                bad(f'plugins/{s}/skills/{s}/{ref}', 'o SKILL.md não a cita: o agente nunca vai abri-la')


def code_only(line, keep_strings):
    """C# sem comentário e, salvo keep_strings, sem o conteúdo dos textos: é assim que o verificador lê a linha."""
    def token(m):
        if m[0].startswith('/'):
            return ''
        return m[0] if keep_strings else '""'
    return re.sub(r'//.*|/\*.*?\*/|[$@]*"(?:\\.|[^"\\])*"', token, line)


def check_forbidden():
    rel = 'plugins/solid-edge-com/skills/solid-edge-com/forbidden.json'
    seen = set()
    for rule in load(rel).get('rules', []):
        rid = rule.get('id', '?')
        if rid in seen:
            bad(rel, f'regra repetida: {rid}')
        seen.add(rid)
        missing = {'id', 'severity', 'pattern', 'why', 'evidence', 'se', 'examples'} - rule.keys()
        if missing:
            bad(rel, f'{rid}: falta {", ".join(sorted(missing))}')
            continue
        # "references/x.md § seção", ou "solid-edge-addin skill, references/x.md § seção" quando é de outra da família.
        source = re.match(r'(?:(solid-edge-\w+) skill, )?(references/[\w-]+\.md|SKILL\.md)', rule['evidence'])
        skill = source and (source[1] or 'solid-edge-com')
        if not source or not os.path.isfile(path('plugins', skill, 'skills', skill, source[2])):
            bad(rel, f'{rid}: a evidência não aponta para um arquivo que existe: {rule["evidence"]}')
        try:
            pattern = re.compile(rule['pattern'])
            unless = re.compile(rule['unless']) if rule.get('unless') else None
        except re.error as e:
            bad(rel, f'{rid}: expressão inválida: {e}')
            continue
        for kind, expected in (('bad', True), ('good', False)):
            examples = rule['examples'].get(kind, [])
            if not examples:
                bad(rel, f'{rid}: sem exemplo "{kind}"')
            for example in examples:
                line = code_only(example, rule.get('strings', False))
                hit = bool(pattern.search(line)) and not (unless and unless.search(line))
                if hit != expected:
                    bad(rel, f'{rid}: {"não pega" if expected else "acusa"} o exemplo "{kind}": {example}')


def check_private(files):
    """O repositório é público: nada de pasta pessoal nem do que foi gerado a partir dos arquivos da Siemens."""
    for f in files:
        if re.search(r'(^|/)(api\.json|inventory|sdk|bin|obj|__pycache__)(/|$)|\.(tlb|dll|exe|skill)$', f):
            bad(f, 'gerado ou de terceiros: não entra no repositório')
        if not re.search(r'\.(md|json|py|ps1|cs|csproj|txt|yml)$', f):
            continue
        try:
            text = read(f)
        except UnicodeDecodeError as e:
            bad(f, f'não é UTF-8: {e}')
            continue
        for n, line in enumerate(text.splitlines(), 1):
            who = re.search(r'[A-Za-z]:[\\/]+Users[\\/]+(?!Public\b)([A-Za-z][\w.-]*)', line)
            if who:
                bad(f'{f}:{n}', f'pasta pessoal: {who[0]}')


def check_versions(base, versions):
    """Quem instalou só recebe a mudança quando a versão sobe. Os evals não vão para o usuário."""
    start = git('merge-base', base, 'HEAD').strip()
    changed = {f.split('/')[1] for f in git('diff', '--name-only', start, 'HEAD').splitlines()
               if re.match(r'plugins/[^/]+/(?!evals/)', f)}
    for name in sorted(changed & versions.keys()):
        try:
            before = json.loads(git('show', f'{start}:plugins/{name}/.claude-plugin/plugin.json')).get('version')
        except subprocess.CalledProcessError:
            continue   # plugin novo
        old, new = version_key(before), version_key(versions[name])
        if old and new and new <= old:
            bad(f'plugins/{name}/.claude-plugin/plugin.json', f'a skill mudou e a versão continua {before}: ninguém recebe a atualização')


def main(args):
    base = args[args.index('--base') + 1] if '--base' in args else None
    files = [f for f in git('ls-files', '--cached', '--others', '--exclude-standard').splitlines() if os.path.isfile(path(f))]
    versions = check_plugins()
    check_links(files)
    check_forbidden()
    check_private(files)
    if base:
        check_versions(base, versions)
    for p in problems:
        print('ERRO  ' + p)
    print(f'{len(versions)} plugins, {len(files)} arquivos, {len(problems)} problema(s)')
    return 1 if problems else 0


if __name__ == '__main__':
    sys.stdout.reconfigure(encoding='utf-8')
    sys.exit(main(sys.argv[1:]))
