<#
.SYNOPSIS
    Signs Windows files using the ESRP client (Authenticode).

.DESCRIPTION
    Generates the ESRP input and policy JSON files for the given files in a
    temporary working directory, then runs 'ESRPClient.exe sign' to sign each
    file in place.

    The script sets the following ESRP client environment variables
    automatically:
      ESRP_AUTH_CONFIG    - Path to the auth JSON file (-EsrpAuth).
      ESRP_POLICY_CONFIG  - Path to the generated policy JSON file.
      ESRP_SESSION_CONFIG - Not set; ESRP client defaults are used.

    The auth JSON refers to the Azure Pipelines system access token by
    environment variable name, so SYSTEM_ACCESSTOKEN must be set for the ESRP
    client to read.

.PARAMETER Path
    One or more files to sign.

.PARAMETER FileList
    Path to a manifest file listing the files to sign, one per line.

.PARAMETER EsrpTool
    Path to ESRPClient.exe. Defaults to the ESRP_TOOL environment variable.

.PARAMETER EsrpAuth
    Path to the ESRP auth JSON file. Defaults to the ESRP_AUTH environment
    variable.

.PARAMETER EsrpKeyCode
    Signing key code. Defaults to the ESRP_KEYCODE environment variable, or
    CP-231522 if neither is set.

.EXAMPLE
    esrpsign.ps1 C:\out\file1.exe C:\out\file2.dll

.EXAMPLE
    esrpsign.ps1 -FileList C:\out\manifest.txt
#>
[CmdletBinding(DefaultParameterSetName = 'Path')]
param (
    [Parameter(ParameterSetName = 'Path', Mandatory, Position = 0, ValueFromRemainingArguments)]
    [string[]] $Path,

    [Parameter(ParameterSetName = 'FileList', Mandatory)]
    [string] $FileList,

    [string] $EsrpTool = $env:ESRP_TOOL,
    [string] $EsrpAuth = $env:ESRP_AUTH,
    [string] $EsrpKeyCode = $env:ESRP_KEYCODE
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$InformationPreference = 'Continue'

# Build a SignRequestFiles entry that signs the given file in place.
function Get-SignRequestFile {
    param([Parameter(Mandatory)] [string] $Path)
    if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) {
        Write-Error "File not found: $Path"
    }
    $fullPath = Convert-Path -LiteralPath $Path
    Write-Information "    - $fullPath"
    return [ordered]@{
        SourceLocation      = $fullPath
        DestinationLocation = $fullPath
    }
}

function Write-JsonFile {
    param(
        [Parameter(Mandatory)] [string] $Path,
        [Parameter(Mandatory)] [System.Collections.IDictionary] $InputObject
    )
    ConvertTo-Json -InputObject $InputObject -Depth 10 |
        Set-Content -LiteralPath $Path -Encoding utf8NoBOM
}

function Show-File {
    param(
        [Parameter(Mandatory)] [string] $Title,
        [Parameter(Mandatory)] [string] $Path
    )
    Write-Information "==> ${Title}:"
    Write-Information (Get-Content -LiteralPath $Path -Raw)
}

if (-not $EsrpTool) {
    Write-Error 'ESRPClient.exe path must be set with -EsrpTool or ESRP_TOOL'
}
if (-not $EsrpAuth) {
    Write-Error 'ESRP auth JSON path must be set with -EsrpAuth or ESRP_AUTH'
}
if (-not $env:SYSTEM_ACCESSTOKEN) {
    Write-Error 'SYSTEM_ACCESSTOKEN environment variable must be set'
}

# Check for an overridden key code, otherwise use Microsoft Third-Party/OSS.
if (-not $EsrpKeyCode) {
    $EsrpKeyCode = 'CP-231522'
}
if ($EsrpKeyCode -cnotmatch '\A[A-Za-z0-9._-]+\z') {
    Write-Error "Invalid ESRP keycode: $EsrpKeyCode"
}

