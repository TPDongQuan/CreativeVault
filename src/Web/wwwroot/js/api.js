const api = {
  async list(type) {
    const url = type ? `/api/media?type=${encodeURIComponent(type)}` : '/api/media';
    const res = await fetch(url);
    if (!res.ok) throw new Error(await errorText(res));
    return res.json();
  },

  async upload(formData) {
    const res = await fetch('/api/media', { method: 'POST', body: formData });
    if (!res.ok) throw new Error(await errorText(res));
    return res.json();
  },

  async remove(id) {
    const res = await fetch(`/api/media/${id}`, { method: 'DELETE' });
    if (!res.ok) throw new Error(await errorText(res));
  },
};

async function errorText(res) {
  try {
    const body = await res.json();
    if (body && body.error) return body.error;
  } catch {
    // body is not JSON, fall through
  }
  return `Lỗi ${res.status}`;
}
