import { memo, useEffect, useMemo, useRef, useState } from 'react';
import { type IkonUiComponentResolver, type UiComponentRendererProps, useUiNode } from '@ikonai/sdk-react-ui';

export const PREVIEW_NODE_TYPE = 'agora-preview';

// What the AI writes is not trusted: anybody in the room can ask it for a page that tries to send what a visitor
// types somewhere, or to look like a sign-in. So a made page runs inside two sandboxed frames, where it can load
// and send nothing. Neither frame has same-origin access, so the page cannot read the app, its cookies or its session.
//
//   - The page's content policy allows no address: no script, picture, font, style, request, socket or form of
//     its own reaches the network.
//   - The frame around it holds nothing the AI wrote and has the same policy. That is what keeps the page from
//     sending itself to an address by a link, a form or a script: when a frame goes to another address, the browser checks
//     the policy of the page around it.
//   - The sandbox, with no allow- but scripts, refuses new windows, downloads and moves of the app's own page.
//   - WebRTC is the one way out that no content policy closes, so the only script the policy lets a page start
//     with is START below, which takes WebRTC away and then runs the page's own scripts from blob: addresses.
//     A frame that the page makes inside itself is under the same policy: it too can only start with START, and
//     it cannot use the page's blob: addresses, because every sandboxed frame is an origin of its own.
//
// A content policy has no say over the hints that ask a browser to look up, connect to or fetch an address ahead
// of time: <link rel="dns-prefetch">, "preconnect" and "prerender". In Chromium a script that adds such a link gets
// a connection out, and with prerender a whole request (the probe showed both). So a made page gets no <link> at all:
//   - The server takes every <link>, <base>, <meta http-equiv>, frame, ping and outside address out of a page
//     before it is kept (Rules/MadePage.cs), and madePage below does it again with the browser's own reader.
//   - START makes createElement give a script an element that does nothing when it asks for a <link>, a <base> or
//     a frame, and cleans every piece of HTML text a script turns into elements (innerHTML, document.write and
//     the rest). Where the browser has Trusted Types the policy makes that cleaning the only way in; elsewhere
//     START wraps the same doors itself, which a browser with a door START does not know would get around.
//   - A link out of the page loses its address a moment after a script adds it, before anybody can press it:
//     pressing one would not leave the page, but a browser may connect to its host when the press begins.
//   - Both frames turn the browser's own look-ahead of link addresses off (x-dns-prefetch-control).
// The probe measures this in the browser that `ikon browse` drives (Chromium). It is not measured in Firefox or
// Safari, and a look-up of a host name leaves no trace the probe can see; the spec and the About dialog say so.
//
// test/frame-probe/frame-probe.html is a page that tries each of these; frame-probe.steps beside it runs it.
const pagePolicy = (startHash: string) =>
  [
    "default-src 'none'",
    `script-src '${startHash}' blob:`,
    "style-src 'unsafe-inline'",
    'img-src data: blob:',
    'media-src data: blob:',
    'font-src data:',
    "form-action 'none'",
    "base-uri 'none'",
    // HTML text becomes elements only through START's cleaning (its two policies are made before any page script)
    "require-trusted-types-for 'script'",
    'trusted-types default agora-raw',
  ].join('; ');

// A draft is only looked at. Its one script is the frame's own, named by a number that nothing in the draft can
// read, so neither a script nor an onerror or onclick in what the AI is writing runs.
const draftPolicy = (nonce: string) =>
  ["default-src 'none'", `script-src 'nonce-${nonce}'`, "style-src 'unsafe-inline'", 'img-src data:', 'font-src data:', "form-action 'none'", "base-uri 'none'"].join('; ');

const PAGE_SCRIPT = 'agora/script';
const LIBRARY = 'agora/lib';

