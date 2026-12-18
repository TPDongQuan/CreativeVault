# Chạy cả dịch vụ Python (cổng 8000) và web (cổng 5000) trong một cửa sổ.
# Nhấn Ctrl+C để dừng cả hai.
$root = $PSScriptRoot
$ai = Join-Path $root 'src\AiService'
$python = Join-Path $ai '.venv\Scripts\python.exe'

if (-not (Test-Path $python)) {
    Write-Host "Không thấy .venv trong src\AiService. Hãy tạo môi trường Python trước." -ForegroundColor Red
    exit 1
}

# Python chạy nền, log hiện chung trong cửa sổ này. Không cần Activate.ps1.
$aiProc = Start-Process -FilePath $python `
    -ArgumentList '-m', 'uvicorn', 'main:app', '--port', '8000', '--reload' `
    -WorkingDirectory $ai -NoNewWindow -PassThru

try {
    Write-Host "Web: http://localhost:5000   |   Dịch vụ Python: http://localhost:8000" -ForegroundColor Green
    dotnet run --project (Join-Path $root 'src\Web') --urls http://localhost:5000
}
finally {
    # Dừng cả cây tiến trình của uvicorn (--reload tạo thêm tiến trình con).
    if ($aiProc -and -not $aiProc.HasExited) {
        taskkill /PID $aiProc.Id /T /F | Out-Null
    }
}