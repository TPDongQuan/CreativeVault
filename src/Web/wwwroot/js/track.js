Object.assign(ICONS, {
  back: '<line x1="19" y1="12" x2="5" y2="12"/><polyline points="12 19 5 12 12 5"/>',
  zap: '<polygon points="13 2 3 14 12 14 11 22 21 10 12 10 13 2"/>',
});

document.querySelectorAll('[data-icon]').forEach((node) => {
  node.innerHTML = icon(node.dataset.icon, Number(node.dataset.size) || 20);
});

const $ = (id) => document.getElementById(id);
const audio = $('audio');
const msg = $('msg');
const playerCard = $('player-card');
const analysisCard = $('analysis-card');
const analyzeBtn = $('analyze');
const analyzeLabel = $('analyze-label');
const grid = $('a-grid');
const emptyNote = $('a-empty');
const note = $('a-note');
const timeline = $('timeline');
const tlTrack = $('tl-track');
const tlInner = $('tl-inner');
const tlBars = $('tl-bars');
const tlHead = $('tl-head');
const tlEnd = $('tl-end');
const toastBox = $('toast');

let item = null;       // dữ liệu bài nhạc đang xem
let analysis = null;   // kết quả phân tích, null nếu chưa có
let toastTimer;

const KEY_MODE = { major: 'trưởng', minor: 'thứ' };
const BRIGHTNESS_HINT = {
  warm: 'Ấm: nhiều âm trầm.',
  balanced: 'Cân bằng giữa âm trầm và âm bổng.',
  bright: 'Sáng: nhiều âm bổng.',
};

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
  }, 4000);
}

function showMessage(text) {
  msg.textContent = text;
  msg.hidden = false;
}

function formatSize(bytes) {
  if (bytes < 1024 * 1024) return `${Math.max(1, Math.round(bytes / 1024))} KB`;
  return `${(bytes / 1024 / 1024).toFixed(1)} MB`;
}

function formatDate(iso) {
  return new Date(iso).toLocaleDateString('vi-VN', { day: '2-digit', month: '2-digit', year: 'numeric' });
}

function formatTime(seconds) {
  if (!Number.isFinite(seconds)) return '0:00';
  const m = Math.floor(seconds / 60);
  const s = Math.floor(seconds % 60).toString().padStart(2, '0');
  return `${m}:${s}`;
}

// Số theo kiểu Việt Nam (dấu phẩy thập phân). null thì hiện dấu gạch.
function num(value, digits = 1) {
  if (value === null || value === undefined) return '—';
  return value.toLocaleString('vi-VN', { maximumFractionDigits: digits });
}

function keyName(key, mode) {
  return `${key} ${KEY_MODE[mode] || mode}`;
}

// Dữ liệu từ máy chủ có thể là chuỗi JSON hoặc đối tượng. Trả về null nếu không dùng được.
function parseAnalysis(raw) {
  if (!raw) return null;
  try {
    const data = typeof raw === 'string' ? JSON.parse(raw) : raw;
    return data && typeof data === 'object' && 'tempoBpm' in data ? data : null;
  } catch {
    return null;
  }
}

/* ---------- ô số liệu ---------- */

function tempoHint(bpm) {
  const options = [];
  if (bpm / 2 >= 40) options.push(Math.round(bpm / 2));
  if (bpm * 2 <= 240) options.push(Math.round(bpm * 2));
  return options.length
    ? `Máy có thể đếm nhầm gấp đôi hoặc một nửa. Thử ${options.join(' hoặc ')} BPM nếu thấy không khớp.`
    : 'Số lần gõ nhịp mỗi phút.';
}

function rangeHint(lu) {
  if (lu === null) return 'Không đo được.';
  if (lu < 3) return 'Chênh lệch to nhỏ: rất đều, ít thay đổi.';
  if (lu < 8) return 'Chênh lệch to nhỏ: vừa phải.';
  return 'Chênh lệch to nhỏ: nhiều tương phản.';
}

