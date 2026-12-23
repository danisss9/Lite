#!/usr/bin/env python3
"""Compare every authored CSS 2.1 reference page with its case in Microsoft Edge.

The reference judge (Lite.Conformance/Css21/ReferenceCheck.cs) compares a case with a page in
Lite.Conformance/overrides/css21/refs/. Lite draws both sides, so a wrong reference could share
an engine bug and pass. This script renders the same pairs in an independent browser and records:

- diffPixels / maxDifference: how far the case is from its reference there (0 is agreement);
- brokenPixels: how far a deliberately broken copy of the case (its style sheets and style
  attributes removed) is from the reference. 0 would mean the reference proves nothing.

A check's "evidence" adjusts this comparison only: "css" is a style sheet added to both pages
(Lite draws text without kerning, which can move a line break), "broken" one that plants the
fault instead of removing the style sheets, for a case that would hold without any.

Results go to Css21/css21-reference-evidence.json, keyed by the sha256 of both files, and
Lite.Tests refuses a reference without current evidence. A pair that differs in Edge needs a
reviewed "explanation" (kept across runs while both hashes stand).

    python scripts/css21-reference-evidence.py [--filter text|@list-file] [--jobs 6] [--png dir] [--write]
Needs: Edge, and the Python packages websocket-client, numpy and Pillow.
"""
import argparse, base64, hashlib, io, json, os, re, subprocess, sys, tempfile, threading, time, urllib.request
from concurrent.futures import ThreadPoolExecutor
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from pathlib import Path
from urllib.parse import parse_qs, unquote, urlencode, urlsplit

import numpy as np
import websocket
from PIL import Image

ROOT = Path(__file__).resolve().parent.parent / 'Lite.Conformance'
CONDITIONS = ROOT / 'Css21' / 'css21-pass-conditions.json'
EVIDENCE = ROOT / 'Css21' / 'css21-reference-evidence.json'
OFFICIAL = 'css21-official/'
EDGE = [r'C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe',
        r'C:\Program Files\Microsoft\Edge\Application\msedge.exe']
TYPES = {'.xht': 'application/xhtml+xml', '.xhtml': 'application/xhtml+xml', '.xml': 'text/xml', '.htm': 'text/html',
         '.html': 'text/html', '.css': 'text/css', '.png': 'image/png', '.gif': 'image/gif', '.jpg': 'image/jpeg',
         '.svg': 'image/svg+xml', '.js': 'text/javascript', '.ttf': 'font/ttf'}
FONTS = {'Ahem': 'fonts/Ahem.ttf'}


def resolve(path: str) -> Path | None:
    path = unquote(path).lstrip('/')
    roots = [ROOT / 'overrides', ROOT / 'vendor' / 'wpt']
    if path.startswith(OFFICIAL):
        roots, path = [ROOT / 'vendor' / 'css21-official-20110323'], path[len(OFFICIAL):]
    for root in roots:
        file = (root / path).resolve()
        if file.is_file() and (root.resolve() in file.parents or (ROOT.parent / 'Lite.Conformance').resolve() in file.parents
                               or 'vendor' in file.parts):
            return file
    return None


def with_css(text: bytes, css: str) -> bytes:
    """The page with one more style sheet after its own."""
    sheet = b'<style type="text/css">' + css.encode() + b'</style>'
    for mark in (rb'</head\s*>', rb'<body\b'):
        if match := re.search(mark, text, flags=re.I):
            return text[:match.start()] + sheet + text[match.start():]
    return text + sheet


def page_url(path: str, *css: str | None, strip: bool = False, own: str | None = None) -> str:
    """The page as the server alters it: more style sheets, or its own ones stripped. A page with
    a parameter of its own (it reads the whole query) is served unaltered."""
    if own:
        return f'{path}?{own}'
    query = [('css', c) for c in css if c] + ([('broken', '1')] if strip else [])
    return path + ('?' + urlencode(query) if query else '')


