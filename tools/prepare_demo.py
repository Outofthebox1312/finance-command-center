#!/usr/bin/env python3
"""Turn the browser demo's publish output into a folder the claude.ai Artifact host accepts (D35).

The host reserves top-level names starting with "_", so:
  _framework -> framework, _content -> xcontent
Avalonia.Browser contains the relative path "../_content/Avalonia.Browser/"; it is patched in place to
"../xcontent/..." (same length) and that file's SHA-256 integrity value in dotnet.js is updated.

Usage: python3 tools/prepare_demo.py <publish-dir>/wwwroot <output-dir>
Only made-up demo code is processed; no data of any kind.
"""
import base64, hashlib, json, os, re, shutil, sys

src, out = sys.argv[1], sys.argv[2]
if os.path.exists(out):
    shutil.rmtree(out)
shutil.copytree(src, out, ignore=shutil.ignore_patterns('*.br', '*.gz', '*.map', 'index.html'))
os.rename(os.path.join(out, '_framework'), os.path.join(out, 'framework'))
os.rename(os.path.join(out, '_content'), os.path.join(out, 'xcontent'))

fw = os.path.join(out, 'framework')
old, new = '../_content/'.encode('utf-16-le'), '../xcontent/'.encode('utf-16-le')
dotnet_js_path = os.path.join(fw, 'dotnet.js')
dotnet_js = open(dotnet_js_path, encoding='utf-8').read()
patched = 0
for name in os.listdir(fw):
    if not name.endswith('.wasm'):
        continue
    path = os.path.join(fw, name)
    data = open(path, 'rb').read()
    if old not in data:
        continue
    before = 'sha256-' + base64.b64encode(hashlib.sha256(data).digest()).decode()
    data = data.replace(old, new)
    open(path, 'wb').write(data)
    after = 'sha256-' + base64.b64encode(hashlib.sha256(data).digest()).decode()
    if before in dotnet_js:
        dotnet_js = dotnet_js.replace(before, after)
    patched += 1
open(dotnet_js_path, 'w', encoding='utf-8').write(dotnet_js)

main_js = os.path.join(out, 'main.js')
s = open(main_js, encoding='utf-8').read().replace('./_framework/dotnet.js', './framework/dotnet.js')
open(main_js, 'w', encoding='utf-8').write(s)

files = sorted(os.path.relpath(os.path.join(r, f), out).replace(os.sep, '/') for r, _, fs in os.walk(out) for f in fs)
leftover = [f for f in files if '_framework' in open(os.path.join(out, f), 'rb').read().decode('latin-1')
            and f.endswith('.js')]
print(json.dumps({'patched_assemblies': patched, 'file_count': len(files), 'js_still_mentioning__framework': leftover}))
json.dump([{'path': f} for f in files], open(os.path.join(out, '..', 'demo-files.json'), 'w'))
