# CreativeVault

A small personal website for storing photos, hand-drawn art and self-composed music, with AI helpers.
It runs on my own machine. Each person has their own account and only sees their own files.

- **Photos and drawings:** upload, browse, zoom, and sharpen them with an OpenCV-based enhancer (separate modes for photos and pencil or ink drawings).
- **Music:** upload mp3, wav, m4a or mp4. The app measures tempo, key, loudness and brightness, then asks an LLM to write feedback from those numbers.
- **Safe by default:** login, upload limits, and a shared key between the two services (see [Security](#security)).

## How it works

```mermaid
flowchart LR
  B["Browser<br/>HTML, CSS, JavaScript"] --> W["ASP.NET Core 10<br/>minimal APIs"]
  W --> D[("SQLite")]
  W --> F[("Local disk<br/>uploads folder")]
  W -- "X-API-Key" --> P["FastAPI service<br/>OpenCV, ffmpeg, librosa"]
  P --> O["OpenRouter<br/>LLM review"]
```

| Part | Technology | Job |
|---|---|---|
| `src/Web` | ASP.NET Core 10 (C#), EF Core, SQLite | Pages, REST APIs, login, upload checks, file storage |
| `src/Web/wwwroot` | Plain HTML, CSS, JavaScript | Gallery, image viewer, track page |
| `src/AiService` | Python, FastAPI | Image enhancement, audio analysis, LLM review |

Audio numbers come from ffmpeg and librosa, not from an LLM. The LLM only writes the feedback text.
By default it receives the title and the numbers. Your lyrics or notes are sent only if you tick the box on the track page.

## Run it locally

Tested on Windows with PowerShell.

**Requirements:** .NET 10 SDK, Python 3.12 or newer, and `ffmpeg` on your `PATH`.

1. **Install the Python packages**

   ```powershell
   python -m venv src\AiService\.venv
   src\AiService\.venv\Scripts\python.exe -m pip install -r src\AiService\requirements.txt
   ```

2. **Create the `.env` file** in the repository root. Copy `.env.example` to `.env` and fill it in:

   | Variable | Meaning |
   |---|---|
   | `AISERVICE_API_KEY` | A long random string. The web app and the Python service must use the same value. |
   | `OPENROUTER_API_KEY` | Optional. Needed only for the music review. Get one at openrouter.ai. |
   | `OPENROUTER_MODEL` | Optional. A model id such as one ending in `:free`. |

   You can make a random value like this:

   ```powershell
   $b = New-Object byte[] 32; [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($b); ($b | ForEach-Object { $_.ToString('x2') }) -join ''
   ```

3. **Give the same key to the web app** (stored outside the repository, in .NET user secrets):

   ```powershell
   dotnet user-secrets set "AiService:ApiKey" "<the same AISERVICE_API_KEY value>" --project src\Web
   ```

4. **Create an account.** The command asks for a user name and a password (at least 10 characters). Only a salted hash is stored. Run it again to add another person or to reset a password. There is no public sign-up page. Stop the web app first and run it inside src\Web, so it uses the same database file.

   ```powershell
      cd src\Web,    dotnet run -- --add-user,    cd ..\..
   ```

5. **Start both services:**

   ```powershell
   powershell -ExecutionPolicy Bypass -File .\dev.ps1
   ```

   Open http://localhost:5000 and sign in. The Python API docs are at http://localhost:8000/docs.

> `.env`, the database (`creativevault.db`) and the `uploads` folder are ignored by git. Never commit them.

## Security

- **Login:** accounts are stored in the database with a PBKDF2-SHA256 hash. The session cookie is HttpOnly and SameSite=Strict, and it stops working when the password is reset. Five wrong passwords from one address lock the login for 15 minutes.
- **Separate data:** every photo, drawing and song belongs to one account. The APIs and the file route only return the owner's items. Other people's items look the same as items that do not exist (404). The session cookie is HttpOnly and SameSite=Strict. Five wrong passwords from one address lock the login for 15 minutes.
- **Default deny:** every page and API needs a session, except the login page and its static files.
- **Service key:** the Python service rejects any request without the right `X-API-Key`. The web app adds the key only to requests going to the AI service.
- **Upload checks:** size, file extension, the real content of the file (its first bytes), and text length. Stored files get random names, so a file name can never become a path.
- **Usage limits:** each account has a storage limit (2 GB by default) and a daily number of tries for music analysis, image enhancing and AI reviews. All accounts also share one daily limit for AI reviews, because the free OpenRouter quota is shared. The numbers are set in configuration (see `src/Web/Services/Quota.cs`).
- **Secrets:** nothing secret is in the repository. A CI job fails if a local-only file or an OpenRouter key is committed.

| Upload limits | Photos and drawings | Music |
|---|---|---|
| Size | 25 MB | 100 MB |
| Types | jpg, jpeg, png, webp | mp3, wav, m4a, mp4 |

Free OpenRouter models have rate limits (a 429 error means: wait and retry), and free providers may log prompts.

## Tests and CI

```powershell
# Python service (needs ffmpeg)
src\AiService\.venv\Scripts\python.exe -m pip install -r src\AiService\requirements-dev.txt
cd src\AiService
.venv\Scripts\python.exe -m pytest -q test_main.py

# Web app
dotnet build src\Web\Web.csproj
```

GitHub Actions (`.github/workflows/ci.yml`) runs on every push:
1. builds the .NET app,
2. runs the Python tests (API key, image enhancement, audio analysis, review errors),
3. checks that no secrets or local-only files are tracked.

## Project layout

```
CreativeVault/
├─ src/
│  ├─ Web/            ASP.NET Core app: Endpoints, Services, Data, Models, wwwroot (front end)
│  └─ AiService/      FastAPI app: main.py, image_enhance.py, audio_analyze.py, llm_review.py, tests
├─ .github/workflows/ CI
├─ .env.example       Names of the settings the app reads
└─ dev.ps1            Starts both services for development
```
## Sharing on a home network

Run `powershell -ExecutionPolicy Bypass -File .\share.ps1` instead of `dev.ps1`. It turns on `CreativeVault__Share=1` for that run, prints the addresses (for example `http://192.168.1.20:5000`), and starts the app. People on the same Wi-Fi open that address and sign in with their own account.

One time, in an Administrator PowerShell, allow the port for the private local network only:

```powershell
New-NetFirewallRule -DisplayName "CreativeVault LAN 5000" -Direction Inbound -Protocol TCP -LocalPort 5000 -Action Allow -Profile Private -RemoteAddress LocalSubnet
```

The connection is plain HTTP, so share only on a network you trust. Do not forward the port on your router. The AI service stays on localhost.

## Status and plans

Everything runs locally: files live on disk and metadata lives in SQLite, so this version is **not ready to be hosted as it is**.
Planned for hosting on Azure: Blob Storage for files, Azure SQL for data, Key Vault for secrets, then deployment.