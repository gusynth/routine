param([string]$DotNetRuntimeVersion='10.0.2')
$ErrorActionPreference='Stop'
function Get-RoutineBuildHash([string]$Path){$stream=[IO.File]::OpenRead($Path);$sha=[Security.Cryptography.SHA256]::Create();try{return ([BitConverter]::ToString($sha.ComputeHash($stream))).Replace('-','').ToLowerInvariant()}finally{$stream.Dispose();$sha.Dispose()}}
function Write-CombinedInstaller([string]$BaseExe,[string]$ZipPath,[string]$OutExe){
    $dir = Split-Path -Parent $OutExe
    if ($dir) { New-Item -ItemType Directory -Force -Path $dir | Out-Null }
    $baseLen = (Get-Item -LiteralPath $BaseExe).Length
    $zipLen = (Get-Item -LiteralPath $ZipPath).Length
    $out = [IO.File]::Open($OutExe,[IO.FileMode]::Create,[IO.FileAccess]::Write,[IO.FileShare]::None)
    try {
        $b = [IO.File]::OpenRead($BaseExe); try { $b.CopyTo($out) } finally { $b.Dispose() }
        $z = [IO.File]::OpenRead($ZipPath); try { $z.CopyTo($out) } finally { $z.Dispose() }
        $footer = New-Object byte[] 24
        [BitConverter]::GetBytes([int64]$baseLen).CopyTo($footer, 0)
        [BitConverter]::GetBytes([int64]$zipLen).CopyTo($footer, 8)
        [Text.Encoding]::ASCII.GetBytes('RTNPAYL1').CopyTo($footer, 16)
        $out.Write($footer, 0, $footer.Length)
    } finally { $out.Dispose() }
}

$root=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$version=(Get-Content -LiteralPath (Join-Path $root 'package.json') -Raw|ConvertFrom-Json).version
$buildRoot=Join-Path $root ('artifacts\installer-build\'+[Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Force -Path $buildRoot|Out-Null
$payloadLog=Join-Path $buildRoot 'payload.log'

& (Join-Path $PSScriptRoot 'build-install-payload.ps1') -DotNetRuntimeVersion $DotNetRuntimeVersion | Tee-Object -FilePath $payloadLog
if($LASTEXITCODE -ne 0){throw 'Falha no payload.'}

$hostLine=Get-Content -LiteralPath $payloadLog|Where-Object {$_ -like 'HOST EXE: *'}|Select-Object -Last 1
if(-not $hostLine){throw 'Executavel unificado nao identificado.'}
$hostExe=$hostLine.Substring('HOST EXE: '.Length)

$payloadLine=Get-Content -LiteralPath $payloadLog|Where-Object {$_ -like 'Internal installer payload*'}|Select-Object -Last 1
if(-not $payloadLine){throw 'Payload nao identificado.'}
$payload=$payloadLine.Substring($payloadLine.IndexOf(': ')+2)

$release=Join-Path $root 'releases';New-Item -ItemType Directory -Force -Path $release|Out-Null
$output=Join-Path $release ('Routine-'+$version+'-Setup.exe')
try {
    Write-CombinedInstaller -BaseExe $hostExe -ZipPath $payload -OutExe $output
}
catch [System.IO.IOException] {
    # Do not interrupt a user's open installer just to replace the build.
    $output=Join-Path $release ('Routine-'+$version+'-Setup-'+(Get-Date -Format 'yyyyMMdd-HHmmss')+'.exe')
    Write-CombinedInstaller -BaseExe $hostExe -ZipPath $payload -OutExe $output
}

$hash=Get-RoutineBuildHash $output
[IO.File]::WriteAllText(($output+'.sha256'),$hash+'  '+[IO.Path]::GetFileName($output)+[Environment]::NewLine,[Text.Encoding]::ASCII)
$hostBytes=(Get-Item -LiteralPath $hostExe).Length
$payloadBytes=(Get-Item -LiteralPath $payload).Length
$report=@{version=$version;architecture='win-x64';dotNet=$DotNetRuntimeVersion;sha256=$hash;bytes=(Get-Item -LiteralPath $output).Length;hostExeBytes=$hostBytes;payloadBytes=$payloadBytes;payloadSha256=(Get-RoutineBuildHash $payload);packaging='single-runtime-overlay';signed=$false;type='installer'}
[IO.File]::WriteAllText(($output+'.build.json'),($report|ConvertTo-Json),[Text.UTF8Encoding]::new($false))
Write-Output ('INSTALLER: '+$output)
Write-Output ('HOST EXE: '+$hostExe+' ('+$hostBytes+' bytes)')
Write-Output ('PAYLOAD: '+$payload+' ('+$payloadBytes+' bytes)')
Write-Output ('BUILD WORKSPACE: '+$buildRoot)