# Create the work dir; remove it and the ESRP client configuration on exit.
$workDir = Join-Path ([System.IO.Path]::GetTempPath()) ([System.IO.Path]::GetRandomFileName())
New-Item -ItemType Directory -Path $workDir | Out-Null
try {
    if ($FileList) {
        if (-not (Test-Path -LiteralPath $FileList -PathType Leaf)) {
            Write-Error "File list not found: $FileList"
        }
        $files = @(Get-Content -LiteralPath $FileList)
    } else {
        $files = $Path
    }

    Write-Information "==> ESRP signing tool: $EsrpTool"
    Write-Information "==> Working directory: $workDir"

    if (-not (Test-Path -LiteralPath $EsrpTool -PathType Leaf)) {
        Write-Error "ESRPClient.exe not found at $EsrpTool"
    }
    $EsrpTool = Convert-Path -LiteralPath $EsrpTool

    # Build the SignRequestFiles array, skipping blank manifest lines.
    Write-Information '==> Preparing files for signing...'
    $signRequestFiles = @(
        $files | Where-Object { $_ } | ForEach-Object { Get-SignRequestFile $_ }
    )
    if ($signRequestFiles.Count -eq 0) {
        Write-Error 'No files to sign'
    }
    Write-Information "==> Submitting $($signRequestFiles.Count) file(s)"

    # Generate the input JSON
    $inputJson = Join-Path $workDir 'input.json'
    $outputJson = Join-Path $workDir 'output.json'

    Write-Information "==> Generating input JSON: $inputJson"
    Write-JsonFile -Path $inputJson -InputObject ([ordered]@{
        Version     = '1.0.0'
        SignBatches = @(
            [ordered]@{
                SourceLocationType      = 'UNC'
                DestinationLocationType = 'UNC'
                SignRequestFiles        = $signRequestFiles
                SigningInfo             = [ordered]@{
                    Operations = @(
                        [ordered]@{
                            KeyCode       = $EsrpKeyCode
                            OperationCode = 'SigntoolSign'
                            ToolName      = 'sign'
                            ToolVersion   = '1.0'
                            Parameters    = [ordered]@{
                                OpusName   = 'Microsoft'
                                OpusInfo   = 'https://www.microsoft.com'
                                FileDigest = '/fd SHA256'
                                PageHash   = '/NPH'
                                TimeStamp  = '/tr "http://rfc3161.gtm.corp.microsoft.com/TSS/HttpTspServer" /td sha256'
                            }
                        }
                        [ordered]@{
                            KeyCode       = $EsrpKeyCode
                            OperationCode = 'SigntoolVerify'
                            ToolName      = 'sign'
                            ToolVersion   = '1.0'
                            Parameters    = @{}
                        }
                    )
                }
            }
        )
    })

    # Generate policy JSON
    Write-Information '==> Generating policy JSON...'
    $policyJson = Join-Path $workDir 'policy.json'
    Write-JsonFile -Path $policyJson -InputObject ([ordered]@{
        Version       = '1.0.0'
        Intent        = 'ProductRelease'
        ContentType   = 'Binaries'
        ContentOrigin = '1stParty'
        ProductState  = 'Current'
        Audience      = 'ExternalBroad'
    })

    # Use auth JSON from -EsrpAuth. It references the ADO system access token
    # via the SYSTEM_ACCESSTOKEN environment variable, which the ESRP client
    # inherits from this process.
    $env:ESRP_AUTH_CONFIG = Convert-Path -LiteralPath $EsrpAuth
    $env:ESRP_POLICY_CONFIG = $policyJson

    # Print generated JSON files for debugging
    Show-File -Title 'Auth JSON' -Path $env:ESRP_AUTH_CONFIG
    Show-File -Title 'Policy JSON' -Path $policyJson
    Show-File -Title 'Input JSON' -Path $inputJson

    # Sign the files
    Write-Information "==> ESRP_AUTH_CONFIG=$env:ESRP_AUTH_CONFIG"
    Write-Information "==> ESRP_POLICY_CONFIG=$env:ESRP_POLICY_CONFIG"
    Write-Information "==> Running: $EsrpTool sign -i $inputJson -o $outputJson"
    & $EsrpTool sign -i $inputJson -o $outputJson
    if ($LASTEXITCODE -ne 0) {
        Write-Error "ESRP signing failed (exit $LASTEXITCODE)"
    }

    Write-Information '==> Signing complete.'
    Show-File -Title 'Output JSON' -Path $outputJson
} finally {
    Remove-Item -LiteralPath $workDir -Recurse -Force -ErrorAction Ignore
    Remove-Item -Path Env:ESRP_AUTH_CONFIG, Env:ESRP_POLICY_CONFIG -ErrorAction Ignore
}
