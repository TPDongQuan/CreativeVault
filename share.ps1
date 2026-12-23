# Run CreativeVault so other computers on the same Wi-Fi can open it.
# Use:  powershell -ExecutionPolicy Bypass -File .\share.ps1
# It turns sharing on for this run only, prints the addresses to give people, then starts dev.ps1.
Set-Location $PSScriptRoot
$env:CreativeVault__Share = "1"

Write-Host ""
Write-Host "Give one of these addresses to people on the same Wi-Fi (pick the Wi-Fi or Ethernet one):"
Get-NetIPAddress -AddressFamily IPv4 |
    Where-Object { $_.IPAddress -match '^(192\.168\.|10\.|172\.(1[6-9]|2[0-9]|3[01])\.)' } |
    ForEach-Object { Write-Host ("  http://{0}:5000   ({1})" -f $_.IPAddress, $_.InterfaceAlias) }
Write-Host "Press Ctrl+C to stop sharing."
Write-Host ""

& "$PSScriptRoot\dev.ps1"