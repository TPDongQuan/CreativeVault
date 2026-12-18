"""Phân tích file nhạc bằng ffmpeg và librosa.

Kết quả là một dict các số liệu đo được. Dict này được lưu thành JSON trong cơ sở dữ liệu
và (ở phần B) gửi cho LLM để viết nhận xét.

Quy trình:
1. ffmpeg đo độ to chuẩn (LUFS, LRA, đỉnh) trên file gốc, giữ nguyên stereo.
2. ffmpeg giải mã sang WAV mono 22 050 Hz. Cách này đọc được mọi định dạng (mp4, mp3, wav, m4a).
3. librosa đo nhịp độ, tông, độ sáng âm sắc, mật độ nốt và đường cong năng lượng.
"""

import logging
import re
import subprocess
import tempfile
from pathlib import Path

import numpy as np

log = logging.getLogger("uvicorn.error")

SAMPLE_RATE = 22050
FRAME_HOP = 512        # bước nhảy khi đo độ sáng và độ to
ONSET_HOP = 256        # bước nhảy nhỏ hơn cho nhịp, để tempo chính xác hơn
MAX_SECONDS = 600      # chỉ phân tích 10 phút đầu của bài
MIN_SECONDS = 3        # ngắn hơn thì số liệu không đáng tin
CURVE_POINTS = 60      # số điểm của đường cong năng lượng
FFMPEG_TIMEOUT = 240   # giây

NOTES = ["C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B"]
# Hồ sơ tông Krumhansl-Kessler: độ "hợp" của 12 nốt với một tông trưởng hoặc thứ (bắt đầu từ nốt chủ).
MAJOR_PROFILE = np.array([6.35, 2.23, 3.48, 2.33, 4.38, 4.09, 2.52, 5.19, 2.39, 3.66, 2.29, 2.88])
MINOR_PROFILE = np.array([6.33, 2.68, 3.52, 5.38, 2.60, 3.53, 2.54, 4.75, 3.98, 2.69, 3.34, 3.17])


class AudioError(Exception):
    """Tệp âm thanh không đọc hoặc không phân tích được (lỗi do tệp)."""


class ToolMissingError(Exception):
    """Máy thiếu công cụ cần cài (ffmpeg hoặc librosa)."""


def run_ffmpeg(args: list[str]) -> str:
    """Chạy ffmpeg, trả về nội dung stderr (ffmpeg ghi thông tin vào đó)."""
    cmd = ["ffmpeg", "-hide_banner", "-nostdin", "-nostats", *args]
    try:
        proc = subprocess.run(
            cmd, capture_output=True, text=True, encoding="utf-8", errors="replace", timeout=FFMPEG_TIMEOUT
        )
    except FileNotFoundError as err:
        raise ToolMissingError("Không tìm thấy ffmpeg. Hãy cài ffmpeg và thêm vào PATH.") from err
    except subprocess.TimeoutExpired as err:
        raise AudioError("Xử lý âm thanh quá lâu. Hãy thử tệp ngắn hơn.") from err
    if proc.returncode != 0:
        log.warning("ffmpeg lỗi %s: %s", proc.returncode, proc.stderr[-400:])
        raise AudioError("Không đọc được âm thanh. Hãy dùng tệp .mp4, .mp3, .wav hoặc .m4a hợp lệ.")
    return proc.stderr


def parse_duration(stderr: str) -> float | None:
    """Đọc thời lượng của cả tệp từ dòng "Duration: 00:03:07.42" của ffmpeg."""
    match = re.search(r"Duration:\s*(\d+):(\d+):(\d+(?:\.\d+)?)", stderr)
    if not match:
        return None
    hours, minutes, seconds = match.groups()
    return int(hours) * 3600 + int(minutes) * 60 + float(seconds)


def measure_loudness(src: Path) -> dict:
    """Độ to theo chuẩn EBU R128: độ to tổng (LUFS), biên độ động (LU), đỉnh thật (dBTP)."""
    stderr = run_ffmpeg(
        ["-i", str(src), "-t", str(MAX_SECONDS), "-vn", "-af", "ebur128=peak=true", "-f", "null", "-"]
    )
    # Bảng tổng kết nằm ở cuối, sau chữ "Summary:". Phần trước đó là nhật ký từng khung.
    summary = stderr[stderr.rfind("Summary:"):] if "Summary:" in stderr else ""

    def grab(label: str, unit: str) -> float | None:
        match = re.search(rf"^\s*{label}:\s*(-?inf|-?\d+(?:\.\d+)?)\s*{unit}", summary, re.MULTILINE)
        if match is None or "inf" in match.group(1):
            return None
        return float(match.group(1))

    return {
        "duration": parse_duration(stderr),
        "lufs": grab("I", "LUFS"),
        "lra": grab("LRA", "LU"),
        "peak": grab("Peak", "dBFS"),
    }


def decode_mono(src: Path, dst: Path) -> None:
    run_ffmpeg(
        ["-y", "-i", str(src), "-t", str(MAX_SECONDS), "-vn", "-ac", "1", "-ar", str(SAMPLE_RATE),
         "-c:a", "pcm_s16le", str(dst)]
    )


