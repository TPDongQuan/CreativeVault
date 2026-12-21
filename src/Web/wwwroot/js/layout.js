// Phiên đăng nhập hết hạn khi đang mở trang: mọi lời gọi /api bị 401 thì chuyển về trang đăng nhập.
const originalFetch = window.fetch.bind(window);
window.fetch = async (...args) => {
  const res = await originalFetch(...args);
  if (res.status === 401 && !location.pathname.endsWith('/login.html')) {
    location.href = '/login.html?next=' + encodeURIComponent(location.pathname + location.search);
  }
  return res;
};

document.addEventListener('click', async (event) => {
  if (!event.target.closest('#logout')) return;
  await originalFetch('/api/auth/logout', { method: 'POST' });
  location.href = '/login.html';
});

const ICONS = {
  logout: '<path d="M9 21H5a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2h4"/><polyline points="16 17 21 12 16 7"/><line x1="21" y1="12" x2="9" y2="12"/>',
  image: '<rect x="3" y="3" width="18" height="18" rx="2" ry="2"/><circle cx="8.5" cy="8.5" r="1.5"/><polyline points="21 15 16 10 5 21"/>',
  pencil: '<path d="M17 3a2.828 2.828 0 1 1 4 4L7.5 20.5 2 22l1.5-5.5L17 3z"/>',
  music: '<path d="M9 18V5l12-2v13"/><circle cx="6" cy="18" r="3"/><circle cx="18" cy="16" r="3"/>',
  upload: '<path d="M21 15v4a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2v-4"/><polyline points="17 8 12 3 7 8"/><line x1="12" y1="3" x2="12" y2="15"/>',
  search: '<circle cx="11" cy="11" r="8"/><line x1="21" y1="21" x2="16.65" y2="16.65"/>',
  trash: '<polyline points="3 6 5 6 21 6"/><path d="M19 6l-1 14a2 2 0 0 1-2 2H8a2 2 0 0 1-2-2L5 6"/><path d="M10 11v6"/><path d="M14 11v6"/><path d="M9 6V4a1 1 0 0 1 1-1h4a1 1 0 0 1 1 1v2"/>',
  x: '<line x1="18" y1="6" x2="6" y2="18"/><line x1="6" y1="6" x2="18" y2="18"/>',
  menu: '<line x1="3" y1="12" x2="21" y2="12"/><line x1="3" y1="6" x2="21" y2="6"/><line x1="3" y1="18" x2="21" y2="18"/>',
  play: '<polygon points="6 3 20 12 6 21 6 3"/>',
  pause: '<rect x="6" y="4" width="4" height="16"/><rect x="14" y="4" width="4" height="16"/>',
  cloud: '<path d="M18 10h-1.26A8 8 0 1 0 9 20h9a5 5 0 0 0 0-10z"/>',
  chart: '<line x1="18" y1="20" x2="18" y2="10"/><line x1="12" y1="20" x2="12" y2="4"/><line x1="6" y1="20" x2="6" y2="14"/>',
};

const PAGES = {
  Image: {
    href: 'anh.html',
    label: 'Ảnh',
    noun: 'ảnh',
    icon: 'image',
    accept: '.jpg,.jpeg,.png,.webp',
    layout: 'masonry',
  },
  Drawing: {
    href: 'tranh-ve.html',
    label: 'Tranh vẽ',
    noun: 'tranh vẽ',
    icon: 'pencil',
    accept: '.jpg,.jpeg,.png,.webp',
    layout: 'grid',
  },
  Music: {
    href: 'nhac.html',
    label: 'Nhạc',
    noun: 'bài nhạc',
    icon: 'music',
    accept: '.mp4,.mp3,.wav,.m4a',
    layout: 'tracks',
  },
};

function icon(name, size = 20) {
  return `<svg class="icon" width="${size}" height="${size}" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true">${ICONS[name]}</svg>`;
}

function extensionsLabel(accept) {
  return accept.split(',').map((ext) => ext.slice(1)).join(', ');
}

function buildLayout(type) {
  const page = PAGES[type];

  const nav = Object.entries(PAGES)
    .map(([key, p]) => {
      const active = key === type ? ' active' : '';
      return `<a class="nav-link${active}" href="${p.href}">${icon(p.icon)}<span>${p.label}</span></a>`;
    })
    .join('');

  const notesField =
    type === 'Music'
      ? `<label class="field">Lời bài hát hoặc ý đồ sáng tác
           <textarea name="notes" rows="3" maxlength="5000"></textarea>
         </label>`
      : '';

  document.getElementById('app').innerHTML = `
    <aside class="sidebar" id="sidebar">
      <div class="brand">
        <span class="brand-mark">CV</span>
        <span class="brand-name">CreativeVault</span>
      </div>
      <nav class="nav">${nav}</nav>
      <p class="sidebar-note">Kho lưu trữ cá nhân cho ảnh, tranh vẽ và nhạc tự sáng tác.</p>
      <button class="nav-link logout-btn" id="logout" type="button">${icon('logout')}<span>Đăng xuất</span></button>
    </aside>
    <div class="scrim" id="scrim"></div>

    <div class="main">
      <header class="topbar">
        <button class="icon-btn menu-btn" id="menu-btn" type="button" aria-label="Mở menu">${icon('menu')}</button>
        <div class="page-title">
          <h1>${page.label}</h1>
          <span class="count" id="count">Đang tải...</span>
        </div>
        <label class="search">
          ${icon('search', 18)}
          <input id="search" type="search" placeholder="Tìm theo tiêu đề...">
        </label>
        <button class="btn primary" id="open-upload" type="button">
          ${icon('upload', 18)}<span>Tải lên</span>
        </button>
      </header>

      <main class="content">
        <div id="gallery" class="gallery ${page.layout}"></div>
        <div id="empty" class="empty" hidden>
          <span class="empty-icon">${icon(page.icon, 36)}</span>
          <h2 id="empty-title"></h2>
          <p id="empty-text"></p>
        </div>
      </main>
    </div>

    <dialog id="upload-dialog" class="dialog">
      <form id="upload-form">
        <div class="dialog-head">
          <h2>Tải lên ${page.noun}</h2>
          <button type="button" class="icon-btn" id="close-upload" aria-label="Đóng">${icon('x')}</button>
        </div>
        <input type="hidden" name="type" value="${type}">
        <label class="dropzone" id="dropzone">
          ${icon('cloud', 34)}
          <strong id="drop-title">Kéo thả tệp vào đây</strong>
          <span id="drop-hint">hoặc bấm để chọn (${extensionsLabel(page.accept)})</span>
          <input type="file" name="file" id="file" accept="${page.accept}" required>
        </label>
        <label class="field">Tiêu đề
          <input name="title" id="title" required maxlength="200">
        </label>
        <label class="field">Mô tả
          <textarea name="description" rows="2" maxlength="1000"></textarea>
        </label>
        ${notesField}
        <p class="form-error" id="upload-error" role="alert" hidden></p>
        <div class="dialog-actions">
          <button type="button" class="btn" id="cancel-upload">Huỷ</button>
          <button type="submit" class="btn primary" id="submit-btn">Tải lên</button>
        </div>
      </form>
    </dialog>

    <dialog id="lightbox" class="lightbox">
      <button type="button" class="icon-btn lightbox-close" id="close-lightbox" aria-label="Đóng">${icon('x')}</button>
      <img id="lightbox-img" alt="">
      <p id="lightbox-caption"></p>
    </dialog>

    <div id="toast" class="toast" role="status"></div>
  `;
}
