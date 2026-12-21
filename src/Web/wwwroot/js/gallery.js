const TYPE = document.body.dataset.type;
const PAGE = PAGES[TYPE];
const MAX_MB = TYPE === 'Music' ? 100 : 25;

buildLayout(TYPE);

const gallery = document.getElementById('gallery');
const emptyBox = document.getElementById('empty');
const emptyTitle = document.getElementById('empty-title');
const emptyText = document.getElementById('empty-text');
const count = document.getElementById('count');
const searchInput = document.getElementById('search');
const toastBox = document.getElementById('toast');

const uploadDialog = document.getElementById('upload-dialog');
const form = document.getElementById('upload-form');
const fileInput = document.getElementById('file');
const titleInput = document.getElementById('title');
const dropzone = document.getElementById('dropzone');
const dropTitle = document.getElementById('drop-title');
const dropHint = document.getElementById('drop-hint');
const submitBtn = document.getElementById('submit-btn');
const uploadError = document.getElementById('upload-error');

const lightbox = document.getElementById('lightbox');
const lightboxImg = document.getElementById('lightbox-img');
const lightboxCaption = document.getElementById('lightbox-caption');

let allItems = [];
let nowPlaying = null;
let toastTimer;

/* ---------- helpers ---------- */

function el(tag, className, text) {
  const node = document.createElement(tag);
  if (className) node.className = className;
  if (text !== undefined) node.textContent = text;
  return node;
}

function toast(text, isError = false) {
  toastBox.textContent = text;
  toastBox.className = `toast show${isError ? ' error' : ''}`;
  clearTimeout(toastTimer);
  toastTimer = setTimeout(() => {
    toastBox.className = 'toast';
  }, 3500);
}

function formatSize(bytes) {
  if (bytes < 1024 * 1024) return `${Math.max(1, Math.round(bytes / 1024))} KB`;
  return `${(bytes / 1024 / 1024).toFixed(1)} MB`;
}

function formatDate(iso) {
  return new Date(iso).toLocaleDateString('vi-VN', {
    day: '2-digit',
    month: '2-digit',
    year: 'numeric',
  });
}

function formatTime(seconds) {
  if (!Number.isFinite(seconds)) return '0:00';
  const m = Math.floor(seconds / 60);
  const s = Math.floor(seconds % 60).toString().padStart(2, '0');
  return `${m}:${s}`;
}

function gradientFor(text) {
  let hash = 0;
  for (const ch of text) hash = (hash * 31 + ch.codePointAt(0)) >>> 0;
  const h1 = hash % 360;
  const h2 = (h1 + 55) % 360;
  return `linear-gradient(135deg, hsl(${h1} 70% 58%), hsl(${h2} 72% 44%))`;
}

function showEmpty(title, text) {
  emptyTitle.textContent = title;
  emptyText.textContent = text;
  emptyBox.hidden = false;
}

/* ---------- render ---------- */

function deleteButton(item) {
  const btn = el('button', 'del icon-btn');
  btn.type = 'button';
  btn.title = 'Xoá';
  btn.setAttribute('aria-label', `Xoá ${item.title}`);
  btn.innerHTML = icon('trash', 18);
  btn.addEventListener('click', (event) => {
    event.stopPropagation();
    removeItem(item);
  });
  return btn;
}

function renderPhoto(item) {
  const card = el('article', 'photo');
  card.tabIndex = 0;

  const img = document.createElement('img');
  img.src = item.fileUrl;
  img.alt = item.title;
  img.loading = 'lazy';

  const overlay = el('div', 'overlay');
  overlay.append(el('h3', '', item.title), el('span', 'meta', formatDate(item.createdAt)));

  card.append(img, deleteButton(item), overlay);
  card.addEventListener('click', () => openViewer(item));
  card.addEventListener('keydown', (event) => {
    if (event.key === 'Enter') openViewer(item);
  });
  return card;
}

