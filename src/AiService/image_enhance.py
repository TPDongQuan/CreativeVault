"""Làm rõ ảnh chụp bằng OpenCV.

Hai chế độ:
- "photo":   ảnh thông thường. Cân bằng độ tương phản cục bộ (CLAHE) rồi làm nét nhẹ.
- "drawing": tranh vẽ bút chì hoặc mực trên giấy trắng, chụp bằng điện thoại.
             San phẳng ánh sáng không đều (bóng, góc tối), làm trắng nền giấy, rồi làm nét.
"""

import cv2
import numpy as np

MAX_SIDE = 4000        # ảnh lớn hơn sẽ được thu nhỏ để tránh tốn RAM
JPEG_QUALITY = 95
MODES = ("photo", "drawing")


def decode_image(data: bytes) -> np.ndarray:
    """Bytes của file ảnh -> mảng BGR. Ném ValueError nếu không đọc được."""
    buf = np.frombuffer(data, dtype=np.uint8)
    img = cv2.imdecode(buf, cv2.IMREAD_COLOR)
    if img is None:
        raise ValueError("Không đọc được ảnh. Hãy dùng tệp .jpg, .png hoặc .webp hợp lệ.")
    return img


def limit_size(img: np.ndarray) -> np.ndarray:
    h, w = img.shape[:2]
    longest = max(h, w)
    if longest <= MAX_SIDE:
        return img
    scale = MAX_SIDE / longest
    return cv2.resize(img, (round(w * scale), round(h * scale)), interpolation=cv2.INTER_AREA)


def unsharp(img: np.ndarray, amount: float = 0.6, sigma: float = 1.6) -> np.ndarray:
    """Làm nét: ảnh + amount * (ảnh - ảnh mờ)."""
    blurred = cv2.GaussianBlur(img, (0, 0), sigma)
    return cv2.addWeighted(img, 1 + amount, blurred, -amount, 0)


def enhance_photo(img: np.ndarray) -> np.ndarray:
    # CLAHE chỉ trên kênh sáng L để không làm lệch màu.
    lab = cv2.cvtColor(img, cv2.COLOR_BGR2LAB)
    l, a, b = cv2.split(lab)
    clahe = cv2.createCLAHE(clipLimit=2.0, tileGridSize=(8, 8))
    lab = cv2.merge((clahe.apply(l), a, b))
    out = cv2.cvtColor(lab, cv2.COLOR_LAB2BGR)
    return unsharp(out)


def estimate_background(channel: np.ndarray) -> np.ndarray:
    """Ước lượng màu nền giấy (đã bỏ nét vẽ) của một kênh màu.

    Làm trên bản thu nhỏ cho nhanh: dilate xoá các nét tối, rồi làm mờ để được ánh sáng mượt.
    """
    h, w = channel.shape
    work = 800 / max(h, w)
    small = cv2.resize(channel, (max(1, round(w * work)), max(1, round(h * work))), interpolation=cv2.INTER_AREA)
    kernel = cv2.getStructuringElement(cv2.MORPH_ELLIPSE, (15, 15))
    small = cv2.dilate(small, kernel)
    small = cv2.medianBlur(small, 21)
    small = cv2.GaussianBlur(small, (0, 0), 8)
    return cv2.resize(small, (w, h), interpolation=cv2.INTER_CUBIC)


def enhance_drawing(img: np.ndarray) -> np.ndarray:
    # 1. Chia cho nền giấy: ánh sáng và màu giấy bị triệt tiêu, nền thành trắng.
    channels = cv2.split(img)
    flat = []
    for ch in channels:
        bg = np.maximum(estimate_background(ch), 1)
        flat.append(cv2.divide(ch, bg, scale=255))
    out = cv2.merge(flat)

    # 2. Kéo giãn mức đen: điểm đen lấy ở phân vị 0.5% để nét vẽ đậm hơn.
    gray = cv2.cvtColor(out, cv2.COLOR_BGR2GRAY)
    low = float(np.percentile(gray, 0.5))
    if low < 200:
        table = np.clip((np.arange(256, dtype=np.float32) - low) * 255.0 / (255.0 - low), 0, 255).astype(np.uint8)
        out = cv2.LUT(out, table)

    # 3. Làm nét nhẹ cho nét vẽ.
    return unsharp(out, amount=0.8, sigma=1.2)


def enhance(data: bytes, mode: str = "photo") -> bytes:
    """Bytes ảnh gốc -> bytes ảnh JPEG đã làm rõ."""
    if mode not in MODES:
        raise ValueError(f"Chế độ không hợp lệ: {mode}. Chọn một trong: {', '.join(MODES)}.")

    img = limit_size(decode_image(data))
    out = enhance_drawing(img) if mode == "drawing" else enhance_photo(img)

    ok, encoded = cv2.imencode(".jpg", out, [cv2.IMWRITE_JPEG_QUALITY, JPEG_QUALITY])
    if not ok:
        raise ValueError("Không mã hoá được ảnh kết quả.")
    return encoded.tobytes()