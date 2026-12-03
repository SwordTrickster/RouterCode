"""Checks a RouterCode language file against the English source.

Usage: python _check.py xx.json
Rules: same keys as _source-en-de.json; every {0}/{1:N0}-style placeholder of the English text appears in the
translation (format after ':' may differ, e.g. a date format); same leading/trailing spaces and line breaks;
same number of line breaks inside; nothing empty.
"""
import json, os, re, sys

here = os.path.dirname(os.path.abspath(__file__))
source = json.load(open(os.path.join(here, '_source-en-de.json'), encoding='utf-8'))
path = sys.argv[1]
data = json.load(open(path, encoding='utf-8'))
problems = []
for field in ('code', 'language', 'englishName', 'translations'):
    if field not in data:
        problems.append(f'missing field "{field}"')
tr = data.get('translations', {})
missing = [k for k in source if k not in tr]
extra = [k for k in tr if k not in source]
problems += [f'missing: {k!r}' for k in missing[:20]]
problems += [f'not in source: {k!r}' for k in extra[:20]]
ph = re.compile(r'\{(\d+)(?:[:,][^}]*)?\}')
for k, v in tr.items():
    if k not in source:
        continue
    if not isinstance(v, str) or not v.strip():
        problems.append(f'empty: {k!r}')
        continue
    if sorted(ph.findall(k)) != sorted(ph.findall(v)):
        problems.append(f'placeholders differ: {k!r} -> {v!r}')
    lead_k, lead_v = len(k) - len(k.lstrip(' ')), len(v) - len(v.lstrip(' '))
    if lead_k != lead_v or (k.endswith(' ') != v.endswith(' ')):
        problems.append(f'leading/trailing spaces differ: {k!r} -> {v!r}')
    if k.count('\n') != v.count('\n'):
        problems.append(f'line breaks differ: {k!r} -> {v!r}')
    for token in ('RouterCode', 'OpenRouter'):
        if token in k and token not in v:
            problems.append(f'{token} missing: {k!r} -> {v!r}')
    for cmd in re.findall(r'(?<![\w/])/[a-z][a-z-]+', k):
        if cmd not in v:
            problems.append(f'command {cmd} missing: {k!r} -> {v!r}')
print(f'{path}: {len(tr)} texts, {len(problems)} problems')
for p in problems[:60]:
    print('  ' + p)
sys.exit(1 if problems else 0)
