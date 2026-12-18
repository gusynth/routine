param([string]$NodeRuntime = (Get-Command node.exe -ErrorAction Stop).Source, [string]$DotNetRuntimeVersion = '10.0.2')
$ErrorActionPreference = 'Stop'
function Get-RoutineBuildHash([string]$Path){$stream=[IO.File]::OpenRead($Path);$sha=[Security.Cryptography.SHA256]::Create();try{return ([BitConverter]::ToString($sha.ComputeHash($stream))).Replace('-','').ToLowerInvariant()}finally{$stream.Dispose();$sha.Dispose()}}
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$version = (Get-Content -LiteralPath (Join-Path $root 'package.json') -Raw | ConvertFrom-Json).version
$release = Join-Path $root 'artifacts\installer-payload'
$staging = Join-Path $release ('windows-' + [Guid]::NewGuid().ToString('N'))
$destination = Join-Path $staging 'Routine'
$hostExeDir = Join-Path $staging 'host-exe'
New-Item -ItemType Directory -Force -Path $destination,$hostExeDir | Out-Null

$nodeInfo = (& $NodeRuntime -p 'JSON.stringify({version:process.version,arch:process.arch,platform:process.platform})') | ConvertFrom-Json
if ($LASTEXITCODE -ne 0 -or $nodeInfo.platform -ne 'win32' -or $nodeInfo.arch -ne 'x64' -or [int]($nodeInfo.version.Split('.')[0].TrimStart('v')) -lt 22) { throw 'Use um runtime Node.js Windows x64 >= 22.' }

# Copia apenas arquivos de runtime (sem public/scene legado nem assets/fonts ja embutidos no .exe)
$files = @('server.js','package.json','lib','LICENSE','README.md','SECURITY.md','THIRD_PARTY_NOTICES.md')
foreach ($relative in $files) {
    $target = Join-Path $destination $relative
    New-Item -ItemType Directory -Force -Path (Split-Path -Parent $target) | Out-Null
    Copy-Item -LiteralPath (Join-Path $root $relative) -Destination $target -Recurse
}

# public/ sem public/scene (cena Three.js legada substituida por pixel canvas)
$pubDest = Join-Path $destination 'public'
New-Item -ItemType Directory -Force -Path $pubDest | Out-Null
Get-ChildItem -LiteralPath (Join-Path $root 'public') | Where-Object { $_.Name -ne 'scene' } | ForEach-Object {
    Copy-Item -LiteralPath $_.FullName -Destination (Join-Path $pubDest $_.Name) -Recurse
}

