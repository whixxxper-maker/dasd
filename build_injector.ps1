$ErrorActionPreference='Stop'
$root=Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$ui=Join-Path $root 'work\injector-ui'
$backend=Join-Path $root 'work\injector-single'
$out=Join-Path $root 'outputs\DASD-FIND-2026-12-08'
$payload=Join-Path $PSScriptRoot 'DASD.dll'
$report=Get-Content -LiteralPath "$PSScriptRoot\report.json" -Raw | ConvertFrom-Json
if((Get-FileHash -LiteralPath $payload).Hash.ToLowerInvariant() -ne $report.sha256) { throw 'Unexpected module hash' }
$tests=Get-Content -LiteralPath "$PSScriptRoot\test-results.json" -Raw | ConvertFrom-Json
if(!$report.windows_image.valid_image -or $tests.passed -ne 380 -or $tests.candidate_sha256 -ne $report.sha256) { throw 'Module validation incomplete' }
New-Item -ItemType Directory -Force $out | Out-Null
& 'C:\Windows\Microsoft.NET\Framework\v4.0.30319\csc.exe' /nologo /target:winexe /platform:x86 /optimize+ /codepage:65001 "/out:$out\DASD Injector.exe" "/win32manifest:$PSScriptRoot\injector\app.manifest" /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll "/resource:$ui\assets\artwork.png,artwork.png" "/resource:$ui\assets\brand.png,brand.png" "/resource:$ui\assets\samp-icon.png,samp-icon.png" "/resource:$payload,DASD.dll" "/resource:$backend\default.actor.cfg,default.actor.cfg" "$PSScriptRoot\injector\Program.cs" "$PSScriptRoot\injector\Theme.cs" "$PSScriptRoot\injector\Loader.cs" "$PSScriptRoot\injector\Payload.cs"
if($LASTEXITCODE -ne 0) { throw 'Compilation failed' }
Get-Item -LiteralPath (Join-Path $out 'DASD Injector.exe') | Select-Object Name,Length
