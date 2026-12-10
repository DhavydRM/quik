$ErrorActionPreference = "Stop"

$projectDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$csproj = Join-Path $projectDir "QuickTV.csproj"
$iss = Join-Path $projectDir "installer\QUIK_Setup.iss"

# Localiza dotnet SDK
$dotnet = "$env:LocalAppData\Microsoft\dotnet\dotnet.exe"
if (-not (Test-Path $dotnet)) {
    $dotnet = (Get-Command dotnet -ErrorAction Stop).Source
}

# Localiza Inno Setup Compiler (ISCC.exe)
$isccCandidates = @(
    "$env:LocalAppData\Programs\Inno Setup 6\ISCC.exe",
    "C:\Program Files (x86)\Inno Setup 6\ISCC.exe",
    "C:\Program Files\Inno Setup 6\ISCC.exe"
)
$iscc = $isccCandidates | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $iscc) {
    $cmd = Get-Command ISCC -ErrorAction SilentlyContinue
    if ($cmd) { $iscc = $cmd.Source }
}
if (-not $iscc) {
    throw "ISCC.exe (Inno Setup 6) não encontrado."
}

Write-Host "1/2 Publicando QuickTV (win-x64 self-contained single-file)..." -ForegroundColor Cyan
& $dotnet publish $csproj `
    -c Release `
    -r win-x64 `
    --self-contained true `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=false `
    -p:DebugType=none `
    -p:DebugSymbols=false

if ($LASTEXITCODE -ne 0) {
    throw "Falha no dotnet publish (exit code $LASTEXITCODE)."
}

Write-Host "2/2 Compilando Instalador_QUIK_Setup.exe via Inno Setup..." -ForegroundColor Cyan
& $iscc $iss

if ($LASTEXITCODE -ne 0) {
    throw "Falha no ISCC.exe (exit code $LASTEXITCODE)."
}

$installerPath = Join-Path $projectDir "Instalador_QUIK_Setup.exe"
$info = Get-Item $installerPath
Write-Host "Concluído: $($info.FullName) ($([Math]::Round($info.Length / 1MB, 2)) MB)" -ForegroundColor Green
