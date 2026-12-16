Object.assign(ICONS, {
  back: '<line x1="19" y1="12" x2="5" y2="12"/><polyline points="12 19 5 12 12 5"/>',
  zoomIn: '<circle cx="11" cy="11" r="8"/><line x1="21" y1="21" x2="16.65" y2="16.65"/><line x1="11" y1="8" x2="11" y2="14"/><line x1="8" y1="11" x2="14" y2="11"/>',
  zoomOut: '<circle cx="11" cy="11" r="8"/><line x1="21" y1="21" x2="16.65" y2="16.65"/><line x1="8" y1="11" x2="14" y2="11"/>',
  fit: '<path d="M8 3H5a2 2 0 0 0-2 2v3"/><path d="M21 8V5a2 2 0 0 0-2-2h-3"/><path d="M16 21h3a2 2 0 0 0 2-2v-3"/><path d="M3 16v3a2 2 0 0 0 2 2h3"/>',
  rotateCcw: '<polyline points="1 4 1 10 7 10"/><path d="M3.51 15a9 9 0 1 0 2.13-9.36L1 10"/>',
  rotateCw: '<polyline points="23 4 23 10 17 10"/><path d="M20.49 15a9 9 0 1 1-2.12-9.36L23 10"/>',
  sun: '<circle cx="12" cy="12" r="5"/><line x1="12" y1="1" x2="12" y2="3"/><line x1="12" y1="21" x2="12" y2="23"/><line x1="4.22" y1="4.22" x2="5.64" y2="5.64"/><line x1="18.36" y1="18.36" x2="19.78" y2="19.78"/><line x1="1" y1="12" x2="3" y2="12"/><line x1="21" y1="12" x2="23" y2="12"/><line x1="4.22" y1="19.78" x2="5.64" y2="18.36"/><line x1="18.36" y1="5.64" x2="19.78" y2="4.22"/>',
  contrast: '<circle cx="12" cy="12" r="10"/><path d="M12 2a10 10 0 0 1 0 20z" fill="currentColor"/>',
  download: '<path d="M21 15v4a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2v-4"/><polyline points="7 10 12 15 17 10"/><line x1="12" y1="15" x2="12" y2="3"/>',
  zap: '<polygon points="13 2 3 14 12 14 11 22 21 10 12 10 13 2"/>',
});

document.querySelectorAll('[data-icon]').forEach((node) => {
  node.innerHTML = icon(node.dataset.icon, Number(node.dataset.size) || 20);
});

const stage = document.getElementById('stage');
const photo = document.getElementById('photo');
const msg = document.getElementById('msg');
const zoomLabel = document.getElementById('zoom-label');
const brightness = document.getElementById('brightness');
const contrast = document.getElementById('contrast');
const toastBox = document.getElementById('toast');
const enhanceBtn = document.getElementById('enhance');
const enhanceLabel = document.getElementById('enhance-label');
const enhanceMode = document.getElementById('enhance-mode');
const compareGroup = document.getElementById('compare-group');
const showOriginalBtn = document.getElementById('show-original');
const showEnhancedBtn = document.getElementById('show-enhanced');
const downloadLink = document.getElementById('download');

const MIN_SCALE = 0.05;
const MAX_SCALE = 16;

// rot cộng dồn (90, 180, 270, 360...) để hiệu ứng xoay luôn đi cùng một chiều
const view = { scale: 1, x: 0, y: 0, rot: 0, fit: true };
let natural = { w: 0, h: 0 };
let item = null;            // dữ liệu mục đang xem
let showing = 'original';   // 'original' hoặc 'enhanced'
let toastTimer;

/* ---------- helpers ---------- */

function formatSize(bytes) {
  if (bytes < 1024 * 1024) return `${Math.max(1, Math.round(bytes / 1024))} KB`;
  return `${(bytes / 1024 / 1024).toFixed(1)} MB`;
}

function formatDate(iso) {
  return new Date(iso).toLocaleDateString('vi-VN', { day: '2-digit', month: '2-digit', year: 'numeric' });
}

function showMessage(text) {
  msg.textContent = text;
  msg.hidden = false;
}

function toast(text, isError = false) {
  toastBox.textContent = text;
  toastBox.className = `toast show${isError ? ' error' : ''}`;
  clearTimeout(toastTimer);
  toastTimer = setTimeout(() => {
    toastBox.className = 'toast';
  }, 4000);
}

/* ---------- vị trí, phóng to, xoay ---------- */

// Gốc toạ độ là tâm khung xem. view.x và view.y là độ lệch của tâm ảnh so với tâm khung.
function commit(animate) {
  photo.classList.toggle('smooth', animate);
  photo.style.transform =
    `translate(${view.x}px, ${view.y}px) rotate(${view.rot}deg) scale(${view.scale}) ` +
    `translate(${-natural.w / 2}px, ${-natural.h / 2}px)`;
  zoomLabel.textContent = `${Math.round(view.scale * 100)}%`;
}

function fitScale() {
  const sideways = Math.abs(view.rot / 90) % 2 === 1;
  const w = sideways ? natural.h : natural.w;
  const h = sideways ? natural.w : natural.h;
  return Math.min(stage.clientWidth / w, stage.clientHeight / h) * 0.94;
}

