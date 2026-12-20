const form = document.getElementById('login-form');
const usernameInput = document.getElementById('username');
const passwordInput = document.getElementById('password');
const errorBox = document.getElementById('login-error');
const button = document.getElementById('login-btn');

// Chỉ cho quay về một đường dẫn trong chính trang web này (không cho chuyển sang trang khác).
function nextUrl() {
  const next = new URLSearchParams(location.search).get('next') || '';
  const safe = next.startsWith('/') && !next.startsWith('//') && !next.startsWith('/\\');
  return safe && !next.startsWith('/login.html') ? next : '/anh.html';
}

function showError(message) {
  errorBox.textContent = message;
  errorBox.hidden = false;
}

// Đã đăng nhập từ trước thì vào thẳng.
fetch('/api/auth/me')
  .then((res) => { if (res.ok) location.replace(nextUrl()); })
  .catch(() => {});

form.addEventListener('submit', async (event) => {
  event.preventDefault();
  errorBox.hidden = true;

  const username = usernameInput.value.trim();
  const password = passwordInput.value;
  if (!username || !password) {
    showError('Nhập tên đăng nhập và mật khẩu.');
    return;
  }

  button.disabled = true;
  button.textContent = 'Đang đăng nhập...';
  try {
    const res = await fetch('/api/auth/login', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ username, password }),
    });
    if (res.ok) {
      location.replace(nextUrl());
      return;
    }
    let message = `Lỗi ${res.status}`;
    try {
      const body = await res.json();
      if (body && body.error) message = body.error;
    } catch {
      // không phải JSON, giữ thông báo mặc định
    }
    showError(message);
    passwordInput.select();
  } catch {
    showError('Không kết nối được máy chủ.');
  }
  button.disabled = false;
  button.textContent = 'Đăng nhập';
});