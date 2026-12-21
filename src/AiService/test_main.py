"""Kiểm tra nhanh dịch vụ AI: khoá X-API-Key, làm rõ ảnh, phân tích nhạc, nhận xét nhạc.

Chạy trong thư mục src/AiService:  python -m pytest -q test_main.py
Không gọi mạng và không cần tệp .env (cài đặt được giả lập trong từng bài kiểm tra).
"""

import array
import io
import math
import wave

import cv2
import numpy as np
import pytest
from fastapi.testclient import TestClient

import main

KEY = "khoa-thu-nghiem"
client = TestClient(main.app)


@pytest.fixture
def settings(monkeypatch):
    """Giả lập cài đặt: settings(AISERVICE_API_KEY="...") thay cho biến môi trường và tệp .env."""

    def apply(**values):
        monkeypatch.setattr(main.llm_review, "setting", lambda name: values.get(name, ""))

    return apply


def png_bytes() -> bytes:
    x = np.tile(np.linspace(0, 255, 96, dtype=np.uint8), (64, 1))
    img = cv2.merge([x, x[::-1], np.full_like(x, 120)])
    ok, buf = cv2.imencode(".png", img)
    assert ok
    return buf.tobytes()


def click_track_wav(seconds: int, bpm: int = 120) -> bytes:
    """Nhạc thử: tiếng bíp 440 Hz mỗi nhịp."""
    rate = 22050
    beat = int(rate * 60 / bpm)
    frames = array.array("h")
    for i in range(rate * seconds):
        in_beat = i % beat
        frames.append(int(12000 * math.sin(2 * math.pi * 440 * i / rate)) if in_beat < 1500 else 0)
    buf = io.BytesIO()
    with wave.open(buf, "wb") as w:
        w.setnchannels(1)
        w.setsampwidth(2)
        w.setframerate(rate)
        w.writeframes(frames.tobytes())
    return buf.getvalue()


# ---------- khoá X-API-Key ----------


def test_health_and_docs_are_open_without_key(settings):
    settings(AISERVICE_API_KEY=KEY)
    assert client.get("/health").json() == {"status": "ok"}
    assert client.get("/openapi.json").status_code == 200


def test_missing_key_header_is_rejected(settings):
    settings(AISERVICE_API_KEY=KEY)
    assert client.post("/review-music", json={}).status_code == 401


def test_wrong_key_is_rejected(settings):
    settings(AISERVICE_API_KEY=KEY)
    res = client.post("/review-music", json={}, headers={"X-API-Key": "sai"})
    assert res.status_code == 401


def test_service_without_configured_key_refuses_everything(settings):
    settings()
    res = client.post("/review-music", json={}, headers={"X-API-Key": KEY})
    assert res.status_code == 503
    assert "AISERVICE_API_KEY" in res.json()["detail"]


# ---------- làm rõ ảnh ----------


@pytest.mark.parametrize("mode", ["photo", "drawing"])
def test_enhance_image_returns_jpeg(settings, mode):
    settings(AISERVICE_API_KEY=KEY)
    res = client.post(
        f"/enhance-image?mode={mode}",
        files={"file": ("a.png", png_bytes(), "image/png")},
        headers={"X-API-Key": KEY},
    )
    assert res.status_code == 200
    assert res.headers["content-type"] == "image/jpeg"
    assert res.content[:3] == b"\xff\xd8\xff"


def test_enhance_image_rejects_non_image(settings):
    settings(AISERVICE_API_KEY=KEY)
    res = client.post(
        "/enhance-image",
        files={"file": ("a.jpg", b"day khong phai anh", "image/jpeg")},
        headers={"X-API-Key": KEY},
    )
    assert res.status_code == 400


def test_enhance_image_rejects_empty_file(settings):
    settings(AISERVICE_API_KEY=KEY)
    res = client.post("/enhance-image", files={"file": ("a.jpg", b"", "image/jpeg")}, headers={"X-API-Key": KEY})
    assert res.status_code == 400


# ---------- phân tích nhạc (cần ffmpeg) ----------


def test_analyze_audio_returns_numbers(settings):
    settings(AISERVICE_API_KEY=KEY)
    res = client.post(
        "/analyze-audio",
        files={"file": ("beep.wav", click_track_wav(12), "audio/wav")},
        headers={"X-API-Key": KEY},
    )
    assert res.status_code == 200
    data = res.json()
    assert abs(data["durationSec"] - 12) < 1
    assert data["tempoBpm"] > 0


def test_analyze_audio_rejects_too_short_track(settings):
    settings(AISERVICE_API_KEY=KEY)
    res = client.post(
        "/analyze-audio",
        files={"file": ("short.wav", click_track_wav(1), "audio/wav")},
        headers={"X-API-Key": KEY},
    )
    assert res.status_code == 400


def test_analyze_audio_rejects_garbage(settings):
    settings(AISERVICE_API_KEY=KEY)
    res = client.post(
        "/analyze-audio",
        files={"file": ("x.mp3", b"day khong phai nhac" * 50, "audio/mpeg")},
        headers={"X-API-Key": KEY},
    )
    assert res.status_code == 400


# ---------- nhận xét nhạc (không gọi mạng) ----------


def test_review_rejects_invalid_analysis(settings):
    settings(AISERVICE_API_KEY=KEY)
    res = client.post("/review-music", json={"analysis": {}}, headers={"X-API-Key": KEY})
    assert res.status_code == 400


def test_review_without_openrouter_key_gives_clear_error(settings):
    settings(AISERVICE_API_KEY=KEY)
    res = client.post("/review-music", json={"analysis": {"tempoBpm": 120}}, headers={"X-API-Key": KEY})
    assert res.status_code == 503
    assert "OPENROUTER_API_KEY" in res.json()["detail"]