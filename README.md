# CreativeVault

Personal website to store photos, hand-drawn artwork and original music, with AI help:
image enhancement (OpenCV) and music feedback (audio features + LLM).

## Architecture
- `src/Web`: ASP.NET Core (C#). Serves html/css/js, REST API, talks to Blob Storage and DB.
- `src/AiService`: Python FastAPI. Only called by `Web`, never by the browser.
- Storage: Azure Blob Storage (files), SQLite in dev / Azure SQL in prod (metadata).

## Data model: MediaItem
| Field | Notes |
|---|---|
| Id | Guid |
| Type | Image, Drawing, Music |
| Title, Description | Text |
| OriginalBlob | Blob name of the uploaded file |
| EnhancedBlob | Nullable. Enhanced image, saved as a new blob |
| ContentType, SizeBytes | From upload |
| Notes | Lyrics or composer intent (music only) |
| AnalysisJson | Nullable. AI review, see below |
| Status | Ready, Processing, Failed |
| CreatedAt | UTC |

## Web API
| Route | Input | Output |
|---|---|---|
| POST /api/media | multipart: file, title, description, type, notes | MediaItem |
| GET /api/media?type= | none | MediaItem[] |
| GET /api/media/{id} | none | MediaItem + fileUrl + enhancedUrl |
| DELETE /api/media/{id} | none | 204 |
| POST /api/media/{id}/enhance | JSON flags: deskew, shadow, contrast, denoise, sharpen, upscale | enhancedUrl |
| POST /api/media/{id}/analyze | none | AnalysisJson |

## AI service API (header `X-API-Key` required except /health)
| Route | Input | Output |
|---|---|---|
| GET /health | none | {"status":"ok"} |
| POST /enhance-image | multipart: file, options (JSON) | image bytes |
| POST /analyze-audio | multipart: file, notes | AnalysisJson |

## AnalysisJson
```json
{
  "summary": "string",
  "strengths": ["string"],
  "issues": ["string"],
  "suggestions": ["string"],
  "scores": { "mix": 0, "rhythm": 0, "structure": 0, "dynamics": 0 },
  "features": {
    "durationSec": 0, "bpm": 0, "key": "A minor",
    "lufs": 0, "peakDb": 0, "dynamicRangeDb": 0
  }
}
```

## Limits
- Image: jpg, png, webp, max 20 MB. Music: mp4, mp3, wav, m4a, max 50 MB.
- Originals are never overwritten.

## Run locally
Requires .NET 10 SDK, Python 3.12, ffmpeg, Azure CLI.
- AI service: `cd src/AiService`, create `.venv`, `pip install -r requirements.txt`, `uvicorn main:app --port 8000 --reload`
- Web: `cd src/Web`, `dotnet run --urls http://localhost:5000`