// The first and only script a made page may start with. It must stay exactly this text: the policy names it by its hash.
const START = String.raw`(() => {
  for (const name of Object.getOwnPropertyNames(window)) {
    if (/^(webkit|moz)?RTC/.test(name)) {
      try {
        delete window[name];
        Object.defineProperty(window, name, { value: undefined });
      } catch (e) {
        /* looked at below */
      }
    }
  }
  if (typeof RTCPeerConnection !== 'undefined' || typeof webkitRTCPeerConnection !== 'undefined') {
    return;
  }
  const lone = (name) => String(name).slice(String(name).indexOf(':') + 1).toLowerCase();
  const refused = new Set(['link', 'base', 'iframe', 'frame', 'frameset', 'object', 'embed', 'portal', 'applet', 'noscript']);
  const scrub = (root) => {
    for (const element of [...root.querySelectorAll('*')]) {
      const name = lone(element.localName);
      if (refused.has(name) || (name === 'meta' && element.hasAttribute('http-equiv'))) {
        element.remove();
        continue;
      }
      element.removeAttribute('ping');
      element.removeAttribute('srcdoc');
      if (element.content instanceof DocumentFragment) {
        scrub(element.content);
      }
    }
  };
  const risky = /link|base|meta|frame|object|embed|portal|applet|noscript|template|ping|srcdoc/i;
  const holder = document.createElement('template');
  const cleaned = (fill) => (html) => {
    html = String(html);
    if (!risky.test(html)) {
      return html;
    }
    fill(html);
    scrub(holder.content);
    return holder.innerHTML;
  };
  if (window.trustedTypes) {
    const raw = trustedTypes.createPolicy('agora-raw', { createHTML: (html) => html });
    trustedTypes.createPolicy('default', {
      createHTML: cleaned((html) => { holder.innerHTML = raw.createHTML(html); }),
      createScriptURL: (url) => (String(url).startsWith('blob:') ? url : null),
      createScript: (code) => code,
    });
  } else {
    const inner = Object.getOwnPropertyDescriptor(Element.prototype, 'innerHTML');
    const clean = cleaned((html) => { inner.set.call(holder, html); });
    const setter = (owner, name) => {
      const known = owner && Object.getOwnPropertyDescriptor(owner.prototype, name);
      if (known && known.set) {
        Object.defineProperty(owner.prototype, name, { ...known, set(html) { known.set.call(this, clean(html)); } });
      }
    };
    const caller = (owner, name, from) => {
      const known = owner && owner.prototype[name];
      if (known) {
        owner.prototype[name] = function (...given) {
          return known.apply(this, given.map((value, i) => (i >= from && (name !== 'parseFromString' || i === 0) ? clean(value) : value)));
        };
      }
    };
    setter(Element, 'innerHTML');
    setter(Element, 'outerHTML');
    setter(window.ShadowRoot, 'innerHTML');
    caller(Element, 'insertAdjacentHTML', 1);
    caller(Element, 'setHTMLUnsafe', 0);
    caller(window.ShadowRoot, 'setHTMLUnsafe', 0);
    caller(Document, 'write', 0);
    caller(Document, 'writeln', 0);
    caller(Range, 'createContextualFragment', 0);
    caller(DOMParser, 'parseFromString', 0);
    if (Document.parseHTMLUnsafe) {
      const parse = Document.parseHTMLUnsafe;
      Document.parseHTMLUnsafe = (html) => parse.call(Document, clean(html));
    }
  }
  for (const [name, at] of [['createElement', 0], ['createElementNS', 1]]) {
    const make = Document.prototype[name];
    Document.prototype[name] = function (...given) {
      if (refused.has(lone(given[at]))) {
        given[at] = 'agora-' + lone(given[at]);
      }
      return make.apply(this, given);
    };
  }
  const define = CustomElementRegistry.prototype.define;
  CustomElementRegistry.prototype.define = function (name, made, options) {
    if (options && options.extends && refused.has(lone(options.extends))) {
      throw new TypeError('A made page cannot build on that element');
    }
    return define.call(this, name, made, options);
  };
  delete window.XSLTProcessor;
  const address = (text) => URL.createObjectURL(new Blob([text], { type: 'text/javascript' }));
  const run = (text, isModule) => new Promise((done) => {
    const script = document.createElement('script');
    if (isModule) {
      script.type = 'module';
    }
    script.onload = script.onerror = done;
    script.src = address(text);
    document.head.append(script);
  });
  let isLoaded = false;
  addEventListener('load', () => { isLoaded = true; }, { once: true });
  document.addEventListener('DOMContentLoaded', async () => {
    const libraries = {};
    for (const library of document.querySelectorAll('script[type="agora/lib"]')) {
      libraries[library.dataset.name] = library.textContent;
      library.remove();
    }
    let withLibraries = (text) => text;
    if (libraries.three && libraries.core && libraries.orbit) {
      const core = address(libraries.core);
      const three = address(libraries.three.split("'./three.core.js'").join(JSON.stringify(core)));
      const orbit = address(libraries.orbit.split("'three'").join(JSON.stringify(three)));
      withLibraries = (text) => text
        .replace(/(['"])three\/addons\/controls\/OrbitControls\.js\1/g, () => JSON.stringify(orbit))
        .replace(/(from\s*|import\s*\(\s*)(['"])three\2/g, (all, before) => before + JSON.stringify(three));
    }
    const listening = new WeakMap();
    const take = (element, found) => {
      for (const attribute of [...element.attributes]) {
        if (/^on[a-z]+$/.test(attribute.name)) {
          found.push([element, attribute.name.slice(2), attribute.value]);
          element.removeAttribute(attribute.name);
        }
      }
    };
    const convert = async (found) => {
      if (found.length === 0) {
        return;
      }
      const made = (window.__agoraHandlers = window.__agoraHandlers || []);
      const first = made.length;
      made.length = first + found.length;
      await run(found.map((handler, i) => '__agoraHandlers[' + (first + i) + ']=function(event){' + handler[2] + '\n};').join('\n'), false);
      found.forEach(([element, type], i) => {
        const handle = made[first + i];
        if (!handle) {
          return;
        }
        const target = element === document.body && type === 'load' ? window : element;
        const before = listening.get(element) || {};
        if (before[type]) {
          target.removeEventListener(type, before[type]);
        }
        before[type] = function (event) {
          if (handle.call(this, event) === false) {
            event.preventDefault();
          }
        };
        listening.set(element, before);
        target.addEventListener(type, before[type]);
      });
    };
    const first = [];
    for (const element of document.querySelectorAll('*')) {
      take(element, first);
    }
    await convert(first);
    const watched = ['ping', 'href'].concat('click dblclick mousedown mouseup mousemove mouseover mouseout mouseenter mouseleave keydown keyup keypress input change submit reset focus blur touchstart touchend touchmove pointerdown pointerup pointermove wheel scroll load error contextmenu dragstart dragover drop'.split(' ').map((type) => 'on' + type));
    new MutationObserver((changes) => {
      const found = [];
      const tidy = (element) => {
        if (element.matches('link,base,meta[http-equiv]')) {
          element.remove();
          return;
        }
        element.removeAttribute('ping');
        if (element.matches('a[href],area[href]') && !element.getAttribute('href').trim().startsWith('#')) {
          element.removeAttribute('href');
        }
        take(element, found);
      };
      for (const change of changes) {
        if (change.type === 'attributes') {
          tidy(change.target);
          continue;
        }
        for (const node of change.addedNodes) {
          if (node.nodeType === 1) {
            tidy(node);
            node.querySelectorAll('*').forEach(tidy);
          }
        }
      }
      convert(found);
    }).observe(document, { subtree: true, childList: true, attributes: true, attributeFilter: watched });
    for (const kept of document.querySelectorAll('script[type="agora/script"]')) {
      const text = withLibraries(kept.textContent);
      const isModule = kept.dataset.module === '1';
      kept.remove();
      await run(text, isModule);
    }
    document.dispatchEvent(new Event('DOMContentLoaded'));
    if (isLoaded) {
      dispatchEvent(new Event('load'));
    }
  }, { once: true });
})();`;

