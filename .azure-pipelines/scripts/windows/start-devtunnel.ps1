param(
    [Parameter(Mandatory)]
    [string]$TunnelName,

    [string]$TempDirectory
)

if (-not $TempDirectory) {
    $TempDirectory = [System.IO.Path]::GetTempPath()
}

$ErrorActionPreference = 'Stop'
$cliDirectory = Join-Path $TempDirectory 'vscode-tunnel'
$null = New-Item -ItemType Directory -Path $cliDirectory -Force

$arch = [System.Runtime.InteropServices.RuntimeInformation]::OSArchitecture
switch ($arch) {
    "X64" { $os = "cli-win32-x64"; break; }
    "Arm64" { $os = "cli-win32-arm64"; break; }
    default { throw "Unsupported architecture: $arch"; }
}

$archive = Join-Path $cliDirectory 'vscode-cli.zip'
Invoke-WebRequest -UseBasicParsing `
    -Uri "https://code.visualstudio.com/sha/download?build=stable&os=$os" `
    -OutFile $archive

Expand-Archive -LiteralPath $archive -DestinationPath $cliDirectory -Force

$code = Join-Path $cliDirectory 'code.exe'
$cliData = Join-Path $cliDirectory 'data'

& $code --cli-data-dir $cliData tunnel user login --provider github
if ($LASTEXITCODE -ne 0) {
    throw "VS Code tunnel login failed with exit code $LASTEXITCODE"
}

& $code --cli-data-dir $cliData tunnel --accept-server-license-terms --name "$TunnelName"

if ($LASTEXITCODE -ne 0) {
    throw "VS Code tunnel failed with exit code $LASTEXITCODE"
}
