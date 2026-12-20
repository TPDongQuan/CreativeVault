from fastapi import FastAPI, File, HTTPException, UploadFile
import image_enhance
import llm_review

from fastapi.responses import Response
from pydantic import BaseModel

import audio_analyze
import image_enhance
import llm_review

app = FastAPI()

@app.get("/health")
def health():
    return {"status": "ok"}

MAX_IMAGE_BYTES = 25 * 1024 * 1024


@app.post("/enhance-image")
def enhance_image(file: UploadFile = File(...), mode: str = "photo"):
    """Nhận một ảnh, trả về ảnh JPEG đã làm rõ. mode là "photo" hoặc "drawing"."""
    data = file.file.read()
    if not data:
        raise HTTPException(status_code=400, detail="Tệp ảnh trống.")
    if len(data) > MAX_IMAGE_BYTES:
        raise HTTPException(status_code=413, detail="Ảnh quá lớn (tối đa 25 MB).")
    try:
        result = image_enhance.enhance(data, mode)
    except ValueError as err:
        raise HTTPException(status_code=400, detail=str(err))
    return Response(content=result, media_type="image/jpeg")

MAX_AUDIO_BYTES = 60 * 1024 * 1024


@app.post("/analyze-audio")
def analyze_audio(file: UploadFile = File(...)):
    """Nhận một tệp nhạc (mp4, mp3, wav, m4a), trả về JSON số liệu: tempo, tông, độ to, độ sáng..."""
    data = file.file.read()
    if not data:
        raise HTTPException(status_code=400, detail="Tệp nhạc trống.")
    if len(data) > MAX_AUDIO_BYTES:
        raise HTTPException(status_code=413, detail="Tệp nhạc quá lớn (tối đa 60 MB).")
    try:
        return audio_analyze.analyze(data, file.filename or "")
    except audio_analyze.AudioError as err:
        raise HTTPException(status_code=400, detail=str(err))
    except audio_analyze.ToolMissingError as err:
        raise HTTPException(status_code=500, detail=str(err))

class ReviewRequest(BaseModel):
    title: str = ""
    notes: str | None = None
    analysis: dict


@app.post("/review-music")
def review_music(body: ReviewRequest):
    """Nhận số liệu phân tích của một bài nhạc, nhờ LLM viết nhận xét. Trả về {"text", "model"}."""
    try:
        return llm_review.review(body.title, body.notes, body.analysis)
    except llm_review.ReviewError as err:
        raise HTTPException(status_code=err.status, detail=str(err))