function renderTrack(item) {
  const card = el('article', 'track');

  const cover = el('div', 'cover');
  cover.style.background = gradientFor(item.title);
  const playBtn = el('button', 'play-btn');
  playBtn.type = 'button';
  playBtn.setAttribute('aria-label', 'Phát');
  playBtn.innerHTML = icon('play', 24);
  cover.append(playBtn);

  const audio = new Audio();
  audio.preload = 'metadata';
  audio.src = item.fileUrl;

  const seek = document.createElement('input');
  seek.type = 'range';
  seek.className = 'seek';
  seek.min = '0';
  seek.max = '100';
  seek.step = '0.1';
  seek.value = '0';
  seek.setAttribute('aria-label', 'Tua nhạc');
  const time = el('span', 'time', '0:00 / 0:00');

  const refreshTime = () => {
    time.textContent = `${formatTime(audio.currentTime)} / ${formatTime(audio.duration)}`;
  };

  playBtn.addEventListener('click', () => {
    if (audio.paused) {
      audio.play().catch(() => toast('Không phát được tệp nhạc này.', true));
    } else {
      audio.pause();
    }
  });
  audio.addEventListener('play', () => {
    if (nowPlaying && nowPlaying !== audio) nowPlaying.pause();
    nowPlaying = audio;
    playBtn.innerHTML = icon('pause', 24);
    playBtn.setAttribute('aria-label', 'Tạm dừng');
    card.classList.add('playing');
  });
  audio.addEventListener('pause', () => {
    playBtn.innerHTML = icon('play', 24);
    playBtn.setAttribute('aria-label', 'Phát');
    card.classList.remove('playing');
  });
  audio.addEventListener('timeupdate', () => {
    if (audio.duration) seek.value = (audio.currentTime / audio.duration) * 100;
    refreshTime();
  });
  audio.addEventListener('loadedmetadata', refreshTime);
  audio.addEventListener('ended', () => {
    seek.value = 0;
    audio.currentTime = 0;
    refreshTime();
  });
  seek.addEventListener('input', () => {
    if (audio.duration) audio.currentTime = (seek.value / 100) * audio.duration;
  });

  const body = el('div', 'track-body');
  body.append(el('h3', '', item.title));
  if (item.description) body.append(el('p', 'desc', item.description));
  if (item.notes) {
    const details = el('details', 'notes');
    details.append(el('summary', '', 'Lời / ý đồ sáng tác'), el('p', '', item.notes));
    body.append(details);
  }

  const progress = el('div', 'progress');
  progress.append(seek, time);

   // Nhãn nhịp độ và tông nếu bài đã được phân tích.
  let analysis = null;
  try {
    analysis = typeof item.analysisJson === 'string' ? JSON.parse(item.analysisJson) : item.analysisJson;
  } catch {
    analysis = null;
  }
  if (analysis && analysis.tempoBpm) {
    const chips = el('div', 'chips');
    chips.append(el('span', 'chip', `${Math.round(analysis.tempoBpm)} BPM`));
    if (analysis.key) {
      chips.append(el('span', 'chip', `${analysis.key} ${analysis.mode === 'minor' ? 'thứ' : 'trưởng'}`));
    }
    body.append(chips);
  }

  const analyzeLink = el('a', 'icon-btn analyze');
  analyzeLink.href = `track.html?id=${item.id}`;
  analyzeLink.title = 'Phân tích âm thanh';
  analyzeLink.setAttribute('aria-label', `Phân tích ${item.title}`);
  analyzeLink.innerHTML = icon('chart', 18);

  const actions = el('div', 'track-actions');
  actions.append(analyzeLink, deleteButton(item));

  const foot = el('div', 'track-foot');
  foot.append(el('span', 'meta', `${formatDate(item.createdAt)} · ${formatSize(item.sizeBytes)}`), actions);

  body.append(progress, foot);
  card.append(cover, body);
  return card;
}