def broken(text: bytes) -> bytes:
    text = re.sub(rb'<style\b.*?</style\s*>', b'', text, flags=re.S | re.I)
    text = re.sub(rb'<link\b[^>]*rel=["\']?stylesheet[^>]*>', b'', text, flags=re.I)
    text = re.sub(rb'<\?xml-stylesheet.*?\?>', b'', text, flags=re.S)
    text = re.sub(rb'<script\b.*?</script\s*>', b'', text, flags=re.S | re.I)
    return re.sub(rb'\sstyle\s*=\s*("[^"]*"|\'[^\']*\')', b'', text, flags=re.I)


SCROLL_BOX = ("(()=>{const boxes=[...document.querySelectorAll('body *')].filter(e=>/auto|scroll/.test(getComputedStyle(e).overflowY)"
              "&&e.scrollHeight>e.clientHeight);%s})()")


class Handler(BaseHTTPRequestHandler):
    protocol_version = 'HTTP/1.1'

    def do_GET(self):
        url = urlsplit(self.path)
        file = resolve(url.path)
        data = file.read_bytes() if file else b'not found'
        query = parse_qs(url.query)
        if file and 'broken' in query:
            data = broken(data)
        for css in query.get('css', []) if file else []:
            data = with_css(data, css)
        self.send_response(200 if file else 404)
        kind = TYPES.get(file.suffix.lower(), 'application/octet-stream') if file else 'text/plain'
        # The official pages carry no charset of their own; w3.org serves them as UTF-8.
        if kind.startswith('text/') and (file and 'css21-official-20110323' in file.parts):
            kind += '; charset=utf-8'
        self.send_header('Content-Type', kind)
        self.send_header('Content-Length', str(len(data)))
        self.send_header('Access-Control-Allow-Origin', '*')
        self.end_headers()
        self.wfile.write(data)

    def log_message(self, *args):
        pass