# assets/ apenas icones e logo de runtime (fontes ja estao embutidas em Routine.exe)
$assetsDest = Join-Path $destination 'assets'
New-Item -ItemType Directory -Force -Path $assetsDest | Out-Null
foreach ($assetFile in @('routine.ico','routine-tray.ico','routine.png')) {
    Copy-Item -LiteralPath (Join-Path $root ('assets\' + $assetFile)) -Destination (Join-Path $assetsDest $assetFile)
}

[IO.File]::WriteAllText((Join-Path $destination 'routine.install.json'), (@{ appId='Routine';layoutVersion=2;dataMode='user';desktopEngine='wpf-native';version=$version } | ConvertTo-Json), [Text.UTF8Encoding]::new($false))

$nodeDirectory = Join-Path $destination 'runtime\node'
New-Item -ItemType Directory -Force -Path $nodeDirectory | Out-Null
Copy-Item -LiteralPath $NodeRuntime -Destination (Join-Path $nodeDirectory 'node.exe')
Invoke-WebRequest -UseBasicParsing -Uri ('https://raw.githubusercontent.com/nodejs/node/' + $nodeInfo.version + '/LICENSE') -OutFile (Join-Path $nodeDirectory 'LICENSE.txt')

# Instala dependencias de producao usando lockfile temporario e remove lockfile + lixo de teste/docs
$tmpLock = Join-Path $destination 'package-lock.json'
Copy-Item -LiteralPath (Join-Path $root 'package-lock.json') -Destination $tmpLock
Push-Location $destination
try { & npm.cmd ci --omit=dev --ignore-scripts; if ($LASTEXITCODE -ne 0) { throw 'Falha ao preparar dependencias de producao.' } } finally { Pop-Location }
Remove-Item -LiteralPath $tmpLock -Force -ErrorAction SilentlyContinue

$nmPath = Join-Path $destination 'node_modules'
if (Test-Path -LiteralPath $nmPath) {
    Get-ChildItem -LiteralPath $nmPath -Recurse -Directory -Force | Where-Object { $_.Name -in @('test','tests','__tests__','example','examples','docs') } | Sort-Object { $_.FullName.Length } -Descending | ForEach-Object {
        if (Test-Path -LiteralPath $_.FullName) { Remove-Item -LiteralPath $_.FullName -Recurse -Force -ErrorAction SilentlyContinue }
    }
    Get-ChildItem -LiteralPath $nmPath -Recurse -File -Force | Where-Object {
        ($_.Name -in @('History.md','HISTORY.md','CHANGELOG.md','Changelog.md','README.md','Readme.md','readme.md','.npmignore','.eslintrc','.eslintrc.json','.editorconfig','browser.js')) -and
        ($_.Name -notlike 'LICENSE*') -and ($_.Name -notlike 'NOTICE*')
    } | ForEach-Object {
        # Only drop browser.js inside pngjs (never needed in Node runtime)
        if ($_.Name -eq 'browser.js' -and $_.FullName -notmatch '\\pngjs\\') { return }
        Remove-Item -LiteralPath $_.FullName -Force -ErrorAction SilentlyContinue
    }
}

# Publica o binario unico unificado (App + Setup + Desinstalador) UMA unica vez
& dotnet publish (Join-Path $root 'desktop\RoutineDesktop.csproj') -c Release -r win-x64 --self-contained true ('-p:RuntimeFrameworkVersion=' + $DotNetRuntimeVersion) -p:AssemblyName=Routine -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:SatelliteResourceLanguages=pt-BR%3Ben -p:DebugType=None -p:DebugSymbols=false -p:NuGetAudit=false -o $hostExeDir
if ($LASTEXITCODE -ne 0) { throw 'Falha ao compilar Routine.exe unificado autocontido.' }
$hostExe = Join-Path $hostExeDir 'Routine.exe'
if (-not (Test-Path -LiteralPath $hostExe)) { throw 'Routine.exe unificado nao foi gerado.' }

$licenseRoot=Join-Path $destination 'runtime\licenses';New-Item -ItemType Directory -Force -Path $licenseRoot|Out-Null
Copy-Item -LiteralPath (Join-Path $root 'assets\fonts\Jersey15-OFL.txt') -Destination (Join-Path $licenseRoot 'Jersey15-OFL.txt')
Copy-Item -LiteralPath (Join-Path $root 'assets\fonts\JetBrainsMono-OFL.txt') -Destination (Join-Path $licenseRoot 'JetBrainsMono-OFL.txt')
$nugetCache=if($env:NUGET_PACKAGES){$env:NUGET_PACKAGES}else{Join-Path $env:USERPROFILE '.nuget\packages'}
$runtimeLicenses=@{
 'dotnet-LICENSE.txt'=('microsoft.netcore.app.runtime.win-x64\'+$DotNetRuntimeVersion+'\LICENSE.TXT');
 'dotnet-THIRD-PARTY-NOTICES.txt'=('microsoft.netcore.app.runtime.win-x64\'+$DotNetRuntimeVersion+'\THIRD-PARTY-NOTICES.TXT');
 'windowsdesktop-LICENSE.txt'=('microsoft.windowsdesktop.app.runtime.win-x64\'+$DotNetRuntimeVersion+'\LICENSE')
}
foreach($name in $runtimeLicenses.Keys){
    $src = Join-Path $nugetCache $runtimeLicenses[$name]
    if (Test-Path -LiteralPath $src) { Copy-Item -LiteralPath $src -Destination (Join-Path $licenseRoot $name) }
}

# Gera manifesto incluindo Routine.exe (que sera extraido do proprio instalador via overlay)
$hashes = @{}
$hashes['Routine.exe'] = Get-RoutineBuildHash $hostExe
Get-ChildItem -LiteralPath $destination -Recurse -File | ForEach-Object { $name=$_.FullName.Substring($destination.Length+1).Replace('\','/'); $hashes[$name]=Get-RoutineBuildHash $_.FullName }
$manifest = @{ version=$version;layoutVersion=2;architecture='win-x64';node=$nodeInfo.version;dotNet=$DotNetRuntimeVersion;webView2='none';packaging='single-runtime-overlay';files=$hashes } | ConvertTo-Json -Depth 5
[IO.File]::WriteAllText((Join-Path $destination 'PROGRAM-MANIFEST.json'),$manifest,[Text.UTF8Encoding]::new($false))

$archive = Join-Path $staging 'Routine-payload.zip'
Add-Type -AssemblyName System.IO.Compression,System.IO.Compression.FileSystem
$payloadZip=[IO.Compression.ZipFile]::Open($archive,[IO.Compression.ZipArchiveMode]::Create)
try {
 Get-ChildItem -LiteralPath $destination -Recurse -File|ForEach-Object {
  $entry='Routine/'+$_.FullName.Substring($destination.Length+1).Replace('\','/')
  [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($payloadZip,$_.FullName,$entry,[IO.Compression.CompressionLevel]::Optimal)|Out-Null
 }
} finally {$payloadZip.Dispose()}
((Get-RoutineBuildHash $archive) + '  ' + [IO.Path]::GetFileName($archive)) | Set-Content -LiteralPath ($archive + '.sha256') -Encoding ASCII
Write-Output ('Program directory: ' + $destination)
Write-Output ('HOST EXE: ' + $hostExe)
Write-Output ('Internal installer payload (not a portable release): ' + $archive)