function render() {
  if (nowPlaying) {
    nowPlaying.pause();
    nowPlaying = null;
  }

  const query = searchInput.value.trim().toLowerCase();
  const items = query
    ? allItems.filter((i) => `${i.title} ${i.description || ''}`.toLowerCase().includes(query))
    : allItems;

  gallery.replaceChildren(...items.map(PAGE.layout === 'tracks' ? renderTrack : renderPhoto));

  count.textContent = query
    ? `${items.length}/${allItems.length} ${PAGE.noun}`
    : `${allItems.length} ${PAGE.noun}`;

  if (allItems.length === 0) {
    showEmpty(`Chưa có ${PAGE.noun} nào`, `Bấm "Tải lên" để thêm ${PAGE.noun} đầu tiên.`);
  } else if (items.length === 0) {
    showEmpty('Không tìm thấy kết quả', 'Thử một từ khoá khác.');
  } else {
    emptyBox.hidden = true;
  }
}

/* ---------- data ---------- */

async function load() {
  try {
    allItems = await api.list(TYPE);
    render();
  } catch (err) {
    count.textContent = '';
    toast(err.message, true);
  }
}

async function removeItem(item) {
  if (!confirm(`Xoá "${item.title}"?`)) return;
  try {
    await api.remove(item.id);
    toast('Đã xoá.');
    await load();
  } catch (err) {
    toast(err.message, true);
  }
}


/* ---------- trang xem chi tiết ---------- */

function openViewer(item) {
  location.href = `item.html?id=${item.id}`;
}

/* ---------- upload dialog ---------- */

function updateDropzone() {
  const file = fileInput.files[0];
  dropTitle.textContent = file ? file.name : 'Kéo thả tệp vào đây';
  dropHint.textContent = file
    ? `${formatSize(file.size)} · bấm để đổi tệp`
    : `hoặc bấm để chọn (${extensionsLabel(PAGE.accept)})`;
  dropzone.classList.toggle('has-file', Boolean(file));
  showUploadError('');
  if (file && !titleInput.value) titleInput.value = file.name.replace(/\.[^.]+$/, '');
}

document.getElementById('open-upload').addEventListener('click', () => uploadDialog.showModal());
document.getElementById('close-upload').addEventListener('click', () => uploadDialog.close());
document.getElementById('cancel-upload').addEventListener('click', () => uploadDialog.close());
uploadDialog.addEventListener('close', () => {
  form.reset();
  updateDropzone();
});

fileInput.addEventListener('change', updateDropzone);
['dragenter', 'dragover'].forEach((name) =>
  dropzone.addEventListener(name, () => dropzone.classList.add('dragging'))
);
['dragleave', 'drop'].forEach((name) =>
  dropzone.addEventListener(name, () => dropzone.classList.remove('dragging'))
);

function showUploadError(text) {
  uploadError.textContent = text;
  uploadError.hidden = !text;
}

function checkFile(file) {
  if (!file) return 'Hãy chọn một tệp.';
  const ext = file.name.slice(file.name.lastIndexOf('.')).toLowerCase();
  if (!PAGE.accept.split(',').includes(ext)) {
    return `Loại tệp không được hỗ trợ. Chỉ nhận: ${extensionsLabel(PAGE.accept)}.`;
  }
  if (file.size === 0) return 'Tệp rỗng.';
  if (file.size > MAX_MB * 1024 * 1024) {
    return `Tệp quá lớn (${formatSize(file.size)}). Tối đa ${MAX_MB} MB.`;
  }
  return '';
}

form.addEventListener('submit', async (event) => {
  event.preventDefault();
  const problem = checkFile(fileInput.files[0]);
  if (problem) {
    showUploadError(problem);
    return;
  }
  showUploadError('');
  submitBtn.disabled = true;
  submitBtn.textContent = 'Đang tải lên...';
  try {
    await api.upload(new FormData(form));
    uploadDialog.close();
    toast('Đã tải lên.');
    await load();
  } catch (err) {
    showUploadError(err.message);
  } finally {
    submitBtn.disabled = false;
    submitBtn.textContent = 'Tải lên';
  }
});

/* ---------- search and mobile menu ---------- */

searchInput.addEventListener('input', render);
document.getElementById('menu-btn').addEventListener('click', () => {
  document.body.classList.toggle('nav-open');
});
document.getElementById('scrim').addEventListener('click', () => {
  document.body.classList.remove('nav-open');
});

load();