class Tab:
    def __init__(self, port: int, base: str, browser_ws: str):
        # Its own window: a background tab gets no animation frames and would never settle.
        self.base, self.id, self.events = base, 0, []
        self.ws = websocket.create_connection(browser_ws, timeout=20, suppress_origin=True)
        target = self.call('Target.createTarget', url='about:blank', newWindow=True)['targetId']
        self.ws.close()
        self.ws = websocket.create_connection(f'ws://127.0.0.1:{port}/devtools/page/{target}', timeout=20, suppress_origin=True)
        self.call('Emulation.setFocusEmulationEnabled', enabled=True)
        self.call('Page.enable')
        self.call('Emulation.setScrollbarsHidden', hidden=True)
        # The suites name Ahem without @font-face (testers install it), as the harness does.
        self.call('Page.addScriptToEvaluateOnNewDocument', source=''.join(
            f"document.fonts.add(new FontFace({json.dumps(n)},'url({base}/{f})'));" for n, f in FONTS.items()))

    def call(self, method, **params):
        self.id += 1
        self.ws.send(json.dumps({'id': self.id, 'method': method, 'params': params}))
        while True:
            message = json.loads(self.ws.recv())
            if message.get('id') == self.id:
                if 'error' in message:
                    raise RuntimeError(f'{method}: {message["error"]}')
                return message['result']
            self.events.append(message.get('method'))

    def js(self, expression):
        result = self.call('Runtime.evaluate', expression=expression, awaitPromise=True, returnByValue=True)
        if 'exceptionDetails' in result:
            raise RuntimeError(result['exceptionDetails'].get('exception', {}).get('description', 'script error'))
        return result['result'].get('value')

    def open(self, path, width, height):
        self.call('Emulation.setDeviceMetricsOverride', width=width, height=height, deviceScaleFactor=1, mobile=False)
        self.call('Input.dispatchMouseEvent', type='mouseMoved', x=width - 2, y=height - 2)
        self.events.clear()
        self.call('Page.navigate', url=f'{self.base}/{path}')
        deadline = time.time() + 15
        while 'Page.loadEventFired' not in self.events:
            if time.time() > deadline:
                raise TimeoutError(path)
            self.events.append(json.loads(self.ws.recv()).get('method'))
        self.js('Promise.all([...document.fonts].map(f=>f.load().catch(()=>0))).then(()=>document.fonts.ready)'
                '.then(()=>new Promise(r=>requestAnimationFrame(()=>requestAnimationFrame(()=>r(1)))))')

    def shot(self):
        data = self.call('Page.captureScreenshot', format='png')['data']
        return np.asarray(Image.open(io.BytesIO(base64.b64decode(data))).convert('RGB')).astype(np.int16)

    def point(self, subject):
        return self.js('''(s=>{let e;if(s==='link')e=document.querySelector('a[href]');else if(s==='a-element')e=document.querySelector('a');
          else{const w=document.createTreeWalker(document.body,NodeFilter.SHOW_TEXT);let n;const q=x=>x.replace(/\\s+/g,' ').trim().toLowerCase();
          while(n=w.nextNode())if(q(n.data).includes(s))e=n.parentElement;}
          if(!e)return null;const r=e.getBoundingClientRect();return [Math.round((r.left+r.right)/2),Math.round((r.top+r.bottom)/2)]})('''
                       + json.dumps(subject) + ')')

    def release(self, width, height):
        """Lets the button go off the subject, so nothing is activated."""
        self.call('Input.dispatchMouseEvent', type='mouseMoved', x=width - 2, y=height - 2)
        self.call('Input.dispatchMouseEvent', type='mouseReleased', x=width - 2, y=height - 2, button='left', clickCount=1)

    def scroll(self, to):
        if part := re.fullmatch(r'(page-)?y(\d+)', to):
            self.js(f'scrollTo(0,{part[2]})' if part[1] else SCROLL_BOX % f'boxes[0]?.scrollTo(0,{part[2]})')
        elif to == 'nested-bottom':
            self.js(SCROLL_BOX % 'boxes.at(-1)?.scrollTo(0,1e6)')
        elif to.startswith('page-'):
            self.js(f"scrollTo({'1e6' if 'right' in to else 0},{'1e6' if 'bottom' in to else 0})")
        else:
            self.js("(()=>{for(const e of document.querySelectorAll('body *'))if(/auto|scroll/.test(getComputedStyle(e).overflow+"
                    "getComputedStyle(e).overflowY)&&(e.scrollHeight>e.clientHeight||e.scrollWidth>e.clientWidth)){"
                    f"{'e.scrollTop=1e6;' if 'bottom' in to else ''}{'e.scrollLeft=1e6;' if 'right' in to else ''}break}}}})()")
        self.js('new Promise(r=>requestAnimationFrame(()=>requestAnimationFrame(()=>r(1))))')


def frames(tab: Tab, path: str, check: dict, width: int, height: int) -> dict:
    """The renders the harness protocol produces, by frame name."""
    tab.open(path, width, height)
    out = {}
    if scroll := check.get('scroll'):
        out['before'] = tab.shot()
        tab.scroll(scroll['to'])
        if scroll.get('then'):
            out['mid'] = tab.shot()
            tab.scroll(scroll['then'])
    elif action := check.get('interaction'):
        out['before'] = tab.shot()
        for i, script in enumerate(action.get('run', [])):
            tab.js(script)
            tab.js('new Promise(r=>requestAnimationFrame(()=>requestAnimationFrame(()=>r(1))))')
            out[f'state-{i}' if i else 'final'] = tab.shot()
        if action['action'] == 'script':
            return out
        at = action.get('at') or tab.point(action.get('subject')) or (0, 0)
        for i in range(0, len(at), 2):
            if i and action['action'] in ('active', 'hover-active'):
                tab.release(width, height)
            x, y = at[i:i + 2]
            tab.call('Input.dispatchMouseEvent', type='mouseMoved', x=x, y=y)
            if action['action'] in ('active', 'hover-active', 'click'):
                tab.call('Input.dispatchMouseEvent', type='mousePressed', x=x, y=y, button='left', clickCount=1)
            if action['action'] == 'click':
                tab.call('Input.dispatchMouseEvent', type='mouseReleased', x=x, y=y, button='left', clickCount=1)
            if wait := action.get('wait'):
                tab.js(f'new Promise(r=>setTimeout(()=>r(1),{wait + 300}))')
            tab.js('new Promise(r=>requestAnimationFrame(()=>requestAnimationFrame(()=>r(1))))')
            out[f'state-{i // 2}' if i else 'final'] = tab.shot()
        if action['action'] in ('active', 'hover-active'):
            tab.release(width, height)
            tab.js('new Promise(r=>requestAnimationFrame(()=>requestAnimationFrame(()=>r(1))))')
            out['mid'] = tab.shot()
        return out
    out['final'] = tab.shot()
    return out


