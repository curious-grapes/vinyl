// Screenshots as tabs, the download that fits this computer, and what is new from the releases on GitHub. The page also works without this file.
document.documentElement.classList.add('js');

// ------------------------------------------------------------ screenshots
const tabs = [...document.querySelectorAll('[role=tab]')];
function show(tab, focus) {
  for (const t of tabs) {
    const on = t === tab;
    t.setAttribute('aria-selected', on); t.tabIndex = on ? 0 : -1;
    document.getElementById(t.getAttribute('aria-controls')).hidden = !on;
  }
  if (focus) tab.focus();
}
document.querySelector('.panels').classList.add('tabbed');
tabs.forEach((t, i) => {
  t.addEventListener('click', () => show(t));
  t.addEventListener('keydown', e => {
    const to = { ArrowDown: i + 1, ArrowRight: i + 1, ArrowUp: i - 1, ArrowLeft: i - 1, Home: 0, End: tabs.length - 1 }[e.key];
    if (to === undefined) return;
    e.preventDefault(); show(tabs[(to + tabs.length) % tabs.length], true);
  });
});
show(tabs[0]);

// ------------------------------------------------------------ the download that fits
/** "win64", "win32", "win-arm", "linux", "linux-arm", "mac" or "other" (phones, tablets and everything unknown). hints: what Chrome and Edge tell about the processor. */
function system(ua, touch, hints) {
  if (/Android|iPhone|iPad|iPod|Mobile/.test(ua) || (/Macintosh/.test(ua) && touch > 1)) return 'other'; // iPads say they are a Mac
  const arm = hints && hints.architecture === 'arm';
  if (/Windows NT/.test(ua)) {
    if (arm) return 'win-arm'; // the text of the browser itself says x64 there
    if (hints && hints.bitness) return hints.bitness === '32' && !hints.wow64 ? 'win32' : 'win64';
    return /Win64|WOW64|x64|ARM64/.test(ua) ? 'win64' : 'win32';
  }
  return /Macintosh/.test(ua) ? 'mac' : /Linux|X11/.test(ua) && !/CrOS/.test(ua) ? (arm ? hints.bitness !== '32' : /aarch64|arm64/i.test(ua)) ? 'linux-arm' : 'linux' : 'other';
}

/** Without a call the page offers the x64 installer, which is also right for phones. */
function offer(sys) {
  const get = document.getElementById('get');
  if (sys === 'win32') {
    get.href = get.href.replace('x64', 'x86'); get.textContent = 'Download for 32-bit Windows';
    document.getElementById('which').textContent = 'This computer seems to have 32-bit Windows. Take the x86 installer.';
  }
  if (sys === 'win-arm') {
    get.href = get.href.replace('x64', 'arm64'); get.textContent = 'Download for Windows on ARM';
    document.getElementById('which').textContent = 'This computer seems to have Windows on ARM. Take the arm64 installer.';
  }
  if (sys === 'linux' || sys === 'linux-arm') {
    get.href = get.href.replace('setup-x64.exe', sys === 'linux' ? 'linux-x64.deb' : 'linux-arm64.deb'); get.textContent = 'Download for Linux';
    document.getElementById('which').textContent = 'This computer seems to have Linux. Take the ' + (sys === 'linux' ? 'x64' : 'arm64') + ' Linux package, if yours can install .deb files.';
  }
  if (sys === 'mac') {
    const note = document.getElementById('fits');
    note.textContent = 'There is no Mac version yet.'; note.hidden = false;
  }
}
const about = navigator.userAgentData;
(about && about.getHighEntropyValues ? about.getHighEntropyValues(['architecture', 'bitness', 'wow64']).catch(() => null) : Promise.resolve(null))
  .then(hints => offer(system(navigator.userAgent, navigator.maxTouchPoints, hints)));

// ------------------------------------------------------------ versions
function el(name, text) { const e = document.createElement(name); if (text) e.textContent = text; return e; }
const plain = s => s.replace(/\[([^\]]+)\]\([^)]*\)/g, '$1').replace(/\*\*|`/g, '').trim();

/** The text of a release up to its line "---"; below that are the downloads. Only headings, lists and paragraphs, and never as HTML. */
function changes(body) {
  const box = el('div'), end = body.search(/^---\s*$/m); let list = null, last = null;
  for (const line of end < 0 ? [] : body.slice(0, end).split(/\r?\n/)) {
    const item = line.match(/^\s*[-*] (.*)/), head = line.match(/^#+ (.*)/);
    if (item) { if (!list) box.append(list = el('ul')); list.append(last = el('li', plain(item[1]))); }
    else if (!line.trim()) { last = null; if (list) list = null; }
    else if (head) { list = last = null; box.append(el('h4', plain(head[1]))); }
    else if (last) last.textContent += ' ' + plain(line);
    else { list = null; box.append(last = el('p', plain(line))); }
  }
  return box;
}

function add(releases) {
  const all = document.getElementById('versions'), first = all.firstElementChild;
  const known = new Set([...all.children].map(a => a.dataset.release));
  releases = releases.filter(r => !r.draft && !r.prerelease);
  if (releases.length) document.querySelector('[data-version]').textContent = releases[0].tag_name.replace(/^v/, '');
  for (const r of releases) {
    const v = r.tag_name.replace(/^v/, '');
    if (known.has(v)) continue;
    const a = el('article'), when = new Date(r.published_at), time = el('time', when.toLocaleDateString('en-GB', { day: 'numeric', month: 'long', year: 'numeric' }));
    time.dateTime = r.published_at.slice(0, 10);
    const text = changes(r.body || '');
    if (!text.childElementCount) { const p = el('p'), link = el('a', 'See it on GitHub'); link.href = 'https://github.com/curious-grapes/vinyl/releases/tag/' + encodeURIComponent(r.tag_name); p.append(link); text.append(p); }
    a.append(el('h3', v), time, text); all.insertBefore(a, first);
  }
}
fetch('https://api.github.com/repos/curious-grapes/vinyl/releases?per_page=30').then(r => r.ok ? r.json() : []).then(add).catch(() => { });