function metrics(a) {
  const loud = a.loudness || {};
  const alt = a.keyAlternative;
  const peak = loud.truePeakDb ?? null;
  const truncated = a.analyzedSec < a.durationSec - 1;

  let keyHint = `Độ khớp ${Math.round((a.keyConfidence || 0) * 100)}%.`;
  if (alt && alt.gap < 0.1) keyHint += ` Cũng có thể là ${keyName(alt.key, alt.mode)}.`;

  return [
    {
      label: 'Nhịp độ',
      value: a.tempoBpm ? num(Math.round(a.tempoBpm), 0) : '—',
      unit: a.tempoBpm ? 'BPM' : '',
      hint: a.tempoBpm ? tempoHint(a.tempoBpm) : 'Không nhận ra nhịp rõ ràng.',
    },
    { label: 'Tông (ước lượng)', value: keyName(a.key, a.mode), unit: '', hint: keyHint },
    {
      label: 'Độ to',
      value: num(loud.integratedLufs ?? null),
      unit: 'LUFS',
      hint: 'Các nền tảng nghe nhạc thường chuẩn hoá quanh −14 LUFS.',
    },
    { label: 'Biên độ động', value: num(loud.rangeLu ?? null), unit: 'LU', hint: rangeHint(loud.rangeLu ?? null) },
    {
      label: 'Đỉnh âm',
      value: num(peak),
      unit: 'dBTP',
      hint: peak !== null && peak > -1 ? 'Sát mức 0 dB, dễ bị méo (clip).' : 'Còn chừa khoảng trống an toàn.',
      warn: peak !== null && peak > -1,
    },
    {
      label: 'Độ sáng âm sắc',
      value: num(a.brightness.centroidHz, 0),
      unit: 'Hz',
      hint: BRIGHTNESS_HINT[a.brightness.label] || '',
    },
    { label: 'Mật độ nốt', value: num(a.rhythm.onsetsPerSec, 2), unit: 'lần/giây', hint: 'Số nốt hoặc tiếng gõ mới mỗi giây.' },
    {
      label: 'Thời lượng',
      value: formatTime(a.durationSec),
      unit: '',
      hint: truncated ? `Chỉ phân tích ${formatTime(a.analyzedSec)} đầu của bài.` : 'Đã phân tích toàn bộ bài.',
    },
  ];
}

function renderMetrics(a) {
  grid.replaceChildren(
    ...metrics(a).map((m) => {
      const card = el('div', `metric${m.warn ? ' warn' : ''}`);
      const value = el('div', 'm-value');
      value.append(el('strong', '', m.value));
      if (m.unit) value.append(el('span', '', ` ${m.unit}`));
      card.append(el('div', 'm-label', m.label), value, el('div', 'm-hint', m.hint));
      return card;
    })
  );
}

/* ---------- đường cong độ to ---------- */

function renderTimeline(a) {
  const curve = a.energyCurve;
  if (!Array.isArray(curve) || curve.length === 0) {
    timeline.hidden = true;
    return;
  }
  // Thang chiều cao: ít nhất 12 dB để bài đều đều không bị phóng đại thành "nhấp nhô".
  const hi = Math.max(...curve);
  const lo = Math.min(Math.min(...curve), hi - 12);

  tlBars.replaceChildren(
    ...curve.map((db, i) => {
      const bar = el('span', 'tl-bar');
      bar.style.height = `${Math.max(6, ((db - lo) / (hi - lo)) * 100)}%`;
      bar.title = `${formatTime((i / curve.length) * a.analyzedSec)} · ${num(db)} dB`;
      return bar;
    })
  );
  tlEnd.textContent = formatTime(a.analyzedSec);
  timeline.hidden = false;
  updatePlayhead();
}

function updatePlayhead() {
  if (!analysis || !analysis.analyzedSec) return;
  const ratio = Math.min(1, audio.currentTime / analysis.analyzedSec);
  tlHead.style.left = `${ratio * 100}%`;
}

