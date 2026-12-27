param(
    [string]$Version = 'V1.3.4',
    [string]$CertSubject = 'KCL PRO'
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$release = Join-Path $root 'release'
$staging = Join-Path $release 'staging\KCLPro'
New-Item -ItemType Directory -Path $release, $staging, (Join-Path $staging 'PCL\Pictures') -Force | Out-Null

# 1. Updater
$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$updater = Join-Path $root 'installer\KCLProUpdater.exe'
& $csc /nologo /target:winexe /optimize+ "/out:$updater" /r:System.dll /r:System.Core.dll /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll (Join-Path $root 'installer\KclUpdater.cs')
if ($LASTEXITCODE -ne 0) { throw 'Updater build failed' }

# 2. KclGlass
$dll = Join-Path $root 'src\KclGlass\bin\Release\KclGlass.dll'
& dotnet build (Join-Path $root 'src\KclGlass\KclGlass.csproj') -c Release --nologo
if ($LASTEXITCODE -ne 0) { throw 'KclGlass build failed' }

# 3. Sign DLL
$cert = Get-ChildItem Cert:\CurrentUser\My | Where-Object { $_.Subject -like "*$CertSubject*" } | Select-Object -First 1
if ($cert) { Set-AuthenticodeSignature -FilePath $dll -Certificate $cert -HashAlgorithm SHA256 | Out-Null }

# 4. Stage payload
Copy-Item $dll (Join-Path $staging 'KclGlass.dll') -Force
Copy-Item (Join-Path $root 'out\Plain Craft Launcher.exe') $staging -Force
Copy-Item $updater $staging -Force
Copy-Item (Join-Path $root 'assets\KCL_sunset_wallpaper.png') (Join-Path $staging 'PCL\Pictures') -Force
$meta = [ordered]@{
    creatorName = 'KAZE17'; creatorInfo = 'KCLPro二创者'; launcherName = 'KCLPro';
    version = $Version; announcement = ''; theme = '0'
}
$meta | ConvertTo-Json | Set-Content (Join-Path $staging 'PCL\KCLPro.json') -Encoding UTF8
$zip = Join-Path $release 'KCLPro_payload.zip'
if (Test-Path $zip) { Remove-Item $zip -Force }
[IO.Compression.ZipFile]::CreateFromDirectory($staging, $zip, 'Optimal', $false)

# 5. Installer
$setup = Join-Path $release 'KCLPro_Setup.exe'
& $csc /nologo /target:winexe /optimize+ "/out:$setup" "/win32icon:$(Join-Path $root 'assets\KCLPro.ico')" "/resource:$zip,payload.zip" "/resource:$(Join-Path $root 'assets\KCLPro_icon.png'),kclicon.png" /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll (Join-Path $root 'installer\Installer.cs')
if ($LASTEXITCODE -ne 0) { throw 'Installer build failed' }
if ($cert) { Set-AuthenticodeSignature -FilePath $setup -Certificate $cert -HashAlgorithm SHA256 | Out-Null }

# 6. Manifest
$ver = $Version.TrimStart('V', 'v')
$hp = (Get-FileHash $zip -Algorithm SHA256).Hash.ToLower()
$hi = (Get-FileHash $setup -Algorithm SHA256).Hash.ToLower()
$manifest = [ordered]@{
    version = $ver; versionText = $Version; published = (Get-Date -Format 'yyyy-MM-dd');
    notes = 'KCL PRO ' + $Version;
    payloadUrl = "https://github.com/KAZE17-NL/KCLPro/releases/download/v$ver/KCLPro_payload.zip";
    payloadSha256 = $hp; payloadSize = (Get-Item $zip).Length;
    installerUrl = "https://github.com/KAZE17-NL/KCLPro/releases/download/v$ver/KCLPro_Setup.exe";
    installerSha256 = $hi; installerSize = (Get-Item $setup).Length
}
$manifest | ConvertTo-Json | Set-Content (Join-Path $root 'update\manifest.json') -Encoding UTF8
$manifest | ConvertTo-Json | Set-Content (Join-Path $release 'manifest.json') -Encoding UTF8
Write-Host "Built $Version -> $zip ($hp) / $setup ($hi)"