const READY = 'agora-draft-ready';
const text = (value: unknown) => (typeof value === 'string' ? value : '');
const attribute = (value: string) => value.replace(/&/g, '&amp;').replace(/"/g, '&quot;');
// The second tag turns off the browser's look-ahead of the addresses in links. Once off, a page cannot turn it on again.
const QUIET = '<meta http-equiv="x-dns-prefetch-control" content="off">';
const policyTag = (policy: string) => `<meta http-equiv="Content-Security-Policy" content="${policy}">${QUIET}`;

// What a made page has no use for and a content policy does not cover. The server took these out already
// (Rules/MadePage.cs); this is the same with the browser's own reader, in case the two read a page differently.
const TAKEN_OUT = 'link, base, meta[http-equiv], noscript, iframe, frame, frameset, object, embed, portal, applet';

let startHash: Promise<string> | undefined;

function loadStartHash(): Promise<string> {
  startHash ??= crypto.subtle.digest('SHA-256', new TextEncoder().encode(START)).then((digest) => `sha256-${btoa(String.fromCharCode(...new Uint8Array(digest)))}`);
  return startHash;
}

// three.js for a 3D game, which cannot load it from an address. The frame hands it over as text, and START gives
// the page's scripts its blob: address where they import 'three'. Only fetched from the app when a 3D game is opened.
type Libraries = Record<string, string>;
let threeLibraries: Promise<Libraries> | undefined;

function loadThree(): Promise<Libraries> {
  threeLibraries ??= Promise.all([
    import('../../../node_modules/three/build/three.module.js?raw'),
    import('../../../node_modules/three/build/three.core.js?raw'),
    import('../../../node_modules/three/examples/jsm/controls/OrbitControls.js?raw'),
  ]).then(([three, core, orbit]) => ({ three: three.default, core: core.default, orbit: orbit.default }));
  return threeLibraries;
}

// The frame around the page. Nothing the AI wrote is in it except as the text of the inner frame's page.
function around(page: string, title: string, policy: string): string {
  return (
    `<!doctype html>${policyTag(policy)}<title>${attribute(title).replace(/</g, '&lt;')}</title>` +
    '<style>html,body{height:100%;margin:0;overflow:hidden}iframe{display:block;width:100%;height:100%;border:0}</style>' +
    `<iframe sandbox="allow-scripts" referrerpolicy="no-referrer" srcdoc="${attribute(page)}"></iframe>`
  );
}

// The page as its frame gets it: the policy and START come first, and the page's own scripts are kept as text
// for START to run. A script from an address and an import map are dropped: neither can work without a network.
// Apart from the hints, which no policy covers, nothing here is what keeps the page in: whatever this lets
// through is still under the policy.
function madePage(html: string, policy: string, libraries: Libraries): string {
  const page = new DOMParser().parseFromString(html, 'text/html');

  for (const element of [...page.querySelectorAll(TAKEN_OUT)]) {
    element.remove();
  }

  for (const element of [...page.querySelectorAll('[ping]')]) {
    element.removeAttribute('ping');
  }

  for (const script of [...page.querySelectorAll('script')]) {
    const type = (script.getAttribute('type') ?? '').trim().toLowerCase();

    if (script.hasAttribute('src') || type === 'importmap') {
      script.remove();
    } else if (type === '' || type === 'module' || /javascript|ecmascript/.test(type)) {
      script.setAttribute('type', PAGE_SCRIPT);

      if (type === 'module') {
        script.setAttribute('data-module', '1');
      }
    }
  }

  const first: HTMLElement[] = [page.createElement('meta'), page.createElement('meta'), page.createElement('script')];
  first[0].setAttribute('http-equiv', 'Content-Security-Policy');
  first[0].setAttribute('content', policy);
  first[1].setAttribute('http-equiv', 'x-dns-prefetch-control');
  first[1].setAttribute('content', 'off');
  first[2].textContent = START;

  for (const [name, source] of Object.entries(libraries)) {
    const library = page.createElement('script');
    library.setAttribute('type', LIBRARY);
    library.setAttribute('data-name', name);
    library.textContent = source.replaceAll('</script', '<\\/script');
    first.push(library);
  }

  page.head.prepend(...first);
  return `<!doctype html>${page.documentElement.outerHTML}`;
}

// Replacing the content instead of the frame keeps the draft from flashing on every update.
function draftPage(nonce: string): string {
  return `<!doctype html>${policyTag(draftPolicy(nonce))}<body><script nonce="${nonce}">
addEventListener('message', (event) => {
  if (event.source !== parent.parent) {
    return;
  }
  document.documentElement.innerHTML = event.data;
  scrollTo(0, document.documentElement.scrollHeight);
});
parent.parent.postMessage('${READY}', '*');
</script></body>`;
}

const FRAME_STYLE = { width: '100%', height: '100%', border: 0, display: 'block' } as const;

// The draft is in the frame inside the frame
const innerOf = (frame: HTMLIFrameElement | null) => frame?.contentWindow?.frames[0];

function DraftFrame({ title, html }: { title: string; html: string }) {
  const frameRef = useRef<HTMLIFrameElement>(null);
  const [ready, setReady] = useState(false);
  const [page] = useState(() => {
    const nonce = crypto.randomUUID().replaceAll('-', '');
    return around(draftPage(nonce), title, draftPolicy(nonce));
  });

  useEffect(() => {
    const onMessage = (event: MessageEvent) => {
      if (event.data === READY && event.source === innerOf(frameRef.current)) {
        setReady(true);
      }
    };
    window.addEventListener('message', onMessage);
    return () => window.removeEventListener('message', onMessage);
  }, []);

  useEffect(() => {
    if (ready) {
      // The target is '*' because a sandboxed frame has no origin to name
      innerOf(frameRef.current)?.postMessage(html, '*');
    }
  }, [ready, html]);

  return <iframe ref={frameRef} title={title} srcDoc={page} sandbox="allow-scripts" referrerPolicy="no-referrer" style={FRAME_STYLE} />;
}

function PageFrame({ title, html, three }: { title: string; html: string; three: boolean }) {
  const [parts, setParts] = useState<{ hash: string; libraries: Libraries }>();

  useEffect(() => {
    let current = true;
    void Promise.all([loadStartHash(), three ? loadThree() : Promise.resolve<Libraries>({})]).then(([hash, libraries]) => {
      if (current) {
        setParts({ hash, libraries });
      }
    });
    return () => {
      current = false;
    };
  }, [three]);

  const page = useMemo(() => {
    if (!parts) {
      return undefined;
    }

    const policy = pagePolicy(parts.hash);
    return around(madePage(html, policy, parts.libraries), title, policy);
  }, [html, parts, title]);

  if (page === undefined) {
    return null;
  }

  return <iframe title={title} srcDoc={page} sandbox="allow-scripts" referrerPolicy="no-referrer" style={FRAME_STYLE} />;
}

const PreviewRenderer = memo(function PreviewRenderer({ nodeId, context, className }: UiComponentRendererProps) {
  const node = useUiNode(context.store, nodeId);

  if (!node) {
    return null;
  }

  const html = text(node.props['html']);
  const draft = text(node.props['draft']);
  const title = text(node.props['title']);
  const classes = [...node.styleIds, className].filter((c): c is string => typeof c === 'string' && c.trim().length > 0).join(' ');

  return (
    <div className={classes || undefined} style={{ overflow: 'hidden', background: '#fff' }}>
      {draft ? <DraftFrame title={title} html={draft} /> : <PageFrame title={title} html={html} three={node.props['three'] === true} />}
    </div>
  );
});

export function createPreviewResolver(): IkonUiComponentResolver {
  return (initialNode) => (initialNode.type === PREVIEW_NODE_TYPE ? PreviewRenderer : undefined);
}
