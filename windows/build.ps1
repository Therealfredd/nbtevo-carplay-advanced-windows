# Builds the single-file Windows app: windows\dist\CarPlayAdvanced.exe
#   powershell -ExecutionPolicy Bypass -File windows\build.ps1
# Needs the .NET SDK (6 or newer; it targets .NET Framework 4.8, which is part of Windows 10 and 11).
$ErrorActionPreference = 'Stop'
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$repo = Split-Path -Parent $here

# Files that bash, ksh or the head unit read must have Unix line endings: refuse to build otherwise.
$text = @(Get-Item (Join-Path $repo 'carplay-advanced-windows.sh')) +
        @(Get-ChildItem (Join-Path $repo 'plugin') -File | Where-Object { $_.Extension -in '.sh', '.xml', '.manifest' }) +
        @(Get-ChildItem (Join-Path $here 'scripts') -File)
$bad = @($text | Where-Object { [System.IO.File]::ReadAllBytes($_.FullName) -contains 13 })
if ($bad.Count) { throw ("Windows (CRLF) line endings in: " + ($bad.FullName -join ', ') + "`nCheck out again with: git config core.autocrlf false") }

dotnet build (Join-Path $here 'CarPlayAdvanced.csproj') -c Release -nologo -v minimal -o (Join-Path $here 'obj\out')
if ($LASTEXITCODE) { throw "dotnet build failed ($LASTEXITCODE)" }

$dist = Join-Path $here 'dist'
New-Item -ItemType Directory -Force $dist | Out-Null
Copy-Item (Join-Path $here 'obj\out\CarPlayAdvanced.exe') $dist -Force
$exe = Get-Item (Join-Path $dist 'CarPlayAdvanced.exe')
$sha = (Get-FileHash $exe.FullName -Algorithm SHA256).Hash.ToLower()
"$sha  CarPlayAdvanced.exe" | Set-Content -Encoding ascii (Join-Path $dist 'CarPlayAdvanced.exe.sha256')
Write-Host ("Built {0} ({1:N0} KB)`nSHA-256 {2}" -f $exe.FullName, ($exe.Length / 1KB), $sha)