function seekTo(seconds) {
  if (!analysis) return;
  audio.currentTime = Math.max(0, Math.min(seconds, analysis.analyzedSec));
}

tlTrack.addEventListener('click', (event) => {
  if (!analysis) return;
  const rect = tlInner.getBoundingClientRect();
  const ratio = Math.min(1, Math.max(0, (event.clientX - rect.left) / rect.width));
  seekTo(ratio * analysis.analyzedSec);
  if (audio.paused) audio.play().catch(() => toast('Không phát được tệp nhạc này.', true));
});

tlTrack.addEventListener('keydown', (event) => {
  if (event.key === 'ArrowRight') seekTo(audio.currentTime + 5);
  else if (event.key === 'ArrowLeft') seekTo(audio.currentTime - 5);
  else return;
  event.preventDefault();
});

audio.addEventListener('timeupdate', updatePlayhead);
audio.addEventListener('seeked', updatePlayhead);

/* ---------- hiển thị kết quả ---------- */

function showAnalysis() {
  const has = Boolean(analysis);
  grid.hidden = !has;
  note.hidden = !has;
  emptyNote.hidden = has;
  analyzeLabel.textContent = has ? 'Phân tích lại' : 'Phân tích';
  $('a-sub').textContent = has ? 'Số liệu đo tự động từ file âm thanh.' : '';

  if (has) {
    renderMetrics(analysis);
    renderTimeline(analysis);
  } else {
    timeline.hidden = true;
  }
}

async function analyze() {
  analyzeBtn.disabled = true;
  analyzeBtn.classList.add('busy');
  analyzeLabel.textContent = 'Đang phân tích...';
  try {
    const res = await fetch(`/api/media/${encodeURIComponent(item.id)}/analyze`, { method: 'POST' });
    if (!res.ok) throw new Error(await errorText(res));
    const data = parseAnalysis(await res.json());
    if (!data) throw new Error('Kết quả phân tích không hợp lệ.');
    analysis = data;
    showAnalysis();
    toast('Đã phân tích xong.');
  } catch (err) {
    toast(err instanceof TypeError ? 'Không kết nối được máy chủ.' : err.message, true);
  } finally {
    analyzeBtn.disabled = false;
    analyzeBtn.classList.remove('busy');
    analyzeLabel.textContent = analysis ? 'Phân tích lại' : 'Phân tích';
  }
}

analyzeBtn.addEventListener('click', analyze);

/* ---------- tải dữ liệu ---------- */

async function load() {
  const id = new URLSearchParams(location.search).get('id');
  if (!id) {
    $('t-title').textContent = 'Không xem được';
    showMessage('Thiếu mã của bài nhạc cần xem.');
    return;
  }

  try {
    const res = await fetch(`/api/media/${encodeURIComponent(id)}`);
    if (!res.ok) {
      throw new Error(res.status === 404 ? 'Không tìm thấy bài này. Có thể nó đã bị xoá.' : await errorText(res));
    }
    item = await res.json();
  } catch (err) {
    $('t-title').textContent = 'Không xem được';
    showMessage(err.message);
    return;
  }

  // Ảnh và tranh vẽ có trang xem riêng.
  if (item.type !== 'Music') {
    location.replace(`item.html?id=${encodeURIComponent(item.id)}`);
    return;
  }

  document.title = `${item.title} · CreativeVault`;
  $('t-title').textContent = item.title;
  $('t-meta').textContent = [item.description, formatDate(item.createdAt), formatSize(item.sizeBytes)]
    .filter(Boolean)
    .join(' · ');

  audio.src = item.fileUrl;
  playerCard.hidden = false;
  analysisCard.hidden = false;

  if (item.notes) {
    $('t-notes-text').textContent = item.notes;
    $('t-notes').hidden = false;
  }

  analysis = parseAnalysis(item.analysisJson);
  showAnalysis();
}

load();