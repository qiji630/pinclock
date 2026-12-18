# PinClock one-click installer for Windows PowerShell.
# Downloads the already-built PinClock.exe (no build tools needed), installs it
# under %LOCALAPPDATA%\Programs\PinClock, creates a desktop shortcut and starts it.
# Run with:
#   powershell -NoProfile -ExecutionPolicy Bypass -Command "irm https://cdn.jsdelivr.net/gh/qiji630/pinclock@main/install.ps1 | iex"

$ErrorActionPreference = 'Stop'
try {
    [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
} catch { }

$dest = Join-Path $env:LOCALAPPDATA 'Programs\PinClock'
$exe = Join-Path $dest 'PinClock.exe'
$urls = @(
    'https://cdn.jsdelivr.net/gh/qiji630/pinclock@main/PinClock.exe',
    'https://raw.githubusercontent.com/qiji630/pinclock/main/PinClock.exe',
    'https://github.com/qiji630/pinclock/raw/main/PinClock.exe'
)

$tmp = Join-Path $env:TEMP ('PinClock-download-' + [guid]::NewGuid().ToString('N') + '.exe')
$downloaded = $false
$lastError = ''
foreach ($url in $urls) {
    try {
        Write-Host ('Downloading PinClock.exe from ' + $url + ' ...')
        Invoke-WebRequest -Uri $url -OutFile $tmp -UseBasicParsing -TimeoutSec 60
        if ((Test-Path -LiteralPath $tmp) -and ((Get-Item -LiteralPath $tmp).Length -gt 50000)) {
            $downloaded = $true
            break
        }
    } catch {
        $lastError = $_.Exception.Message
    }
}
if (-not $downloaded) {
    throw ('PinClock download failed. Check your network or VPN and try again. Last error: ' + $lastError)
}

New-Item -ItemType Directory -Force -Path $dest | Out-Null
Get-Process -Name PinClock -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 350
Copy-Item -LiteralPath $tmp -Destination $exe -Force
Remove-Item -LiteralPath $tmp -Force -ErrorAction SilentlyContinue
Unblock-File -LiteralPath $exe -ErrorAction SilentlyContinue

$ws = New-Object -ComObject WScript.Shell
$lnk = Join-Path ([Environment]::GetFolderPath('Desktop')) 'PinClock.lnk'
$sc = $ws.CreateShortcut($lnk)
$sc.TargetPath = $exe
$sc.WorkingDirectory = $dest
$sc.IconLocation = ($exe + ',0')
$sc.Description = 'PinClock desktop clock'
$sc.Save()

Start-Process -FilePath $exe
Write-Host ''
Write-Host 'PinClock installed and started.'
Write-Host ('  Program : ' + $exe)
Write-Host ('  Shortcut: ' + $lnk)
Write-Host '  Tray menu: right-click the PinClock icon in the notification area.'