def compare(a, b):
    if a.shape != b.shape:
        return a.shape[0] * a.shape[1], 255
    d = np.abs(a - b).max(axis=2)
    return int((d > 0).sum()), int(d.max())


def sha(path: str) -> str:
    # Line endings are normalised: a checkout may rewrite them, the page is the same.
    return hashlib.sha256(resolve(path).read_bytes().replace(b'\r\n', b'\n')).hexdigest()


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument('--filter', default='')
    ap.add_argument('--jobs', type=int, default=6)
    ap.add_argument('--png', help='write case/reference images of differing pairs here')
    ap.add_argument('--write', action='store_true')
    args = ap.parse_args()
    cases = [c for c in json.loads(CONDITIONS.read_text(encoding='utf-8'))['cases']
             if (c.get('check') or {}).get('kind') == 'reference']
    paths = {c['path'] for c in cases}
    if args.filter.startswith('@'):
        wanted = set(Path(args.filter[1:]).read_text(encoding='utf-8').split())
        cases = [c for c in cases if c['path'] in wanted]
    else:
        cases = [c for c in cases if args.filter in c['path']]
    server = ThreadingHTTPServer(('127.0.0.1', 0), Handler)
    threading.Thread(target=server.serve_forever, daemon=True).start()
    base = f'http://127.0.0.1:{server.server_port}'
    edge = next(e for e in EDGE if os.path.exists(e))
    profile = tempfile.TemporaryDirectory(prefix='css21-edge-', ignore_cleanup_errors=True)
    browser = subprocess.Popen([edge, '--headless=new', '--remote-debugging-port=0', f'--user-data-dir={profile.name}',
                                '--no-first-run', '--disable-renderer-backgrounding',
                                '--disable-backgrounding-occluded-windows', '--force-color-profile=srgb', '--disable-lcd-text', 'about:blank'],
                               stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
    results = []
    try:
        port_file = Path(profile.name) / 'DevToolsActivePort'
        for _ in range(150):
            if port_file.exists() and port_file.read_text().strip():
                break
            time.sleep(0.1)
        port = int(port_file.read_text().split()[0])
        about = json.load(urllib.request.urlopen(f'http://127.0.0.1:{port}/json/version'))
        version = about['Browser']
        local = threading.local()

        def judge(case):
            tab = getattr(local, 'tab', None) or Tab(port, base, about['webSocketDebuggerUrl'])
            local.tab = tab
            check, path = case['check'], case['path']
            # "css": a setting of both pages that Lite's text has and Edge's has not (no kerning).
            # "broken": the fault to plant where the case would hold without any style sheet.
            css, breaks = (check.get('evidence', {}).get(k) for k in ('css', 'broken'))
            own = check.get('interaction', {}).get('query')
            found = []
            sizes = [tuple(map(int, v.split('x'))) for v in check.get('viewports', [])] or [(w, 2400) for w in check.get('resize', [])]
            for width, height in sizes or [(800, 600)]:
                got = frames(tab, page_url(path, css, own=own), check, width, height)
                bad = frames(tab, page_url(path, breaks, strip=not breaks),
                             {k: v for k, v in check.items() if k == 'scroll'}, width, height)
                wanted = {'final': check['target'], **check.get('frames', {})}
                for name, reference in wanted.items():
                    want = frames(tab, page_url(reference, css), {'scroll': check['scroll']} if name == 'final' and check.get('scrollReference')
                                  else {}, width, height)['final']
                    if name not in got:
                        raise RuntimeError(f'no {name} frame')
                    n, most = compare(got[name], want)
                    if n:  # a window still resizing can repeat the page in one shot; a real difference repeats
                        got = frames(tab, page_url(path, css, own=own), check, width, height)
                        want = frames(tab, page_url(reference, css), {'scroll': check['scroll']} if name == 'final' and check.get('scrollReference')
                                      else {}, width, height)['final']
                        n, most = compare(got[name], want)
                    entry = {'path': path, 'frame': name if not sizes else f'{name}@{width}x{height}', 'reference': reference,
                             'pathSha256': sha(path), 'referenceSha256': sha(reference), 'diffPixels': n, 'maxDifference': most,
                             'brokenPixels': compare(bad['final'], want)[0],
                             **check.get('evidence', {})}
                    found.append(entry)
                    if n and args.png:
                        os.makedirs(args.png, exist_ok=True)
                        stem = f"{Path(path).stem}-{'W' if path.startswith('css/') else 'O'}-{name}"
                        Image.fromarray(np.hstack([got[name], want]).astype(np.uint8)).save(Path(args.png) / f'{stem}.png')
            return found

        def safe(case):
            try:
                return judge(case)
            except Exception as ex:  # reported per case; the run goes on
                local.tab = None
                return [{'path': case['path'], 'error': f'{type(ex).__name__}: {ex}'}]

        with ThreadPoolExecutor(args.jobs) as pool:
            for found in pool.map(safe, cases):
                results += found
    finally:
        browser.terminate()
        browser.wait(10)
        server.shutdown()
    old = {(e['path'], e['frame']): e for e in json.loads(EVIDENCE.read_text(encoding='utf-8'))['entries']} if EVIDENCE.exists() else {}
    for e in results:
        previous = old.get((e['path'], e.get('frame')))
        if previous and 'explanation' in previous and all(previous[k] == e.get(k) for k in ('pathSha256', 'referenceSha256')):
            e['explanation'] = previous['explanation']
    errors = [e for e in results if 'error' in e]
    differing = [e for e in results if e.get('diffPixels')]
    vacuous = [e for e in results if e.get('brokenPixels') == 0]
    for e in errors:
        print('ERROR', e['path'], e['error'])
    for e in differing:
        print(f"DIFF  {e['path']} [{e['frame']}] {e['diffPixels']} px, max {e['maxDifference']}"
              + (' (explained)' if 'explanation' in e else ''))
    for e in vacuous:
        print('VACUOUS', e['path'], e['frame'], 'the broken copy equals the reference')
    print(f'{version}: {len(results)} frames, {len(results) - len(errors) - len(differing)} equal, {len(differing)} differ, '
          f'{len(vacuous)} vacuous, {len(errors)} errors')
    if args.write:
        fresh = {(e['path'], e['frame']): {**e, 'browser': version} for e in results if 'error' not in e}
        merged = {k: v for k, v in {**old, **fresh}.items() if k[0] in paths}
        EVIDENCE.write_text(json.dumps({
            'schemaVersion': 1,
            'description': 'Each authored reference compared with its case in Microsoft Edge; see scripts/css21-reference-evidence.py.',
            'entries': [merged[k] for k in sorted(merged)]}, indent=1, ensure_ascii=False) + '\n', encoding='utf-8')
    return 1 if errors or vacuous or any('explanation' not in e for e in differing) else 0


if __name__ == '__main__':
    sys.exit(main())