function fitView(animate = true) {
  if (!natural.w) return;
  view.scale = fitScale();
  view.x = 0;
  view.y = 0;
  view.fit = true;
  commit(animate);
}

// Phóng to quanh điểm (cx, cy): điểm dưới con trỏ đứng yên trên màn hình.
function zoomAt(cx, cy, next, animate = false) {
  if (!natural.w) return;
  next = Math.min(MAX_SCALE, Math.max(MIN_SCALE, next));
  const ratio = next / view.scale;
  view.x = cx - (cx - view.x) * ratio;
  view.y = cy - (cy - view.y) * ratio;
  view.scale = next;
  view.fit = false;
  commit(animate);
}

function rotate(direction) {
  if (!natural.w) return;
  view.rot += direction * 90;
  if (view.fit) {
    view.scale = fitScale();
    view.x = 0;
    view.y = 0;
  }
  commit(true);
}

function stagePoint(event) {
  const r = stage.getBoundingClientRect();
  return { x: event.clientX - r.left - r.width / 2, y: event.clientY - r.top - r.height / 2 };
}

/* ---------- độ sáng, độ tương phản ---------- */

function applyFilters() {
  photo.style.filter = `brightness(${brightness.value}%) contrast(${contrast.value}%)`;
  document.getElementById('brightness-value').textContent = `${brightness.value}%`;
  document.getElementById('contrast-value').textContent = `${contrast.value}%`;
}

brightness.addEventListener('input', applyFilters);
contrast.addEventListener('input', applyFilters);

/* ---------- chuột và cảm ứng ---------- */

stage.addEventListener(
  'wheel',
  (event) => {
    event.preventDefault();
    const dy = event.deltaMode === 1 ? event.deltaY * 33 : event.deltaY;
    const p = stagePoint(event);
    zoomAt(p.x, p.y, view.scale * Math.exp(-dy * 0.0015));
  },
  { passive: false }
);

const pointers = new Map();
let pinch = null;

function pinchState() {
  const [a, b] = [...pointers.values()];
  const r = stage.getBoundingClientRect();
  return {
    dist: Math.hypot(a.x - b.x, a.y - b.y) || 1,
    cx: (a.x + b.x) / 2 - r.left - r.width / 2,
    cy: (a.y + b.y) / 2 - r.top - r.height / 2,
  };
}

stage.addEventListener('pointerdown', (event) => {
  stage.setPointerCapture(event.pointerId);
  pointers.set(event.pointerId, { x: event.clientX, y: event.clientY });
  stage.classList.add('dragging');
  if (pointers.size === 2) pinch = pinchState();
});

stage.addEventListener('pointermove', (event) => {
  const prev = pointers.get(event.pointerId);
  if (!prev) return;
  const cur = { x: event.clientX, y: event.clientY };
  pointers.set(event.pointerId, cur);

  if (pointers.size === 1) {
    view.x += cur.x - prev.x;
    view.y += cur.y - prev.y;
    view.fit = false;
    commit(false);
  } else if (pointers.size === 2 && pinch) {
    const now = pinchState();
    view.x += now.cx - pinch.cx;
    view.y += now.cy - pinch.cy;
    zoomAt(now.cx, now.cy, view.scale * (now.dist / pinch.dist));
    pinch = now;
  }
});

function endPointer(event) {
  pointers.delete(event.pointerId);
  if (pointers.size < 2) pinch = null;
  if (pointers.size === 0) stage.classList.remove('dragging');
}
stage.addEventListener('pointerup', endPointer);
stage.addEventListener('pointercancel', endPointer);

stage.addEventListener('dblclick', (event) => {
  const p = stagePoint(event);
  if (Math.abs(view.scale - 1) < 0.01) fitView();
  else zoomAt(p.x, p.y, 1, true);
});

/* ---------- nút bấm và phím tắt ---------- */

document.getElementById('zoom-in').addEventListener('click', () => zoomAt(0, 0, view.scale * 1.25, true));
document.getElementById('zoom-out').addEventListener('click', () => zoomAt(0, 0, view.scale / 1.25, true));
document.getElementById('fit').addEventListener('click', () => fitView());
document.getElementById('actual').addEventListener('click', () => zoomAt(0, 0, 1, true));
document.getElementById('rotate-left').addEventListener('click', () => rotate(-1));
document.getElementById('rotate-right').addEventListener('click', () => rotate(1));

document.getElementById('reset').addEventListener('click', () => {
  brightness.value = 100;
  contrast.value = 100;
  applyFilters();
  view.rot = 0;
  fitView(false);
});

document.addEventListener('keydown', (event) => {
  if (event.ctrlKey || event.metaKey || event.altKey) return;
  if (event.target.matches('input, textarea')) return;
  switch (event.key) {
    case '+':
    case '=':
      zoomAt(0, 0, view.scale * 1.25, true);
      break;
    case '-':
      zoomAt(0, 0, view.scale / 1.25, true);
      break;
    case '0':
      fitView();
      break;
    case '1':
      zoomAt(0, 0, 1, true);
      break;
    case 'r':
    case 'R':
      rotate(event.shiftKey ? -1 : 1);
      break;
    case 'c':
    case 'C':
      showVersion(showing === 'enhanced' ? 'original' : 'enhanced');
      break;
    case 'Escape':
      location.href = document.getElementById('back').href;
      break;
  }
});