def estimate_key(librosa, y: np.ndarray) -> dict:
    """Đoán tông bằng cách so 12 nốt trung bình của bài với hồ sơ 24 tông (12 trưởng, 12 thứ)."""
    chroma = librosa.feature.chroma_stft(y=y, sr=SAMPLE_RATE, n_fft=4096, hop_length=2048)
    profile = chroma.mean(axis=1)

    scores = []
    for mode, reference in (("major", MAJOR_PROFILE), ("minor", MINOR_PROFILE)):
        for shift in range(12):
            corr = float(np.corrcoef(profile, np.roll(reference, shift))[0, 1])
            scores.append((corr, NOTES[shift], mode))
    scores.sort(reverse=True)

    best, second = scores[0], scores[1]
    return {
        "key": best[1],
        "mode": best[2],
        "keyConfidence": round(max(0.0, best[0]), 2),
        "keyAlternative": {"key": second[1], "mode": second[2], "gap": round(best[0] - second[0], 3)},
    }


def energy_curve(y: np.ndarray) -> list[float]:
    """Chia bài thành CURVE_POINTS đoạn bằng nhau, mỗi đoạn một giá trị độ to (dB, 0 là to nhất có thể)."""
    values = []
    for chunk in np.array_split(y, CURVE_POINTS):
        rms = float(np.sqrt(np.mean(np.square(chunk)))) if len(chunk) else 0.0
        values.append(round(20 * np.log10(max(rms, 1e-5)), 1))
    return values


def brightness_label(centroid_hz: float) -> str:
    if centroid_hz < 1800:
        return "warm"       # ấm, nhiều âm trầm
    if centroid_hz < 3200:
        return "balanced"   # cân bằng
    return "bright"         # sáng, nhiều âm bổng


def measure_signal(y: np.ndarray, loud: dict) -> dict:
    import librosa  # nạp muộn vì librosa mất vài giây để khởi động

    analyzed = len(y) / SAMPLE_RATE

    onset_env = librosa.onset.onset_strength(y=y, sr=SAMPLE_RATE, hop_length=ONSET_HOP)
    tempo, _ = librosa.beat.beat_track(onset_envelope=onset_env, sr=SAMPLE_RATE, hop_length=ONSET_HOP)
    tempo = float(np.atleast_1d(tempo)[0])
    onsets = librosa.onset.onset_detect(onset_envelope=onset_env, sr=SAMPLE_RATE, hop_length=ONSET_HOP)

    # Độ sáng âm sắc: trọng tâm phổ (Hz). Chỉ tính các khung có tiếng, bỏ khung im lặng.
    centroid = librosa.feature.spectral_centroid(y=y, sr=SAMPLE_RATE, n_fft=2048, hop_length=FRAME_HOP)[0]
    rms = librosa.feature.rms(y=y, frame_length=2048, hop_length=FRAME_HOP)[0]
    frames = min(len(centroid), len(rms))
    active = rms[:frames] > rms[:frames].max() * 0.01
    centroid_hz = float(np.mean(centroid[:frames][active])) if active.any() else float(np.mean(centroid))

    result = {
        "version": 1,
        "durationSec": round(loud["duration"] or analyzed, 1),
        "analyzedSec": round(analyzed, 1),
        "tempoBpm": round(tempo, 1) if tempo > 0 else None,
        **estimate_key(librosa, y),
        "loudness": {
            "integratedLufs": loud["lufs"],
            "rangeLu": loud["lra"],
            "truePeakDb": loud["peak"],
        },
        "brightness": {"centroidHz": int(round(centroid_hz)), "label": brightness_label(centroid_hz)},
        "rhythm": {"onsetsPerSec": round(len(onsets) / analyzed, 2)},
        "energyCurve": energy_curve(y),
    }
    return result


def analyze(data: bytes, filename: str = "") -> dict:
    """Bytes của file nhạc -> dict số liệu. Ném AudioError nếu tệp không dùng được."""
    try:
        import librosa  # noqa: F401  (kiểm tra sớm để báo lỗi dễ hiểu)
        import soundfile
    except ImportError as err:
        raise ToolMissingError("Thiếu thư viện librosa. Chạy: pip install -r requirements.txt") from err

    extension = re.sub(r"[^a-z0-9]", "", Path(filename).suffix.lower())[:5] or "bin"

    with tempfile.TemporaryDirectory(ignore_cleanup_errors=True) as tmp:
        src = Path(tmp) / f"input.{extension}"
        src.write_bytes(data)  # ghi ra tệp vì mp4 cần đọc tới lui, không đọc được từ luồng

        loud = measure_loudness(src)
        wav = Path(tmp) / "decoded.wav"
        decode_mono(src, wav)
        y, _ = soundfile.read(str(wav), dtype="float32")

    if len(y) < MIN_SECONDS * SAMPLE_RATE:
        raise AudioError(f"Bản nhạc quá ngắn (cần ít nhất {MIN_SECONDS} giây).")
    if float(np.max(np.abs(y))) < 1e-4:
        raise AudioError("Tệp gần như im lặng, không có gì để phân tích.")

    return measure_signal(y, loud)