// Khi cửa sổ đổi kích thước mà đang ở chế độ "vừa khung" thì vừa lại.
new ResizeObserver(() => {
  if (view.fit) fitView(false);
}).observe(stage);

/* ---------- hiển thị ảnh, gốc và đã làm rõ ---------- */

function currentUrl() {
  return showing === 'enhanced' && item.enhancedUrl ? item.enhancedUrl : item.fileUrl;
}

function updateVersionUi() {
  compareGroup.hidden = !item.enhancedUrl;
  showOriginalBtn.classList.toggle('active', showing === 'original');
  showEnhancedBtn.classList.toggle('active', showing === 'enhanced');
  enhanceLabel.textContent = item.enhancedUrl ? 'Làm rõ lại' : 'Làm rõ';

  const ext = currentUrl().split('?')[0].split('.').pop();
  const suffix = showing === 'enhanced' ? ' (đã làm rõ)' : '';
  downloadLink.href = currentUrl();
  downloadLink.download = `${item.title}${suffix}.${ext}`;
}

// Nạp ảnh vào khung. keepView = true: giữ nguyên vị trí và độ phóng to đang xem.
async function showImage(url, keepView) {
  const probe = new Image();
  probe.src = url;
  try {
    await probe.decode();
  } catch {
    showMessage('Không tải được ảnh này.');
    return false;
  }

  const old = natural;
  natural = { w: probe.naturalWidth, h: probe.naturalHeight };
  photo.src = url;
  photo.style.width = `${natural.w}px`;
  photo.style.height = `${natural.h}px`;
  msg.hidden = true;

  if (keepView && old.w && !view.fit) {
    // Hai bản có thể khác số điểm ảnh (ảnh lớn bị thu nhỏ): giữ nguyên kích thước hiển thị.
    view.scale *= old.w / natural.w;
    commit(false);
  } else {
    fitView(false);
  }
  stage.classList.add('ready');
  return true;
}

async function showVersion(which) {
  if (!item || which === showing) return;
  if (which === 'enhanced' && !item.enhancedUrl) return;
  showing = which;
  updateVersionUi();
  await showImage(currentUrl(), true);
}

showOriginalBtn.addEventListener('click', () => showVersion('original'));
showEnhancedBtn.addEventListener('click', () => showVersion('enhanced'));

/* ---------- làm rõ ảnh ---------- */

async function enhance() {
  if (!item) return;
  enhanceBtn.disabled = true;
  enhanceBtn.classList.add('busy');
  enhanceLabel.textContent = 'Đang làm rõ...';
  try {
    const res = await fetch(
      `/api/media/${encodeURIComponent(item.id)}/enhance?mode=${encodeURIComponent(enhanceMode.value)}`,
      { method: 'POST' }
    );
    if (!res.ok) throw new Error(await errorText(res));
    const data = await res.json();

    item.enhancedUrl = data.enhancedUrl;
    showing = 'enhanced';
    updateVersionUi();
    await showImage(item.enhancedUrl, true);
    toast('Đã làm rõ. Nhấn C để so sánh với ảnh gốc.');
  } catch (err) {
    toast(err.message, true);
  } finally {
    enhanceBtn.disabled = false;
    enhanceBtn.classList.remove('busy');
    updateVersionUi();
  }
}

enhanceBtn.addEventListener('click', enhance);

/* ---------- tải dữ liệu ---------- */

async function load() {
  const id = new URLSearchParams(location.search).get('id');
  if (!id) {
    showMessage('Thiếu mã của mục cần xem.');
    return;
  }

  try {
    const res = await fetch(`/api/media/${encodeURIComponent(id)}`);
    if (!res.ok) {
      throw new Error(res.status === 404 ? 'Không tìm thấy mục này. Có thể nó đã bị xoá.' : await errorText(res));
    }
    item = await res.json();
  } catch (err) {
    document.getElementById('v-title').textContent = 'Không xem được';
    showMessage(err.message);
    return;
  }

  if (item.type === 'Music') {
    location.replace(PAGES.Music.href);
    return;
  }

  const page = PAGES[item.type];
  document.body.dataset.type = item.type;
  document.title = `${item.title} · CreativeVault`;
  document.getElementById('v-title').textContent = item.title;
  document.getElementById('v-meta').textContent = [item.description, formatDate(item.createdAt), formatSize(item.sizeBytes)]
    .filter(Boolean)
    .join(' · ');

  const back = document.getElementById('back');
  back.href = page.href;
  back.title = `Quay lại ${page.label}`;

  // Tranh vẽ mặc định dùng kiểu "drawing", ảnh dùng "photo".
  enhanceMode.value = item.type === 'Drawing' ? 'drawing' : 'photo';

  downloadLink.hidden = false;
  photo.alt = item.title;
  updateVersionUi();
  await showImage(item.fileUrl, false);
}

load();